using UnityEngine;

namespace OtterLocomotion
{
    public sealed partial class SurfacePickup
    {
        // The host knows where a generated rock ends. The motor owns pose,
        // hand reach and the swept hull test, including while a target drifts.
        public delegate bool Ledge(int item, Vector3 point, out Vector3 outward);
        public Ledge FindLedge;
        public delegate bool Wall(Vector3 root, out Vector3 outward, out float clearance);
        public Wall NearestLedge;
        public System.Func<Vector3,Vector3,bool> HullClear;
        public System.Func<int,Vector3,Vector3> FallDirection;
        internal bool Docking => docking;
        bool docking, standing, collecting;
        float dockBank, dockAge, standLift;
        Vector3 dockFacing, strikePoint, chestOffset;
        float Size => controls.BodyLength;
        internal bool Treading => (phase == Phase.StandReach || docking && standing) && controls.Gears.Upright;
        // Let the legs buoy up the shoulders so the stone passes below the chin.
        // Settle back into ordinary treading once the tool clears the ledge.
        internal float HighReach
        {
            get
            {
                if (!docking || !Treading || collecting) return 0f;
                if (phase == Phase.Approach) return Screw.Ease(Mathf.InverseLerp(.55f, 1f, elapsed / arc.seconds));
                return Acting ? 1f - Screw.Ease(Mathf.InverseLerp(.65f, 1f, Progress)) : 1f;
            }
        }
        internal float StandLift => standLift * HighReach;
        internal float RiseRoom => docking && standing ? Mathf.Clamp(
            Vector3.Dot(Flat(DockPoint - controls.ChestBone.position) + chestOffset, dockFacing) / Size, .02f, .51f) : float.PositiveInfinity;
        Vector3 DockPoint => collecting ? Target.Position : StrikeTarget;

        bool LedgeAt(int i, Vector3 point, out Vector3 normal)
        {
            normal = default;
            return FindLedge != null && FindLedge(i, point, out normal) && normal.sqrMagnitude > .9f;
        }

        // The long tail hangs below the standing otter. Reserve the full
        // swimming span for every other obstacle, even on the final reach.
        Collider dockRock;
        float StandRadius => .50f * Size;
        internal float ContactRadius(Collider obstacle, float usual) =>
            obstacle == dockRock && Treading && controls.LookoutWeight >= .99f ? StandRadius : usual;

        Vector3 RockGrip(Vector3 point) => point + chestOffset.normalized * Target.Radius;

        bool CanStrike(Vector3 point)
        {
            if (!InReach(point)) return false;
            if (collecting || ReferenceEquals(dockRock, null)) return true;
            // Recheck the face on the downswing. A moved or disabled prop
            // cannot open the shell where the player originally clicked.
            if (!dockRock || !dockRock.enabled || !dockRock.gameObject.activeInHierarchy) return false;
            Vector3 grip = RockGrip(point);
            return dockRock.Raycast(new Ray(grip, point - grip), out var hit, Target.Radius + .005f)
                && Vector3.Distance(hit.point, point) < .005f && controls.PawsCanReach(grip, Target.Radius);
        }

