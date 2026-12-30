using UnityEngine;
using UnityEngine.SceneManagement;

namespace OtterLocomotion
{
    // Optional surface interaction. The controller owns keyboard edges, gears and the
    // rigidbody. This component owns the candidate set and one confirmed swim route.
    [DefaultExecutionOrder(650), DisallowMultipleComponent, RequireComponent(typeof(OtterControls))]
    public sealed partial class SurfacePickup : MonoBehaviour
    {
        [Min(.1f)] public float radius = 1.46f;
        [Tooltip("Ball offsets from the starting position, in metres along world X and Z.")]
        public Vector2[] spawns = System.Array.Empty<Vector2>();
        public Shader markerShader;

        enum Phase { Free, StandReach, Recline, Approach, Gather, Dock }
        Phase phase;
        bool attemptedReach;
        OtterControls controls;
        Water water;
        Rigidbody body;
        PathRider rider;
        OtterFloatBall[] balls;
        bool[] available;
        bool waitForRelease;
        PickupMarkers markers;
        readonly Collider[] hits = new Collider[16];
        PickupRoute route;
        // Choose once on confirmation. Hovering or an extra render frame
        // must never reroll the animation or advance Unity's world RNG.
        readonly System.Random choices = new System.Random();
        internal int StyleOverride = -1;
#if UNITY_EDITOR
        public void SetReplayStyle(bool scoop) => StyleOverride = scoop ? 1 : 0;
#endif
        internal bool Scooping => route.style == PickupRoute.Style.Scoop;
        internal float Dip { get; private set; }
        internal float Draft { get; private set; }
        internal float ScoopSupport => Swimming && Scooping ? Mathf.SmoothStep(0f,1f,-Dip / (.052f * controls.BodyLength)) : 0f;
        internal float Paddle { get; private set; }

        // Only the accepted route is measured. No per-candidate allocation or
        // resampling during hover. The same station drives depth and bank.
        const int Divisions = 32;
        readonly float[] lengths = new float[Divisions + 1];
        float previousRun, run, previousRelease, release;
        float Span => lengths[Divisions];
        void MeasureApproach()
        {
            previousRun = run = previousRelease = release = 0f;
            Vector3 p = arc.At(0f);
            for (int i = 1; i <= Divisions; ++i)
            {
                Vector3 next = arc.At(i / (float)Divisions);
                lengths[i] = lengths[i - 1] + Vector3.Distance(next, p);
                p = next;
            }
        }

        float DistanceAt(float t)
        {
            float u = Mathf.Clamp01(t) * Divisions;
            int i = Mathf.Min((int)u, Divisions - 1);
            return Mathf.Lerp(lengths[i], lengths[i + 1], u - i);
        }

        internal float SweepWeight => Swimming && Scooping
            ? Screw.Ease(Mathf.InverseLerp(0f, .22f, Mathf.Lerp(previousRun, run, OtterControls.SwimRenderProgress) / Mathf.Max(.001f, Span)))
                * (1f - Mathf.Lerp(previousRelease, release, OtterControls.SwimRenderProgress)) : 0f;

