using System.Collections.Generic;
using UnityEngine;

namespace OtterLocomotion
{
    // An immutable analytic span can travel with its samples. Rebasing/slicing the path does not refit
    // the span between rounded world-space positions (in particular just before an exact stage knot).
    internal interface ISwimPathCurve
    {
        PathPoint Sample(double distance);
    }

    /// <summary>
    /// A point along the swim path: where it is, which way the body faces there and which way its belly is (frame:
    /// +Z ahead, +Y the back), how fast that frame turns along the path, and how far the body lies along the
    /// path there. On recorded contact spans the transported frame need not face in the direction of motion.
    /// </summary>
    public struct PathPoint
    {
        /// <summary>Distance along the path from the present (m): behind it negative, ahead positive.</summary>
        public float s;
        public Vector3 position;
        /// <summary>LookRotation(ahead, -belly).</summary>
        public Quaternion frame;
        /// <summary>How fast the frame turns along the path (rad/m), a rotation vector in the world.</summary>
        public Vector3 turn;
        /// <summary>How fast that turn changes along the path (rad/m², in the world).</summary>
        public Vector3 turnChange;
        /// <summary>How far the body passing here lies along the path rather than as it would off it (0..1).</summary>
        public float weight;
        /// <summary>How far the frame is rolled over about the way on from lying on its belly (deg, the positive way
        /// about Ahead; ±180 on the back), told apart from the belly carried round a steep way.</summary>
        public float roll;
        internal float surfacePose; // Share of banking carried in the ribbon's base frame at this station.
        internal ISwimPathCurve curve;
        internal double curveS;
        internal bool jumpKnot;
        internal bool contactSpan; // The incoming position span follows measured motion, not frame tangents.

        public Vector3 Ahead => frame * Vector3.forward;
        /// <summary>The frame lying on its belly, its roll taken out: over the top of a loop, the way it came over,
        /// belly up in the world.</summary>
        public Quaternion Level => frame * Quaternion.Euler(0f, 0f, -roll);
        public Vector3 Belly => frame * Vector3.down;
        /// <summary>How sharply the frame bends here (1/m); on contact this excludes the actual position's bend.</summary>
        public float Curvature => Vector3.Cross(turn, Ahead).magnitude;
        /// <summary>How fast the body rolls about the way it goes (rad/m).</summary>
        public float Twist => Vector3.Dot(turn, Ahead);
        /// <summary>-1 lying on the belly .. 1 on the back.</summary>
        public float BellyUp => Belly.y;

        /// <summary>The same point carried straight on (or back) along the way it faces, no longer turning.</summary>
        public PathPoint Straight(float ds)
        {
            if (Mathf.Abs(ds) <= 1e-7f)
            {
                PathPoint same = this;
                same.s += ds;
                same.position += Ahead * ds;
                if (ds != 0f)
                {
                    same.curve = null;
                    same.jumpKnot = false;
                    same.contactSpan = false;
                }
                return same;
            }
            return new PathPoint
            {
                s = s + ds,
                position = position + Ahead * ds,
                frame = frame,
                weight = weight,
                roll = roll,
                surfacePose = surfacePose,
            };
        }

        /// <summary>Between two points, t of the way from a to b. Normal positions follow their frame tangents;
        /// recorded contact positions follow the measured segment independently of the interpolated frame.</summary>
        public static PathPoint Lerp(PathPoint a, PathPoint b, float t)
        {
            float h = b.s - a.s, t2 = t * t, t3 = t2 * t;
            return new PathPoint
            {
                s = a.s + h * t,
                // Evaluate Hermite in local coordinates; rebasing a station must not turn
                // a change in the interpolation fraction into world-space origin jitter.
                position = b.contactSpan ? Vector3.Lerp(a.position, b.position, t)
                    : a.position + ((3f * t2 - 2f * t3) * (b.position - a.position)
                        + (t3 - 2f * t2 + t) * h * a.Ahead + (t3 - t2) * h * b.Ahead),
                frame = Quaternion.Slerp(a.frame, b.frame, t),
                turn = Vector3.Lerp(a.turn, b.turn, t),
                turnChange = Vector3.Lerp(a.turnChange, b.turnChange, t),
                weight = Mathf.Lerp(a.weight, b.weight, t),
                roll = Mathf.LerpAngle(a.roll, b.roll, t),
                surfacePose = Mathf.Lerp(a.surfacePose, b.surfacePose, t),
                contactSpan = b.contactSpan,
            };
        }

