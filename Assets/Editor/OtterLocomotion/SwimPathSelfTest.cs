using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    /// <summary>
    /// Checks the swim path's geometry without playing: screws end exactly on their target frame, no longer turning,
    /// with the axis wherever the two frames put it; they bend smoothly out of the turn they come in with and no
    /// tighter than asked; they pick their side as the rules say and hold it; and re-planning keeps the path smooth at
    /// the present and never moves the past. Writes Logs/SwimPath_SelfTest.txt.
    /// </summary>
    static class SwimPathSelfTest
    {
        const float Length = 0.5f, Entry = 0.09f;

        [MenuItem("Tools/Otter Locomotion/Self-Test Swim Path")]
        static void Run()
        {
            var lines = new List<string>();
            int failed = 0;
            void Check(string name, bool ok, string detail)
            {
                lines.Add($"{(ok ? "PASS" : "FAIL")}  {name}: {detail}");
                if (!ok) failed++;
            }

            // a half turn level, back to belly, turning round: a half loop about the body's side, head down first
            {
                PathPoint from = At(Vector3.zero, Frame(0f, 0f, true));
                Quaternion to = Frame(180f, 0f, false);
                Screw s = Screw.Solve(from, to, Length, Entry, Vector3.zero, 1);
                var pts = Fill(s, Length + 0.2f);
                float end = FrameError(s.FrameAt(Length), to), endTurn = s.TurnAt(Length * 0.999f).magnitude, minY = MinY(pts);
                Check("仰→俯 掉头 180°：终点", end < 1e-4f && endTurn < 1e-3f, $"frame error {end:E1}, turn at the end {endTurn:E1}/m");
                Check("仰→俯 掉头 180°：轴水平、半圈、头先往下", Mathf.Abs(s.Axis.y) < 1e-3f && Mathf.Abs(Mathf.Abs(s.Angle) - Mathf.PI) < 1e-3f && pts[0].Ahead.y < 0f && minY < -0.05f,
                    $"axis {V(s.SignedAxis)}, angle {s.Angle * Mathf.Rad2Deg:F1}°, first step ahead.y {pts[0].Ahead.y:F4}, lowest {minY:F3} m, ends at {V(pts[pts.Count - 1].position)}");
            }

            // back to belly, turning 90°: the axis level, along the bisector of the two headings
            {
                PathPoint from = At(Vector3.zero, Frame(0f, 0f, true));
                Quaternion to = Frame(90f, 0f, false);
                Screw s = Screw.Solve(from, to, Length, Entry, Vector3.zero, 1);
                var pts = Fill(s, Length);
                float end = FrameError(s.FrameAt(Length), to), bisector = Mathf.Abs(Vector3.Dot(s.Axis, new Vector3(1f, 0f, 1f).normalized));
                Check("仰→俯 转 90°：轴在角平分线上", end < 1e-4f && Mathf.Abs(s.Axis.y) < 1e-3f && bisector > 0.999f && Mathf.Abs(Mathf.Abs(s.Angle) - Mathf.PI) < 1e-3f && pts[0].Ahead.y < 0f,
                    $"frame error {end:E1}, axis {V(s.SignedAxis)} (·bisector {bisector:F5}), angle {s.Angle * Mathf.Rad2Deg:F1}°, lowest {MinY(pts):F3} m");
            }

            // belly to back while turning 60° and pitching down 30°: an oblique axis
            Screw oblique;
            {
                PathPoint from = At(Vector3.zero, Frame(0f, 0f, false));
                Quaternion to = Frame(60f, 30f, true);
                oblique = Screw.Solve(from, to, Length, Entry, Vector3.zero, 1);
                float end = FrameError(oblique.FrameAt(Length), to), endTurn = oblique.TurnAt(Length * 0.999f).magnitude;
                float up = Mathf.Abs(oblique.Axis.y), along = Mathf.Abs(Vector3.Dot(oblique.Axis, Vector3.forward));
                Check("俯→仰 转 60° 下压 30°：斜轴", end < 1e-4f && endTurn < 1e-3f && up > 0.1f && up < 0.95f && along < 0.95f,
                    $"frame error {end:E1}, axis {V(oblique.SignedAxis)}, angle {oblique.Angle * Mathf.Rad2Deg:F1}°, turn at the end {endTurn:E1}/m");
            }

            // rolling over going straight: either way is as good, tieBreak picks it, the path stays straight
            Screw straight;
            {
                PathPoint from = At(Vector3.zero, Frame(0f, 0f, true));
                Quaternion to = Frame(0f, 0f, false);
                straight = Screw.Solve(from, to, Length, Entry, Vector3.zero, 1);
                Screw other = Screw.Solve(from, to, Length, Entry, Vector3.zero, -1);
                float bend = Mathf.Max(MaxCurvature(Fill(straight, Length)), MaxCurvature(Fill(other, Length)));
                float end = Mathf.Max(FrameError(straight.FrameAt(Length), to), FrameError(other.FrameAt(Length), to));
                Check("直线翻身：随机数选边，路径笔直", end < 1e-4f && Vector3.Dot(straight.SignedAxis, Vector3.forward) > 0.999f && Vector3.Dot(other.SignedAxis, Vector3.forward) < -0.999f && bend < 1e-3f,
                    $"frame error {end:E1}, +1 rolls about {V(straight.SignedAxis)}, -1 about {V(other.SignedAxis)}, sharpest bend {bend:E1}/m");
            }

            // a little way into that roll, asked again with the other tieBreak: holds its side only when told to
            {
                float at = 0.05f;
                var way = Fill(straight, at);
                PathPoint from = At(way[way.Count - 1].position, straight.FrameAt(at), straight.TurnAt(at));
                Quaternion to = Frame(0f, 0f, false);
                Screw kept = Screw.Solve(from, to, Length - at, Entry, straight.SignedAxis, -1);
                Screw free = Screw.Solve(from, to, Length - at, Entry, Vector3.zero, -1);
                float carry = (kept.TurnAt(0f) - from.turn).magnitude;
                Check("翻身途中重算：保持同一边", Vector3.Dot(kept.SignedAxis, straight.SignedAxis) > 0.99f && Vector3.Dot(free.SignedAxis, straight.SignedAxis) < 0f && carry < 1e-4f,
                    $"kept {V(kept.SignedAxis)} {kept.Angle * Mathf.Rad2Deg:F1}°, left free {V(free.SignedAxis)} {free.Angle * Mathf.Rad2Deg:F1}°, turn carried on to {carry:E1}");
            }

            // diving while turning hard: the turn carries into the screw, no break in the bend
            {
                PathPoint from = At(Vector3.zero, Frame(0f, 0f, false), Vector3.up * 3f);
                Quaternion to = Frame(30f, 40f, false);
                Screw s = Screw.Solve(from, to, Length, Entry, Vector3.zero, 1);
                var pts = Fill(s, Length);
                float start = (s.TurnAt(0f) - from.turn).magnitude, end = FrameError(s.FrameAt(Length), to), endTurn = s.TurnAt(Length * 0.999f).magnitude;
                float slope = Mathf.Max(TurnSlopeError(s, 0.03f), TurnSlopeError(s, 0.2f));
                float jump = (pts[0].turn - from.turn).magnitude;
                for (int k = 1; k < pts.Count; k++) jump = Mathf.Max(jump, (pts[k].turn - pts[k - 1].turn).magnitude);
                // no faster than the entry's steepest fade of the turn it came in with
                float fade = 1.875f * from.turn.magnitude * SwimPath.Spacing / Entry;
                Check("转弯中下潜：带着曲率进入", start < 1e-4f && end < 1e-4f && endTurn < 1e-3f && slope < 2e-3f && jump < 1.1f * fade,
                    $"turn at the start off by {start:E1}, frame error {end:E1}, turn at the end {endTurn:E1}/m, turn against the frames' own {slope:E1}, largest change per sample {jump:F3} rad/m against the entry's {fade:F3} (was 3 all at once)");
            }

            // asked for the frame it is in while turning: turns on a little and comes back
            {
                PathPoint from = At(Vector3.zero, Frame(0f, 0f, false), Vector3.up * 3f);
                Screw s = Screw.Solve(from, from.frame, Length, Entry, Vector3.zero, 1);
                float start = (s.TurnAt(0f) - from.turn).magnitude, end = FrameError(s.FrameAt(Length), from.frame), most = 0f;
                for (float at = 0f; at <= Length; at += 0.01f) most = Mathf.Max(most, Vector3.Angle(Vector3.forward, s.FrameAt(at) * Vector3.forward));
                Check("已在目标朝向但正转着：转一点再回来", start < 1e-4f && end < 1e-4f && Mathf.Abs(s.Angle) < 1e-4f && most < 30f,
                    $"turn at the start off by {start:E1}, frame error {end:E1}, swings out {most:F1}°");
            }

            // the shortest length for a radius bends just that tight
            {
                PathPoint from = At(Vector3.zero, Frame(0f, 0f, true));
                Quaternion to = Frame(180f, 0f, false);
                Screw probe = Screw.Solve(from, to, Length, Entry, Vector3.zero, 1);
                float radius = 0.15f, shortest = Screw.ShortestLength(probe.Angle, probe.Axis, from.Ahead, radius);
                Screw s = Screw.Solve(from, to, shortest, Entry, Vector3.zero, 1);
                float most = 0f;
                for (float at = 0f; at <= shortest; at += 0.001f) most = Mathf.Max(most, Vector3.Cross(s.TurnAt(at), s.FrameAt(at) * Vector3.forward).magnitude);
                Check("最短长度：最小半径处正好", most * radius < 1.01f && most * radius > 0.98f,
                    $"shortest {shortest:F3} m for {radius} m, sharpest bend {most:F3}/m (radius {1f / most:F4} m)");
            }

            // rolling over going straight, swung out toward the belly: round the way it goes with the back to the
            // middle, out by the swing halfway with the belly to the side, back on the way by the end facing the target
            {
                const float length = 0.8f, swing = 0.1f;
                PathPoint from = At(Vector3.zero, Frame(0f, 0f, true));
                Quaternion to = Frame(0f, 0f, false);
                Screw s = Screw.Solve(from, to, length, Entry, Vector3.zero, 1);
                var way = Fill(s, length + 0.1f);
                var swung = new List<PathPoint>();
                s.Fill(swung, SwimPath.Spacing, SwimPath.Spacing, length + 0.1f, swing);
                int mid = Mathf.RoundToInt(0.5f * length / SwimPath.Spacing) - 1, end = Mathf.RoundToInt(length / SwimPath.Spacing) - 1;
                Vector3 off = swung[mid].position - way[mid].position;
                float outward = Vector3.Dot(off, way[mid].Belly), aside = (off - outward * way[mid].Belly).magnitude;
                float back = (swung[end].position - way[end].position).magnitude, faces = FrameError(swung[end].frame, to);
                float chord = 0f, bend = 0f, longest = 0f;
                for (int k = 0; k + 1 < swung.Count; k++)
                {
                    Vector3 step = swung[k + 1].position - swung[k].position;
                    chord = Mathf.Max(chord, Vector3.Angle(swung[k].Ahead, step));
                    bend = Mathf.Max(bend, Vector3.Angle(swung[k].Ahead, swung[k + 1].Ahead) * Mathf.Deg2Rad / step.magnitude);
                    longest = Mathf.Max(longest, step.magnitude);
                }
                // halfway, the bell's own bend (24 swing / length²) and the roll swinging the body round at the swing,
                // over the way going on and round
                float roll = Mathf.PI * 1.875f / length, round = swing * roll;
                float most = (24f * swing / (length * length) + round * roll) / (1f + round * round);
                // each point's way ahead halfway into the turn to the next
                float half = 0.5f * bend * longest * Mathf.Rad2Deg;
                Check("直线翻身外摆：肚子朝圈外、起止在原路上、平滑", Mathf.Abs(outward - swing) < 1e-4f && aside < 1e-4f && Mathf.Abs(swung[mid].BellyUp) < 0.02f
                    && swung[0].BellyUp > 0.99f && back < 1e-4f && faces < 1e-4f && swung[end].BellyUp < -0.99f && chord < 1.1f * half && bend < 1.05f * most,
                    $"halfway out {outward:F4} m toward the belly ({aside:E1} aside), belly up {swung[0].BellyUp:F3} -> {swung[mid].BellyUp:F3} -> {swung[end].BellyUp:F3}, end off the way {back:E1} m, frame error {faces:E1}, ahead against the chord at most {chord:F2}° (half the turn over the longest step {half:F2}°), sharpest bend {bend:F2}/m against {most:F2} halfway");
            }

            // rolled over onto the back along a plan: each point's roll goes on without a jump from the present's to a
            // half turn over the side asked, and taking it out leaves the frame lying on its belly
            {
                const float length = 0.8f;
                var path = new SwimPath(0.9f);
                path.Reset(Vector3.zero, Frame(0f, 0f, false));
                path.Plan(Screw.Solve(path.Present, Frame(0f, 0f, true), length, Entry, Vector3.zero, -1), length, 0.1f);
                var future = path.Future;
                float leap = 0f, unlevel = 0f;
                PathPoint before = path.Present;
                for (int i = 0; i < future.Count; i++)
                {
                    PathPoint p = future[i];
                    // the roll can change no more than the frame and the frame lying level turn between them
                    float step = Mathf.Abs(p.roll - before.roll), turned = Quaternion.Angle(before.frame, p.frame) + Quaternion.Angle(before.Level, p.Level);
                    leap = Mathf.Max(leap, step - turned);
                    unlevel = Mathf.Max(unlevel, Vector3.Angle(p.Level * Vector3.up, Vector3.ProjectOnPlane(Vector3.up, p.Ahead)));
                    before = p;
                }
                float end = future[future.Count - 1].roll;
                Check("翻身计划：横滚逐点连续、去掉横滚即趴着", Mathf.Abs(end + 180f) < 0.01f && leap < 1e-2f && unlevel < 0.01f,
                    $"roll 0 -> {end:F2}°, beyond the frames' own turn by at most {leap:E1}°, lying level off by at most {unlevel:F4}°");
            }

            // the position summed every centimetre against summing every tenth of a millimetre
            {
                var pts = Fill(oblique, Length);
                Vector3 coarse = pts[pts.Count - 1].position, fine = Reference(oblique, Length, 1e-4f);
                float error = (coarse - fine).magnitude;
                Check("位置积分精度（每 1 cm 对每 0.1 mm）", error < 1e-4f, $"off by {error:E1} m at {V(fine)}");
            }

            // re-planned to somewhere else partway: smooth at the present
            {
                var path = new SwimPath(0.9f);
                path.Reset(Vector3.zero, Frame(0f, 0f, true));
                path.Plan(Screw.Solve(path.Present, Frame(180f, 0f, false), Length, Entry, Vector3.zero, 1), 0.8f);
                path.Advance(0.073f);
                PathPoint present = path.Present, oldFirst = path.Future[0];
                Quaternion to = Frame(90f, 0f, false);
                Screw s = Screw.Solve(present, to, 0.45f, Entry, Vector3.zero, 1);
                path.Plan(s, 0.8f);
                PathPoint newFirst = path.Future[0];
                float turn = (s.TurnAt(0f) - present.turn).magnitude, moved = (newFirst.position - oldFirst.position).magnitude;
                float turned = Vector3.Angle(newFirst.Ahead, oldFirst.Ahead), end = FrameError(s.FrameAt(0.45f), to);
                Check("中途改目标重算：现在点处连续", turn < 1e-4f && moved < 2e-4f && turned < 0.2f && Mathf.Abs(newFirst.s - oldFirst.s) < 1e-6f && end < 1e-4f,
                    $"turn off by {turn:E1}, next point moved {moved:E1} m and turned {turned:F3}°, frame error at the new end {end:E1}");
            }

            // swum on in uneven steps, re-planned every step toward changing targets: what was passed is locked as it
            // was planned, a point every centimetre, kept as far back as asked
            {
                var path = new SwimPath(0.9f);
                path.Reset(Vector3.zero, Frame(0f, 0f, false));
                bool locked = true, even = true, smooth = true, kept = true;
                float worstGap = 0f, worstJump = 0f;
                for (int k = 0; k < 60; k++)
                {
                    bool supine = (k / 15) % 2 == 1;
                    Quaternion to = Frame(90f * Mathf.Sin(k * 0.37f), 20f * Mathf.Sin(k * 0.71f), supine);
                    path.Plan(Screw.Solve(path.Present, to, Length, Entry, Vector3.zero, 1), 0.8f);
                    float d = 0.004f + 0.02f * Mathf.Repeat(k * 0.618f, 1f);
                    var passed = new List<PathPoint>();
                    foreach (var f in path.Future) if (f.s < d - 1e-6f) passed.Add(f);
                    path.Advance(d);
                    var past = path.Past;
                    for (int i = 0; i < passed.Count; i++)
                    {
                        PathPoint now = past[past.Count - passed.Count + i];
                        locked &= now.position == passed[i].position && now.frame == passed[i].frame && Mathf.Abs(now.s - (passed[i].s - d)) < 1e-5f;
                    }
                    for (int i = 1; i < past.Count; i++)
                    {
                        float gap = Mathf.Abs(past[i].s - past[i - 1].s - SwimPath.Spacing);
                        worstGap = Mathf.Max(worstGap, gap);
                        even &= gap < 1e-4f;
                    }
                    even &= -past[past.Count - 1].s < SwimPath.Spacing + 1e-4f;
                    kept &= past[0].s <= -path.PastLength + 1e-4f && past[1].s >= -path.PastLength - 1e-4f;
                    float jump = (path.Sample(1e-4f).position - path.Sample(-1e-4f).position).magnitude;
                    worstJump = Mathf.Max(worstJump, jump);
                    smooth &= jump < 5e-4f;
                }
                Check("过去段锁死、每 1 cm 一点、保留长度", locked && even && kept && smooth,
                    $"locked as planned {locked}, spacing off by at most {worstGap:E1} m, kept {path.PastLength} m back {kept}, across the present {worstJump:E1} m over 0.2 mm");
            }

            // moved on point to point round a circle, as where the chest really is each frame: the points it passes lie
            // on the circle, a centimetre apart
            {
                const float r = 0.3f;
                var path = new SwimPath(0.5f);
                Vector3 OnCircle(float a) => new Vector3(r - r * Mathf.Cos(a), 0f, r * Mathf.Sin(a));
                Quaternion Along(float a) => PathPoint.Facing(new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)), false, Quaternion.identity);
                path.Reset(Vector3.zero, Along(0f));
                float angle = 0f, off = 0f, gap = 0f;
                for (int k = 0; k < 80; k++)
                {
                    angle += (0.004f + 0.021f * Mathf.Repeat(k * 0.618f, 1f)) / r;
                    path.MoveTo(new PathPoint { position = OnCircle(angle), frame = Along(angle) });
                }
                var past = path.Past;
                for (int i = 0; i < past.Count; i++)
                {
                    if (past[i].s < -angle * r) continue;
                    off = Mathf.Max(off, Mathf.Abs((past[i].position - new Vector3(r, 0f, 0f)).magnitude - r));
                    if (i > 0 && past[i - 1].s >= -angle * r) gap = Mathf.Max(gap, Mathf.Abs((past[i].position - past[i - 1].position).magnitude - SwimPath.Spacing));
                }
                Check("逐帧移到实际位置：经过的点在弧上、间距 1 cm", off < 2e-4f && gap < 2e-4f,
                    $"off the circle by at most {off:E1} m, spacing off by at most {gap:E1} m, {past.Count} points kept");
            }

            // the body's weight on the path kept where it was swum: off it for 10 cm, then on it, swum on to 30 cm;
            // eased between the points either side, held past the oldest, carried on by a plan
            {
                var path = new SwimPath(0.5f);
                Quaternion ahead = Frame(0f, 0f, false);
                path.Reset(Vector3.zero, ahead);
                for (int k = 1; k <= 30; k++)
                    path.MoveTo(new PathPoint { position = Vector3.forward * (0.01f * k), frame = ahead, weight = k <= 10 ? 0f : 1f });
                float off = path.Sample(-0.25f).weight, on = path.Sample(-0.1f).weight, between = path.Sample(-0.195f).weight, oldest = path.Sample(-1f).weight;
                path.Plan(Screw.Solve(path.Present, Frame(30f, 0f, false), Length, Entry, Vector3.zero, 1), 0.3f);
                float planned = path.Future[path.Future.Count - 1].weight;
                Check("路径权重：记在游过的地方、之间插值、计划沿用", off == 0f && on == 1f && between > 0.4f && between < 0.6f && oldest == 0f && planned == 1f,
                    $"off {off}, on {on}, halfway between {between:F3}, past the oldest {oldest}, planned {planned}");
            }

            // facing straight down from level on the belly: the belly carried round to face back, and smoothly so
            {
                Quaternion down = PathPoint.Facing(Vector3.down, false, Frame(0f, 0f, false));
                float belly = (down * Vector3.down - Vector3.back).magnitude, worst = 0f;
                Quaternion previous = Frame(0f, 0f, false);
                for (int p = 1; p <= 90; p++)
                {
                    Quaternion f = PathPoint.Facing(Quaternion.Euler(p, 0f, 0f) * Vector3.forward, false, previous);
                    worst = Mathf.Max(worst, Vector3.Angle(f * Vector3.down, previous * Vector3.down));
                    previous = f;
                }
                Check("竖直朝向：肚子朝向平行传输过去", belly < 1e-3f && worst < 1.5f,
                    $"straight down the belly faces {V(down * Vector3.down)}, pitching down a degree at a time it turns at most {worst:F2}° a step");
            }

            lines.Insert(0, $"# swim path self-test {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}: {lines.Count - failed}/{lines.Count} pass");
            Directory.CreateDirectory("Logs");
            File.WriteAllLines(Path.Combine("Logs", "SwimPath_SelfTest.txt"), lines);
            Debug.Log($"[SwimPathSelfTest] {lines.Count - 1 - failed}/{lines.Count - 1} pass, see Logs/SwimPath_SelfTest.txt");
        }

        // facing a heading (deg, from +Z toward +X) pitched down (deg), on the belly or the back
        static Quaternion Frame(float heading, float pitch, bool supine)
        {
            Quaternion facing = Quaternion.Euler(pitch, heading, 0f);
            return PathPoint.Facing(facing * Vector3.forward, supine, facing);
        }

        static PathPoint At(Vector3 position, Quaternion frame, Vector3 turn = default) =>
            new PathPoint { position = position, frame = frame, turn = turn };

        static List<PathPoint> Fill(Screw s, float until)
        {
            var pts = new List<PathPoint>();
            s.Fill(pts, SwimPath.Spacing, SwimPath.Spacing, until);
            return pts;
        }

        static float FrameError(Quaternion a, Quaternion b) =>
            Mathf.Max((a * Vector3.forward - b * Vector3.forward).magnitude, (a * Vector3.down - b * Vector3.down).magnitude);

        static float MinY(List<PathPoint> pts)
        {
            float y = 0f;
            foreach (var p in pts) y = Mathf.Min(y, p.position.y);
            return y;
        }

        static float MaxCurvature(List<PathPoint> pts)
        {
            float c = 0f;
            foreach (var p in pts) c = Mathf.Max(c, p.Curvature);
            return c;
        }

        // the screw's turn against the rate its frames turn at, from either side of a point
        static float TurnSlopeError(Screw s, float at)
        {
            const float h = 1e-3f;
            Quaternion d = s.FrameAt(at + h) * Quaternion.Inverse(s.FrameAt(at - h));
            if (d.w < 0f) d = new Quaternion(-d.x, -d.y, -d.z, -d.w);
            var v = new Vector3(d.x, d.y, d.z);
            float sin = v.magnitude;
            Vector3 rate = sin > 1e-9f ? v / sin * (2f * Mathf.Atan2(sin, d.w) / (2f * h)) : Vector3.zero;
            return (rate - s.TurnAt(at)).magnitude / Mathf.Max(1f, rate.magnitude);
        }

        static Vector3 Reference(Screw s, float until, float step)
        {
            double x = 0, y = 0, z = 0;
            int n = Mathf.CeilToInt(until / step);
            double h = until / (double)n;
            for (int k = 0; k < n; k++)
            {
                Vector3 a = s.FrameAt((float)(k * h)) * Vector3.forward, m = s.FrameAt((float)((k + 0.5) * h)) * Vector3.forward, b = s.FrameAt((float)((k + 1) * h)) * Vector3.forward;
                x += h / 6 * (a.x + 4.0 * m.x + b.x);
                y += h / 6 * (a.y + 4.0 * m.y + b.y);
                z += h / 6 * (a.z + 4.0 * m.z + b.z);
            }
            return new Vector3((float)x, (float)y, (float)z);
        }

        static string V(Vector3 v) => $"({v.x:F3}, {v.y:F3}, {v.z:F3})";
    }
}