        internal float StationRoll(float behind)
        {
            float f = OtterControls.SwimRenderProgress;
            float travel = Mathf.Lerp(previousRun, run, f);
            float fade = Mathf.Lerp(previousRelease, release, f);
            float s = Mathf.Clamp01((travel - behind) / Mathf.Max(.001f, Span));
            return route.Roll(s) * (1f - fade);
        }
        int streak, previousStyle = -1;
        PickupRoute.Arc arc;
        float elapsed, fromRoll, lastRoll, lastFocus;
        Vector3 drift, initialBall, fromHeading;
        OtterFloatBall Target => TargetIndex >= 0 ? balls[TargetIndex] : null;
        internal OtterFloatBall Item(int slot) => balls[slot];
        public int Count => balls?.Length ?? 0;
        public int TargetIndex { get; private set; } = -1;
        public int Hovered { get; private set; } = -1;
        public bool Preview { get; private set; }
        public bool Busy => phase != Phase.Free || Acting;
        public bool Available(int index) => Preview && available[index];
        public Vector3 Position(int index) => balls[index].View.position;
        public bool IsVisible(int index) => Valid(index) && balls[index].View.gameObject.activeInHierarchy;
        internal bool StandingReach => phase == Phase.StandReach;
        internal bool Swimming => phase == Phase.Approach || phase == Phase.Gather;
        internal bool Recovered => phase == Phase.Gather && elapsed >= arc.seconds;
        internal float Roll { get; private set; }
        internal float ShownRoll => Mathf.Lerp(lastRoll, Roll, OtterControls.SwimRenderProgress);
        internal float Speed { get; private set; }
        internal Vector3 Heading { get; private set; }
        internal string Status => Notice ?? (Acting ? Action.ToString() : walking ? "Swimming to strike" :
            Busy ? "Picking up" : controls.HoldingBall ? ThrowStatus
            : InFlight ? "In flight" : "Hold Q and click a floating item");
        float focus;
        internal float Focus => Mathf.Lerp(lastFocus, focus, OtterControls.SwimRenderProgress);
        internal float LookWeight => .55f * Focus;

        internal void Initialize(OtterControls owner, Water surface, Rigidbody swimmer, PathRider path)
        {
            controls = owner;
            water = surface;
            body = swimmer;
            rider = path;
            if (!rider || !markerShader)
            {
                Debug.LogError("Surface pickup requires a PathRider and a pickup marker shader.", this);
                enabled = false;
                return;
            }
            balls = new OtterFloatBall[spawns.Length];
            available = new bool[balls.Length];
            for (int i = 0; i < balls.Length; i++)
            {
                Vector2 offset = spawns[i];
                Vector3 spawn = transform.position + new Vector3(offset.x, 0, offset.y);
                balls[i] = new OtterFloatBall(spawn, water.HeightAt(spawn), controls.BodyLength, controls.floatBallMaterial);
            }
            InitPocket();
            markers = new PickupMarkers(markerShader, balls);
            SetVisible(isActiveAndEnabled);
        }

        void OnDisable() => SetVisible(false);
        void OnEnable() => SetVisible(true);
        void OnDestroy()
        {
            if (chime) { Destroy(chime.clip); Destroy(chime); }
            markers?.Dispose();
            if (balls != null) foreach (var ball in balls) ball.DestroyView();
        }

        internal void SetVisible(bool shown)
        {
            if (balls == null) return;
            if (!shown)
            {
                CancelAim();
                markers.HideTrail();
                draw = 0f;
                End();
                ResetTaps();
                ResetCargo();
                pending = false;
                Preview = false;
                markers.Hide();
            }
            for (int i = 0; i < balls.Length; ++i) balls[i].SetVisible(shown && (!balls[i].Suspended || mounted == i));
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);
        Vector3 Surface(Vector3 v) => Flat(v) + Vector3.up * water.HeightAt(v);
        Vector3 Flow(Vector3 p) => Flat(water.CurrentAt(Surface(p)));
        Vector3 Pace => Flat(body.GetPointVelocity(body.position)) - controls.WaterVelocity;

        internal void Float(float dt)
        {
            if (balls == null) return;
            for (int i = 0; i < balls.Length; ++i)
            {
                var ball = balls[i];
                if (attached[i] || ball.Resting || ball.Suspended || ball.Held || ball.Flying) continue;
                Vector3 move = Flow(ball.Position) * dt;
                if (move != Vector3.zero && !Clear(ball.Position, ball.Position + move, ball.Radius))
                    move = Vector3.zero;
                // Sample at the end of the drift, including while the paws reach.
                ball.Step(dt, water.HeightAt(ball.Position + move) - .26f * ball.Radius);
                ball.Drift(move);
            }
        }

