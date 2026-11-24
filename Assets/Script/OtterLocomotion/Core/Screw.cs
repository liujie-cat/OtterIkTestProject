using System.Collections.Generic;
using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>
    /// The way from one frame on the path to another as a single screw motion (Chasles): the frame turns about one
    /// fixed axis, however it lies, through the whole angle between them, eased in and out along the way
    /// (θ(s) = φ·g(s/L), g the smootherstep), the body going the way it faces, so the path ends exactly facing the
    /// target with the belly the target's way, no longer turning. Turned a half turn, as rolling from the back onto
    /// the belly, either way about the axis is as short (the side): it goes the way that takes the head down first,
    /// else toward the turn, else as tieBreak says, and holds that side through the move when told (keepSide). A turn
    /// the path is already in carries on into the screw rather than stopping short, and so does the way that turn was
    /// changing: their parts about the axis ease the screw's start, and the rest dies away over the entry, the axis
    /// solved from the frame it leaves, so the path bends without a break and still ends on the target. Solved afresh
    /// partway along toward the same target and end, it is the same screw. A loop may be laid over it, curling the
    /// path round whole turns about a second axis on the way, which leaves where it ends facing as it was.
    /// </summary>
    public struct Screw
    {
        /// <summary>
        /// Whole turns the frame makes about a second axis fixed in the world as it goes, laid over a screw: the path
        /// curls round in a loop (a pig's tail) and comes out of it facing as the screw alone leaves it, eased in and
        /// out over its own length (smootherstep), the screw starting a distance through it.
        /// </summary>
        public struct Loop
        {
            /// <summary>The axis it curls about (unit, world), turning the positive way about it.</summary>
            public Vector3 axis;
            /// <summary>How many turns: whole, or the screw does not end facing its target.</summary>
            public float turns;
            /// <summary>How long it is from start to end (m).</summary>
            public float length;
            /// <summary>How far through it the screw starts (m).</summary>
            public float at;

            public bool On => turns != 0f && length > 1e-4f;
            /// <summary>What is left of it where the screw starts (m).</summary>
            public float Left => On ? Mathf.Max(0f, length - at) : 0f;

            // how far round it is a distance on from where the screw starts (rad), and how fast it turns there (rad/m)
            internal float Angle(float s) => On ? 2f * Mathf.PI * turns * Ease(Mathf.Clamp01((at + s) / length)) : 0f;
            internal float Rate(float s)
            {
                float u = On ? (at + s) / length : 0f;
                return u <= 0f || u >= 1f ? 0f : 2f * Mathf.PI * turns * EaseSlope(u) / length;
            }
            // and how fast that changes (rad/m²)
            internal float RateChange(float s)
            {
                float u = On ? (at + s) / length : 0f;
                return u <= 0f || u >= 1f ? 0f : 2f * Mathf.PI * turns * 60f * u * (1f - u) * (1f - 2f * u) / (length * length);
            }
        }

        private Vector3 start;
        private Quaternion startFrame;
        private Vector3 axis;
        // startChange: how fast the turn about the axis changes at the start (rad/m²)
        private float angle, length, startRate, startChange, entryLength;
        // the entry's turn across the axis, dying away; and what that leaves of the turn the path came in with, and of
        // the way it was changing, which die away and come back to nothing over the entry
        private Vector3 across, rest, restChange;
        // the loop laid over it, and how far round it is where the screw starts (rad)
        private Loop loop;
        private float loopFrom;

        /// <summary>The axis the frame turns about (unit, world).</summary>
        public Vector3 Axis => axis;
        /// <summary>How far the frame turns about it (rad, signed).</summary>
        public float Angle => angle;
        /// <summary>The axis the way it is turned about, so the angle is positive.</summary>
        public Vector3 SignedAxis => angle >= 0f ? axis : -axis;
        /// <summary>How long the screw is along the path (m).</summary>
        public float Length => length;
        /// <summary>How fast the frame already turns the way the screw turns it, where it starts (rad/m).</summary>
        public float Onward => angle >= 0f ? startRate : -startRate;

        /// <summary>
        /// The screw from a point on the path to a target frame, over a length (m), the turn it comes in with dying
        /// away over the entry (m). keepSide, if not zero, is the side (SignedAxis) chosen earlier in the move;
        /// tieBreak (±1) picks the side when nothing else does. sideFreedom (deg): how far short of a half turn the
        /// side is still a free choice. With a loop laid over it, it is no shorter than what is left of the loop, and
        /// the screw itself goes to the target with the loop's turn still to come taken off, the loop's share of the
        /// turn it comes in with left to the loop.
        /// </summary>
        public static Screw Solve(PathPoint from, Quaternion target, float length, float entry, Vector3 keepSide, int tieBreak, float sideFreedom = 25f, Loop loop = default)
        {
            var screw = new Screw { start = from.position, startFrame = from.frame, length = Mathf.Max(1e-4f, length, loop.Left), loop = loop };
            screw.entryLength = Mathf.Clamp(entry, 1e-4f, screw.length);
            screw.loopFrom = loop.Angle(0f);
            target = Quaternion.Inverse(screw.LoopTurn(screw.length)) * target;
            Vector3 looping = loop.axis * loop.Rate(0f), turnIn = from.turn - looping, ahead = from.Ahead, aheadTo = target * Vector3.forward;
            Vector3 changeIn = from.turnChange - loop.axis * loop.RateChange(0f) - Vector3.Cross(looping, turnIn);
            Vector3 axis = turnIn.sqrMagnitude > 1e-12f ? turnIn.normalized : Vector3.up, side = keepSide, across = Vector3.zero;
            float angle = 0f;
            // the entry's turn across the axis depends on the axis it is solved for: a few passes bring them together,
            // and whatever is left over the entry's rest takes up, so the end is exact however far they come
            for (int pass = 0; pass < 3; pass++)
            {
                across = turnIn - Vector3.Dot(turnIn, axis) * axis;
                Quaternion settled = Rotation(across * (0.5f * screw.entryLength)) * from.frame;
                AxisAngle(target * Quaternion.Inverse(settled), axis, out axis, out angle);
                angle = ChooseSide(axis, angle, ahead, aheadTo, side, tieBreak, sideFreedom * Mathf.Deg2Rad);
                side = angle >= 0f ? axis : -axis;
            }
            screw.axis = axis;
            screw.angle = angle;
            screw.startRate = Vector3.Dot(turnIn, axis);
            screw.across = across;
            screw.rest = turnIn - screw.startRate * axis - across;
            // what the turn's change at the start is short of once the turns about the axis and over the entry are
            // compounded: the part about the axis eases the screw, the rest the entry
            Vector3 changeShort = changeIn - Vector3.Cross(screw.startRate * axis, across + screw.rest) - Vector3.Cross(across, screw.rest);
            screw.startChange = Vector3.Dot(changeShort, axis);
            screw.restChange = changeShort - screw.startChange * axis;
            return screw;
        }

        /// <summary>The shortest screw that bends the path no tighter than a radius (m), turning an angle (rad) about
        /// an axis from facing ahead.</summary>
        public static float ShortestLength(float angle, Vector3 axis, Vector3 ahead, float minRadius) =>
            1.875f * Mathf.Abs(angle) * minRadius * Vector3.Cross(axis.normalized, ahead.normalized).magnitude;

        /// <summary>The frame a distance along the screw (m), the target's past its end.</summary>
        public Quaternion FrameAt(float s)
        {
            float u = Mathf.Clamp01(s / length), e = Mathf.Clamp01(s / entryLength);
            return LoopTurn(s) * Rotation(axis * Turned(u)) * Rotation(across * (entryLength * Fade(e))) * Rotation(Settling(e)) * startFrame;
        }

        // how far round the axis the frame is a share of the way along (rad)
        private float Turned(float u) => angle * Ease(u) + startRate * length * Carry(u) + startChange * length * length * Lean(u);

        // the turn left over from coming in, and its change, as a rotation a share of the way through the entry
        private Vector3 Settling(float e) => rest * (entryLength * Carry(e)) + restChange * (entryLength * entryLength * Lean(e));

        /// <summary>How fast the frame turns a distance along the screw (rad/m), a rotation vector in the world.</summary>
        public Vector3 TurnAt(float s)
        {
            if (s <= 0f) s = 0f;
            return loop.On ? loop.axis * loop.Rate(s) + LoopTurn(s) * OwnTurnAt(s) : OwnTurnAt(s);
        }

        /// <summary>Where the path ends, the way the frame faces summed along it in steps (Simpson's rule).</summary>
        public Vector3 End(int steps = 32)
        {
            Vector3 p = start, a = startFrame * Vector3.forward;
            float h = length / Mathf.Max(1, steps);
            for (int k = 0; k < steps; k++)
            {
                Vector3 b = FrameAt((k + 1) * h) * Vector3.forward;
                p += h / 6f * (a + 4f * (FrameAt((k + 0.5f) * h) * Vector3.forward) + b);
                a = b;
            }
            return p;
        }

        // the loop's turn from where the screw starts to a distance along it
        private Quaternion LoopTurn(float s) => loop.On ? Rotation(loop.axis * (loop.Angle(s) - loopFrom)) : Quaternion.identity;

        // the screw's own turn, the loop's left out
        private Vector3 OwnTurnAt(float s)
        {
            if (s >= length) return Vector3.zero;
            float u = s / length;
            Vector3 turn = axis * (angle / length * EaseSlope(u) + startRate * CarrySlope(u) + startChange * length * LeanSlope(u));
            if (s >= entryLength) return turn;
            float e = s / entryLength;
            Vector3 settling = RateOf(Settling(e), rest * CarrySlope(e) + restChange * (entryLength * LeanSlope(e)));
            Vector3 entering = across * (1f - Ease(e)) + Rotation(across * (entryLength * Fade(e))) * settling;
            return turn + Rotation(axis * Turned(u)) * entering;
        }

        // how fast a rotation (a rotation vector) turns in the world as the vector changes at a rate
        private static Vector3 RateOf(Vector3 v, Vector3 dv)
        {
            float a = v.magnitude;
            if (a < 1e-6f) return dv + 0.5f * Vector3.Cross(v, dv);
            Vector3 n = v / a, cross = Vector3.Cross(n, dv);
            return dv + (1f - Mathf.Cos(a)) / a * cross + (1f - Mathf.Sin(a) / a) * Vector3.Cross(n, cross);
        }

        /// <summary>
        /// Adds the path's points from first (m along it) every spacing as far as until, the position the way the frame
        /// faces summed along it (Simpson's rule each step), straight on past the screw's end.
        /// </summary>
        public void Fill(List<PathPoint> into, float first, float spacing, float until)
        {
            Vector3 p = start, ahead = startFrame * Vector3.forward;
            float s = 0f;
            for (int k = 0; ; k++)
            {
                float next = first + k * spacing;
                if (next > until + 1e-6f) break;
                Quaternion frame = FrameAt(next);
                Vector3 aheadNext = frame * Vector3.forward;
                p += (next - s) / 6f * (ahead + 4f * (FrameAt(0.5f * (s + next)) * Vector3.forward) + aheadNext);
                into.Add(new PathPoint { s = next, position = p, frame = frame, turn = TurnAt(next), turnChange = TurnChangeAt(next) });
                s = next;
                ahead = aheadNext;
            }
        }

        /// <summary>How fast the turn changes a distance along the screw (rad/m², in the world).</summary>
        public Vector3 TurnChangeAt(float s)
        {
            const float H = 1e-3f;
            float a = Mathf.Max(0f, s - H), b = s + H;
            return (TurnAt(b) - TurnAt(a)) / (b - a);
        }

        /// <summary>
        /// As Fill, the path swung out toward the belly by as much as swing (m) and back onto the screw's own way by
        /// its end, a bell across its length flat at both ends to the bend; the belly turning as the screw turns it, so
        /// the body goes round with its back to the middle rather than turning where it is. Distances along it (s) are
        /// along the path as swung.
        /// </summary>
        public void Fill(List<PathPoint> into, float first, float spacing, float until, float swing)
        {
            int from = into.Count;
            Fill(into, first, spacing, until);
            if (Mathf.Abs(swing) < 1e-6f) return;
            Vector3 last = start, turnBefore = TurnAt(0f);
            Quaternion before = startFrame;
            float along = 0f, was = 0f;
            for (int i = from; i < into.Count; i++)
            {
                PathPoint p = into[i];
                float u = Mathf.Clamp01(p.s / length), r = swing * Bell(u), slope = swing * BellSlope(u) / length;
                Vector3 belly = p.frame * Vector3.down;
                Vector3 ahead = p.frame * Vector3.forward + slope * belly + r * Vector3.Cross(p.turn, belly);
                Vector3 at = p.position + r * belly;
                along += Vector3.Distance(at, last);
                Quaternion frame = Quaternion.LookRotation(ahead, -belly);
                AxisAngle(frame * Quaternion.Inverse(before), Vector3.up, out Vector3 axisNow, out float turned);
                float step = Mathf.Max(1e-6f, along - was);
                Vector3 turn = axisNow * (turned / step);
                into[i] = new PathPoint { s = along, position = at, frame = frame, turn = turn, turnChange = (turn - turnBefore) / step, weight = p.weight };
                last = at;
                before = frame;
                was = along;
                turnBefore = turn;
            }
        }

        /// <summary>The swing's share at a share of the way (0..1): a bell from 0 up to 1 halfway and back, flat at both
        /// ends to the second derivative.</summary>
        public static float Bell(float u) => 64f * u * u * u * (1f - u) * (1f - u) * (1f - u);
        // and its slope
        private static float BellSlope(float u) => 192f * u * u * (1f - u) * (1f - u) * (1f - 2f * u);

        /// <summary>How far through its turn the frame is at a share of the way (0..1): smootherstep, flat at both ends.</summary>
        public static float Ease(float u) => u * u * u * (u * (6f * u - 15f) + 10f);
        // and its slope
        private static float EaseSlope(float u) => 30f * u * u * (1f - u) * (1f - u);
        // 1 - smootherstep summed from 0 to u: 0 to 1/2
        private static float Fade(float u) => u - u * u * u * u * (u * (u - 3f) + 2.5f);
        // leaving 0 at slope 1 and back to 0 by 1, flat there
        private static float Carry(float u) => u * (1f + u * u * (-6f + u * (8f - 3f * u)));
        private static float CarrySlope(float u) => 1f + u * u * (-18f + u * (32f - 15f * u));
        // leaving 0 flat and bending at 1 there, back to 0 by 1, flat and straight there
        private static float Lean(float u) => 0.5f * u * u * (1f - u) * (1f - u) * (1f - u);
        private static float LeanSlope(float u) => u * (1f - u) * (1f - u) * (1f - 2.5f * u);

        private static Quaternion Rotation(Vector3 v)
        {
            float a = v.magnitude;
            if (a < 1e-9f) return Quaternion.identity;
            Vector3 n = v * (Mathf.Sin(0.5f * a) / a);
            return new Quaternion(n.x, n.y, n.z, Mathf.Cos(0.5f * a));
        }

        // the shorter of the two ways a rotation turns: 0 .. π about an axis (fallback when it hardly turns)
        private static void AxisAngle(Quaternion q, Vector3 fallback, out Vector3 axis, out float angle)
        {
            if (q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            var v = new Vector3(q.x, q.y, q.z);
            float sin = v.magnitude;
            angle = 2f * Mathf.Atan2(sin, q.w);
            axis = sin > 1e-7f ? v / sin : fallback;
        }

        // near a half turn either way about the axis is as short: the angle, or the long way round (angle - 2π)
        private static float ChooseSide(Vector3 axis, float angle, Vector3 ahead, Vector3 aheadTo, Vector3 keepSide, int tieBreak, float freedom)
        {
            if (angle < Mathf.PI - freedom) return angle;
            bool other;
            float down = Vector3.Dot(Vector3.Cross(axis, ahead), Vector3.up), yaw = axis.y, turn = Vector3.Cross(ahead, aheadTo).y;
            if (keepSide.sqrMagnitude > 1e-12f) other = Vector3.Dot(axis, keepSide) < 0f;
            // the head down first: the short way starts the nose up
            else if (Mathf.Abs(down) > 0.05f) other = down > 0f;
            // toward the turn
            else if (Mathf.Abs(yaw) > 0.05f && Mathf.Abs(turn) > 0.05f) other = yaw * turn < 0f;
            // tieBreak +1: turning about the way it faces
            else
            {
                float along = Vector3.Dot(axis, ahead);
                if (Mathf.Abs(along) < 1e-3f) along = yaw;
                other = (tieBreak >= 0) != (along >= 0f);
            }
            return other ? angle - 2f * Mathf.PI : angle;
        }
    }
}
