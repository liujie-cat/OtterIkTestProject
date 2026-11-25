using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>How the way ahead is planned: how tightly it may bend, how long its screws run, and the loop a roll
    /// going straight on curls into.</summary>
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
        [Tooltip("Steering, the way is fitted to its aim afresh once the target has turned this far since (deg) or the screw is all but through; between, it is planned to end where it was. A maneuver's end is put off then as far as what is left of it needs.")]
        public float refitAngle = 10f;
        [Tooltip("Turning further than this toward the target at once (deg) is a maneuver, as rolling over is.")]
        public float bigTurn = 120f;
        [Tooltip("How deep the loop a roll going straight on curls into under the water is (body lengths), at cruise and faster; slower, as much shallower as slower. A roll that does not curl into one runs at least half round its circle.")]
        public float loopDiameterBL = 1f;
        [Tooltip("Rolling over with the screw's axis no further off the way it goes than this (the sine between them), the path curls into a loop rather than rolling over where it is.")]
        [Range(0f, 1f)] public float loopBelow = 0.5f;
        [Tooltip("Each maneuver's size varied by up to this share either way, drawn once as it starts.")]
        [Range(0f, 0.3f)] public float variance = 0.12f;
        [Tooltip("How far short of a half turn the side to roll over is still a free choice (deg).")]
        public float sideFreedom = 25f;
        [Tooltip("A maneuver is done when the frame is within this of its target and its loop is through (deg).")]
        public float doneWithin = 5f;
    }

    /// <summary>
    /// Plans the way ahead of the present on a swim path toward a target frame, afresh every step: a screw from the
    /// present's frame to the target's (Screw), and straight on past it. Its end is fitted as near the point it is
    /// aimed at as the turn allows, though no nearer than bends the path tighter than minRadius, nor further than
    /// keeps a turn already under way from turning back; then held where it is along the path until the target has
    /// turned refitAngle since or the screw is all but through, so the way swum is the way that was drawn ahead while
    /// the target holds still. The end faces the target exactly. Rolling over (the belly the other way up) or turning
    /// further than bigTurn at once is a maneuver: its side and size (±variance) are drawn once, and it ends where it
    /// was first planned to, along the path, re-solved toward a target that moves meanwhile and held to its side; put
    /// off if the target turns refitAngle further, as far as what is left needs. Ending, its end is held still. A roll
    /// going straight on, which the screw alone does where it is, curls the path into a loop first, head down under
    /// the water, as deep as the pace allows; through it the screw is solved from wherever the present is in the loop,
    /// so the way still comes out facing the target. A roll that does not curl runs at least half round the loop's
    /// circle.
    /// </summary>
    public sealed class ManeuverPlanner
    {
        public ManeuverSettings settings = new ManeuverSettings();

        private readonly System.Random chance;
        private Screw screw;
        private Screw.Loop loop;
        private Vector3 keepSide;
        private int tieBreak = 1;
        // planned: a screw to carry on from; posed: told or shown which way up the body lies (supine)
        private bool planned, posed, supine, fitted;
        // where along the path (Travelled) the maneuver's loop starts, the screw ends, and the screw was solved from (m)
        private float loopStart, endAt, solvedAt;
        // the target the screw's end was last fitted to
        private Quaternion fittedTo;
        // how deep a loop one metre long curls below the way it sets off along
        private static float loopDepth;

        public ManeuverPlanner(int seed) => chance = new System.Random(seed);

        /// <summary>The screw last planned.</summary>
        public Screw Screw => screw;
        /// <summary>The loop the maneuver curls into, off when none (or through).</summary>
        public Screw.Loop Loop => loop;
        /// <summary>From rolling over or a big turn until the frame is within doneWithin of the target.</summary>
        public bool Maneuvering { get; private set; }
        /// <summary>The maneuver's size, drawn as it started (1 ± variance).</summary>
        public float Size { get; private set; } = 1f;
        /// <summary>The side drawn for it (±1), which picks the way to roll when nothing else does.</summary>
        public int Side => tieBreak;
        /// <summary>Where the screw ends.</summary>
        public Vector3 End { get; private set; }

        /// <summary>
        /// Plans the path's future toward a target frame and a point it aims at, filled as far as ahead (m) past the
        /// screw's end; pace (0..1) is how near cruise the body swims, which sizes a loop, and a roll beginning now
        /// curls into one only if it may (mayLoop).
        /// </summary>
        public void Plan(SwimPath path, Quaternion target, Vector3 aim, float bodyLength, float pace, float ahead, bool mayLoop = true)
        {
            PathPoint from = path.Present;
            // carried on from the screw it is swimming, where that has brought it, rather than from the path's points a
            // centimetre apart, so the turn and its change carry on exactly; unless the path has been moved off it since
            float since = path.Travelled - solvedAt;
            if (planned && screw.Length > 0f && Quaternion.Angle(screw.FrameAt(since), from.frame) < 0.01f)
            {
                from.turn = screw.TurnAt(since);
                from.turnChange = screw.TurnChangeAt(since);
            }
            bool up = (target * Vector3.down).y > 0f;
            bool rolls = posed && up != supine;
            posed = true;
            supine = up;
            if (rolls || (!Maneuvering && Vector3.Angle(from.Ahead, target * Vector3.forward) > settings.bigTurn))
                Begin(path, target, bodyLength, pace, rolls, mayLoop);
            if (loop.On)
            {
                loop.at = path.Travelled - loopStart;
                if (loop.at >= loop.length) loop = default;
            }

            float entry = settings.entryBL * bodyLength, least = settings.minLengthBL * bodyLength;
            Vector3 side = Maneuvering ? keepSide : Vector3.zero;
            Screw probe = Screw.Solve(from, target, least, entry, side, tieBreak, settings.sideFreedom, loop);
            float bends = Screw.ShortestLength(probe.Angle, probe.Axis, from.Ahead, settings.minRadiusBL * bodyLength), length;
            bool turned = Quaternion.Angle(fittedTo, target) > settings.refitAngle;
            if (Maneuvering)
            {
                if (turned)
                {
                    endAt = Mathf.Max(endAt, path.Travelled + Size * Mathf.Max(least, bends));
                    fittedTo = target;
                }
                length = Mathf.Max(endAt - path.Travelled, bends, entry);
            }
            else if (fitted && endAt - path.Travelled >= entry && !turned)
                length = Mathf.Max(endAt - path.Travelled, bends, entry);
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
                    Screw s = Screw.Solve(from, target, length, entry, side, tieBreak, settings.sideFreedom, loop);
                    Vector3 way = (s.End() - from.position) / s.Length;
                    float far = way.sqrMagnitude;
                    length = far > 1e-6f ? Mathf.Clamp(Vector3.Dot(aim - from.position, way) / far, shortest, longest) : shortest;
                }
                endAt = path.Travelled + length;
                fittedTo = target;
                fitted = true;
            }
            screw = Screw.Solve(from, target, length, entry, side, tieBreak, settings.sideFreedom, loop);
            planned = true;
            solvedAt = path.Travelled;
            End = screw.End();
            path.Plan(screw, screw.Length + ahead);
            if (!Maneuvering) return;
            keepSide = screw.SignedAxis;
            if (!loop.On && Mathf.Abs(screw.Angle) * Mathf.Rad2Deg < settings.doneWithin) Maneuvering = false;
        }

        /// <summary>Lets the path go, to be moved some other way until it is planned again, which then starts afresh
        /// from wherever its present has got to, the body lying on its back or not (supine) as it lies there: a target
        /// the other way up is rolling over.</summary>
        public void Release(bool supine)
        {
            planned = fitted = false;
            Maneuvering = false;
            loop = default;
            posed = true;
            this.supine = supine;
        }

        private void Begin(SwimPath path, Quaternion target, float bodyLength, float pace, bool rolls, bool mayLoop)
        {
            PathPoint from = path.Present;
            Maneuvering = true;
            keepSide = Vector3.zero;
            tieBreak = chance.NextDouble() < 0.5 ? -1 : 1;
            Size = 1f + settings.variance * (2f * (float)chance.NextDouble() - 1f);
            loop = default;
            loopStart = path.Travelled;
            float least = settings.minLengthBL * bodyLength;
            Screw alone = Screw.Solve(from, target, least, settings.entryBL * bodyLength, Vector3.zero, tieBreak, settings.sideFreedom);
            float length = Size * Mathf.Max(least, Screw.ShortestLength(alone.Angle, alone.Axis, from.Ahead, settings.minRadiusBL * bodyLength));
            Vector3 across = Vector3.Cross(from.Ahead, Vector3.down);
            float deep = settings.loopDiameterBL * bodyLength * Size * Mathf.Clamp(pace, 0.2f, 1f);
            if (rolls && mayLoop && Vector3.Cross(alone.Axis, from.Ahead).magnitude <= settings.loopBelow && across.sqrMagnitude > 1e-4f)
            {
                loop = new Screw.Loop { axis = across.normalized, turns = 1f, length = deep / LoopDepth() };
                length = Mathf.Max(length, loop.length);
            }
            else if (rolls) length = Mathf.Max(length, 0.5f * Mathf.PI * deep);
            endAt = path.Travelled + length;
            fittedTo = target;
            fitted = true;
        }

        // a loop one metre long, setting off level: as far down as it curls
        private static float LoopDepth()
        {
            if (loopDepth > 0f) return loopDepth;
            const int Steps = 2000;
            var unit = new Screw.Loop { axis = Vector3.right, turns = 1f, length = 1f };
            float y = 0f, lowest = 0f;
            for (int k = 0; k < Steps; k++)
            {
                y -= Mathf.Sin(unit.Angle((k + 0.5f) / Steps)) / Steps;
                lowest = Mathf.Min(lowest, y);
            }
            return loopDepth = -lowest;
        }
    }
}