        // Optional world response for light flotsam. Never nudge a reserved
        // catch, wake a hidden object, or tunnel through the solid bank.
        internal bool Nudge(int index, Vector3 offset)
        {
            var ball = balls[index];
            if (Reserved(index) || attached[index] || ball.Suspended || ball.Held || ball.Reaching || ball.Flying) return false;
            var end = ball.Position + Flat(offset);
            if (!Clear(ball.Position, end, ball.Radius)) return false;
            end.y = water.HeightAt(end) + .74f * ball.Radius;
            ball.Drift(end - ball.Position);
            return true;
        }

        // A swept sphere also detects starting overlaps. Exclude the swimmer's own rig.
        bool Clear(Vector3 a, Vector3 b, float width, Collider standingRock = null)
        {
            if (width >= .45f * controls.RibbonLength && HullClear != null && !HullClear(a,b)) return false;
            Vector3 start = Surface(a), end = Surface(b);
            return ClearWorld(start, end, width, standingRock)
                && (!standingRock || ClearWorld(start, end, StandRadius));
        }

        bool ClearWorld(Vector3 a, Vector3 b, float width, Collider standingRock = null)
        {
            int count = gameObject.scene.GetPhysicsScene().OverlapCapsule(a, b, width,
                hits, controls.contactLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit != standingRock && hit.attachedRigidbody != body && !hit.transform.IsChildOf(transform)
                    && !Physics.GetIgnoreLayerCollision(gameObject.layer, hit.gameObject.layer)) return false;
            }
            return true;
        }

        PickupRoute Plan(OtterFloatBall ball, PickupRoute.Style style = PickupRoute.Style.Flank, float hand = 1f) => new PickupRoute(Flat(body.position), Flat(ball.Position),
            body.rotation * Vector3.forward, Pace, controls.BodyLength,
            controls.Gears.GatherPosture == Posture.Prone, controls.Gears.Gear != Gear.Park,
            rider.AppliedBend, style, hand);

        bool TryRoute(OtterFloatBall ball, bool commit, out PickupRoute result)
        {
            bool canDip = Flat(ball.Position - body.position).sqrMagnitude > .36f * controls.BodyLength * controls.BodyLength
                && water.SurfaceY - water.FloorY > controls.BodyLength * .82f;
            int first = !commit ? 0 : StyleOverride >= 0 ? StyleOverride : streak >= 2 ? 1 - previousStyle : choices.Next(2);
            if (commit && AwaitingDrop && warning == CargoUse.Pickup && warnedTarget == TargetIndex)
                first = (int)PickupRoute.Style.Scoop;
            float hand = commit && choices.Next(2) == 0 ? -1f : 1f;
            bool symmetric = Vector3.Angle(body.rotation * Vector3.forward, Flat(ball.Position - body.position)) < 15f;
            for (int j = 0; j < 2; ++j)
            {
                int index = first ^ j;
                if (index == 1 && !canDip) continue;
                result = Plan(ball, (PickupRoute.Style)index, hand);
                if (!Open(ball, result, 0f))
                {
                    if (!symmetric) continue;
                    result = Plan(ball, (PickupRoute.Style)index, -hand);
                    if (!Open(ball, result, 0f)) continue;
                }
                if (commit)
                {
                    if (mounted >= 0 && result.TipsCargo())
                    {
                        if (!ConfirmCargo(CargoUse.Pickup, TargetIndex)) return false;
                        releaseOnTilt = true;
                    }
                    else ClearWarning();
                    streak = index == previousStyle ? streak + 1 : 1;
                    previousStyle = index;
                }
                return true;
            }
            result = default;
            return false;
        }

        // Recheck the direct reach AND the swept body. No navigation around a blocked ball.
        bool Open(OtterFloatBall ball, PickupRoute plan, float progress)
        {
            Vector3 start = Flat(body.position);
            if (!Clear(start, ball.Position, 1.15f * ball.Radius)) return false;
            var path = plan.approach;
            Vector3 flow = Flow(ball.Position);
            Vector3 previous = start;
            for (int j = 1; j <= 10; ++j)
            {
                float t = Mathf.Lerp(progress, 1f, .1f * j);
                Vector3 p = path.At(t) + flow * ((t - progress) * path.seconds);
                if (phase == Phase.Approach) p += drift;
                if (!Clear(previous, p, .52f * controls.RibbonLength)) return false;
                previous = p;
            }
            return Clear(previous, ball.Position + flow * ((1f - progress) * path.seconds), ball.Radius);
        }