        internal static PathPoint Between(PathPoint a, PathPoint b, float s)
        {
            if (s == a.s) return a;
            if (s == b.s) return b;
            float t = (s - a.s) / (b.s - a.s);
            double local = b.curveS + ((double)s - b.s);
            PathPoint p = b.curve == null || local < -1e-7 ? Lerp(a, b, t) : b.curve.Sample(local);
            p.s = s;
            p.weight = Mathf.Lerp(a.weight, b.weight, t);
            p.surfacePose = Mathf.Lerp(a.surfacePose, b.surfacePose, t);
            return p;
        }

        /// <summary>
        /// The frame facing a way with the belly down (or up on the back) as near as it can be across it. Facing nearly
        /// straight up or down, where that is all but undefined, the belly goes over instead to where it was in the frame
        /// before (previous), turned the least that faces the new way.
        /// </summary>
        public static Quaternion Facing(Vector3 ahead, bool supine, Quaternion previous)
        {
            Vector3 t = ahead.normalized;
            Vector3 carried = Quaternion.FromToRotation(previous * Vector3.forward, t) * (previous * Vector3.down);
            Vector3 belly = carried;
            float steep = Mathf.InverseLerp(0.8f, 0.95f, Mathf.Abs(t.y));
            if (steep < 1f)
            {
                Vector3 level = Vector3.ProjectOnPlane(supine ? Vector3.up : Vector3.down, t).normalized;
                belly = steep > 0f ? Vector3.Slerp(level, Vector3.ProjectOnPlane(carried, t).normalized, steep) : level;
            }
            return Quaternion.LookRotation(t, -Vector3.ProjectOnPlane(belly, t));
        }
    }

    /// <summary>
    /// The way the body's chest goes through the water: where it has been, held as it was (the past), where it is (the
    /// present), and where it is about to go, planned afresh as the controls change (the future). The past keeps a
    /// point every Spacing, as far back as pastLength, so what is behind the chest follows the way the chest really
    /// came; normal steps lock traversed future into the past, while contact locks in measured chest motion.
    /// Re-planning never moves what is behind. Distances along it (s) count from the present.
    /// </summary>
    public sealed class SwimPath
    {
        /// <summary>How far apart its points are (m).</summary>
        public const float Spacing = 0.01f;

        private readonly List<PathPoint> past = new List<PathPoint>();
        private readonly List<PathPoint> future = new List<PathPoint>();
        private PathPoint present;
        // When a physical anchor replaces a posed target, the old and new branches share a station
        // but not a position. Negative samples still terminate at the old, frozen endpoint.
        private PathPoint? historyTip;
        private readonly List<PoseBridge> poseBridges = new List<PoseBridge>();
        // how far the present is on from the last point the past keeps a point at (m, 0 .. Spacing)
        private double onGrid;

        private struct PoseBridge
        {
            public float station, span;
            public Vector3 offset;

            public void AddAt(float s, ref Vector3 shift, ref Vector3 slope)
            {
                if (s >= station) return;
                // Carry the entire posed chain across the anchor without changing segment lengths.
                // Farther back, return to the factual path with zero slope at both ends.
                float taper = Mathf.Max(span, 4f * offset.magnitude);
                float u = Mathf.Clamp01((station - s - span) / taper), v = 1f - u;
                shift += offset * (v * v * v * (1f + u * (3f + 6f * u)));
                slope += offset * (30f * u * u * v * v / taper);
            }
        }

        public SwimPath(float pastLength) => PastLength = Mathf.Max(Spacing, pastLength);

        /// <summary>How far back normal advance keeps the past (m).</summary>
        public float PastLength { get; }
        public PathPoint Present => present;
        /// <summary>Oldest first, each behind the present (s &lt; 0).</summary>
        public IReadOnlyList<PathPoint> Past => past;
        /// <summary>Nearest first, each ahead of the present (s &gt; 0).</summary>
        public IReadOnlyList<PathPoint> Future => future;
        /// <summary>How far ahead the future is planned (m).</summary>
        public float FutureLength => future.Count > 0 ? future[future.Count - 1].s : 0f;
        /// <summary>The next distance on the path's centimetre sampling grid.</summary>
        internal float NextSampleDistance => (float)(Spacing - onGrid);
        internal int Revision { get; private set; }
        internal double ExactTravelled { get; private set; }
        // The planned route clock does not spend distance when a solver step records contact instead of Advance.
        internal double ExactForwardTravelled { get; private set; }
        /// <summary>How far the present has come along the path since it started afresh (m): a point s along the path
        /// is Travelled + s from its start, which re-planning never changes behind the present.</summary>
        public float Travelled => (float)ExactTravelled;

