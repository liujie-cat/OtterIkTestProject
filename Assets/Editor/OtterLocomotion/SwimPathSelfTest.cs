using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    /// <summary>
    /// Checks the swim path's geometry without playing: screws end exactly on their target frame, no longer turning,
    /// with the axis wherever the two frames put it; they bend smoothly out of the turn they come in with and no
    /// tighter than asked; they pick their side as the rules say and hold it; a roll's coil swings round the way and
    /// back onto it, the same way planned afresh partway round; and re-planning keeps the path smooth at the present
    /// and never moves the past. Writes Logs/SwimPath_SelfTest.txt.
    /// </summary>
    static class SwimPathSelfTest
    {
        const float Length = 0.5f, Entry = 0.09f;

        [MenuItem("Tools/Otter Locomotion/Self-Test Swim Path")]
        public static void Run()
        {
            var lines = new List<string>();
            int failed = 0;
            void Check(string name, bool ok, string detail)
            {
                lines.Add($"{(ok ? "PASS" : "FAIL")}  {name}: {detail}");
                if (!ok)
                {
                    failed++;
                    Debug.LogError($"[SwimPathSelfTest] {lines[lines.Count - 1]}");
                }
            }

            CheckRigCurvature(Check);
            CheckTransitionCurvature(Check);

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

            // rolling over going straight round a coil 0.2 m wide over a metre, the way under it straight on: off the
            // way out to the right first, round under it as deep as it is wide halfway, up on the left and back on the
            // way by its end rolled onto the belly; each point going the way it faces, its turn the frames' either side
            {
                const float length = 1f, radius = 0.1f;
                PathPoint from = At(Vector3.zero, Frame(0f, 0f, true));
                Quaternion to = Frame(0f, 0f, false);
                Screw s = Screw.Solve(from, from.frame, length, Entry, Vector3.zero, 1);
                Coil coil = Coil.Lap(radius, 1f, length, Mathf.PI);
                var way = Fill(s, length + 0.1f);
                var swung = new List<PathPoint>();
                var along = new List<float>();
                coil.Fill(s, swung, along, SwimPath.Spacing, SwimPath.Spacing, length + 0.1f);
                int mid = Mathf.RoundToInt(0.5f * length / SwimPath.Spacing) - 1, end = Mathf.RoundToInt(length / SwimPath.Spacing) - 1;
                Vector3 deepest = swung[mid].position - way[mid].position;
                float right = 0f, left = 0f;
                for (int k = 0; k < swung.Count; k++)
                {
                    float x = swung[k].position.x - way[k].position.x;
                    if (k <= mid) right = Mathf.Max(right, x);
                    else left = Mathf.Min(left, x);
                }
                float back = (swung[end].position - way[end].position).magnitude, faces = FrameError(swung[end].frame, to);
                float chord = 0f, bend = 0f, longest = 0f, turnError = 0f;
                var exact = new Vector3[swung.Count];
                for (int k = 0; k < swung.Count; k++) coil.Way(s, along[k], out _, out exact[k], out _);
                for (int k = 0; k + 1 < swung.Count; k++)
                {
                    Vector3 step = swung[k + 1].position - swung[k].position;
                    chord = Mathf.Max(chord, Vector3.Angle(swung[k].Ahead, step));
                    bend = Mathf.Max(bend, Vector3.Angle(swung[k].Ahead, swung[k + 1].Ahead) * Mathf.Deg2Rad / step.magnitude);
                    longest = Mathf.Max(longest, step.magnitude);
                    // each point's turn is its frames' over the steps either side of it: off the turn at the point by
                    // no more than half what the turn changes over them
                    float leeway = 0.5f * (exact[k + 1] - exact[Mathf.Max(0, k - 1)]).magnitude + 0.01f * Mathf.Max(1f, exact[k].magnitude);
                    turnError = Mathf.Max(turnError, (exact[k] - swung[k].turn).magnitude / leeway);
                }
                // each point's way ahead halfway into the turn to the next
                float half = 0.5f * bend * longest * Mathf.Rad2Deg;
                Check("弹簧圈翻身：先向右外摆、绕到下方半程最深、从左边回来、终点回到原路", (deepest - Vector3.down * (2f * radius)).magnitude < 1e-4f
                    && Mathf.Abs(right - radius) < 1e-3f && Mathf.Abs(left + radius) < 1e-3f && swung[3].position.x > 0f && swung[3].position.y < 0f
                    && back < 1e-4f && faces < 1e-4f && Mathf.Abs(along[end] - length) < 1e-5f && chord < 1.1f * half && turnError < 1f,
                    $"halfway off the way {V(deepest)}, out right {right:F4} m then left {left:F4} m, end off the way {back:E1} m, frame error {faces:E1}, ahead against the chord at most {chord:F2}° (half the turn over the longest step {half:F2}°), sharpest bend {bend:F2}/m, turns off the coil's own by at most {turnError:F2} of the leeway");
            }

            // rolled over onto the back along a plan round a coil: each point's roll goes on without a jump from the
            // present's to a half turn over the side asked, and taking it out leaves the frame lying on its belly
            {
                const float length = 0.8f;
                var path = new SwimPath(0.9f);
                path.Reset(Vector3.zero, Frame(0f, 0f, false));
                path.Plan(Screw.Solve(path.Present, Frame(0f, 0f, true), length, Entry, Vector3.zero, -1), length, Coil.Lap(0.05f, -1f, length));
                var future = path.Future;
                float leap = 0f, unlevel = 0f;
                PathPoint before = path.Present;
                for (int i = 0; i < future.Count; i++)
                {
                    PathPoint p = future[i];
                    // the roll can change no more than the frame and the frame lying level turn between them
                    float step = Mathf.Abs(p.roll - before.roll), turned = Turned(before.frame, p.frame) + Turned(before.Level, p.Level);
                    leap = Mathf.Max(leap, step - turned);
                    unlevel = Mathf.Max(unlevel, Between(p.Level * Vector3.up, Vector3.ProjectOnPlane(Vector3.up, p.Ahead)));
                    before = p;
                }
                float end = future[future.Count - 1].roll;
                Check("翻身计划：横滚逐点连续、去掉横滚即趴着", Mathf.Abs(end + 180f) < 0.01f && leap < 1e-2f && unlevel < 0.01f,
                    $"roll 0 -> {end:F2}°, beyond the frames' own turn by at most {leap:E1}°, lying level off by at most {unlevel:F4}°");
            }

            // rolling over through the planner swimming straight on: round a coil as deep as it is wide, going on all
            // the way, back on the way past it; planned afresh partway round toward the same target, the same way
            {
                const float bodyLength = 0.438f;
                var path = new SwimPath(0.9f);
                path.Reset(Vector3.zero, Frame(0f, 0f, true), 0f, 180f);
                var planner = new ManeuverPlanner(3);
                Vector3 aim = Vector3.forward * 3f;
                planner.Plan(path, Frame(0f, 0f, true), aim, bodyLength, bodyLength);
                path.Advance(0.05f);
                planner.Plan(path, Frame(0f, 0f, false), aim, bodyLength, bodyLength);
                Coil coil = planner.Coil;
                var before = new List<PathPoint>(path.Future);
                const float step = 0.137f;
                path.Advance(step);
                planner.Plan(path, Frame(0f, 0f, false), aim, bodyLength, bodyLength);
                float apart = 0f, lowest = 0f, onward = 1f;
                foreach (PathPoint p in before)
                {
                    lowest = Mathf.Min(lowest, p.position.y);
                    onward = Mathf.Min(onward, p.Ahead.z);
                    if (p.s > step + 0.02f) apart = Mathf.Max(apart, (path.Sample(p.s - step).position - p.position).magnitude);
                }
                PathPoint last = before[before.Count - 1];
                Check("弹簧圈：规划器翻身、一路向前、途中重算路线不变", coil.On && Mathf.Abs(lowest + 2f * coil.radius) < 2e-3f && onward > 0.1f
                    && Mathf.Abs(last.position.x) < 1e-3f && Mathf.Abs(last.position.y) < 1e-3f && last.BellyUp < -0.999f && apart < 5e-4f,
                    $"coil {2f * coil.radius:F3} m wide over {coil.end:F2} m, lowest {lowest:F3} m, facing on by at least {onward:F2}, ends at {V(last.position)} belly up {last.BellyUp:F3}, planned afresh {step} m on it is off the way before by at most {apart:E1} m");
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

            // a boundary knot can be a few micrometres beyond both the grid sample and this step's end
            {
                var path = new SwimPath(2f);
                path.Reset(Vector3.zero, Quaternion.identity);
                const float Knot = 1.120005f, FirstAdvance = 1.120001f;
                var point = At(Vector3.forward * Knot, Quaternion.identity);
                point.s = Knot;
                var further = At(Vector3.forward * (Knot + 0.01f), Quaternion.identity);
                further.s = Knot + 0.01f;
                typeof(SwimPath).GetMethod("ReplaceFuture", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(path, new object[] { new[] { point, further } });

                path.Advance(FirstAdvance);
                float lastBeforeKnot = path.Past[path.Past.Count - 1].s;
                bool strictlyBehind = lastBeforeKnot < 0f && path.Future[0].s == Knot - FirstAdvance;
                path.Advance(path.Future[0].s);
                path.Advance(0.021f);
                bool ordered = true;
                int copies = 0;
                for (int i = 0; i < path.Past.Count; i++)
                {
                    ordered &= path.Past[i].s < 0f && (i == 0 || path.Past[i - 1].s < path.Past[i].s);
                    if (path.Past[i].position.z == Knot) copies++;
                }
                Check("Advance never appends an untravelled near-grid knot or a duplicate", strictlyBehind && ordered && copies <= 1,
                    $"last Past at {FirstAdvance:F6} m was {lastBeforeKnot * 1e6:F2} µm from Present; ordered {ordered}, exact {Knot:F6} m knot copies {copies}");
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

            // A chest can be pushed backwards while its display frame continues facing forward.
            {
                var path = new SwimPath(0.5f);
                path.Reset(Vector3.zero, Quaternion.identity);
                path.Plan(Screw.Solve(path.Present, Quaternion.identity, Length, Entry, Vector3.zero, 1), Length);
                const float Distance = 0.1f;
                PathPoint measured = At(Vector3.back * Distance, Quaternion.identity);
                path.RecordContactMotion(new[] { measured });

                float forward = 0f, overshoot = 0f, reversal = 0f, previous = 0f;
                bool carried = true;
                for (int i = 0; i <= 200; i++)
                {
                    PathPoint p = path.Sample(-Distance + Distance * i / 200f);
                    forward = Mathf.Max(forward, p.position.z);
                    overshoot = Mathf.Max(overshoot, measured.position.z - p.position.z);
                    reversal = Mathf.Max(reversal, p.position.z - previous);
                    previous = p.position.z;
                    carried &= FrameError(p.frame, Quaternion.identity) < 1e-6f;
                }
                Check("backward contact does not invent forward motion or overshoot",
                    forward < 1e-6f && overshoot < 1e-6f && reversal < 1e-6f && carried
                    && path.Present.position.Equals(measured.position) && path.Travelled == Distance && path.Future.Count == 0,
                    $"forward excursion {forward * 1000f:F3} mm, overshoot {overshoot * 1000f:F3} mm, frame unchanged {carried}");
            }

            // A sharp series of measured moves must retain even off-grid vertices and the whole prior history.
            {
                var path = new SwimPath(0.5f);
                path.Reset(Vector3.zero, Quaternion.identity);
                path.Plan(Screw.Solve(path.Present, Quaternion.identity, Length, Entry, Vector3.zero, 1), Length);
                path.Advance(0.037f);
                PathPoint start = path.Present;
                var prior = new List<PathPoint>(path.Past);
                float travelled = path.Travelled;
                PathPoint side = At(start.position + Vector3.right * 0.033f, Quaternion.Euler(0f, 0.5f, 0f));
                PathPoint back = At(side.position + Vector3.back * 0.027f, Quaternion.Euler(0f, 1f, 0f));
                PathPoint end = At(back.position + Vector3.right * 0.019f, Quaternion.Euler(0f, 1.3f, 0f));
                float total = Vector3.Distance(start.position, side.position) + Vector3.Distance(side.position, back.position)
                    + Vector3.Distance(back.position, end.position);
                path.RecordContactMotion(new[] { side, back, end });

                bool priorUnchanged = path.Past.Count > prior.Count;
                for (int i = 0; priorUnchanged && i < prior.Count; i++)
                {
                    PathPoint old = prior[i], rebased = path.Past[i];
                    priorUnchanged = old.position.Equals(rebased.position) && old.frame.Equals(rebased.frame)
                        && old.turn.Equals(rebased.turn) && old.turnChange.Equals(rebased.turnChange)
                        && old.weight == rebased.weight && old.roll == rebased.roll
                        && Mathf.Abs(rebased.s - (old.s - total)) < 1e-6f;
                }
                bool ordered = path.Past.Count > prior.Count + 3;
                for (int i = 0; i < path.Past.Count; i++)
                    ordered &= path.Past[i].s < 0f && (i == 0 || path.Past[i - 1].s < path.Past[i].s);
                bool Has(PathPoint measured)
                {
                    foreach (PathPoint p in path.Past)
                        if (p.position.Equals(measured.position) && p.frame.Equals(measured.frame)) return true;
                    return false;
                }
                bool vertices = Has(start) && Has(side) && Has(back) && path.Present.position.Equals(end.position)
                    && path.Present.frame.Equals(end.frame);
                float middle = -Vector3.Distance(back.position, end.position) - 0.5f * Vector3.Distance(side.position, back.position);
                PathPoint interpolated = path.Sample(middle);
                float deviation = Vector3.Distance(interpolated.position, 0.5f * (side.position + back.position));
                bool display = FrameError(interpolated.frame, Quaternion.Slerp(side.frame, back.frame, 0.5f)) < 1e-6f;
                bool travelledExactly = Mathf.Abs(path.Travelled - travelled - total) < 1e-6f && path.Future.Count == 0;
                float actual = path.Travelled - travelled;
                path.Plan(Screw.Solve(path.Present, end.frame, Length, Entry, Vector3.zero, 1), Length);
                const float AfterContact = 0.003f;
                path.Advance(AfterContact);
                PathPoint savedEnd = path.Sample(-AfterContact);
                bool keptEnd = savedEnd.position.Equals(end.position) && savedEnd.frame.Equals(end.frame);
                Check("sharp contact retains all measured vertices and the earlier Past",
                    priorUnchanged && ordered && vertices && display && deviation < 1e-6f && travelledExactly && keptEnd,
                    $"earlier history unchanged {priorUnchanged}, all measured vertices {vertices}, ordered {ordered}, "
                    + $"between-point deviation {deviation * 1000f:F3} mm, travelled {actual:F3} m (expected {total:F3}), "
                    + $"last measurement survived normal advance {keptEnd}");
            }

            // Contact with no displacement cancels stale motion but cannot spend a frame correction in zero metres.
            {
                var path = new SwimPath(0.5f);
                path.Reset(Vector3.zero, Quaternion.identity);
                path.Plan(Screw.Solve(path.Present, Quaternion.identity, Length, Entry, Vector3.zero, 1), Length);
                int count = path.Past.Count;
                path.RecordContactMotion(new[] { At(Vector3.zero, Quaternion.Euler(0f, 5f, 0f)) });
                Check("stationary contact invalidates Future without changing Present or Travelled",
                    path.Travelled == 0f && path.Past.Count == count && path.Future.Count == 0
                    && path.Present.frame.Equals(Quaternion.identity), $"travelled {path.Travelled:F3} m, frame {Turned(path.Present.frame, Quaternion.identity):F3}°");
            }

            // A roll can finish after the otter has come to a complete stop.
            {
                var path = new SwimPath(0.5f);
                path.Reset(Vector3.zero, Quaternion.identity, 0.8f);
                path.MoveTo(new PathPoint { position = Vector3.forward * 0.06f, frame = Quaternion.identity, weight = 0.8f });
                float travelled = path.Travelled;
                Vector3 at = path.Present.position;
                path.Fade(0.2f, 0.25f);
                float first = path.Present.weight;
                path.Fade(0.2f, 0.5f);
                Check("原地翻身结束：当前点和历史点都能淡出，不需要继续前移",
                    Mathf.Approximately(first, 0.55f) && Mathf.Approximately(path.Present.weight, 0.2f)
                    && Mathf.Approximately(path.Sample(-0.03f).weight, 0.2f) && path.Travelled == travelled && path.Present.position == at,
                    $"present {first:F2} → {path.Present.weight:F2}, past {path.Sample(-0.03f).weight:F2}");
            }

            // The ordinary posed tip and the physical launch can differ at the same station.
            foreach (bool contactFirst in new[] { false, true })
            {
                var path = new SwimPath(0.5f);
                path.Reset(Vector3.zero, Quaternion.identity, 0.25f);
                path.MoveTo(new PathPoint { position = 0.007f * Vector3.forward, frame = Frame(9f, 5f, false), weight = 0.8f });
                const float Behind = -0.0002f;
                PathPoint before = path.Sample(Behind), anchor = path.Present;
                float travelled = path.Travelled;
                anchor.position += new Vector3(0.05f, -0.035f, 0.015f);
                anchor.frame = Frame(-20f, -12f, false);
                typeof(SwimPath).GetMethod("AnchorPresent", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(path, new object[] { anchor });
                bool same = before.Equals(path.Sample(Behind)) && path.Travelled == travelled;
                bool startsHere = path.Sample(0f).position.Equals(anchor.position)
                    && path.Sample(0.005f).position.Equals(anchor.Straight(0.005f).position);
                const float Step = 0.019f;
                if (contactFirst) path.RecordContactMotion(new[] { anchor.Straight(Step) });
                else path.Advance(Step);
                float from = travelled - path.Travelled;
                PathPoint oldBranch = path.Sample(from + Behind), newBranch = path.Sample(from + 0.0002f);
                float change = Vector3.Distance(before.position, oldBranch.position);
                Check($"launch anchor preserves the off-grid history tip through {(contactFirst ? "contact" : "advance")}",
                    same && startsHere && change < 1e-6f && Vector3.Distance(newBranch.position, anchor.position) < 0.0003f,
                    $"immediate history bit-stable={same}, rebased history error={change:E2} m, new route starts on actual chest={startsHere}");
            }

            // a rigid body's heading can turn much faster than its spine can bend when it is moving slowly. The way
            // recorded for the spine bends no faster than the distance travelled permits, while the rest of the turn
            // carries the whole path rigidly so the body still reaches the heading.
            {
                const float radius = 0.3f, step = 0.01f;
                Quaternion carried = PathRider.CarryHeadingTurn(Vector3.forward, Vector3.right, step, radius);
                Vector3 entering = carried * Vector3.forward;
                float bent = Vector3.Angle(entering, Vector3.right);
                float limit = step / radius * Mathf.Rad2Deg;
                Check("水下低速转向：脊柱路径曲率受身体转弯半径限制",
                    Vector3.Angle(entering, Vector3.forward) > 0f && bent <= limit + 1e-3f,
                    $"whole path carried {Vector3.Angle(Vector3.forward, entering):F3}°, then bends {bent:F3}° over {step:F3} m (limit {limit:F3}°, radius {radius:F2} m)");

                carried = PathRider.CarryHeadingTurn(Vector3.forward, Vector3.right, 0f, radius);
                Check("水下原地转向：整条身体路径随朝向旋转，不会锁住",
                    Vector3.Angle(carried * Vector3.forward, Vector3.right) < 1e-3f,
                    $"carried heading ends {Vector3.Angle(carried * Vector3.forward, Vector3.right):F4}° from the target");

                var path = new SwimPath(0.5f);
                path.Reset(Vector3.zero, PathPoint.Facing(Vector3.forward, false, Quaternion.identity));
                Vector3 behind = path.Sample(-0.2f).position;
                path.RotateAround(path.Present.position, carried);
                Check("水下原地转向：过去的路径整体刚性旋转，形状和长度不变",
                    Vector3.Angle(path.Present.Ahead, Vector3.right) < 1e-3f
                    && (path.Sample(-0.2f).position - carried * behind).magnitude < 1e-5f,
                    $"present ends {Vector3.Angle(path.Present.Ahead, Vector3.right):F4}° from target, past point off rigid turn by {(path.Sample(-0.2f).position - carried * behind).magnitude:E1} m");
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
            if (Application.isBatchMode) EditorApplication.Exit(failed == 0 ? 0 : 1);
        }

        static void CheckTransitionCurvature(System.Action<string, bool, string> check)
        {
            var settings = new RigTurnSettings();
            float[] spans = { 0.041f, 0.080f, 0.079f };
            var rig = RigCurvature.Solve(settings, spans, null, Vector2.one, 1.45f, 0f);
            var loose = RigCurvature.Solve(settings, spans, null, Vector2.zero, 0.6f, 0f);
            check("extension reserves space for dives and rolls", rig.diveLimit > 0f && rig.diveLimit < loose.diveLimit
                && rig.rollLimit > 0f && rig.rollLimit < loose.rollLimit, $"{rig.diveLimit:F2}, {rig.rollLimit:F2}/m");
            var dive = new DivePath();
            var d = new DiveSettings();
            dive.Step(d, true, false, 0f, 0f, 1.5f, 0.02f, rig: rig);
            float radius = dive.BendRadius;
            float preview = dive.Height(0.6f);
            for (int i = 0; i < 60; i++) dive.Step(d, true, false, 0.01f, 0f, 1.5f, 0.02f, rig: loose);
            check("pitch radius held through the crest and plunge", Mathf.Abs(radius * rig.diveLimit - 1f) < 1e-4f
                && dive.BendRadius == radius && Mathf.Abs(dive.Height(0f) - preview) < 0.001f, $"radius={radius:F3} m");
            dive.Step(d, false, false, 0.01f, 0f, 1.5f, 0.02f, minBend: 0.8f, rig: loose);
            check("heave authority still wins", Mathf.Abs(dive.BendRadius - 0.8f) < 1e-4f, $"radius={dive.BendRadius:F3} m");
            foreach (bool back in new[] { false, true })
            {
                var path = new SwimPath(1f);
                path.Reset(Vector3.zero, Frame(0f, 0f, back), 0f, back ? 180f : 0f);
                var planner = new ManeuverPlanner(1);
                planner.Release(back);
                planner.Plan(path, Frame(0f, 0f, !back), Vector3.forward, Length, 0.2f, cruiseFlip: true, rig: rig);
                float peak = 0f;
                foreach (var point in path.Future) peak = Mathf.Max(peak, point.Curvature);
                var loop = planner.Coil;
                check($"roll from supine={back} fits without reducing twist", peak <= 1.02f * rig.rollLimit
                    && loop.end > 2.8f * Length && Mathf.Abs(Mathf.Abs(loop.roll.total) - Mathf.PI) < 1e-4f,
                    $"length={loop.end:F3} m, peak={peak:F2} / {rig.rollLimit:F2}");
            }
        }

        static void CheckRigCurvature(System.Action<string, bool, string> check)
        {
            const float angle = 20f * Mathf.Deg2Rad;
            float equal = RigCurvature.ChordLimit(0.1f, 0.1f, 20f);
            float k = RigCurvature.ChordLimit(0.04f, 0.08f, 20f);
            float angleBack = Mathf.Asin(0.02f * k) + Mathf.Asin(0.04f * k);
            check("chord inversion and scaling", Mathf.Abs(equal - 20f * Mathf.Sin(angle * 0.5f)) < 1e-5f
                && Mathf.Abs(angleBack - angle) < 1e-5f
                && Mathf.Abs(2f * RigCurvature.ChordLimit(0.08f, 0.16f, 20f) - k) < 1e-5f, $"k={k}");

            var settings = new RigTurnSettings { bendDegrees = new[] { new Vector2(8, 25), new Vector2(25, 12) } };
            float[] lengths = { 0.06f, 0.08f, 0.08f };
            RigCurvature Solve(float speed, float reach, float up = 0f) =>
                RigCurvature.Solve(settings, lengths, null, Vector2.one * reach, speed, up);
            var folded = Solve(0.6f, 0f);
            var extended = Solve(0.6f, 1f);
            var fast = Solve(2f, 1f);
            var back = Solve(0.6f, 0f, 1f);
            check("directional joints and supine reversal", folded.leftJoint == 1 && folded.rightJoint == 2
                && back.rightJoint == 1 && back.leftJoint == 2, $"{folded.limit} / {back.limit}");
            check("reach and speed widen the arc independently", folded.limit.x > extended.limit.x
                && extended.limit.x > fast.limit.x, $"{folded.limit} / {extended.limit} / {fast.limit}");
            check("missing profile falls back", !RigCurvature.Solve(settings, new float[3], null, default, 0f, 0f).Valid
                && !RigCurvature.Solve(settings, new float[2], null, default, 0f, 0f).Valid
                && float.IsPositiveInfinity(default(RigCurvature).ForTurn(1f)), "invalid spans");
            var blocked = RigCurvature.Solve(settings, lengths, new[] { 9f, 0f }, default, 0f, 0f);
            check("pitch can exhaust one side only", blocked.Valid && blocked.limit.x == 0f && blocked.limit.y > 0f, $"{blocked.limit}");

            var steering = new ForepawTurn(1f, 1f, 0f, 1f, fast, 0.66f);
            var curve = new DolphinSwimCurve();
            curve.Seed(Vector3.forward, 0f, 0f);
            for (int i = 0; i < 50; i++) curve.Step(Vector3.left, 0.02f, 0f, steering);
            check("ribbon converts rad/m to rad/ribbon length", Mathf.Abs(steering.Limit(-1f) - fast.limit.x * 0.66f) < 1e-5f
                && curve.CurvatureBL >= -steering.Limit(-1f) && curve.CurvatureBL < 0f, $"{curve.CurvatureBL}");
            curve.Seed(Vector3.forward, 0f, 0f);
            curve.Step(Vector3.left, 0.2f, 0f, new ForepawTurn(1f, 1f, 0f, 1f, blocked));
            check("zero bend keeps finite straight ribbon", curve.Heading == Vector3.forward && curve.BankDeg == 0f, $"{curve.Heading}");

            foreach (float yaw in new[] { -145f, 90f, 145f })
            {
                var path = new SwimPath(1f);
                path.Reset(Vector3.zero, Quaternion.identity);
                Quaternion target = Frame(yaw, 0f, false);
                var planner = new ManeuverPlanner(1);
                planner.Plan(path, target, target * Vector3.forward, Length, 0.2f, rig: folded);
                var s = planner.Screw;
                float peak = Mathf.Abs(s.TurnAt(0.5f * s.Length).y);
                check($"bounded turn {yaw} degrees hits aim", peak <= folded.ForTurn(yaw) + 1e-4f
                    && Turned(target, s.FrameAt(s.Length)) < 0.01f, $"peak={peak} / {folded.ForTurn(yaw)}");
            }
            var straight = new SwimPath(1f);
            straight.Reset(Vector3.zero, Quaternion.identity);
            var stop = new ManeuverPlanner(1);
            stop.Plan(straight, Frame(-90f, 0f, false), Vector3.left, Length, 0.2f, rig: blocked);
            check("blocked steering has finite planning horizon", stop.Screw.Length <= 12f * Length
                && Mathf.Abs(stop.Screw.Angle) < 1e-4f, $"length={stop.Screw.Length}");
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

        // the angle between two directions (deg), as fine near nothing as anywhere
        static float Between(Vector3 a, Vector3 b) => Mathf.Atan2(Vector3.Cross(a, b).magnitude, Vector3.Dot(a, b)) * Mathf.Rad2Deg;

        // the angle between two frames (deg), not rounded to nothing below a tenth of a degree as Quaternion.Angle is
        static float Turned(Quaternion a, Quaternion b)
        {
            Quaternion q = Quaternion.Inverse(a) * b;
            return 2f * Mathf.Atan2(new Vector3(q.x, q.y, q.z).magnitude, Mathf.Abs(q.w)) * Mathf.Rad2Deg;
        }
    }
}