        bool AtSurface => !controls.Gears.Underwater && !controls.DivePath.DivingOrSurfacing
            && !rider.JumpActive && !controls.Gears.Braking;

        internal bool WantsPointer(bool held)
        {
            if (secondDown) return false;
            if (!held) waitForRelease = false;
            // A fresh Q held during the return stroke can start aiming at the
            // handoff. The original selection press still requires a release.
            else if ((Busy && !controls.HoldingBall) || InFlight || !(AtSurface || controls.HoldingBall && (AirWindow || PreparingJump)))
                waitForRelease = true;
            return held && !waitForRelease;
        }

        internal void ReadPointer(bool held, bool click, Vector2 pointer, bool interrupt)
        {
            if (balls == null) return;
            var cam = controls.PointerCamera;
            // A rejected gesture or the first drop reminder must not break
            // the exchange. A confirmed departure keeps the current pair.
            bool stop = action == PocketMove.Swap ? releaseOnTilt : interrupt;
            if (Busy && action != PocketMove.Eat && (!AtSurface || stop)) End();
            StepPocket();
            ReadThrow(held, click, pointer, interrupt);
            Preview = held && !waitForRelease && !interrupt && !Busy && AtSurface && !controls.HoldingBall && cam;
            Hovered = -1;
            if (!Preview) return;
            float closest = float.PositiveInfinity;
            for (int i = 0; i < balls.Length; ++i)
            {
                var ball = balls[i];
                Vector3 p = ball.Position;
                available[i] = !ball.Suspended && !attached[i] && Flat(p - body.position).sqrMagnitude <= radius * radius
                    && !rider.OnPostureManeuver && CanGather(i, p);
                if (!available[i] || !cam.pixelRect.Contains(pointer)) continue;
                Vector3 pixel = cam.WorldToScreenPoint(p);
                float pad = Vector3.Distance(pixel, cam.WorldToScreenPoint(p + cam.transform.right * ball.Radius));
                float distance = ((Vector2)pixel - pointer).sqrMagnitude;
                float hit = Mathf.Max(10f, 1.65f * pad);
                if (pixel.z <= 0f || distance > hit * hit || distance >= closest) continue;
                Hovered = i;
                closest = distance;
            }
            if (!click || Hovered < 0) return;
            waitForRelease = true;
            TargetIndex = Hovered;
            Preview = false;
            if (controls.Gears.Upright)
            {
                if (WithinPaws(Target, out var face))
                {
                    // Reserve the item, never a horizontal route. The body may
                    // turn in place, but only the pads can complete this catch.
                    controls.BeginDock(Target);
                    Heading = face;
                    elapsed = 0f;
                    attemptedReach = false;
                    phase = Phase.StandReach;
                }
                else LeaveLookout();
                return;
            }
            GatherFromWater();
        }

        bool CanGather(int i, Vector3 point)
        {
            if (controls.Gears.Upright && WithinPaws(balls[i], out _)) return true;
            if (LedgeAt(i, point, out var normal))
                return DockPlan(point, normal, true, false);
            return TryRoute(balls[i], false, out _);
        }

        bool WithinPaws(OtterFloatBall item, out Vector3 face)
        {
            Vector3 delta = item.Position - body.position;
            face = Flat(delta).normalized;
            if (face == Vector3.zero || controls.LookoutWeight < .98f) return false;
            // Rotate the target back into the current shoulder frame. This
            // tests the two arm chains without sliding the root to make it fit.
            var unturn = Quaternion.FromToRotation(face, Flat(body.rotation * Vector3.forward).normalized);
            Vector3 at = body.position + unturn * delta;
            return InReach(at) && controls.PawsCanReach(at, item.Radius)
                && Clear(body.position, item.Position, item.Radius);
        }

