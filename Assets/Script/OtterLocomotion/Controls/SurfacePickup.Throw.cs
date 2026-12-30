using UnityEngine;

namespace OtterLocomotion
{
    public sealed partial class SurfacePickup
    {
        [Header("Throw")]
        [Range(.05f, .5f)] public float holdToAim = .14f;
        [Tooltip("Nominal backstroke range in pickup radii. Lookout and leaping throws reach farther.")]
        [Range(1f, 2f)] public float throwRange = 1.13f;
        [Range(15f, 60f)] public float throwAngle = 36f;
        [Range(0f, 1f)] public float speedShare = .22f;
        [Range(0f, 1f)] public float backstrokeShare = .65f;

        public enum ThrowPose { None, Supine, Lookout, Air }
        public ThrowPose AimPose { get; private set; }
        internal float AimRange => radius * throwRange * (AimPose switch
        {
            ThrowPose.Supine => 1f,
            ThrowPose.Lookout => 1.28f,
            ThrowPose.Air => 1.55f,
            _ => 0f
        });
        public bool ThrowReady { get; private set; }
        public bool InFlight => projectile != null;
        public Vector3 PredictedHit { get; private set; }
        public bool AimingAtObstacle { get; private set; }
        public Vector3 LastHit { get; private set; }
        public float LastRange { get; private set; }
        public float LastSpeed { get; private set; }
        public event System.Action<Vector3, Vector3> BallSplash;

        readonly RaycastHit[] casts = new RaycastHit[16];
        OtterFloatBall projectile;
        ThrowArc previewArc, flight;
        Vector2 pointer;
        bool rebounded;
        float pressedAt = -1f, draw, flightTime, releasedAt = -1f;
        Vector3 launch, releaseDirection;
        bool AirWindow => rider.JumpAirborne && rider.JumpStage == DolphinJumpStage.Airborne;
        float Descent => Mathf.Clamp01(-body.velocity.y / controls.BodyLength);
        bool PreparingJump => rider.JumpStage == DolphinJumpStage.Launch;
        string ThrowStatus => ThrowReady ? "Click to throw" : pressedAt >= 0f ? "Preparing throw" : "Hold Q to aim";

        void CancelAim()
        {
            pressedAt = -1f;
            ThrowReady = AimingAtObstacle = false;
            AimPose = ThrowPose.None;
            markers?.HideAim();
        }

        void ReadThrow(bool held, bool click, Vector2 screen, bool interrupt)
        {
            if (!held || interrupt || Busy || Target?.Gathered != true || !(AtSurface || AirWindow || PreparingJump)
                || (AimPose == ThrowPose.Air && !AirWindow))
            {
                if (held && controls.HoldingBall && !Busy) waitForRelease = true;
                CancelAim();
                return;
            }

            bool moved = screen != pointer;
            pointer = screen;
            if (pressedAt < 0f) pressedAt = Time.time;
            if (PreparingJump) return;
            // The airborne opportunity is brief. Spend less of it on the hold.
            if (Time.time - pressedAt < (AirWindow ? Mathf.Min(.04f, holdToAim) : holdToAim)) return;
            if (AirWindow) AimPose = ThrowPose.Air;
            else if (controls.Gears.Upright) AimPose = ThrowPose.Lookout;
            else
            {
                AimPose = ThrowPose.Supine;
                if (!rider.Maneuvering) controls.PrepareThrow();
            }
            // Keep the displayed grip even during a fast jump. A mouse move
            // arriving with the click still gets the new landing point.
            if (!click || !ThrowReady || !PoseReady || !ClearWorld(previewArc.origin, previewArc.origin, Target.Radius)) return;
            var shot = previewArc;
            if (moved && !TryAim(controls.PointerCamera, previewArc.origin, out shot, out _)) return;
            Release(shot);
        }

        bool PoseReady => AimPose switch
        {
            ThrowPose.Air => AirWindow,
            ThrowPose.Lookout => AtSurface && controls.Gears.Upright && controls.LookoutWeight > .97f,
            ThrowPose.Supine => AtSurface && !controls.Gears.Upright && controls.LookoutWeight < .03f
                && controls.Gears.Posture == Posture.Supine && controls.brain.Posture.Current == Posture.Supine
                && !controls.brain.Posture.IsFlipping && !rider.Maneuvering,
            _ => false
        };

        // The same displacement moves the sphere and both pad targets. Never
        // raise the swimmer's root to get a ball clear of the water.
        internal Vector3 GripOffset(Transform chest)
        {
            float amount = Mathf.SmoothStep(0, 1, draw);
            float stand = controls.LookoutWeight;
            // Reach out and down together to clear the nose as it tips into re-entry.
            float reach = AirWindow ? Mathf.Lerp(.05f, .10f, Descent) : Mathf.Lerp(.067f, .094f, stand);
            Vector3 offset = reach * chest.forward + Mathf.Lerp(-.025f, .155f, stand) * chest.up;
            // Limit the extra drop to what both forepaws can still reach.
            if (AirWindow) offset -= Vector3.up * Mathf.Min(.026f, .065f * Descent);
            return amount * offset;
        }