        bool DockPlan(Vector3 p, Vector3 n, bool take, bool commit, bool forceRise = false, Collider rock = null)
        {
            Vector3 from = Flat(body.position), entry = Flat(body.rotation * Vector3.forward).normalized;
            Vector3 gap = Flat(p) - from;
            float height = p.y - water.HeightAt(p);
            // Stop the rounded hand sweep at the near face. Check the
            // swimming and standing footprints separately below.
            Vector3 reachEnd = rock ? p + n * (Target.Radius + .005f * Size) : p;
            if (height > .47f * Size || !Clear(from, reachEnd, .075f * Size)) return false;
            bool up = !take && controls.Gears.Upright;
            bool prone = take && controls.Gears.GatherPosture == Posture.Prone;
            if (n == Vector3.zero) n = gap.sqrMagnitude > .001f ? -gap.normalized : -entry;
            var tangent = Vector3.Cross(n, Vector3.up);
            if (Vector3.Dot(tangent, gap) < 0) tangent = -tangent;
            // Reaching from a stand is handled in place. A travelling pickup
            // must always approach on a swimming flank, never in lookout.
            bool low = take || (!rock && !forceRise && !up && height <= .21f * Size && controls.Gears.Posture == Posture.Supine);
            float approachYaw = take || rock || gap.sqrMagnitude < .001f ? 0f
                : Mathf.Clamp(Vector3.SignedAngle(-n, gap, Vector3.up), -46f, 46f);
            // If the incoming angle is blocked, try straight out from the rim.
            int last = take ? 1 : Mathf.Abs(approachYaw) > 1f ? 3 : 2;
            for (int pass = low ? 0 : 2; pass <= last; pass++)
            {
                bool rise = pass >= 2;
                Vector3 along = pass == 1 ? -tangent : tangent;
                // Approach within the open-water cone. Both the rise and the final
                // reach lie on this ray, so the chest already faces the target.
                Vector3 face = rise ? Quaternion.AngleAxis(pass == 2 ? approachYaw : 0f, Vector3.up) * -n
                    : (along - .08f * n).normalized;
                // Allow the chest lead (.15 BL), the rise (.51 BL), and space
                // for the muzzle to swing through before the last paddle in.
                float lead = up ? .15f : .86f;
                Vector3 berth = rise ? -face * .50f : n * .367f + .080f * along;
                Vector3 flank = take ? .277f * n - (prone ? .205f : .145f) * along : .407f * n + .028f * along;
                if (rock) berth = -face * .40f;
                Vector3 end = Flat(p) + Size * (rise ? berth - lead * face : flank);
                float turn = Vector3.Angle(entry, face);
                float seconds = Mathf.Max(.48f + (up ? .78f : .45f) * Vector3.Distance(from,end) / Size, turn / 133f);
                Vector3 bow = rock ? Vector3.zero : n * Mathf.Min(.38f * Size, gap.magnitude * .205f);
                var plan = new PickupRoute.Arc(from, end, Vector3.ClampMagnitude(Pace, Size), Vector3.zero, seconds, bow: bow);
                Vector3 prev = from;
                bool clear = true;
                for (int j = 1; j <= 14; ++j)
                {
                    Vector3 next = plan.At(j / 14f);
                    if (!Clear(prev, next, .52f * controls.RibbonLength, up ? rock : null)) { clear = false; break; }
                    prev = next;
                }
                if (!clear || !Clear(end, reachEnd, .08f * Size)) continue;
                if (rise && !up && !Clear(end, Flat(p) + (berth - .15f * face) * Size, .52f * controls.RibbonLength, rock)) continue;
                if (!commit) return true;
                if (rise && mounted >= 0 && rider.TipsCargo(SwimRequest.Lookout))
                {
                    if (!ConfirmCargo(CargoUse.Strike, anvil)) return false;
                    releaseOnTilt = true;
                }
                dockRock = rock;
                docking = true;
                standing = rise;
                collecting = take;
                dockAge = 0f;
                standLift = Mathf.Clamp(height - .18f * Size, 0f, .23f * Size);
                dockFacing = face;
                chestOffset = berth * Size;
                float roll = prone ? -132f : take ? 46f : 41f;
                dockBank = rise ? 0 : -Mathf.Sign(Vector3.Dot(-n, Vector3.Cross(Vector3.up, face))) * roll;
                route = default;
                arc = plan;
                Heading = fromHeading = entry;
                initialBall = Flat(p);
                elapsed = lastRoll = Roll = Speed = Dip = Paddle = lastFocus = focus = 0f;
                Draft = body.position.y - water.HeightAt(body.position);
                drift = Vector3.zero;
                walking = !take;
                CancelAim();
                controls.BeginDock(Target);
                phase = Phase.Approach;
                return true;
            }
            return false;
        }