        void LeaveLookout()
        {
            Target.CancelReach();
            controls.SelectPickup(Target);
            phase = Phase.Recline;
            elapsed = 0f;
        }

        void GatherFromWater()
        {
            phase = Phase.Approach;
            elapsed = 0f;
            if (LedgeAt(TargetIndex, Target.Position, out var normal))
            {
                if (!DockPlan(Target.Position, normal, true, true)) End();
                return;
            }
            controls.SelectPickup(Target);
            Approach();
        }

        bool ReachStanding(float dt)
        {
            if (Target.Held)
            {
                if (!Target.Gathered) return true;
                End();
                return false;
            }
            elapsed += dt;
            if (!controls.Gears.Upright || !AtSurface || Target.Suspended
                || !Clear(body.position, Target.Position, Target.Radius))
            {
                End();
                return false;
            }
            if (!Target.Reaching)
            {
                // If the pads missed a drifting object, switch to a stroke
                // instead of repeating the same reach at arm's length.
                if (attemptedReach || !WithinPaws(Target, out var face) || elapsed > 1.65f)
                {
                    LeaveLookout();
                    return false;
                }
                Heading = face;
                if (Vector3.Dot(Flat(body.rotation * Vector3.forward).normalized, face) > .99f)
                    attemptedReach = controls.ReachPickup(.25f);
            }
            return true;
        }

        void Approach()
        {
            drift = Vector3.zero;
            if (!TryRoute(Target, true, out route)) { End(); return; }
            Draft = body.position.y - water.HeightAt(body.position);
            arc = route.approach;
            if (Scooping) MeasureApproach();
            Heading = fromHeading = route.entry;
            fromRoll = Roll = 0f;
            Speed = Pace.magnitude;
            initialBall = Flat(Target.Position);
            drift = Vector3.zero;
            elapsed = 0f;
            phase = Phase.Approach;
        }

        void End()
        {
            ResetMeal();
            ClearDock();
            walking = false;
            action = PocketMove.None;
            anvil = -1;
            if (phase != Phase.Free && !controls.HoldingBall)
            {
                Target.CancelReach();
                controls.ReleasePickup();
                TargetIndex = -1;
            }
            lastFocus = focus = lastRoll = Roll = Speed = Dip = Paddle = 0;
            phase = Phase.Free;
        }