        // Reserve room for the first part of the lob. Use the existing
        // skin-aware grip fit, so the two palms and sphere stay together.
        internal float MuzzleClearance => AimPose == ThrowPose.Supine
            ? .055f * controls.BodyLength * Mathf.SmoothStep(0, 1, draw) : 0f;

        internal Vector3 FollowThrough(Vector3 start, Vector3 goal, Transform girdle, float length)
        {
            // Let both paws settle from the swallow or the pocket fold.
            if (CarryRelease > 0f) return Vector3.Lerp(goal, start, CarryRelease);
            float t = (Time.time - releasedAt) / .24f;
            if (t >= 1f) return goal;
            Vector3 send = girdle.InverseTransformDirection(releaseDirection) * (.22f * length);
            return Vector3.Lerp(start + send * Mathf.Sin(t * Mathf.PI), goal, Mathf.SmoothStep(0, 1, t));
        }

        void UpdateThrow()
        {
            if (InFlight) Fly();
            // Close the preview on steep descent. A click on the last visible
            // arc still counts while airborne, even if physics advanced first.
            bool ready = PoseReady && (!AirWindow || body.velocity.y > -controls.BodyLength);
            draw = Mathf.MoveTowards(draw, ready ? 1f : 0f, Time.deltaTime / (AirWindow ? .06f : .16f));
            if (pressedAt < 0f) return;
            Camera cam = controls.PointerCamera;
            if (!cam || !controls.HoldingBall || !Target.Gathered) { CancelAim(); return; }

            Vector3 grip = controls.FloatBallPosition;
            ThrowReady = false;
            // At takeoff and re-entry the chest can be dry while the ball is
            // skimming a crest. Wait for enough room for an airborne throw.
            float clearance = Target.Radius + (AirWindow ? .4f * controls.BodyLength : 0f);
            if (ready && draw >= .95f
                && grip.y > water.HeightAt(grip) + clearance
                && ClearWorld(grip, grip, Target.Radius)
                && TryAim(cam, grip, out previewArc, out var hit))
            {
                ThrowReady = true;
                PredictedHit = hit.centre;
                AimingAtObstacle = hit.solid;
                markers.Aim(cam, previewArc, hit, Target.Radius);
            }
            if (!ThrowReady) markers.Wait(cam, grip, Target.Radius);
        }

        static float FlightTime(float up, float drop)
        {
            const float g = OtterFloatBall.Gravity;
            return (up + Mathf.Sqrt(up * up + 2f * g * drop)) / g;
        }

        bool TryAim(Camera cam, Vector3 grip, out ThrowArc arc, out ThrowArc.Hit hit)
        {
            arc = default;
            hit = default;
            if (!cam || !cam.pixelRect.Contains(pointer)) return false;
            Ray ray = cam.ScreenPointToRay(pointer);
            if (ray.direction.y >= -.001f) return false;

            // Keep the existing full-power lob for each pose. Only motion along
            // the shot adds reach, so swimming sideways cannot push it off aim.
            bool back = AimPose == ThrowPose.Supine;
            bool air = AimPose == ThrowPose.Air;
            float range = AimRange;
            float angle = back ? Mathf.Min(70f, throwAngle + 20f) : air ? .28f * throwAngle : throwAngle;
            float slope = Mathf.Tan(angle * Mathf.Deg2Rad);
            float referenceDrop = air ? .75f * controls.BodyLength : 0f;
            float horizontal = range * Mathf.Sqrt(OtterFloatBall.Gravity / (2f * (range * slope + referenceDrop)));
            Vector3 carry = (back ? backstrokeShare : speedShare) * Flat(body.velocity);
            float fullUp = horizontal * slope;
            if (air)
            {
                fullUp *= 1f - Descent;
                fullUp += body.velocity.y * (body.velocity.y < 0f ? Mathf.Max(speedShare, .8f) : speedShare);
            }

            // Intersect the pointer with the wave at arrival. Refine the height
            // at the clamped splash point, even when the cursor is past the bank.
            float level = water.Datum(grip);
            // A raised shell's screen centre projects past it on the water.
            // Correct only the aim point. Range, cover and flight still apply.
            int aimItem = PairUnderPointer(cam, pointer, true);
            Vector3 velocity = default;
            for (int i = 0; i < 4; i++)
            {
                float depth = (level - ray.origin.y) / ray.direction.y;
                if (depth <= 0f) return false;
                Vector3 delta = Flat((aimItem >= 0 ? balls[aimItem].Position : ray.GetPoint(depth)) - grip);
                Vector3 aim = delta.normalized;
                float drop = Mathf.Max(0f, grip.y - Target.Radius - level);
                float reach = (horizontal + Vector3.Dot(carry, aim)) * FlightTime(fullUp, drop);
                // Protect the maximum against the current without setting any minimum throw distance.
                reach = Mathf.Max(reach, radius - Vector3.Dot(grip - transform.position, aim));
                Vector3 travel = Vector3.ClampMagnitude(delta, reach);
                // Scale peak height with distance. Retain some lift over the
                // nose on the back and keep downward momentum on re-entry.
                float fraction = travel.magnitude / reach;
                float up = fullUp > 0f ? fullUp * Mathf.Sqrt(Mathf.Lerp(back ? .22f : 0f, 1f, fraction)) : fullUp;
                float time = FlightTime(up, drop);
                if (time <= 0f) return false;
                velocity = travel / time + up * Vector3.up;
                float nextLevel = water.ForecastHeightAt(grip + travel, time);
                if (Mathf.Abs(nextLevel - level) < .00001f) break;
                level = nextLevel;
            }
            arc = new ThrowArc(grip, velocity, Target.Radius);
            return arc.Trace(water, body, controls.contactLayers, casts, 0f, 2f, out hit);
        }