        /// <summary>Starts afresh at a point and frame, rolled over by roll (deg), having come straight along the way it
        /// faces, the body lying along it by weight.</summary>
        public void Reset(Vector3 position, Quaternion frame, float weight = 0f, float roll = 0f)
        {
            Revision++;
            past.Clear();
            future.Clear();
            historyTip = null;
            poseBridges.Clear();
            onGrid = 0f;
            ExactTravelled = ExactForwardTravelled = 0.0;
            present = new PathPoint { s = 0f, position = position, frame = frame, weight = weight, roll = roll };
            for (int k = Mathf.CeilToInt(PastLength / Spacing); k >= 1; k--) past.Add(present.Straight(-k * Spacing));
        }

        /// <summary>Replaces the future with a screw solved from the present, as far ahead as length (m) along the
        /// screw, swung round a coil laid over it if one is on (Coil.Fill; the screw solved from the base way under the
        /// present then, each point's distance along the screw kept in along if given), the body lying along it as it
        /// does at the present. Each point's roll is its frame's from the present's frame on its belly carried along,
        /// which over the top of a loop lies the other way up in the world, as it came over, so the roll is only the
        /// screw's own about the way.</summary>
        public void Plan(Screw screw, float length, Coil coil = default, List<float> along = null)
            => Plan(screw, length, coil, along, 0f, 1f);

        internal void Plan(Screw screw, float length, Coil coil, List<float> along,
            float incomingSurfacePose, float fadeLength)
        {
            Revision++;
            future.Clear();
            along?.Clear();
            coil.Fill(screw, future, along, NextSampleDistance, Spacing, length);
            float roll = present.roll;
            Quaternion level = present.Level;
            for (int i = 0; i < future.Count; i++)
            {
                PathPoint p = future[i];
                p.weight = present.weight;
                if (incomingSurfacePose > 0f)
                    p.surfacePose = incomingSurfacePose * (1f - Screw.Ease(Mathf.Clamp01(p.s / fadeLength)));
                Vector3 carried = Quaternion.FromToRotation(level * Vector3.forward, p.Ahead) * (level * Vector3.down);
                level = PathPoint.Facing(p.Ahead, carried.y > 0f, level);
                roll += Mathf.DeltaAngle(roll, Vector3.SignedAngle(level * Vector3.up, p.frame * Vector3.up, p.Ahead));
                p.roll = roll;
                future[i] = p;
            }
        }

        /// <summary>Replaces only the untravelled part of the path with ordered points measured from the present.</summary>
        internal void ReplaceFuture(IReadOnlyList<PathPoint> points)
        {
            float after = 0f;
            for (int i = 0; i < points.Count; i++)
            {
                PathPoint point = points[i];
                if (!(point.s > after) || float.IsInfinity(point.s))
                    throw new System.ArgumentException("Future path points must have strictly increasing positive distances.", nameof(points));
                after = point.s;
            }
            Revision++;
            future.Clear();
            future.AddRange(points);
        }

        // Keep both sides of the branch; refitting the final historical span to the physical
        // anchor would move already-travelled interpolated samples, even if Past's knots stayed put.
        internal void AnchorPresent(PathPoint anchor) => AnchorWithPose(anchor, 0f);

        internal void AnchorWithPose(PathPoint anchor, float poseSpan)
        {
            Revision++;
            historyTip ??= present;
            if (poseSpan > 0f && !present.position.Equals(anchor.position))
                poseBridges.Add(new PoseBridge { span = poseSpan, offset = anchor.position - present.position });
            anchor.s = 0f;
            anchor.curve = null;
            anchor.curveS = 0.0;
            anchor.jumpKnot = anchor.contactSpan = false;
            present = anchor;
        }

        private bool KeepHistoryTip(float station)
        {
            if (!(historyTip is PathPoint tip)) return false;
            tip.s = station;
            past.Add(tip);
            historyTip = null;
            return true;
        }

