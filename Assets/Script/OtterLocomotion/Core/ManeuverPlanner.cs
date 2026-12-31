using System.Collections.Generic;
using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>The coil a roll swings round its way in: a circle hung under the way (Coil.Lap), or a bulge swung out
    /// whichever way the water leaves room for and the target turns toward (Coil.Bulge).</summary>
    public enum CoilShape { Circle, Bulge }

    /// <summary>How the way ahead is planned: how tightly it may bend, how long its screws run, and the coil a roll
    /// swings round its way in.</summary>
    [System.Serializable]
    public class ManeuverSettings
    {
        [Tooltip("The tightest the path bends (body lengths of radius).")]
        public float minRadiusBL = 0.35f;
        [Tooltip("Over how far the turn the path comes in with dies away (body lengths).")]
        public float entryBL = 0.2f;
        [Tooltip("The shortest and longest a screw runs toward its aim (body lengths).")]
        public float minLengthBL = 0.5f;
        public float maxLengthBL = 4f;
        [Tooltip("Steering, the way is fitted to its aim afresh once the target has turned this far since (deg) or the screw is all but through; between, it is planned to end where it was. A big turn's end is put off then as far as what is left of it needs.")]
        public float refitAngle = 10f;
        [Tooltip("Turning further than this toward the target at once (deg) is a maneuver of its own.")]
        public float bigTurn = 120f;
        [Tooltip("How wide the coil a roll swings round its way in is (body lengths), drawn at random between these as each roll begins.")]
        public Vector2 coilDiameterBL = new Vector2(0.3f, 0.6f);
        [Tooltip("How far along its way a lap of the coil runs (body lengths), by the roll's size.")]
        public float coilLapBL = 2.5f;
        [Tooltip("Maximum heading added by a surface lap on a straight course (degrees). The base turn, roll and depth stay independent.")]
        [Range(0, 20)] public float surfaceRollYaw = 4f;
        [Tooltip("The coil's shape: a circle hung under the way, or a bulge swung out the way the water leaves room for and the target turns toward.")]
        public CoilShape coilShape = CoilShape.Circle;
        [Tooltip("A bulge: how far round the way it swings as it goes out and back (deg), and how far through it it is furthest out (share), each drawn between these as each roll begins.")]
        public Vector2 coilSweepDeg = new Vector2(90f, 180f);
        public Vector2 coilPeakAt = new Vector2(0.35f, 0.65f);
        [Tooltip("Each maneuver's size varied by up to this share either way, drawn once as it starts.")]
        [Range(0f, 0.3f)] public float variance = 0.12f;
        [Tooltip("How far short of a half turn the side to turn is still a free choice (deg).")]
        public float sideFreedom = 25f;
        [Tooltip("A big turn is done when the frame is within this of its target (deg).")]
        public float doneWithin = 5f;
    }

    /// <summary>
    /// Plans the way ahead of the present on a swim path toward a target frame, afresh every step: a screw from the
    /// present's frame to the target's (Screw), and straight on past it. Its end is fitted as near the point it is
    /// aimed at as the turn allows, though no nearer than bends the path tighter than minRadius, nor further than
    /// keeps a turn already under way from turning back; then held where it is along the path until the target has
    /// turned refitAngle since or the screw is all but through, so the way swum is the way that was drawn ahead while
    /// the target holds still. The end faces the target exactly. Turning further than bigTurn at once is a maneuver:
    /// its side and size (±variance) are drawn once, and it ends where it was first planned to, along the path,
    /// re-solved toward a target that moves meanwhile and held to its side; put off if the target turns refitAngle
    /// further, as far as what is left needs, and drawn in to what is left needs once a coil is through, which it
    /// needed room inside the bend for. Rolling over (the belly the other way up) is the coil's (Coil): the path
    /// swings round its way in a coil of a width and side drawn at random, out toward where the body's top turns
    /// first (so it falls over into its swing, on its back or its belly alike) and round under it, a lap along
    /// coilLapBL of it, rolling over about the swung way as it goes round and done rolling as the coil ends. The screw is then the base way under it, solved from where it is under the present
    /// (Base) as the way is steered, lying as the body did when the coil began; so the coil goes wherever the way
    /// goes, and the way bends no tighter than leaves the coil's whole width room inside the bend, so swung round it
    /// the path bends no tighter than minRadius even where it whirls fastest outside the bend. Rolling over again
    /// meanwhile, it rolls on half a turn more the same way, round another lap if less than half of one is left. A
    /// bulge (coilShape) swings out instead, its sweep and where it is furthest out drawn too, facing whichever way
    /// keeps it between the surface and the floor it is told of, of those the nearest the way the target turns the
    /// way across it, else one drawn at random; drawn out as far as it needs to bend no tighter by itself than
    /// minRadius leaves once the base way under it bends as tight as it may, and given more length rather than a lap.
    /// </summary>
    public sealed class ManeuverPlanner
    {
        public ManeuverSettings settings = new ManeuverSettings();

        private readonly System.Random chance;
        private Screw screw;
        private Coil coil;
        private Vector3 keepSide;
        private int tieBreak = 1;
        // planned: a screw to carry on from; posed: told or shown which way up the body lies (supine); turning: a big
        // turn under way; and whether the base way lies on its back while a coil is on
        private bool planned, posed, supine, fitted, turning, baseSupine;
        // how far the base way has come since it started (m), where along it the screw ends, and how far the path had
        // come (Travelled) when it was last planned; the highest and lowest a bulge may take it (world, m)
        private float along, endAt, plannedAt, surface = float.PositiveInfinity, floor = float.NegativeInfinity;
        // each point of the future last planned: how far along the path from the present then (m), and along the screw
        private readonly List<float> pathAt = new List<float>(), baseAt = new List<float>();
        // the target the screw's end was last fitted to
        private Quaternion fittedTo;

        public ManeuverPlanner(int seed) => chance = new System.Random(seed);

        /// <summary>The screw last planned: the base way under the coil while one is on.</summary>
        public Screw Screw => screw;
        /// <summary>The coil the path swings round the screw's way in, where the path's present was last planned; off
        /// when none (or through).</summary>
        public Coil Coil => coil;
        /// <summary>Rolling over round a coil, or a big turn until it is within doneWithin of the target.</summary>
        public bool Maneuvering => turning || coil.On;
        /// <summary>A big turn under way, until it is within doneWithin of the target.</summary>
        public bool Turning => turning;
        /// <summary>The maneuver's size, drawn as it started (1 ± variance).</summary>
        public float Size { get; private set; } = 1f;
        /// <summary>The side drawn for it (±1): the way a roll goes, and the way to turn when nothing else picks it.</summary>
        public int Side => tieBreak;
        /// <summary>Where the screw ends.</summary>
        public Vector3 End { get; private set; }

        /// <summary>The base way under a path's present: where the screw last planned has come to as far as the path
        /// has gone on since, the coil's swing there taken off the present, lying as the base way does; once the coil
        /// is through there, rolled over as far as it rolled. The present itself while no coil is on.</summary>
        public PathPoint Base(SwimPath path)
        {
            PathPoint present = path.Present;
            if (!planned || !coil.On) return present;
            float b = BaseAlong(path.Travelled - plannedAt);
            Quaternion frame = screw.FrameAt(b);
            present.turn = screw.TurnAt(b);
            present.turnChange = screw.TurnChangeAt(b);
            present.position -= coil.Off(frame * Vector3.forward, present.turn, b);
            present.frame = b < coil.end ? frame : coil.Swing(frame, present.turn, b, out _);
            return present;
        }

        /// <summary>How much further the way swung round the coil goes than the base way under it where a path's
        /// present is (m per m); 1 while no coil is on.</summary>
        public float Stretch(SwimPath path)
        {
            if (!planned || !coil.On) return 1f;
            float b = BaseAlong(path.Travelled - plannedAt);
            coil.Swing(screw.FrameAt(b), screw.TurnAt(b), b, out float stretch);
            return stretch;
        }

        internal Coil CoilAt(SwimPath path) => coil.Advanced(BaseAlong(path.Travelled - plannedAt));

        private float ArcAt(float b)
        {
            int next = baseAt.BinarySearch(b);
            if (next >= 0) return pathAt[next];
            next = ~next;
            if (next == 0) return b;
            if (next >= baseAt.Count) return pathAt[next - 1] + b - baseAt[next - 1];
            return Mathf.Lerp(pathAt[next - 1], pathAt[next], Mathf.InverseLerp(baseAt[next - 1], baseAt[next], b));
        }

        /// <summary>Actual frame and turn on the swung path, and the base screw's
        /// turn derivative carried into the next solve. False before the first plan.</summary>
        public bool Way(SwimPath path, out Quaternion frame, out Vector3 turn, out Vector3 baseChange)
        {
            frame = path.Present.frame;
            turn = baseChange = Vector3.zero;
            if (!planned) return false;
            float b = BaseAlong(path.Travelled - plannedAt);
            coil.Way(screw, b, out frame, out turn);
            baseChange = screw.TurnChangeAt(b);
            return true;
        }

        /// <summary>
        /// Plans the path's future toward a target frame and a point it aims at, filled as far as ahead (m) past the
        /// screw's end; a bulge begun now kept below surface and above floor (world heights, m).
        /// </summary>
        public void Plan(SwimPath path, Quaternion target, Vector3 aim, float bodyLength, float ahead,
            float surface = float.PositiveInfinity, float floor = float.NegativeInfinity, bool cruiseFlip = false,
            RigCurvature rig = default, bool diveEntry = false)
        {
            this.surface = surface;
            this.floor = floor;
            float since = planned ? BaseAlong(path.Travelled - plannedAt) : 0f;
            PathPoint from = Base(path);
            bool coiled = planned && coil.On;
            coil = coil.Advanced(since);
            along += since;
            // carried on from the screw it is swimming, where that has brought it, rather than from the path's points a
            // centimetre apart, so the turn and its change carry on exactly; unless the path has been moved off it since
            if (!coiled && planned && screw.Length > 0f && Quaternion.Angle(screw.FrameAt(since), from.frame) < 0.01f)
            {
                from.turn = screw.TurnAt(since);
                from.turnChange = screw.TurnChangeAt(since);
            }
            bool up = (target * Vector3.down).y > 0f;
            if (posed && up != supine)
            {
                bool continuing = coil.On;
                BeginRoll(from, target, bodyLength, up, cruiseFlip, diveEntry);
                if (!continuing && rig.Valid) coil = coil.FitBend(rig.rollLimit);
            }
            posed = true;
            supine = up;
            // the base way under a coil keeps lying as the body did when the coil began
            if (coil.On) target = PathPoint.Facing(target * Vector3.forward, baseSupine, target);
            bool starting = !turning && Vector3.Angle(from.Ahead, target * Vector3.forward) > settings.bigTurn;
            if (starting) BeginTurn();

            float entry = settings.entryBL * bodyLength, least = settings.minLengthBL * bodyLength;
            Vector3 side = turning ? keepSide : Vector3.zero;
            Screw probe = Screw.Solve(from, target, least, entry, side, tieBreak, settings.sideFreedom);
            float bendRadius = settings.minRadiusBL * bodyLength + (coil.On ? 2f * coil.radius : 0f);
            float bends = Screw.ShortestLength(probe.Angle, probe.Axis, from.Ahead, bendRadius), length;
            // Project the tangent change onto horizontal steering. Pitch and roll
            // alone consume no lateral budget. Coils retain their own clearance.
            if (rig.Valid && !coil.On && !cruiseFlip)
            {
                Vector3 right = Vector3.Cross(Vector3.up, from.Ahead).normalized;
                float yaw = Vector3.Dot(Vector3.Cross(probe.SignedAxis, from.Ahead), right);
                float k = rig.ForTurn(yaw);
                // A blocked side must not allocate an arbitrarily long future. Plan only
                // the reachable part of the turn, reconsidering the original aim next tick.
                float horizon = 12f * bodyLength;
                float needed = Screw.ShortestLength(probe.Angle * yaw, Vector3.up, Vector3.forward, 1f);
                if (needed > horizon * k)
                {
                    target = Quaternion.AngleAxis(probe.Angle * Mathf.Rad2Deg * (horizon * k / needed), probe.Axis) * from.frame;
                    probe = Screw.Solve(from, target, least, entry, side, tieBreak, settings.sideFreedom);
                    bends = k == 0f ? 0f : horizon;
                }
                else if (k > 0f) bends = Mathf.Max(bends, needed / k);
            }
            if (starting)
            {
                float initial = coil.On
                    ? Screw.ShortestLength(probe.Angle, probe.Axis, from.Ahead, settings.minRadiusBL * bodyLength)
                    : bends;
                endAt = along + Size * Mathf.Max(least, initial);
                fittedTo = target;
                fitted = true;
            }
            bool turned = Quaternion.Angle(fittedTo, target) > settings.refitAngle;
            if (turning)
            {
                if (coiled && !coil.On) endAt = Mathf.Min(endAt, along + Size * Mathf.Max(least, bends));
                if (turned)
                {
                    endAt = Mathf.Max(endAt, along + Size * Mathf.Max(least, bends));
                    fittedTo = target;
                }
                length = Mathf.Max(endAt - along, bends, entry);
            }
            else if (fitted && endAt - along >= entry && !turned)
                length = Mathf.Max(endAt - along, bends, entry);
            else
            {
                float shortest = Mathf.Max(least, bends), longest = Mathf.Max(shortest, settings.maxLengthBL * bodyLength);
                // turning the way it is to turn already, no longer than keeps it from turning back: the smootherstep's
                // slope outweighs the carried turn's ebbing below it everywhere once φ/L ≥ k/2.5
                if (probe.Onward > 1e-3f) longest = Mathf.Max(shortest, Mathf.Min(longest, 2.5f * Mathf.Abs(probe.Angle) / probe.Onward));
                length = Mathf.Clamp(Vector3.Distance(aim, from.position), shortest, longest);
                // the end lies along a way that hardly changes with the length: a few passes put it nearest the aim
                for (int pass = 0; pass < 3; pass++)
                {
                    Screw s = Screw.Solve(from, target, length, entry, side, tieBreak, settings.sideFreedom);
                    Vector3 way = (s.End() - from.position) / s.Length;
                    float far = way.sqrMagnitude;
                    length = far > 1e-6f ? Mathf.Clamp(Vector3.Dot(aim - from.position, way) / far, shortest, longest) : shortest;
                }
                endAt = along + length;
                fittedTo = target;
                fitted = true;
            }
            screw = Screw.Solve(from, target, length, entry, side, tieBreak, settings.sideFreedom);
            planned = true;
            End = screw.End();
            path.Plan(screw, screw.Length + ahead, coil, baseAt);
            Index(path);
            if (!turning) return;
            keepSide = screw.SignedAxis;
            if (Mathf.Abs(screw.Angle) * Mathf.Rad2Deg < settings.doneWithin) turning = false;
        }

        private void Index(SwimPath path)
        {
            pathAt.Clear();
            var future = path.Future;
            for (int i = 0; i < future.Count; i++) pathAt.Add(future[i].s);
            plannedAt = path.Travelled;
        }

        /// <summary>Lets the path go, to be moved some other way until it is planned again, which then starts afresh
        /// from wherever its present has got to, the body lying on its back or not (supine) as it lies there: a target
        /// the other way up is rolling over.</summary>
        public void Release(bool supine)
        {
            planned = fitted = turning = false;
            coil = default;
            posed = true;
            this.supine = supine;
        }

        // One committed Screw + Coil, with yaw, bank and heave each carried exactly once.
        internal float PlanDolphinTurnover(SwimPath path, float bodyLength, float approachRatio, Vector3 aim,
            float phase, float amplitude, float stride, float home, float floor)
        {
            PathPoint from = path.Present;
            Release(false);
            baseSupine = false;
            Size = Mathf.Clamp(approachRatio, 1f, 1.85f);
            float length = Mathf.Lerp(0.70f, 1f, Mathf.InverseLerp(1f, 1.85f, Size)) * settings.coilLapBL * bodyLength;
            float radius = 0.25f * (settings.coilDiameterBL.x + settings.coilDiameterBL.y) * Size * bodyLength;
            float bank = Mathf.DeltaAngle(0f, from.roll);
            tieBreak = Mathf.Abs(bank) > 2f ? (int)Mathf.Sign(bank) : from.turn.y > 0f ? -1 : 1;
            coil = Coil.Lap(radius, -tieBreak, length, tieBreak * Mathf.PI);
            coil.roll.left -= bank * Mathf.Deg2Rad;
            float room = Mathf.Max(0.001f * bodyLength, 0.5f * (from.position.y - floor));
            Vector3 incoming = Vector3.ProjectOnPlane(from.Ahead, Vector3.up);
            float grade = from.Ahead.y / Mathf.Max(0.01f, incoming.magnitude);
            coil.ShapeDolphinTurnover(Mathf.Min(0.12f * bodyLength, room), amplitude,
                phase, stride, 0.36f * bodyLength, grade, home - from.position.y);

            float lead = Mathf.Clamp(Vector3.SignedAngle(incoming, aim, Vector3.up), -30f, 30f);
            Vector3 heading = Quaternion.AngleAxis(lead, Vector3.up) * incoming;
            from.frame = PathPoint.Facing(incoming, false, from.frame);
            // A two-render-frame derivative is not a stable curvature for a whole turn.
            float yaw = Mathf.Clamp(from.turn.y, -1.2f / bodyLength, 1.2f / bodyLength);
            from.turn = Vector3.up * yaw;
            from.turnChange = Vector3.zero;
            screw = Screw.Solve(from, PathPoint.Facing(heading, false, from.frame), length,
                settings.entryBL * bodyLength, Vector3.zero, tieBreak, settings.sideFreedom);
            End = screw.End() + Vector3.up * (home - from.position.y);
            planned = supine = true;
            path.Plan(screw, length + bodyLength, coil, baseAt, path.Present.surfacePose, 0.55f * bodyLength);
            Index(path);
            return ArcAt(length);
        }

        private Coil SurfaceLap(float radius, int side, float length, float roll)
        {
            var lap = Coil.Lap(radius, side, length, roll);
            // Lateral offset = side * radius * sin(phase). The phase speed
            // peaks at mid-lap, where |cos(phase)| = 1. Limit the derivative,
            // not the bone yaw: position and tangent must describe one curve.
            lap.surfaceLap = true;
            float peak = radius * lap.round.At(.5f * lap.end, lap.end, 1);
            float slope = Mathf.Tan(Mathf.Clamp(settings.surfaceRollYaw, 0f, 20f) * Mathf.Deg2Rad);
            if (peak > slope) lap.side *= slope / peak;
            return lap;
        }

        // rolling over onto the back (up) or the belly: round a coil of a width and side drawn at random (a bulge's
        // sweep, way round and where it is furthest out drawn after those), rolling half a turn the way drawn; or, a
        // coil already under way, half a turn more the way it rolls, round a lap more if less than half of one is left
        private void BeginRoll(PathPoint from, Quaternion target, float bodyLength, bool up, bool cruiseFlip, bool diveEntry)
        {
            if (coil.On)
            {
                if (coil.round.left < Mathf.PI) coil = coil.Lengthened(Size * settings.coilLapBL * bodyLength);
                coil = coil.RolledOn(Mathf.Sign(coil.roll.total) * Mathf.PI);
                return;
            }
            baseSupine = !up;
            if (cruiseFlip)
            {
                // Otter.html's Lap: one C³ loop below the base line, with a half roll on the same phase.
                float yawRate = from.turn.y;
                int side = yawRate < -1e-3f ? -1 : 1;
                float radius = Mathf.Clamp(0.5f * (from.position.y - floor), 0.001f * bodyLength, 0.21f * bodyLength);
                tieBreak = -side;
                Size = 1f;
                coil = SurfaceLap(radius, side, 2.8f * bodyLength, -side * Mathf.PI);
                return;
            }
            tieBreak = chance.NextDouble() < 0.5 ? -1 : 1;
            Size = 1f + settings.variance * (2f * (float)chance.NextDouble() - 1f);
            float wide = Mathf.Lerp(settings.coilDiameterBL.x, settings.coilDiameterBL.y, (float)chance.NextDouble());
            float length = Size * settings.coilLapBL * bodyLength;
            if (diveEntry && !up)
            {
                // The base screw already pitches toward depth. Swing the roll
                // sideways so the return half cannot lift the chest back up.
                float yaw = Vector3.Cross(from.Ahead, target * Vector3.forward).y;
                if (Mathf.Abs(yaw) > 0.05f) tieBreak = -(int)Mathf.Sign(yaw);
                float facing = -tieBreak * .5f * Mathf.PI;
                coil = Coil.Bulge(.5f * wide * bodyLength, facing, 0f, .5f, length,
                    1f / (settings.minRadiusBL * bodyLength), tieBreak * Mathf.PI);
                return;
            }
            if (settings.coilShape != CoilShape.Bulge)
            {
                // out toward where the body's top turns first, so it falls over into its swing: rolling the positive way
                // about the way (tieBreak +1) turns it to the left
                coil = SurfaceLap(0.5f * wide * bodyLength, -tieBreak, length, tieBreak * Mathf.PI);
                return;
            }
            float sweep = Mathf.Lerp(settings.coilSweepDeg.x, settings.coilSweepDeg.y, (float)chance.NextDouble()) * Mathf.Deg2Rad;
            if (chance.NextDouble() < 0.5) sweep = -sweep;
            float peakAt = Mathf.Lerp(settings.coilPeakAt.x, settings.coilPeakAt.y, (float)chance.NextDouble());
            float width = wide * bodyLength, minRadius = settings.minRadiusBL * bodyLength;
            coil = Coil.Bulge(width, BulgeFacing(from, target, width, sweep), sweep, peakAt, length,
                1f / minRadius - 1f / (minRadius + width), tieBreak * Mathf.PI);
        }

        // the way a bulge faces (rad from straight down toward the way's right): of the ways round that keep it below
        // the surface and above the floor, the nearest the way the target turns the way across it, else one drawn at
        // random; none keeping it in, the one coming out least
        private float BulgeFacing(PathPoint from, Quaternion target, float width, float sweep)
        {
            const int Ways = 72;
            Vector3 ahead = from.Ahead, lift = Vector3.up - ahead.y * ahead;
            Vector3 up = lift / Mathf.Max(1e-3f, lift.magnitude), right = Vector3.Cross(up, ahead);
            Vector3 across = Vector3.ProjectOnPlane(target * Vector3.forward, ahead);
            bool toward = across.magnitude > Mathf.Sin(10f * Mathf.Deg2Rad);
            float wanted = Mathf.Atan2(Vector3.Dot(across, right), -Vector3.Dot(across, up)) * Mathf.Rad2Deg;
            float above = surface - from.position.y, below = from.position.y - floor;
            var outside = new float[Ways];
            int fits = 0, least = 0, nearest = -1;
            for (int i = 0; i < Ways; i++)
            {
                Vector2 reach = Coil.BulgeReach(ahead, width, Facing(i), sweep);
                outside[i] = Mathf.Max(reach.x - above, -reach.y - below);
                if (outside[i] < outside[least]) least = i;
                if (outside[i] > 1e-3f) continue;
                fits++;
                if (nearest < 0 || Off(i) < Off(nearest)) nearest = i;
            }
            if (fits == 0) return Facing(least);
            if (toward) return Facing(nearest);
            int pick = chance.Next(fits);
            for (int i = 0; i < Ways; i++)
                if (outside[i] <= 1e-3f && pick-- == 0) return Facing(i);
            return Facing(nearest);

            float Facing(int i) => 2f * Mathf.PI * i / Ways - Mathf.PI;
            float Off(int i) => Mathf.Abs(Mathf.DeltaAngle(Facing(i) * Mathf.Rad2Deg, wanted));
        }

        // a turn further than bigTurn: its side and size drawn, ending as far on as it needs to bend no tighter than
        // minRadius
        private void BeginTurn()
        {
            turning = true;
            keepSide = Vector3.zero;
            tieBreak = chance.NextDouble() < 0.5 ? -1 : 1;
            Size = 1f + settings.variance * (2f * (float)chance.NextDouble() - 1f);
        }

        // how far along the screw last planned the path's present is, gone on a distance along the path since (m)
        private float BaseAlong(float d)
        {
            if (d <= 0f || pathAt.Count == 0) return Mathf.Max(0f, d);
            int hi = 0;
            while (hi < pathAt.Count && pathAt[hi] < d) hi++;
            if (hi == pathAt.Count) return baseAt[hi - 1] + d - pathAt[hi - 1];
            float s0 = hi == 0 ? 0f : pathAt[hi - 1], b0 = hi == 0 ? 0f : baseAt[hi - 1];
            return Mathf.Lerp(b0, baseAt[hi], (d - s0) / Mathf.Max(1e-9f, pathAt[hi] - s0));
        }
    }
}
