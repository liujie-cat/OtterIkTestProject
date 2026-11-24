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
    /// the path is already in carries on into the screw rather than stopping short: its part about the axis eases the
    /// screw's start, and the rest dies away over the entry, the axis solved from the frame it leaves, so the path
    /// bends without a break and still ends on the target.
    /// </summary>
    public struct Screw
    {
        private Vector3 start;
        private Quaternion startFrame;
        private Vector3 axis;
        private float angle, length, startRate, entryLength;
        // the entry's turn across the axis, dying away; and what that leaves of the turn the path came in with, which
        // dies away and comes back to nothing over the entry
        private Vector3 across, rest;

        /// <summary>The axis the frame turns about (unit, world).</summary>
        public Vector3 Axis => axis;
        /// <summary>How far the frame turns about it (rad, signed).</summary>
        public float Angle => angle;
        /// <summary>The axis the way it is turned about, so the angle is positive.</summary>
        public Vector3 SignedAxis => angle >= 0f ? axis : -axis;
        /// <summary>How long the screw is along the path (m).</summary>
        public float Length => length;

        /// <summary>
        /// The screw from a point on the path to a target frame, over a length (m), the turn it comes in with dying
        /// away over the entry (m). keepSide, if not zero, is the side (SignedAxis) chosen earlier in the move;
        /// tieBreak (±1) picks the side when nothing else does. sideFreedom (deg): how far short of a half turn the
        /// side is still a free choice.
        /// </summary>
        public static Screw Solve(PathPoint from, Quaternion target, float length, float entry, Vector3 keepSide, int tieBreak, float sideFreedom = 25f)
        {
            var screw = new Screw { start = from.position, startFrame = from.frame, length = Mathf.Max(1e-4f, length) };
            screw.entryLength = Mathf.Clamp(entry, 1e-4f, screw.length);
            Vector3 turnIn = from.turn, ahead = from.Ahead, aheadTo = target * Vector3.forward;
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
            return Rotation(axis * (angle * Ease(u) + startRate * length * Carry(u)))
                * Rotation(across * (entryLength * Fade(e))) * Rotation(rest * (entryLength * Carry(e))) * startFrame;
        }

        /// <summary>How fast the frame turns a distance along the screw (rad/m), a rotation vector in the world.</summary>
        public Vector3 TurnAt(float s)
        {
            if (s <= 0f) s = 0f;
            if (s >= length) return Vector3.zero;
            float u = s / length;
            Vector3 turn = axis * (angle / length * EaseSlope(u) + startRate * CarrySlope(u));
            if (s >= entryLength) return turn;
            float e = s / entryLength;
            Vector3 entering = across * (1f - Ease(e)) + Rotation(across * (entryLength * Fade(e))) * (rest * CarrySlope(e));
            return turn + Rotation(axis * (angle * Ease(u) + startRate * length * Carry(u))) * entering;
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
                into.Add(new PathPoint { s = next, position = p, frame = frame, turn = TurnAt(next) });
                s = next;
                ahead = aheadNext;
            }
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
            Vector3 last = start;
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
                into[i] = new PathPoint { s = along, position = at, frame = frame, turn = axisNow * (turned / Mathf.Max(1e-6f, along - was)), weight = p.weight };
                last = at;
                before = frame;
                was = along;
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