        private void MovePoseBridges(double distance)
        {
            for (int i = poseBridges.Count - 1; i >= 0; i--)
            {
                PoseBridge bridge = poseBridges[i];
                bridge.station = (float)(bridge.station - distance);
                if (bridge.station < past[0].s) poseBridges.RemoveAt(i);
                else poseBridges[i] = bridge;
            }
        }

        /// <summary>Moves the present a distance on along the future, straight on past its end, locking what it passes
        /// into the past.</summary>
        public void Advance(float distance) => Advance(distance, false);

        void Advance(float distance, bool keepStart)
        {
            if (distance <= 0f) return;
            Revision++;
            PathPoint next = Ahead(distance);
            int passed = 0;
            bool explicitCurve = future.Count > 0 && future[0].curve != null;
            if (KeepHistoryTip(0f) || onGrid == 0.0 || explicitCurve || keepStart || present.jumpKnot || present.contactSpan)
                past.Add(present);
            if (explicitCurve)
            {
                // Keep the traversed span knots, including their analytic geometry, rather than fitting a
                // centimetre-grid chord across a stage seam. The endpoint itself belongs only to Present.
                while (passed < future.Count && future[passed].s < distance)
                    past.Add(future[passed++]);
            }
            for (float at = NextSampleDistance; at < distance; at += Spacing)
            {
                if (explicitCurve && at <= FutureLength) continue;
                // Sample exactly the travelled grid distance. A nearby future knot may not have been
                // travelled yet, or may already be kept as the previous sample.
                past.Add(Ahead(at));
            }
            while (passed < future.Count && future[passed].s <= distance) passed++;
            if (passed > 0) future.RemoveRange(0, passed);
            onGrid = (onGrid + distance) % Spacing;

            for (int i = 0; i < past.Count; i++) past[i] = Moved(past[i], -distance);
            for (int i = 0; i < future.Count; i++) future[i] = Moved(future[i], -distance);
            present = next;
            present.s = 0f;
            ExactTravelled += distance;
            ExactForwardTravelled += distance;
            while (past.Count > 1 && past[1].s < -PastLength) past.RemoveAt(0);
            MovePoseBridges(distance);
        }

        /// <summary>Moves the present on to a point, the path running there from where it was, locking what it passes;
        /// the future goes. The point turns as fast as its frame has turned from the present's over the way there.
        /// Use RecordContactMotion when the frame does not necessarily follow the measured displacement.</summary>
        public void MoveTo(PathPoint next) => MoveTo(next, false);

        internal void MoveTo(PathPoint next, bool preserveTurn)
        {
            Revision++;
            float distance = Vector3.Distance(present.position, next.position);
            bool keepStart = present.curve != null || (future.Count > 0 && future[0].curve != null);
            future.Clear();
            next.curve = null;
            next.jumpKnot = false;
            next.contactSpan = false;
            if (distance <= 1e-6f)
            {
                present.curve = null;
                present.position = next.position;
                present.frame = next.frame;
                present.weight = next.weight;
                present.roll = next.roll;
                present.surfacePose = next.surfacePose;
                return;
            }
            if (!preserveTurn)
            {
                (next.frame * Quaternion.Inverse(present.frame)).ToAngleAxis(out float angle, out Vector3 axis);
                if (angle > 180f) angle -= 360f;
                next.turn = Mathf.Abs(angle) > 1e-4f ? axis * (angle * Mathf.Deg2Rad / distance) : Vector3.zero;
            }
            next.s = distance;
            future.Add(next);
            Advance(distance, keepStart);
        }