        internal bool Swim(float dt, out Vector3 step)
        {
            step = Vector3.zero;
            if (phase == Phase.StandReach) return ReachStanding(dt);
            if (phase == Phase.Recline)
            {
                // Periscope owns the return stroke. Re-plan from the real
                // water pose after the roll, with the item's current position.
                elapsed += dt;
                if (!AtSurface || elapsed > 2.5f || Target.Suspended
                    || !Clear(body.position, Target.Position, Target.Radius))
                {
                    End();
                    return false;
                }
                if (controls.LookoutWeight > .001f || rider.OnPostureManeuver) return false;
                GatherFromWater();
            }
            if (docking && !Acting) return DockStep(dt, out step);
            // Keep station through the hit. Otherwise the ordinary steering
            // handoff can carry the torso past the shelf during the downswing.
            if (action == PocketMove.Knock && controls.Gears.Gear == Gear.Park)
            {
                Heading = body.rotation * Vector3.forward;
                step = docking ? Recoil(dt) : Flat(controls.WaterVelocity) * dt;
                if (docking && !Clear(body.position, body.position + step, .52f * controls.RibbonLength, dockRock)) step = Vector3.zero;
                return true;
            }
            if (!Busy || Acting) return false;
            if (!AtSurface || rider.Maneuvering) { End(); return false; }
            if (walking && elapsed >= arc.seconds)
            {
                if (InReach(StrikeTarget)) StartStrike();
                else { End(); Hint("Out of reach"); }
                return false;
            }
            if (!walking && phase == Phase.Approach && Target.Held)
            {
                phase = Phase.Gather;
                fromRoll = Roll;
                fromHeading = Heading;
                arc = route.Recover(Flat(body.position), Pace, controls.BodyLength);
                elapsed = 0f;
                drift = Vector3.zero;
            }

            bool entering = phase == Phase.Approach;
            float t = Mathf.Clamp01(elapsed / arc.seconds);
            if (walking)
            {
                drift = Flat(StrikeTarget) - initialBall;
                if (drift.sqrMagnitude > .16f) { End(); return false; }
            }
            else if (entering)
            {
                drift = Flat(Target.Position) - initialBall;
                if (!Open(Target, route, t) || elapsed > arc.seconds + .27f) { End(); return false; }
                float remaining = arc.seconds - elapsed;
                if (!Target.Reaching && remaining <= .40f) controls.ReachPickup(Mathf.Max(.16f, remaining - 2.5f * dt));
            }
            else if (t >= 1f) { End(); return false; }

            elapsed += dt;
            // Clamp only a fractional final tick. A missed contact must still
            // advance the grace timer, otherwise the swimmer treads forever.
            if (Mathf.Abs(arc.seconds - elapsed) < .001f * dt) elapsed = arc.seconds;
            float next = Mathf.Clamp01(elapsed / arc.seconds);
            // Float already advanced the target on this same fixed tick.
            // Integrate flow only after the item leaves the water.
            if (!entering) drift += controls.WaterVelocity * dt;
            step = arc.At(next) + drift - Flat(body.position);
            Vector3 correction = controls.ContactCorrection(step / dt);
            if (correction.sqrMagnitude > 1e-5f || walking && !Clear(body.position, body.position + step, .52f * controls.RibbonLength))
            {
                if (walking && InReach(StrikeTarget)) StartStrike(); else End();
                return false;
            }

            // The return stroke unwinds towards the incoming cruise direction.
            float ease = Mathf.SmoothStep(0, 1, next);
            Vector3 endHeading = route.resume == Vector3.zero ? route.forward : route.entry;
            Vector3 wanted = entering ? route.Aim(next) : Quaternion.AngleAxis(
                ease * Vector3.SignedAngle(fromHeading, endHeading, Vector3.up), Vector3.up) * fromHeading;
            float turn = Vector3.SignedAngle(Heading, wanted, Vector3.up);
            Heading = Quaternion.AngleAxis(Mathf.Clamp(turn, -235f * dt, 235f * dt), Vector3.up) * Heading;
            Paddle = Mathf.Clamp(-turn / (165f * dt), -1f, 1f) * (entering ? 1f - Mathf.SmoothStep(0, 1, next) : 0f);
            float station = next;
            if (Scooping)
            {
                previousRun = run;
                previousRelease = release;
                run = entering ? DistanceAt(next) : run + Vector3.Distance(arc.At(t), arc.At(next));
                station = Mathf.Clamp01(run / Mathf.Max(.001f, Span));
                release = entering ? 0f : Screw.Ease(next);
            }
            Dip = entering && Scooping ? route.Immerse(station, Span) : 0f;
            lastRoll = Roll;
            lastFocus = focus;
            Roll = entering ? route.Roll(station)
                : fromRoll * (1f - Mathf.SmoothStep(0, 1, (next - .08f) / .90f));
            focus = entering ? Mathf.SmoothStep(0f, 1f, next / .6f) : 1f - ease;
            Vector3 stroke = (arc.At(next) - arc.At(t)) / dt;
            float along = Mathf.Max(0f, Vector3.Dot(Heading, stroke));
            Speed = Mathf.Lerp(along, stroke.magnitude, .68f);

            return true;
        }

        void LateUpdate()
        {
            if (markers == null || !controls.isActiveAndEnabled) return;
            // Present both items against the same solved chest, including
            // any drift or roll since the input pass.
            if (mounted >= 0) balls[mounted].FlyTo(CargoPosition);
            UpdateThrow();
            if (!Preview) { markers.Hide(); return; }
            markers.Show(Surface(transform.position), radius, controls.PointerCamera, available, Hovered);
        }
    }
}