        void Release(ThrowArc arc)
        {
            struckItem = false;
            projectile = Target;
            launch = arc.origin;
            flight = arc;
            flightTime = 0f;
            rebounded = false;
            releasedAt = Time.time;
            releaseDirection = arc.velocity.normalized;
            projectile.Launch(launch, arc.velocity);
            LastSpeed = arc.velocity.magnitude;
            LastRange = 0;
            controls.ReleasePickup();
            TargetIndex = -1;
            waitForRelease = true;
            CancelAim();
        }

        bool struckItem;
        void CheckImpact(Vector3 next)
        {
            if (struckItem) return;
            int tool = System.Array.IndexOf(balls, projectile);
            Vector3 from = projectile.Position, path = next - from;
            int first = -1;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < balls.Length; ++i)
            {
                var item = balls[i];
                if (item.Suspended || !CanPair(tool, i)) continue;
                float t = Mathf.Clamp01(Vector3.Dot(item.Position - from, path) / Mathf.Max(1e-8f, path.sqrMagnitude));
                float contact = item.Radius + projectile.Radius;
                if (t >= nearest || (from + path * t - item.Position).sqrMagnitude > contact * contact) continue;
                nearest = t;
                first = i;
            }
            if (first >= 0) struckItem = ResolveHit(tool, first, balls[first].Position);
        }

        void Fly()
        {
            float age = flight.Age;
            if (!flight.Trace(water, body, controls.contactLayers, casts, flightTime, age, out var hit))
            {
                CheckImpact(flight.At(age));
                projectile.FlyTo(flight.At(age));
                flightTime = age;
                markers.Trail(controls.PointerCamera, flight, age);
                return;
            }

            Vector3 p = hit.centre;
            CheckImpact(p);
            Vector3 speed = flight.Speed(hit.time);
            if (!rebounded)
            {
                LastHit = p;
                LastRange = Flat(p - launch).magnitude;
            }
            if (hit.solid && !rebounded)
            {
                int index = System.Array.IndexOf(balls, projectile);
                if (Brittle(kinds[index])) ResolveHit(index, -1, p);
                ThrownContact?.Invoke(index, p, speed);
                // Lose most of the impulse at the bank and fall back into the river.
                rebounded = true;
                Vector3 start = p + hit.normal * .004f;
                Vector3 rebound = Vector3.Reflect(speed, hit.normal) * .22f;
                // A steep lob against a nearby bank can fall straight back
                // across the muzzle. Limit horizontal travel on the return
                // only, leaving the displayed first hit and vertical arc intact.
                Vector3 toHead = Flat(controls.HeadPoint - start);
                float closing = Vector3.Dot(rebound, toHead.normalized);
                if (closing > 0f)
                {
                    float drop = Mathf.Max(0f, start.y - water.HeightAt(start) - projectile.Radius);
                    float travel = closing * FlightTime(rebound.y, drop);
                    float room = Mathf.Max(0f, toHead.magnitude - .24f * controls.BodyLength - projectile.Radius);
                    if (travel > room) rebound -= Flat(rebound) * (1f - room / travel);
                }
                flight = new ThrowArc(start, rebound, projectile.Radius);
                flightTime = 0f;
                projectile.FlyTo(p);
                markers.HideTrail();
                return;
            }

            // Preserve the aimed horizontal point. Splash and flotation use
            // the actual wave under the ball on this frame.
            p.y = water.HeightAt(p);
            projectile.Land(p + .74f * projectile.Radius * Vector3.up);
            ThrownSplash?.Invoke(System.Array.IndexOf(balls, projectile), p);
            projectile = null;
            markers.HideTrail();
            BallSplash?.Invoke(p, speed);
        }
    }
}