        /// <summary>
        /// Invalidates Future and records successive measured chest positions after Present, in travel order.
        /// Each point supplies its already-transported display frame, turn and other display data; s is ignored.
        /// Between measurements, positions follow the measured chords while display data interpolates separately.
        /// Keeps off-grid measurements as knots, advances by the sum of the chord lengths, and only rebases the
        /// earlier Past (normal retention resumes on Advance). Repeated positions spend no distance or frame change.
        /// An empty list records contact without motion and still invalidates Future.
        /// </summary>
        public void RecordContactMotion(IReadOnlyList<PathPoint> measured)
        {
            if (measured == null) throw new System.ArgumentNullException(nameof(measured));
            var anchors = new List<(double distance, PathPoint point)>(measured.Count + 1) { (0.0, present) };
            PathPoint last = present;
            double distance = 0.0;
            foreach (PathPoint measuredPoint in measured)
            {
                PathPoint point = measuredPoint;
                float step = Vector3.Distance(last.position, point.position);
                if (float.IsNaN(step) || float.IsInfinity(step))
                    throw new System.ArgumentException("Contact motion must have finite distances.", nameof(measured));
                if (step == 0f) continue;
                distance += step;
                point.curve = null;
                point.curveS = 0.0;
                point.jumpKnot = false;
                point.contactSpan = true;
                anchors.Add((distance, point));
                last = point;
            }

            Revision++;
            future.Clear();
            if (distance == 0.0) return;

            for (int i = 0; i < past.Count; i++)
            {
                PathPoint point = past[i];
                point.s = (float)(point.s - distance);
                past[i] = point;
            }
            KeepHistoryTip((float)-distance);
            double grid = Spacing - onGrid;
            for (int i = 1; i < anchors.Count; i++)
            {
                var (from, a) = anchors[i - 1];
                var (to, b) = anchors[i];
                a.s = (float)(from - distance);
                b.s = (float)(to - distance);
                past.Add(a);
                for (; grid < to; grid += Spacing)
                {
                    float s = (float)(grid - distance);
                    // A rounded grid station can coincide with a measurement; keep the measured one.
                    if (s > a.s && s < b.s) past.Add(PathPoint.Between(a, b, s));
                }
            }
            present = last;
            present.s = 0f;
            onGrid = (onGrid + distance) % Spacing;
            ExactTravelled += distance;
            MovePoseBridges(distance);
        }

        /// <summary>How far the body lies along the path from the present on (0..1), until planned or moved on afresh.</summary>
        public void Weigh(float weight)
        {
            Revision++;
            present.weight = weight;
            for (int i = 0; i < future.Count; i++)
            {
                PathPoint p = future[i];
                p.weight = weight;
                future[i] = p;
            }
        }

        /// <summary>Moves the whole path in the world, past, present and future alike.</summary>
        public void Shift(Vector3 offset)
        {
            Revision++;
            present.position += offset;
            present.curve = null;
            if (historyTip is PathPoint tip) historyTip = Shifted(tip, offset);
            for (int i = 0; i < past.Count; i++) past[i] = Shifted(past[i], offset);
            for (int i = 0; i < future.Count; i++) future[i] = Shifted(future[i], offset);
        }

        /// <summary>Turns the whole recorded way rigidly around a point, preserving its shape and distances. Used when
        /// the body turns more while moving slowly than its spine can express as curvature.</summary>
        public void RotateAround(Vector3 pivot, Quaternion rotation)
        {
            Revision++;
            present = RotatedAround(present, pivot, rotation);
            if (historyTip is PathPoint tip) historyTip = RotatedAround(tip, pivot, rotation);
            for (int i = 0; i < past.Count; i++) past[i] = RotatedAround(past[i], pivot, rotation);
            for (int i = 0; i < future.Count; i++) future[i] = RotatedAround(future[i], pivot, rotation);
            for (int i = 0; i < poseBridges.Count; i++)
            {
                PoseBridge bridge = poseBridges[i];
                bridge.offset = rotation * bridge.offset;
                poseBridges[i] = bridge;
            }
        }

        /// <summary>Rolls the whole path over about its own way at every point by an angle (deg, the positive way about
        /// Ahead), past, present and future alike: the body rolling over where it is.</summary>
        public void Roll(float angle)
        {
            if (Mathf.Abs(angle) < 1e-6f) return;
            Revision++;
            Quaternion turn = Quaternion.Euler(0f, 0f, angle);
            present = Rolled(present, turn, angle);
            if (historyTip is PathPoint tip) historyTip = Rolled(tip, turn, angle);
            for (int i = 0; i < past.Count; i++) past[i] = Rolled(past[i], turn, angle);
            for (int i = 0; i < future.Count; i++) future[i] = Rolled(future[i], turn, angle);
        }