        bool DockStep(float dt, out Vector3 step)
        {
            step = Vector3.zero;
            if (!AtSurface) { End(); return false; }
            if (Treading && controls.LookoutWeight < .99f) return false;
            if (phase == Phase.Approach)
            {
                float prior = Mathf.Clamp01(elapsed / arc.seconds);
                float t = Mathf.Clamp01((elapsed += dt) / arc.seconds);
                Vector3 offset = Flat(DockPoint) - initialBall;
                // Follow the tangent. Correct residual drift over a response
                // interval rather than trying to recover a missed chord in one tick.
                Vector3 prev = arc.At(prior) + offset * Screw.Ease(prior);
                Vector3 advance = arc.At(t) + offset * Screw.Ease(t) - prev;
                step = advance + (prev - Flat(body.position)) * (Treading ? 1f - Mathf.Exp(-8f * dt) : 1f);
                if (Treading) step = Vector3.ClampMagnitude(step, 1.7f * Size * dt);
                if (offset.sqrMagnitude > .16f || !Clear(body.position, body.position + step, .52f * controls.RibbonLength, Treading ? dockRock : null)
                    || controls.ContactCorrection(step / dt).sqrMagnitude > .00001f)
                {
                    End(); Hint("Path blocked"); return false;
                }
                Heading = Quaternion.AngleAxis(Vector3.SignedAngle(fromHeading, dockFacing, Vector3.up)
                    * Screw.Ease(t), Vector3.up) * fromHeading;
                Speed = step.magnitude / dt;
                lastRoll = Roll;
                Roll = dockBank * (collecting ? 1f : .68f) * Screw.Ease(Mathf.InverseLerp(.45f, 1, t));
                if (t >= 1f) phase = Phase.Dock;
                return true;
            }

            dockAge += dt;
            if (standing && !controls.Gears.Upright)
            {
                controls.RaiseForDock();
                return false;
            }
            if (standing && controls.LookoutWeight < .99f) return false;
            Speed = 0f;
            Heading = dockFacing;
            if (standing)
            {
                Vector3 desired = Flat(DockPoint) + chestOffset;
                Vector3 offset = desired - Flat(controls.ChestBone.position);
                step = Vector3.ClampMagnitude(offset * 7f, Size * .66f) * dt;
                if (!Clear(body.position, body.position + step, .52f * controls.RibbonLength, Treading ? dockRock : null)) step = Vector3.zero;
                // At a solid face the hull can settle just short of the
                // nominal berth. The actual two-paw reach still gates the swing.
                float tolerance = dockRock ? .45f * Target.Radius : .019f * Size;
                if (offset.sqrMagnitude > tolerance * tolerance && dockAge < 1.6f) return true;
                Heading = Flat(DockPoint - controls.ChestBone.position).normalized;
                if (Vector3.Dot(Flat(controls.ChestBone.forward).normalized, Heading) < .992f)
                {
                    if (dockAge > 2.35f) { End(); Hint("Cannot face target"); }
                    return true;
                }
            }
            if (collecting && Target.Held)
            {
                if (Target.Gathered) End();
                return true;
            }
            if (dockAge > 2.35f) { End(); Hint("Out of reach"); return false; }
            if (!CanStrike(DockPoint))
            {
                // A trough can lower the shoulder after the side approach.
                // Re-plan from this live pose once. Never extend the arm to compensate.
                if (!collecting && !standing && dockAge > .26f && LedgeAt(anvil, DockPoint, out var normal))
                {
                    if (!DockPlan(DockPoint, normal, collecting, true, forceRise: true))
                    {
                        End();
                        if (!AwaitingDrop) Hint("No room to rise");
                    }
                    return false;
                }
                return true;
            }
            if (collecting)
            {
                if (!Target.Reaching) controls.ReachPickup(.25f);
            }
            else StartStrike();
            return true;
        }

        internal Vector3 Recoil(float dt)
        {
            // Leave nose room as the swimmer looks down at the loose shell.
            float After(float u) => Screw.Ease(Mathf.InverseLerp(.63f, 1f, u));
            // A standing swimmer can turn the entire neck back toward the shelf.
            float retreat = standing ? .34f : .21f;
            return chestOffset.normalized * (retreat * Size * (After(Progress + dt / duration) - After(Progress)));
        }

        internal float DockRoll
        {
            get
            {
                if (!docking || standing) return 0;
                if (!Acting) return phase == Phase.Approach ? ShownRoll : dockBank * (collecting ? 1f - (Target?.Cradle ?? 0) : .68f);
                float u = Progress;
                // Unwind into the backswing, then drive the shoulder through
                // contact. The spine provider tapers the roll towards the hips.
                return dockBank * (u < .31f ? Mathf.Lerp(.68f,.35f,Screw.Ease(u/.31f)) :
                    u < .58f ? Mathf.Lerp(.35f,1f,Screw.Ease((u-.31f)/.27f)) :
                    1f - Screw.Ease((u-.58f)/.42f));
            }
        }

        void ClearDock()
        {
            dockRock = null;
            docking = collecting = standing = false;
            dockBank = 0;
        }
    }
}
