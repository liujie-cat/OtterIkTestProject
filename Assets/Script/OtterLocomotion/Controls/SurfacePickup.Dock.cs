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
        float dockBank, dockAge;
        Vector3 dockFacing, strikePoint, chestOffset;
        float Size => controls.BodyLength;
        internal bool Treading => docking && standing && controls.Gears.Upright;
        internal float RiseRoom => docking && standing ? Mathf.Clamp(
            Vector3.Dot(Flat(DockPoint - controls.ChestBone.position) + chestOffset, dockFacing) / Size, .02f, .51f) : float.PositiveInfinity;
        Vector3 DockPoint => collecting ? Target.Position : StrikeTarget;

        bool LedgeAt(int i, Vector3 point, out Vector3 normal)
        {
            normal = default;
            return FindLedge != null && FindLedge(i, point, out normal) && normal.sqrMagnitude > .9f;
        }

        bool DockPlan(Vector3 p, Vector3 n, bool take, bool commit, bool forceRise = false)
        {
            Vector3 from = Flat(body.position), entry = Flat(body.rotation * Vector3.forward).normalized;
            Vector3 gap = Flat(p) - from;
            float height = p.y - water.HeightAt(p);
            // Reserve enough room for the front paws and the raised head.
            if (height > .47f * Size || !Clear(from, p, .075f * Size)) return false;
            bool up = controls.Gears.Upright;
            if (n == Vector3.zero) n = gap.sqrMagnitude > .001f ? -gap.normalized : -entry;
            var tangent = Vector3.Cross(n, Vector3.up);
            if (Vector3.Dot(tangent, gap) < 0) tangent = -tangent;
            bool low = !forceRise && !up && height <= .21f * Size && controls.Gears.Posture == Posture.Supine;
            for (int pass = low ? 0 : 2; pass <= 2; pass++)
            {
                bool rise = pass == 2;
                Vector3 along = pass == 1 ? -tangent : tangent;
                Vector3 face = rise ? (take ? -n : (.84f * along - .54f * n).normalized)
                    : (along - .08f * n).normalized;
                // Root-to-chest lead is about .15 BL on the back. Stand up
                // one arc-run earlier so the nose never sweeps across the rock.
                Vector3 berth = take ? n * .315f : n * .367f + .080f * along;
                Vector3 end = Flat(p) + Size * (rise ? berth - (up ? .15f : .66f) * face :
                    (take ? .277f : .407f) * n + (take ? -.145f : .028f) * along);
                float turn = Vector3.Angle(entry, face);
                float seconds = Mathf.Max(.48f + (up ? .78f : .45f) * Vector3.Distance(from,end) / Size, turn / 133f);
                Vector3 bow = n * Mathf.Min(.38f * Size, gap.magnitude * .205f);
                var plan = new PickupRoute.Arc(from, end, Vector3.ClampMagnitude(Pace, Size), Vector3.zero, seconds, bow: bow);
                Vector3 prev = from;
                bool clear = true;
                for (int j = 1; j <= 14; ++j)
                {
                    Vector3 next = plan.At(j / 14f);
                    if (!Clear(prev, next, .52f * controls.RibbonLength)) { clear = false; break; }
                    prev = next;
                }
                if (!clear || !Clear(end, p, .08f * Size)) continue;
                if (rise && !up && !Clear(end, Flat(p) + (berth - .15f * face) * Size, .52f * controls.RibbonLength)) continue;
                if (!commit) return true;
                docking = true;
                standing = rise;
                collecting = take;
                dockAge = 0f;
                dockFacing = face;
                chestOffset = berth * Size;
                dockBank = rise ? 0 : -Mathf.Sign(Vector3.Dot(-n, Vector3.Cross(Vector3.up, face))) * (take ? 46f : 41f);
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
                if (offset.sqrMagnitude > .16f || !Clear(body.position, body.position + step, .52f * controls.RibbonLength)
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
                if (!Clear(body.position, body.position + step, .52f * controls.RibbonLength)) step = Vector3.zero;
                if (offset.sqrMagnitude > .0012f && dockAge < 1.6f) return true;
            }
            if (collecting && Target.Held)
            {
                if (Target.Gathered) End();
                return true;
            }
            if (dockAge > 2.35f) { End(); Hint("Out of reach"); return false; }
            if (!InReach(DockPoint))
            {
                // A trough can lower the shoulder after the side approach.
                // Re-plan from this live pose once. Never extend the arm to compensate.
                if (!standing && dockAge > .26f && LedgeAt(collecting ? TargetIndex : anvil, DockPoint, out var normal))
                {
                    if (!DockPlan(DockPoint, normal, collecting, true, forceRise: true))
                    {
                        End(); Hint("No room to rise");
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
            docking = collecting = standing = false;
            dockBank = 0;
        }
    }
}