        /// <summary>Rolls each point of the past over about its own way toward the present's roll, by no more than an
        /// angle (deg): the rest of the body rolling over where it is after the chest.</summary>
        public void Settle(float angle)
        {
            Revision++;
            if (historyTip is PathPoint tip) historyTip = Settled(tip);
            for (int i = 0; i < past.Count; i++) past[i] = Settled(past[i]);

            PathPoint Settled(PathPoint point)
            {
                float by = Mathf.Clamp(present.roll - point.roll, -angle, angle);
                return Mathf.Abs(by) > 1e-6f ? Rolled(point, Quaternion.Euler(0f, 0f, by), by) : point;
            }
        }

        /// <summary>Fades pose weights above a floor at the present and behind it.
        /// The torso can let go of its last path sample even when it has stopped advancing.</summary>
        public void Fade(float floor, float by)
        {
            Revision++;
            present = Faded(present);
            if (historyTip is PathPoint tip) historyTip = Faded(tip);
            for (int i = 0; i < past.Count; i++) past[i] = Faded(past[i]);

            PathPoint Faded(PathPoint point)
            {
                if (point.weight > floor) point.weight = Mathf.Max(floor, point.weight - by);
                return point;
            }
        }

        /// <summary>The path a distance from the present (m; behind it negative), straight on past either end.</summary>
        public PathPoint Sample(float s) => s >= 0f ? Ahead(s) : Behind(s);

        /// <summary>Display/clearance view of the same route, continuous across physical anchors. A preview
        /// may supply the proposed offset before it is approved. Factual samples and travelled metres stay put.</summary>
        internal PathPoint SamplePose(float s, Vector3 proposedOffset = default, float poseSpan = 0f)
        {
            if (s >= 0f || (poseBridges.Count == 0 && poseSpan <= 0f)) return Sample(s);
            float at = past.Count == 0 ? s : Mathf.Max(s, past[0].s);
            PathPoint point = Sample(at);
            Vector3 shift = Vector3.zero, slope = Vector3.zero;
            foreach (PoseBridge bridge in poseBridges) bridge.AddAt(at, ref shift, ref slope);
            if (poseSpan > 0f)
                new PoseBridge { span = poseSpan, offset = proposedOffset }.AddAt(at, ref shift, ref slope);
            point.position += shift;
            if (slope.sqrMagnitude > 1e-12f)
                point.frame = Quaternion.FromToRotation(point.Ahead, point.Ahead + slope) * point.frame;
            return point.Straight(s - at);
        }

        private PathPoint Ahead(float s)
        {
            if (future.Count == 0 || s <= 0f) return s <= 0f ? present : present.Straight(s);
            if (s >= future[future.Count - 1].s) return future[future.Count - 1].Straight(s - future[future.Count - 1].s);
            int hi = Find(future, s);
            PathPoint a = hi == 0 ? present : future[hi - 1], b = future[hi];
            return PathPoint.Between(a, b, s);
        }

        private PathPoint Behind(float s)
        {
            if (past.Count == 0) return (historyTip ?? present).Straight(s);
            if (s < past[0].s) return past[0].Straight(s - past[0].s);
            int hi = Find(past, s);
            if (hi < past.Count && past[hi].s == s)
            {
                // At the branch itself choose the actual launch. Either side uses its own
                // endpoint, never an interpolated bridge across the zero-distance gap.
                while (hi + 1 < past.Count && past[hi + 1].s == s) hi++;
                return past[hi];
            }
            PathPoint a = past[hi - 1], b = hi < past.Count ? past[hi] : (historyTip ?? present);
            return PathPoint.Between(a, b, s);
        }

        // the first point at or past s (the count if none)
        private static int Find(List<PathPoint> points, float s)
        {
            int lo = 0, hi = points.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (points[mid].s < s) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        private static PathPoint Moved(PathPoint p, float ds)
        {
            p.s += ds;
            return p;
        }

        private static PathPoint Shifted(PathPoint p, Vector3 offset)
        {
            p.position += offset;
            p.curve = null;
            return p;
        }

        private static PathPoint Rolled(PathPoint p, Quaternion turn, float angle)
        {
            p.frame *= turn;
            p.roll += angle;
            p.curve = null;
            return p;
        }

        private static PathPoint RotatedAround(PathPoint p, Vector3 pivot, Quaternion rotation)
        {
            p.position = pivot + rotation * (p.position - pivot);
            p.frame = rotation * p.frame;
            p.turn = rotation * p.turn;
            p.turnChange = rotation * p.turnChange;
            p.curve = null;
            return p;
        }
    }
}
