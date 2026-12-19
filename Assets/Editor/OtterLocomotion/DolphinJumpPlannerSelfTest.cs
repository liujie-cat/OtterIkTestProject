using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    /// <summary>
    /// Executable contract for the pure dolphin-jump planner. Writes Logs/DolphinJumpPlanner_SelfTest.txt.
    ///
    /// Stage distances are metres from Begin; the ordinary track uses cumulative SwimPath metres.
    /// Route previews are read-only and commit replaces only Future; the caller records factual contact beforehand.
    /// </summary>
    static class DolphinJumpPlannerSelfTest
    {
        const float BodyLength = 0.8f;
        const float FixedDeltaTime = 0.1f;
        const string LogPath = "Logs/DolphinJumpPlanner_SelfTest.txt";

        sealed class Api
        {
            readonly Dictionary<object, float> levelTrackReach = new Dictionary<object, float>();

            public object NewSettings() => new DolphinJumpSettings();
            public object NewPlanner(object settings, float bodyLength = BodyLength, float phase = 0.37f)
            {
                var tuning = (DolphinJumpSettings)settings;
                var planner = new DolphinJumpPlanner(tuning, bodyLength, phase);
                levelTrackReach.Add(planner, Mathf.Max(2.5f, 4f * tuning.minRadiusBL) * bodyLength);
                return planner;
            }

            public bool Begin(object planner, SwimPath path)
            {
                float surface = path.Present.position.y;
                float distance = levelTrackReach[planner];
                return Begin(planner, path, surface, (s, heading, origin) =>
                {
                    Vector3 point = origin + distance * heading;
                    point.y = surface;
                    return new PathPoint { position = point, frame = Quaternion.LookRotation(heading, Vector3.up), weight = 1f };
                });
            }
            public bool Begin(object planner, SwimPath path, PathPoint recoveryTarget)
            {
                Vector3 origin = path.Present.position, basis = Horizontal(path.Present.Ahead);
                return Begin(planner, path, origin.y, (s, heading, deep) =>
                {
                    Quaternion rotation = Quaternion.AngleAxis(Vector3.SignedAngle(basis, heading, Vector3.up), Vector3.up);
                    PathPoint rotated = recoveryTarget;
                    rotated.position = origin + rotation * (recoveryTarget.position - origin);
                    rotated.frame = rotation * recoveryTarget.frame;
                    rotated.turn = rotation * recoveryTarget.turn;
                    return rotated;
                });
            }
            public bool Begin(object planner, SwimPath path, float surfaceY, Func<float, Vector3, Vector3, PathPoint> track) =>
                BeginFixture((DolphinJumpPlanner)planner, path, surfaceY, track);
            public void Steer(object planner, SwimPath path, Vector3 heading, float dt) => TrySteer(planner, path, heading, dt);
            public bool TrySteer(object planner, SwimPath path, Vector3 heading, float dt)
            {
                var jump = (DolphinJumpPlanner)planner;
                return jump.TryCreateSteerCandidate(path, heading, dt, out var candidate)
                    && jump.TryCommitCandidate(path, candidate);
            }
            public float ClampAdvance(object planner, SwimPath path, float requested) =>
                ((DolphinJumpPlanner)planner).ClampAdvance(path, requested);
            public float[] SplitAdvance(object planner, SwimPath path, float budget) =>
                ((DolphinJumpPlanner)planner).SplitAdvance(path, budget);
            public bool TryShorten(object planner, SwimPath path, PathPoint safeEntry)
            {
                var jump = (DolphinJumpPlanner)planner;
                return jump.TryCreateSafeEntryCandidate(path, safeEntry, 0f, default, out var candidate)
                    && jump.TryCommitCandidate(path, candidate);
            }
            public string Stage(object planner, float travelled) => ((DolphinJumpPlanner)planner).StageAt(travelled).ToString();
            public float Float(object planner, string name) => (float)typeof(DolphinJumpPlanner).GetProperty(name).GetValue(planner);
            public bool Bool(object planner, string name) => (bool)typeof(DolphinJumpPlanner).GetProperty(name).GetValue(planner);
            public Vector3 Vector(object planner, string name) => (Vector3)typeof(DolphinJumpPlanner)
                .GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(planner);
            public PathPoint Point(object planner, string name) => (PathPoint)typeof(DolphinJumpPlanner).GetProperty(name).GetValue(planner);
            public void SetFloat(object target, string name, float value) => typeof(DolphinJumpSettings).GetField(name).SetValue(target, value);
        }

        [MenuItem("Tools/Otter Locomotion/Self-Test Dolphin Jump Planner")]
        public static void Run()
        {
            var lines = new List<string>();
            int passed = 0, failed = 0;

            void Check(string name, Func<string> test)
            {
                try
                {
                    string detail = test();
                    passed++;
                    lines.Add($"PASS  {name}: {detail}");
                    if (Application.isBatchMode) Debug.Log($"[DolphinJumpPlannerSelfTest] {lines[lines.Count - 1]}");
                }
                catch (Exception e)
                {
                    failed++;
                    lines.Add($"FAIL  {name}: {e.GetType().Name}: {e.Message}");
                    Debug.LogError($"[DolphinJumpPlannerSelfTest] {lines[lines.Count - 1]}");
                }
            }

            var api = new Api();
            Check("trajectory bridge preserves boundary state and supports interruption", TrajectoryBridgeBoundaries);
            Check("ribbon water entry and wet retarget inherit the actual frame rate", RibbonEntryBridge);
            Check("exact apex and normalized geometry scale in body lengths", () => ExactApex(api));
            Check("low, default and high apex adjust span without changing apex or entry angle", () => HeightRange(api));
            Check("one apex and strict stage order", () => ApexAndStages(api));
            Check("stage endpoints and tangents are continuous", () => Continuity(api));
            Check("recovery returns to the supplied level-track fixture", () => RecoveryEndpoint(api));
            Check("advance clamps to exact geometric knots", () => AdvanceClamp(api));
            Check("advance budget preserves remainder across exact knots", () => AdvanceBudget(api));
            Check("realistic dolphin-wave seam begins continuously", () => DolphinWaveStart(api));
            Check("unavoidable incoming rise cannot miss the declared apex", () => UnavoidableApexRise(api));
            Check("phase recovery target is stored and reached exactly", () => RecoveryTarget(api));
            Check("maximum steering reevaluates the supplied track frame", () => SteeredRecoveryTarget(api));
            Check("one-degree reentry reaches recovery without endpoint snap", () => ShallowReentry(api));
            Check("one-degree reentry traverses the configured depth", () => ReentryDepth(api));
            Check("raw heading beyond the flight cone continues underwater", () => UnrestrictedPostEntryHeading(api));
            Check("reentry reversal refits the untravelled plunge and moves its lowest point", () => ReentryReversalStability(api));
            Check("underwater turn honors plunge depth and banks from signed curvature", () => PlungeAndRecoveryRoll(api));
            Check("sub-degree recovery input noise keeps a finite handoff", () => RecoveryHorizonConverges(api));
            Check("large Recovery refits stay inside one fixed-step CPU budget", () => RecoveryRefitBudget(api));
            Check("rejected Recovery refits stay inside one fixed-step CPU budget", () => RejectedRecoveryRefitBudget(api));
            Check("near-180 recovery retarget holds one deterministic geometric side", () => NearHalfTurnDeterminism(api));
            Check("steering clamps and preserves travelled samples", () => Steering(api));
            Check("active steering reversal carries current turn", () => SteeringReversal(api));
            Check("carried yaw remains inside the steering envelope", () => SteeringEnvelope(api));
            Check("late recovery steering extends only the untravelled continuation", () => InfeasibleSteering(api));
            Check("combined pitch and yaw obey geometric curvature cap", () => CombinedCurvature(api));
            Check("unchanged steering leaves Future untouched", () => UnchangedSteering(api));
            Check("launch is sweepable before it replaces the ordinary path", LaunchPreview);
            Check("base and pace-stretched launch previews are independent", LaunchReachOptions);
            Check("blocked and stale steering retain the last clear route", () => SteeringPreview(api));
            Check("same inputs produce identical samples", () => Determinism(api));
            Check("collision entry connects from actual chest with bounded curvature", () => CollisionRejoin(api));
            Check("collision recovery carries the entry turn", () => CollisionEntryTurn(api));
            Check("infeasible collision connector reports failure unchanged", () => InfeasibleCollision(api));
            Check("collision route cannot rewind or lose its approved connector", () => CollisionRouteOwnership(api));
            Check("replanning preserves crossed stage answers", () => HistoricalStages(api));
            Check("repeated reroutes preserve history and apex abandonment", () => RepeatedReroutes(api));
            Check("unsafe future shortens to a safe entry", () => ShortenedEntry(api));
            Check("near-boundary samples are uniquely spaced", () => BoundarySamples(api));
            Check("fine path geometry has no interpolation spikes", () => FineGeometry(api));
            Check("sub-epsilon advance lands on the exact apex", () => SubEpsilonApexAdvance(api));
            Check("10.53 degree rise with -0.253/m pitch rate rejects an infeasible 0.08 BL apex", () => FalseApexCounterexample(api));
            Check("steering 0.5 micrometres before the apex keeps the exact knot", () => SteerNearApex(api));
            Check("water crossing and recovery use the ordinary wave's final phase", () => WaterAndPhase(api));
            Check("steering curvature eases into the yaw envelope", () => SmoothYawEnvelope(api));
            Check("collision rejoin can be swept before commit and preserves the original suffix", () => CollisionPreview(api));
            Check("steering a rejoin preserves the approved connector, apex, stages and recovery phase", () => SteeringAfterRejoin(api));
            Check("max and reversed recovery steering leave the flight cone with bounded curvature", RecoverySteeringEnvelope);
            Check("rejoin can retain the old route across the descending water crossing", () => CrossingRejoin(api));
            Check("a predicted bypass can include a clearance waypoint and expires after Advance", WaypointPreview);
            Check("safe entry candidate ends on the supplied wave and rejects a stale commit", () => SafeEntryPreview(api));
            Check("a contact excursion cannot consume an unvisited apex or water crossing", ContactIsNotProgress);
            Check("dense interpolation agrees with its frame and turn", () => DenseInterpolation(api));
            Check("a rejected recovery replan cannot publish a second apex", RejectedRecoveryReplan);

            lines.Insert(0, $"# dolphin jump planner self-test {DateTime.Now:yyyy-MM-dd HH:mm:ss}: {passed} passed, {failed} failed");
            Directory.CreateDirectory("Logs");
            File.WriteAllLines(LogPath, lines);
            Debug.Log($"[DolphinJumpPlannerSelfTest] {(failed == 0 ? "GREEN" : "RED")} — {passed} passed, {failed} failed, see {LogPath}");
            if (Application.isBatchMode) EditorApplication.Exit(failed == 0 ? 0 : 1);
        }

        static string HeightRange(Api api)
        {
            float defaultFlight = 0f, highFlight = 0f;
            foreach (float height in new[] { 0.45f, 1.25f, 3f })
            {
                var settings = new DolphinJumpSettings { apexHeightBL = height };
                var path = new SwimPath(1.6f);
                path.Reset(Vector3.zero, Quaternion.identity, 1f);
                var jump = (DolphinJumpPlanner)api.NewPlanner(settings);
                Require(api.Begin(jump, path), $"could not plan a {height} BL apex");
                PathPoint apex = path.Sample(jump.ApexS), entry = path.Sample(jump.AirborneEnd);
                Require(Mathf.Abs(apex.position.y - height * BodyLength) < 1e-5f && Mathf.Abs(apex.Ahead.y) < 1e-5f,
                    $"{height} BL apex was lowered or tilted");
                Require(Mathf.Abs(entry.Ahead.y + Mathf.Sin(settings.reentryAngleDeg * Mathf.Deg2Rad)) < 1e-5f,
                    "height adaptation changed the entry angle");
                Require(path.Future.All(p => p.Curvature <= 1.001f / (settings.minRadiusBL * BodyLength)),
                    "height adaptation exceeded curvature");
                if (height == 1.25f) defaultFlight = jump.AirborneEnd;
                if (height == 3f) highFlight = jump.AirborneEnd;
            }
            Require(highFlight > defaultFlight, "higher apex did not extend the path");
            return $"0.45/1.25/3 BL; flight span {defaultFlight:F3} -> {highFlight:F3} m";
        }

        static string ExactApex(Api api)
        {
            float[] bodyLengths = { 0.42f, BodyLength, 1.35f };
            float[] referenceBoundaries = null;
            Vector3[] referencePositions = null;
            Vector3[] referenceTangents = null;
            const int Probes = 24;

            foreach (float bodyLength in bodyLengths)
            {
                Vector3 start = new Vector3(0.25f, -0.4f, -0.3f);
                SwimPath path = NewPath(start);
                object planner = Started(api, path, bodyLength);
                float expected = start.y + 1.25f * bodyLength;
                float declared = api.Float(planner, "ApexHeight");
                float apexS = api.Float(planner, "ApexS");
                PathPoint apex = path.Sample(apexS);
                float highest = start.y;
                foreach (PathPoint point in path.Future) highest = Mathf.Max(highest, point.position.y);

                Require(Mathf.Abs(declared - expected) < 1e-4f, $"{bodyLength:F2} m body declared apex {declared:F6} m, expected {expected:F6} m");
                Require(Mathf.Abs(apex.position.y - expected) < 1e-4f, $"{bodyLength:F2} m body sampled apex {apex.position.y:F6} m, expected {expected:F6} m");
                Require(Mathf.Abs(apex.Ahead.y) < 1e-4f, $"{bodyLength:F2} m body apex tangent y is {apex.Ahead.y:E2}");
                Require(Mathf.Abs(highest - expected) < 1e-4f, $"{bodyLength:F2} m body highest sample {highest:F6} m, expected {expected:F6} m");

                float[] normalizedBoundaries =
                {
                    api.Float(planner, "ApexS") / bodyLength,
                    api.Float(planner, "LaunchEnd") / bodyLength,
                    api.Float(planner, "AirborneEnd") / bodyLength,
                    api.Float(planner, "ReentryEnd") / bodyLength,
                    api.Float(planner, "RecoveryEnd") / bodyLength,
                };
                var normalizedPositions = new Vector3[Probes + 1];
                var tangents = new Vector3[Probes + 1];
                float recoveryBL = normalizedBoundaries[4];
                for (int i = 0; i <= Probes; i++)
                {
                    PathPoint point = path.Sample(recoveryBL * i / Probes * bodyLength);
                    normalizedPositions[i] = (point.position - start) / bodyLength;
                    tangents[i] = point.Ahead;
                }

                if (referenceBoundaries == null)
                {
                    referenceBoundaries = normalizedBoundaries;
                    referencePositions = normalizedPositions;
                    referenceTangents = tangents;
                    continue;
                }

                for (int i = 0; i < referenceBoundaries.Length; i++)
                    Require(Mathf.Abs(normalizedBoundaries[i] - referenceBoundaries[i]) < 1e-4f,
                        $"{bodyLength:F2} m body boundary {i} is {normalizedBoundaries[i]:F6} BL, expected {referenceBoundaries[i]:F6} BL");
                for (int i = 0; i <= Probes; i++)
                {
                    Require(Vector3.Distance(normalizedPositions[i], referencePositions[i]) < 2e-3f,
                        $"{bodyLength:F2} m body normalized position {i} differs by {Vector3.Distance(normalizedPositions[i], referencePositions[i]):E2} BL");
                    Require(Vector3.Angle(tangents[i], referenceTangents[i]) < 0.2f,
                        $"{bodyLength:F2} m body tangent {i} differs by {Vector3.Angle(tangents[i], referenceTangents[i]):F3}°");
                }
            }

            return $"exact 1.25 BL apex and matching normalized geometry for {string.Join(", ", bodyLengths)} m bodies";
        }

        static string ApexAndStages(Api api)
        {
            SwimPath path = NewPath(Vector3.zero);
            object planner = Started(api, path);
            float launch = api.Float(planner, "LaunchEnd");
            float airborne = api.Float(planner, "AirborneEnd");
            float reentry = api.Float(planner, "ReentryEnd");
            float recovery = api.Float(planner, "RecoveryEnd");
            float apex = api.Float(planner, "ApexS");

            Require(0f < launch && launch < apex && apex < airborne && airborne < reentry && reentry < recovery,
                $"boundaries are launch {launch:F3}, apex {apex:F3}, airborne {airborne:F3}, reentry {reentry:F3}, recovery {recovery:F3}");
            Require(api.Stage(planner, 0.5f * launch) == "Launch", "StageAt does not report Launch");
            Require(api.Stage(planner, 0.5f * (launch + airborne)) == "Airborne", "StageAt does not report Airborne");
            Require(api.Stage(planner, 0.5f * (airborne + reentry)) == "Reentry", "StageAt does not report Reentry");
            Require(api.Stage(planner, 0.5f * (reentry + recovery)) == "Recovery", "StageAt does not report Recovery");

            int apexCount = 0;
            bool ascending = false;
            foreach (PathPoint point in path.Future)
            {
                if (point.Ahead.y > 1e-4f) ascending = true;
                else if (ascending && point.Ahead.y < -1e-4f)
                {
                    apexCount++;
                    ascending = false;
                }
            }
            Require(apexCount == 1, $"found {apexCount} positive-to-negative tangent crossings");
            return $"Launch < Airborne (one apex) < Reentry < Recovery through {recovery:F3} m";
        }

        static string Continuity(Api api)
        {
            SwimPath path = NewPath(new Vector3(-0.2f, -0.15f, 0.1f));
            PathPoint start = path.Present;
            object planner = Started(api, path);
            const float h = 0.0025f;
            PathPoint first = path.Sample(h);
            Require(Vector3.Distance(start.position, first.position) < 1.2f * h, "launch position jumps away from Present");
            Require(Vector3.Angle(start.Ahead, first.Ahead) < 1f, "launch tangent jumps away from Present");

            float worstAngle = 0f, worstDistance = 0f;
            foreach (string boundary in new[] { "LaunchEnd", "AirborneEnd", "ReentryEnd" })
            {
                float at = api.Float(planner, boundary);
                PathPoint before = path.Sample(at - h);
                PathPoint after = path.Sample(at + h);
                worstAngle = Mathf.Max(worstAngle, Vector3.Angle(before.Ahead, after.Ahead));
                worstDistance = Mathf.Max(worstDistance, Vector3.Distance(before.position, after.position));
            }
            Require(worstDistance < 2.5f * h, $"boundary position span {worstDistance:E2} m over {2f * h:F4} m");
            Require(worstAngle < 1.5f, $"boundary tangent changes {worstAngle:F3} degrees");
            return $"largest boundary span {worstDistance:E2} m, tangent change {worstAngle:F3}°";
        }

        static string RecoveryEndpoint(Api api)
        {
            Vector3 launch = new Vector3(0.2f, -0.35f, -0.1f);
            SwimPath path = NewPath(launch);
            object planner = Started(api, path);
            PathPoint end = path.Sample(api.Float(planner, "RecoveryEnd"));
            Require(Mathf.Abs(end.position.y - launch.y) < 1e-4f,
                $"recovery ends at {end.position.y:F6} m, launch track is {launch.y:F6} m");
            Require(Mathf.Abs(end.Ahead.y) < 1e-4f, $"recovery tangent is not level ({end.Ahead.y:E2})");
            return $"ends at launch y {end.position.y:F4} m with tangent y {end.Ahead.y:E2}";
        }

        static string AdvanceClamp(Api api)
        {
            SwimPath path = NewPath(Vector3.zero);
            object planner = Started(api, path);
            float[] knots =
            {
                api.Float(planner, "LaunchEnd"),
                api.Float(planner, "ApexS"),
                api.Float(planner, "AirborneEnd"),
                api.Float(planner, "ReentryEnd"),
                api.Float(planner, "RecoveryEnd"),
            };
            for (int i = 0; i < knots.Length; i++)
            {
                float step = api.ClampAdvance(planner, path, knots[i] - path.Travelled + 0.137f);
                Require(step > 0f, $"clamp returned {step:F6} before knot {i}");
                Require(Mathf.Abs(path.Travelled + step - knots[i]) < 1e-6f,
                    $"step would miss knot {i} by {path.Travelled + step - knots[i]:E2} m");
                path.Advance(step);
                Require(Mathf.Abs(path.Travelled - knots[i]) < 1e-6f,
                    $"Advance missed knot {i} by {path.Travelled - knots[i]:E2} m");
                if (i == 1)
                {
                    Require(Mathf.Abs(path.Present.position.y - api.Float(planner, "ApexHeight")) < 1e-4f,
                        "clamped traversal did not reach the geometric apex height");
                    Require(Mathf.Abs(path.Present.Ahead.y) < 1e-4f,
                        "clamped traversal did not reach the level apex tangent");
                }
            }
            return "arbitrary steps stopped exactly at Launch, apex, Airborne, Reentry and Recovery knots";
        }

        static string AdvanceBudget(Api api)
        {
            SwimPath path = NewPath(Vector3.zero);
            path.MoveTo(new PathPoint
            {
                position = Vector3.forward * 0.137f,
                frame = path.Present.frame,
                weight = 1f,
            });
            float beganAt = path.Travelled;
            object planner = Started(api, path);
            float apex = api.Float(planner, "ApexS");
            path.Advance(apex - 0.48e-6f);
            api.Steer(planner, path, Vector3.right, FixedDeltaTime);
            const float Budget = 0.237f;
            float[] steps = api.SplitAdvance(planner, path, Budget);
            float sum = 0f;
            bool reachedApex = false;
            for (int i = 0; i < steps.Length; i++)
            {
                Require(steps[i] > 0f, $"substep {i} is not positive ({steps[i]:E2})");
                sum += steps[i];
                path.Advance(steps[i]);
                float relative = path.Travelled - beganAt;
                if (Mathf.Abs(relative - apex) < 1e-6f)
                {
                    reachedApex = true;
                    Require(Mathf.Abs(path.Present.position.y - api.Float(planner, "ApexHeight")) < 1e-4f,
                        "0.48 µm apex substep missed geometric apex height");
                    Require(Mathf.Abs(path.Present.Ahead.y) < 1e-4f,
                        "0.48 µm apex substep missed level apex tangent");
                }
            }
            Require(Mathf.Abs(sum - Budget) < 1e-7f, $"substeps lost {Budget - sum:E2} m of budget");
            Require(reachedApex, "substeps skipped the apex 0.48 µm ahead");

            SwimPath all = NewPath(Vector3.zero);
            object allPlanner = Started(api, all);
            float allBudget = api.Float(allPlanner, "RecoveryEnd") + 0.123f;
            float[] across = api.SplitAdvance(allPlanner, all, allBudget);
            float allSum = 0f;
            for (int i = 0; i < across.Length; i++) allSum += across[i];
            Require(across.Length >= 6, $"one budget crossing all knots produced only {across.Length} substeps");
            Require(Mathf.Abs(allSum - allBudget) < 1e-6f, $"multi-knot split lost {allBudget - allSum:E2} m");
            return $"{steps.Length} apex substeps and {across.Length} multi-knot substeps consumed both budgets exactly";
        }

        static string DolphinWaveStart(Api api)
        {
            SwimPath path = DolphinWavePath();
            PathPoint before = path.Present;
            float incomingMagnitude = before.Curvature;
            Require(Mathf.Abs(Mathf.Abs(before.Ahead.y) - 0.204f) < 2e-3f,
                $"fixture slope is {before.Ahead.y:F4}, expected about 0.204");
            Require(Mathf.Abs(incomingMagnitude - 0.64f) < 0.02f,
                $"fixture curvature is {incomingMagnitude:F4}/m, expected about 0.64/m");
            object planner = api.NewPlanner(api.NewSettings());
            Require(api.Begin(planner, path), "realistic eligible dolphin-wave Present was rejected");
            Require(Same(path.Present, before), "Begin moved the dolphin-wave Present");
            PathPoint first = path.Future[0];
            float limit = 1f / (0.45f * BodyLength);
            Vector3 incoming = CurvatureVector(path.Past[path.Past.Count - 1], path.Present);
            Vector3 outgoing = CurvatureVector(path.Present, first);
            Require(Vector3.Distance(path.Present.position, first.position) < 1.05f * first.s,
                "dolphin-wave launch position is discontinuous");
            Require(Vector3.Angle(path.Present.Ahead, first.Ahead) < 0.5f,
                $"dolphin-wave tangent snaps {Vector3.Angle(path.Present.Ahead, first.Ahead):F3}°");
            Require(Vector3.Distance(incoming, outgoing) < 0.05f * limit,
                $"dolphin-wave curvature jumps {Vector3.Distance(incoming, outgoing):F4}/m");
            float launchCurvature = MaxGeometricCurvatureFine(
                path, 0f, api.Float(planner, "LaunchEnd"), 0.001f, out float launchSharpestAt);
            Require(launchCurvature <= limit * 1.02f,
                $"dolphin-wave launch curvature {launchCurvature:F4}/m at {launchSharpestAt:F4} m exceeds {limit:F4}/m");
            return $"accepted slope {before.Ahead.y:F3}, curvature {incomingMagnitude:F3}/m with seam Δκ {Vector3.Distance(incoming, outgoing):F4}/m";
        }

        static string UnavoidableApexRise(Api api)
        {
            object settings = api.NewSettings();
            api.SetFloat(settings, "apexHeightBL", 0.08f);
            const float IncomingPitch = 24f;
            Vector3 ahead = Quaternion.AngleAxis(-IncomingPitch, Vector3.right) * Vector3.forward;
            var path = new SwimPath(2.5f);
            path.Reset(new Vector3(0f, -0.4f, 0f), PathPoint.Facing(ahead, false, Quaternion.identity), 1f);
            object planner = api.NewPlanner(settings);
            bool accepted = api.Begin(planner, path);
            if (!accepted)
                return $"rejected {IncomingPitch:F0}° incoming pitch for a 0.08 BL apex";

            float apex = api.Float(planner, "ApexS");
            float declared = api.Float(planner, "ApexHeight");
            PathPoint reached = path.Sample(apex);
            Require(Mathf.Abs(reached.position.y - declared) < 1e-4f,
                $"{IncomingPitch:F0}° incoming pitch was accepted but apex rose to {reached.position.y:F6} m, declared {declared:F6} m (miss {reached.position.y - declared:F4} m)");
            Require(Mathf.Abs(reached.Ahead.y) < 1e-4f,
                $"{IncomingPitch:F0}° incoming pitch accepted with nonlevel apex tangent {reached.Ahead.y:F5}");
            return $"solved the low apex from {IncomingPitch:F0}° incoming pitch exactly";
        }

        static string RecoveryTarget(Api api)
        {
            Vector3 start = new Vector3(-0.15f, -0.3f, 0.25f);
            SwimPath baseline = NewPath(start);
            object baselinePlanner = Started(api, baseline);
            PathPoint ordinary = baseline.Sample(api.Float(baselinePlanner, "RecoveryEnd"));
            Vector3 targetAhead = Quaternion.AngleAxis(6f, Vector3.up) * ordinary.Ahead;
            PathPoint target = new PathPoint
            {
                position = ordinary.position + new Vector3(0.08f, 0.05f, 0.1f),
                frame = PathPoint.Facing(targetAhead, false, ordinary.frame),
                turn = Vector3.up * 0.08f,
                weight = 1f,
            };

            SwimPath path = NewPath(start);
            object planner = api.NewPlanner(api.NewSettings());
            Require(api.Begin(planner, path, target), "feasible phase-correct recovery target was rejected");
            PathPoint stored = api.Point(planner, "RecoveryTarget");
            Require(stored.position == target.position && stored.frame == target.frame && stored.turn == target.turn,
                "planner did not store the supplied phase target exactly");
            PathPoint end = path.Sample(api.Float(planner, "RecoveryEnd"));
            Require(Vector3.Distance(end.position, target.position) < 1e-4f,
                $"phase target position missed by {Vector3.Distance(end.position, target.position):E2} m");
            Require(FrameError(end.frame, target.frame) < 0.1f,
                $"phase target frame missed by {FrameError(end.frame, target.frame):F3}°");
            Require(Vector3.Distance(end.turn, target.turn) < 1e-4f,
                $"phase target turn missed by {Vector3.Distance(end.turn, target.turn):E2}/m");
            float limit = 1f / (0.45f * BodyLength);
            float sharpest = MaxGeometricCurvatureFine(path, 0f, api.Float(planner, "RecoveryEnd"), 0.002f);
            PathPoint beforeEnd = path.Sample(api.Float(planner, "RecoveryEnd") - 0.002f);
            Vector3 endIncoming = CurvatureVector(beforeEnd, end);
            Require(sharpest <= limit * 1.02f,
                $"phase-target route curvature {sharpest:F4}/m exceeds {limit:F4}/m");
            Require(Vector3.Distance(endIncoming, target.turn) < 0.05f * limit,
                $"phase-target end seam turn differs by {Vector3.Distance(endIncoming, target.turn):F4}/m");
            Require(FrameError(beforeEnd.frame, end.frame) < 0.2f,
                $"phase-target frame snaps {FrameError(beforeEnd.frame, end.frame):F3}° at the endpoint");
            return $"stored and reached phase target within {Vector3.Distance(end.position, target.position):E2} m";
        }

        static string SteeredRecoveryTarget(Api api)
        {
            object settings = api.NewSettings();
            api.SetFloat(settings, "steerRateDeg", 360f);
            Vector3 start = new Vector3(0.25f, -0.35f, -0.15f);
            SwimPath ordinaryPath = NewPath(start);
            object ordinaryPlanner = api.NewPlanner(settings);
            Require(api.Begin(ordinaryPlanner, ordinaryPath), "ordinary target fixture was rejected");
            PathPoint ordinary = ordinaryPath.Sample(api.Float(ordinaryPlanner, "RecoveryEnd"));
            Vector3 tilted = Quaternion.AngleAxis(-4f, Vector3.right)
                * (Quaternion.AngleAxis(5f, Vector3.up) * ordinary.Ahead);
            PathPoint target = new PathPoint
            {
                position = ordinary.position + new Vector3(0.06f, 0.045f, 0.08f),
                frame = PathPoint.Facing(tilted, false, ordinary.frame),
                turn = new Vector3(0.035f, 0.045f, 0f),
                weight = 1f,
            };

            SwimPath path = NewPath(start);
            object planner = api.NewPlanner(settings);
            Require(api.Begin(planner, path, target), "nonflat phase target fixture was rejected");
            Require(api.TrySteer(planner, path, Vector3.right, 1f), "feasible maximum steering was rejected");

            PathPoint stored = api.Point(planner, "RecoveryTarget");
            PathPoint end = path.Sample(api.Float(planner, "RecoveryEnd"));
            float flight = Vector3.SignedAngle(Vector3.forward, Horizontal(api.Vector(planner, "SteeringHeading")), Vector3.up);
            float recovery = Vector3.SignedAngle(Horizontal(target.Ahead), Horizontal(stored.Ahead), Vector3.up);
            Require(Mathf.Abs(flight - 22f) < 0.01f && Mathf.Abs(recovery - 90f) < 0.1f,
                $"flight/raw recovery changes were {flight:F2}°/{recovery:F2}° instead of 22°/90°");
            Require(Vector3.Distance(end.position, stored.position) < 1e-4f
                && FrameError(end.frame, stored.frame) < 0.1f,
                "steered endpoint did not reach its unrestricted phase target exactly");
            float limit = 1f / (0.45f * BodyLength);
            float sharpest = MaxGeometricCurvatureFine(path, 0f, path.FutureLength, 0.002f, out float at);
            Require(sharpest <= limit * 1.02f,
                $"steered custom recovery published {sharpest:F4}/m curvature at {at:F4} m, limit {limit:F4}/m");
            float seam = api.Float(planner, "ReentryEnd");
            PathPoint before = path.Sample(seam - 0.002f);
            PathPoint after = path.Sample(seam + 0.002f);
            Require(Vector3.Distance(before.position, after.position) < 0.005f,
                $"steered custom recovery jumps {Vector3.Distance(before.position, after.position):F4} m at its connector");
            return $"flight held at {flight:F1}° while recovery reached {recovery:F1}°; curvature {sharpest:F3}/m";
        }

        static string ShallowReentry(Api api)
        {
            object settings = api.NewSettings();
            api.SetFloat(settings, "reentryAngleDeg", 1f);
            Vector3 launch = new Vector3(0f, -0.2f, 0f);
            SwimPath path = NewPath(launch);
            object planner = api.NewPlanner(settings);
            Require(api.Begin(planner, path), "one-degree reentry was rejected");
            float endAt = api.Float(planner, "RecoveryEnd");
            const float Fine = 0.002f;
            PathPoint before = path.Sample(endAt - Fine);
            PathPoint end = path.Sample(endAt);
            float lastSpeed = Vector3.Distance(before.position, end.position) / Fine;
            float limit = 1f / (0.45f * BodyLength);
            float sharpest = MaxGeometricCurvatureFine(path, 0f, endAt, Fine, out float sharpestAt);
            Require(Mathf.Abs(end.position.y - launch.y) < 1e-4f,
                $"shallow recovery misses target height by {end.position.y - launch.y:E2} m");
            Require(Mathf.Abs(lastSpeed - 1f) < 0.01f,
                $"shallow recovery endpoint chord speed is {lastSpeed:F4}, indicating a pin/snap");
            Require(Vector3.Angle((end.position - before.position).normalized, end.Ahead) < 0.2f,
                "shallow recovery endpoint chord disagrees with its level tangent");
            Require(sharpest <= limit * 1.02f,
                $"shallow recovery fine curvature {sharpest:F4}/m at {sharpestAt:F4} m ({FineDetail(path, sharpestAt, Fine)}) exceeds {limit:F4}/m");
            return $"endpoint chord speed {lastSpeed:F4}; fine curvature {sharpest:F3}/m";
        }

        static string ReentryDepth(Api api)
        {
            object settings = api.NewSettings();
            api.SetFloat(settings, "reentryAngleDeg", 1f);
            SwimPath path = NewPath(new Vector3(0f, -0.2f, 0f));
            object planner = api.NewPlanner(settings);
            Require(api.Begin(planner, path), "one-degree depth fixture was rejected");
            PathPoint entered = path.Sample(api.Float(planner, "AirborneEnd"));
            PathPoint recoveredFrom = path.Sample(api.Float(planner, "ReentryEnd"));
            float traversed = entered.position.y - recoveredFrom.position.y;
            float configured = 0.35f * BodyLength;
            Require(traversed >= configured - 1e-4f,
                $"1° reentry traversed only {traversed:F6} m vertically, configured depth is {configured:F6} m");
            return $"1° reentry traversed {traversed:F3} m for configured minimum {configured:F3} m";
        }

        static string UnrestrictedPostEntryHeading(Api api)
        {
            object settings = api.NewSettings();
            api.SetFloat(settings, "steerRateDeg", 360f);
            SwimPath path = NewPath(Vector3.zero);
            object planner = api.NewPlanner(settings);
            Require(api.Begin(planner, path), "unrestricted-heading fixture was rejected");
            Vector3 requested = Quaternion.AngleAxis(160f, Vector3.up) * Vector3.forward;
            Require(api.TrySteer(planner, path, requested, 1f), "raw +160° request was rejected");
            float flight = Vector3.SignedAngle(Vector3.forward, Horizontal(api.Vector(planner, "SteeringHeading")), Vector3.up);
            float recovery = Vector3.SignedAngle(Vector3.forward, Horizontal(api.Point(planner, "RecoveryTarget").Ahead), Vector3.up);
            Require(Mathf.Abs(flight) <= 22.01f, $"flight heading escaped its ±22° cone ({flight:F2}°)");
            Require(Mathf.Abs(Mathf.DeltaAngle(recovery, 160f)) < 1f,
                $"recovery ended at {recovery:F2}° instead of the unrestricted +160° request");

            requested = Quaternion.AngleAxis(-160f, Vector3.up) * Vector3.forward;
            Require(api.TrySteer(planner, path, requested, 1f), "raw -160° reversal was rejected");
            recovery = Vector3.SignedAngle(Vector3.forward, Horizontal(api.Point(planner, "RecoveryTarget").Ahead), Vector3.up);
            Require(Mathf.Abs(Mathf.DeltaAngle(recovery, -160f)) < 1f,
                $"recovery reversal ended at {recovery:F2}° instead of -160°");
            return $"flight {flight:F1}°, recovery reached both unrestricted ±160° headings";
        }

        static string ReentryReversalStability(Api api)
        {
            object settings = api.NewSettings();
            api.SetFloat(settings, "steerRateDeg", 360f);
            SwimPath path = NewPath(Vector3.zero);
            object planner = api.NewPlanner(settings);
            Require(api.Begin(planner, path), "reentry-stability fixture was rejected");
            Vector3 right = Quaternion.AngleAxis(160f, Vector3.up) * Vector3.forward;
            Require(api.TrySteer(planner, path, right, 1f), "initial +160° plan was rejected");
            float crossing = api.Float(planner, "AirborneEnd");
            float depth = api.Float(planner, "ReentryEnd");
            path.Advance(crossing + 0.04f);
            PathPoint oldDeepest = path.Sample(depth - (crossing + 0.04f));
            var history = path.Past.ToArray();
            PathPoint present = path.Present;

            Vector3 left = Quaternion.AngleAxis(-160f, Vector3.up) * Vector3.forward;
            Require(api.TrySteer(planner, path, left, 1f), "reentry -160° reversal was rejected");
            Require(SameBits(history, path.Past), "reentry reversal changed travelled history");
            Require(SameBits(present, path.Present), "reentry reversal changed the factual Present");
            float movedDepth = api.Float(planner, "ReentryEnd");
            float progress = api.Float(planner, "RouteProgress");
            Require(movedDepth > progress && movedDepth < api.Float(planner, "RecoveryEnd"),
                $"dynamic lowest point {movedDepth:F3} was not inside the untravelled underwater route");
            PathPoint newDeepest = path.Sample(movedDepth - progress);
            Require(Vector3.Distance(oldDeepest.position, newDeepest.position) > 0.01f,
                "large wet reversal left the old deepest-point position fixed");
            Require(newDeepest.position.y <= oldDeepest.position.y + 0.01f,
                $"refitted plunge became too shallow ({oldDeepest.position.y:F3} -> {newDeepest.position.y:F3})");
            float recovery = Vector3.SignedAngle(Vector3.forward, Horizontal(api.Point(planner, "RecoveryTarget").Ahead), Vector3.up);
            Require(Mathf.Abs(Mathf.DeltaAngle(recovery, -160f)) < 1f,
                $"untravelled recovery did not adopt -160° ({recovery:F2}°)");
            return $"Past stayed exact while the lowest point moved {Vector3.Distance(oldDeepest.position, newDeepest.position):F3} m";
        }

        static string PlungeAndRecoveryRoll(Api api)
        {
            const float DepthBL = 0.47f;
            object settings = api.NewSettings();
            api.SetFloat(settings, "reentryDepthBL", DepthBL);
            api.SetFloat(settings, "steerRateDeg", 360f);
            SwimPath path = NewPath(Vector3.zero);
            object planner = api.NewPlanner(settings);
            Require(api.Begin(planner, path), "plunge-roll fixture was rejected");
            Vector3 requested = Quaternion.AngleAxis(120f, Vector3.up) * Vector3.forward;
            Require(api.TrySteer(planner, path, requested, 1f), "signed recovery turn was rejected");
            float crossing = api.Float(planner, "AirborneEnd"), deepest = api.Float(planner, "ReentryEnd");
            float crossingY = path.Sample(crossing).position.y;
            float previousY = crossingY;
            for (float s = crossing + 0.002f; s < deepest; s += 0.002f)
            {
                float y = path.Sample(s).position.y;
                Require(y <= previousY + 2e-5f, $"plunge turned upward before its depth seam at {s:F3} m");
                previousY = y;
            }
            float traversed = crossingY - path.Sample(deepest).position.y;
            Require(traversed >= DepthBL * BodyLength - 1e-4f,
                $"water crossing to deepest point traversed {traversed:F4} m, configured {DepthBL * BodyLength:F4} m");

            float maxRoll = 0f, signedRoll = 0f, maxFrameStep = 0f, maxSemanticRoll = 0f;
            Quaternion previous = path.Sample(deepest).frame;
            for (float s = deepest + 0.002f; s <= path.FutureLength; s += 0.002f)
            {
                PathPoint point = path.Sample(Mathf.Min(s, path.FutureLength));
                float roll = Vector3.SignedAngle(Vector3.ProjectOnPlane(Vector3.up, point.Ahead),
                    point.frame * Vector3.up, point.Ahead);
                maxSemanticRoll = Mathf.Max(maxSemanticRoll, Mathf.Abs(point.roll));
                if (Mathf.Abs(roll) > Mathf.Abs(signedRoll)) signedRoll = roll;
                maxRoll = Mathf.Max(maxRoll, Mathf.Abs(roll));
                maxFrameStep = Mathf.Max(maxFrameStep, FrameError(previous, point.frame));
                previous = point.frame;
            }
            Require(maxRoll > 2f && maxRoll <= 35f,
                $"curvature-driven recovery roll was absent or unbounded ({signedRoll:F2}°)");
            Require(maxSemanticRoll < 0.1f,
                $"geometric recovery bank leaked into semantic PathPoint.roll ({maxSemanticRoll:F2}°)");
            Require(maxFrameStep < 2f, $"recovery frame snapped {maxFrameStep:F2}° between 2 mm samples");
            for (float s = 0f; s <= crossing; s += 0.01f)
                Require(Mathf.Abs(path.Sample(s).roll) < 0.1f,
                    $"airborne semantic roll was non-neutral at {s:F3} m ({path.Sample(s).roll:F2}°)");
            return $"plunged {traversed:F3} m, recovery frame bank {signedRoll:F1}°, semantic roll {maxSemanticRoll:F2}°";
        }

        static string RecoveryHorizonConverges(Api api)
        {
            object settings = api.NewSettings();
            api.SetFloat(settings, "steerRateDeg", 360f);
            SwimPath path = NewPath(Vector3.zero);
            object planner = api.NewPlanner(settings);
            Require(api.Begin(planner, path), "recovery-horizon fixture was rejected");
            path.Advance(api.Float(planner, "ReentryEnd") + 0.04f);
            float initialEnd = api.Float(planner, "RecoveryEnd");
            Vector3 initialEndpoint = api.Point(planner, "RecoveryTarget").position;
            int committed = 0;
            float farthestEndpoint = 0f;
            for (int i = 0; i < 120 && path.FutureLength > 0f; i++)
            {
                // Pointer/camera noise around one intended heading must not rebuild the entire wet ribbon.
                float angle = 8f + ((i & 1) == 0 ? 0.24f : -0.24f) + 0.13f * Mathf.Sin(i * 0.71f);
                Vector3 requested = Quaternion.AngleAxis(angle, Vector3.up) * Vector3.forward;
                if (api.TrySteer(planner, path, requested, FixedDeltaTime)) committed++;
                farthestEndpoint = Mathf.Max(farthestEndpoint,
                    Vector3.Distance(initialEndpoint, api.Point(planner, "RecoveryTarget").position));
                path.Advance(Mathf.Min(0.015f, path.FutureLength));
            }
            float growth = api.Float(planner, "RecoveryEnd") - initialEnd;
            Require(committed >= 1 && committed <= 3,
                $"sub-degree heading noise caused {committed} recovery rebuilds instead of one coalesced retarget");
            Require(growth <= BodyLength,
                $"120 material recovery updates pushed the absolute handoff {growth:F3} m away");
            Require(farthestEndpoint <= 2f * BodyLength,
                $"recovery endpoint wandered {farthestEndpoint:F3} m from its committed absolute target");

            int steps = 0;
            while (path.FutureLength > 0f && steps++ < 400)
            {
                float angle = 8f + ((steps & 1) == 0 ? 0.24f : -0.24f)
                    + 0.13f * Mathf.Sin((steps + 120) * 0.71f);
                api.TrySteer(planner, path,
                    Quaternion.AngleAxis(angle, Vector3.up) * Vector3.forward, FixedDeltaTime);
                path.Advance(Mathf.Min(0.025f, path.FutureLength));
            }
            Require(path.FutureLength == 0f && steps < 400,
                $"continuously retargeted recovery did not reach its finite handoff after {steps} advances");
            return $"{committed} coalesced update(s) grew the horizon {growth:F3} m and completed in {steps} advances";
        }

        static string RecoveryRefitBudget(Api api)
        {
            object settings = api.NewSettings();
            api.SetFloat(settings, "steerRateDeg", 360f);
            SwimPath path = NewPath(Vector3.zero);
            object planner = api.NewPlanner(settings);
            Require(api.Begin(planner, path), "recovery performance fixture was rejected");
            path.Advance(api.Float(planner, "ReentryEnd") + 0.03f);

            var watch = new System.Diagnostics.Stopwatch();
            double worstMs = 0.0, totalMs = 0.0;
            int committed = 0;
            for (int i = 0; i < 12; i++)
            {
                float angle = (i & 1) == 0 ? 160f - i : -160f + i;
                watch.Restart();
                bool changed = api.TrySteer(planner, path,
                    Quaternion.AngleAxis(angle, Vector3.up) * Vector3.forward, 1f);
                watch.Stop();
                if (changed) committed++;
                double elapsed = watch.Elapsed.TotalMilliseconds;
                worstMs = Math.Max(worstMs, elapsed);
                totalMs += elapsed;
            }

            Require(committed >= 8, $"only {committed}/12 large Recovery refits were feasible");
            Require(worstMs <= 20.0 && totalMs <= 120.0,
                $"Recovery refits exceeded the fixed-step work budget: worst {worstMs:F1} ms, total {totalMs:F1} ms");
            return $"{committed}/12 refits, worst {worstMs:F2} ms, total {totalMs:F2} ms";
        }

        static string RejectedRecoveryRefitBudget(Api api)
        {
            object settings = api.NewSettings();
            api.SetFloat(settings, "steerRateDeg", 360f);
            SwimPath path = NewPath(Vector3.zero);
            object planner = api.NewPlanner(settings);
            float surface = path.Present.position.y;
            Require(api.Begin(planner, path, surface, (s, heading, origin) =>
            {
                float turn = Vector3.Angle(Vector3.forward, Horizontal(heading));
                Vector3 point = origin + (turn < 1f ? 2.5f * BodyLength : 0.02f * BodyLength) * heading;
                point.y = surface;
                return new PathPoint
                {
                    position = point,
                    frame = Quaternion.LookRotation(heading, Vector3.up),
                    weight = 1f,
                };
            }), "rejected-refit performance fixture was rejected");
            path.Advance(api.Float(planner, "ReentryEnd") + 0.03f);
            var future = new List<PathPoint>(path.Future);

            var watch = System.Diagnostics.Stopwatch.StartNew();
            bool changed = api.TrySteer(planner, path, Vector3.right, 1f);
            watch.Stop();

            Require(!changed, "deliberately unreachable recovery target unexpectedly committed");
            Require(SameBits(future, path.Future), "rejected recovery refit changed the committed route");
            Require(watch.Elapsed.TotalMilliseconds <= 20.0,
                $"rejected Recovery refit exceeded the fixed-step work budget: {watch.Elapsed.TotalMilliseconds:F1} ms");
            return $"rejected unreachable target in {watch.Elapsed.TotalMilliseconds:F2} ms without changing the route";
        }

        static string NearHalfTurnDeterminism(Api api)
        {
            (PathPoint[] route, float side, float semanticRoll) Run()
            {
                object settings = api.NewSettings();
                api.SetFloat(settings, "steerRateDeg", 360f);
                SwimPath path = NewPath(Vector3.zero);
                object planner = api.NewPlanner(settings);
                Require(api.Begin(planner, path), "near-half-turn fixture was rejected");
                path.Advance(api.Float(planner, "ReentryEnd") + 0.03f);
                Vector3 request = Quaternion.AngleAxis(179.8f, Vector3.up) * Vector3.forward;
                Require(api.TrySteer(planner, path, request, 1f), "initial 179.8° recovery retarget was rejected");
                Vector3 retainedSide = api.Vector(planner, "RecoverySide");
                Require(retainedSide.sqrMagnitude > 0.9f, "near-180 recovery retained no Screw side");
                float firstEnd = api.Float(planner, "RecoveryEnd");
                float side = 0f, maxRoll = 0f;
                for (int repeat = 0; repeat < 8; repeat++)
                {
                    float angle = 179.8f - 0.2f * (repeat & 1);
                    api.TrySteer(planner, path, Quaternion.AngleAxis(angle, Vector3.up) * Vector3.forward, FixedDeltaTime);
                    Vector3 fittedSide = api.Vector(planner, "RecoverySide");
                    Require(Vector3.Dot(retainedSide, fittedSide) > 0f,
                        $"near-180 Screw SignedAxis changed side at repeat {repeat}");
                    bool screwTurnStarted = false, screwTurnEnded = false;
                    foreach (PathPoint point in path.Future)
                    {
                        float yaw = Vector3.Dot(point.turn, Vector3.up);
                        if (Mathf.Abs(yaw) > 0.02f)
                        {
                            if (!screwTurnEnded)
                            {
                                screwTurnStarted = true;
                                if (side == 0f) side = Mathf.Sign(yaw);
                                Require(Mathf.Sign(yaw) == side,
                                    $"near-180 Screw changed turn side at repeat {repeat} ({yaw:F6}/m)");
                            }
                        }
                        else if (screwTurnStarted) screwTurnEnded = true;
                        maxRoll = Mathf.Max(maxRoll, Mathf.Abs(point.roll));
                    }
                    path.Advance(Mathf.Min(0.005f, path.FutureLength));
                }
                Require(side != 0f, "near-180 route exposed no signed geometric turn");
                Require(api.Float(planner, "RecoveryEnd") - firstEnd <= BodyLength,
                    "near-180 updates moved the bounded absolute recovery horizon by more than one body length");
                return (path.Future.ToArray(), side, maxRoll);
            }

            var a = Run();
            var b = Run();
            Require(a.side == b.side && SameBits(a.route, b.route),
                $"identical near-180 runs differed (turn sides {a.side}/{b.side}, samples {a.route.Length}/{b.route.Length})");
            Require(Mathf.Max(a.semanticRoll, b.semanticRoll) < 0.1f,
                $"near-180 recovery used semantic roll/Coil variance ({Mathf.Max(a.semanticRoll, b.semanticRoll):F2}°)");
            return $"{a.route.Length} samples bit-identical on stable side {a.side:+0;-0}; semantic roll {a.semanticRoll:F2}°";
        }

        static string Steering(Api api)
        {
            SwimPath path = NewPath(Vector3.zero);
            object planner = Started(api, path);
            path.Advance(0.35f);
            var past = new List<PathPoint>(path.Past);
            PathPoint present = path.Present;
            float travelled = path.Travelled;

            api.Steer(planner, path, Vector3.right, FixedDeltaTime);

            Require(path.Travelled == travelled, "steering changed Travelled");
            Require(Same(path.Present, present), "steering changed Present");
            Require(Same(past, path.Past), "steering changed already-travelled samples");
            Vector3 heading = Vector3.ProjectOnPlane(api.Vector(planner, "SteeringHeading"), Vector3.up).normalized;
            float angle = Vector3.SignedAngle(Vector3.forward, heading, Vector3.up);
            Require(Mathf.Abs(angle) <= 22f + 1e-3f, $"heading escaped ±22° clamp: {angle:F3}°");
            Require(Mathf.Abs(angle) <= 60f * FixedDeltaTime + 1e-3f, $"heading escaped 60°/s rate clamp: {angle:F3}° in {FixedDeltaTime:F2}s");
            return $"travelled samples exact; accepted heading {angle:F3}°";
        }

        static string SteeringReversal(Api api)
        {
            object settings = api.NewSettings();
            api.SetFloat(settings, "steerRateDeg", 180f);
            api.SetFloat(settings, "steerLookAheadBL", 0.1f);
            SwimPath path = NewPath(Vector3.zero);
            object planner = api.NewPlanner(settings);
            Require(api.Begin(planner, path), "steering reversal baseline was rejected");
            api.Steer(planner, path, Vector3.right, 1f);
            float activeAt = 0f, activeYaw = 0f;
            PathPoint previous = path.Present;
            foreach (PathPoint point in path.Future)
            {
                if (point.s > api.Float(planner, "AirborneEnd")) break;
                float yaw = Mathf.Abs(CurvatureVector(previous, point).y);
                if (yaw > activeYaw)
                {
                    activeYaw = yaw;
                    activeAt = point.s;
                }
                previous = point;
            }
            Require(activeAt > 0f && activeYaw > 0.05f, $"planned steering never becomes active ({activeYaw:F4}/m)");
            path.Advance(activeAt);
            Vector3 incoming = CurvatureVector(path.Past[path.Past.Count - 1], path.Present);
            Require(Mathf.Abs(incoming.y) > 0.05f, $"fixture is not actively yawing ({V(incoming)}/m)");
            float beforeHeading = Vector3.SignedAngle(Vector3.forward, api.Vector(planner, "SteeringHeading"), Vector3.up);

            api.Steer(planner, path, Vector3.left, 0.05f);

            PathPoint first = path.Future[0];
            Vector3 outgoing = CurvatureVector(path.Present, first);
            float limit = 1f / (0.45f * BodyLength);
            float afterHeading = Vector3.SignedAngle(Vector3.forward, api.Vector(planner, "SteeringHeading"), Vector3.up);
            Require(afterHeading < beforeHeading, $"reversal did not move heading left ({beforeHeading:F2}° -> {afterHeading:F2}°)");
            Require(Vector3.Distance(incoming, outgoing) < 0.03f * limit,
                $"reversal restarted current turn (in {V(incoming)}, Present.turn {V(path.Present.turn)}, out {V(outgoing)}, first s {first.s:E2}, angle {Vector3.Angle(path.Present.Ahead, first.Ahead):F4}°)");
            Require(MaxGeometricCurvatureFine(path, 0f, Mathf.Min(0.2f, path.FutureLength), 0.001f) <= limit * 1.02f,
                "reversal near future exceeds geometric curvature limit");
            return $"heading reversed {beforeHeading:F1}°->{afterHeading:F1}° with seam Δκ {Vector3.Distance(incoming, outgoing):F4}/m";
        }

        static string SteeringEnvelope(Api api)
        {
            object settings = api.NewSettings();
            api.SetFloat(settings, "steerRateDeg", 180f);
            SwimPath path = NewPath(Vector3.zero);
            object planner = api.NewPlanner(settings);
            Require(api.Begin(planner, path), "steering-envelope baseline was rejected");
            Require(api.TrySteer(planner, path, Vector3.right, 1f), "initial maximum steering was rejected");

            float activeAt = 0f, strongest = 0f, activeHeading = 0f;
            PathPoint previous = path.Present;
            for (int i = 0; i < path.Future.Count; i++)
            {
                PathPoint point = path.Future[i];
                float heading = Vector3.SignedAngle(Vector3.forward, Horizontal(point.Ahead), Vector3.up);
                float yaw = CurvatureVector(previous, point).y;
                if (yaw > strongest && heading > 4f && heading < 20f)
                {
                    strongest = yaw;
                    activeAt = point.s;
                    activeHeading = heading;
                }
                previous = point;
            }
            Require(activeAt > 0f && strongest > 0.1f,
                $"could not find active carried-yaw fixture (heading {activeHeading:F2}°, turn {strongest:F3}/m)");
            path.Advance(activeAt);
            Require(api.TrySteer(planner, path, Vector3.left, 0.01f), "small reversal from active yaw was rejected");

            float worst = Mathf.Abs(Vector3.SignedAngle(Vector3.forward, Horizontal(path.Present.Ahead), Vector3.up));
            foreach (PathPoint point in path.Future)
            {
                if (point.s > api.Float(planner, "ReentryEnd") - api.Float(planner, "RouteProgress")) break;
                worst = Mathf.Max(worst,
                    Mathf.Abs(Vector3.SignedAngle(Vector3.forward, Horizontal(point.Ahead), Vector3.up)));
            }
            Require(worst <= 22.01f,
                $"look-ahead carried path heading to {worst:F3}°, outside the frozen ±22° envelope (started at {activeHeading:F3}°, {strongest:F3}/m)");
            return $"carried yaw from {activeHeading:F2}° stayed inside ±22° (max {worst:F3}°)";
        }

        static string InfeasibleSteering(Api api)
        {
            object settings = api.NewSettings();
            api.SetFloat(settings, "steerRateDeg", 360f);
            SwimPath path = NewPath(Vector3.zero);
            object planner = api.NewPlanner(settings);
            Require(api.Begin(planner, path), "late-steering baseline was rejected");
            path.Advance(api.Float(planner, "RecoveryEnd") - 0.015f);
            var history = new List<PathPoint>(path.Past);
            PathPoint present = path.Present;

            bool accepted = api.TrySteer(planner, path, Vector3.right, 1f);
            Require(accepted, "late unrestricted recovery continuation was rejected");
            Require(SameBits(path.Present, present) && SameBits(path.Past, history),
                "late recovery steering changed Present or travelled history");
            float recovery = Vector3.SignedAngle(Vector3.forward,
                Horizontal(api.Point(planner, "RecoveryTarget").Ahead), Vector3.up);
            Require(Mathf.Abs(recovery - 90f) < 0.1f,
                $"late recovery target ended at {recovery:F2}° instead of 90°");
            return $"extended the last 0.015 m into a bounded continuation ending at {recovery:F1}°";
        }

        static string CombinedCurvature(Api api)
        {
            object settings = api.NewSettings();
            // 1.45 BL is itself infeasible under the required dense interpolated-geometry check
            // (0.8896/m measured versus a 0.8621/m cap), before any yaw is introduced.
            api.SetFloat(settings, "minRadiusBL", 1.4f);
            api.SetFloat(settings, "steerAngleDeg", 60f);
            api.SetFloat(settings, "steerRateDeg", 360f);
            api.SetFloat(settings, "steerLookAheadBL", 0f);
            SwimPath path = NewPath(Vector3.zero);
            object planner = api.NewPlanner(settings);
            Require(api.Begin(planner, path), "tight-radius feasible baseline was rejected");
            Vector3 requested = Quaternion.AngleAxis(22f, Vector3.up) * Vector3.forward;
            Require(api.TrySteer(planner, path, requested, 1f), "tight-radius combined pitch/yaw replan was rejected");
            float limit = 1f / (1.4f * BodyLength);
            float sharpest = MaxGeometricCurvature(path, 0f, path.FutureLength);
            Require(sharpest <= limit * 1.02f,
                $"combined pitch/yaw curvature {sharpest:F4}/m exceeds {limit:F4}/m");
            return $"combined geometric curvature {sharpest:F3}/m <= {limit:F3}/m";
        }

        static string UnchangedSteering(Api api)
        {
            SwimPath path = NewPath(Vector3.zero);
            var planner = (DolphinJumpPlanner)Started(api, path);
            var before = new List<PathPoint>(path.Future);
            IEnumerator<PathPoint> enumerator = ((IEnumerable<PathPoint>)path.Future).GetEnumerator();
            Require(enumerator.MoveNext(), "future is empty before unchanged steering");
            Require(!planner.TryCreateSteerCandidate(path, planner.SteeringHeading, FixedDeltaTime, out var candidate)
                && candidate == null, "unchanged steering returned a replacement candidate");
            bool invalidated = false;
            try
            {
                enumerator.MoveNext();
            }
            catch (InvalidOperationException)
            {
                invalidated = true;
            }
            finally
            {
                enumerator.Dispose();
            }
            Require(!invalidated, "unchanged steering rebuilt and invalidated Future");
            Require(Same(before, path.Future), "unchanged steering altered Future samples");
            return "Future collection and samples remained untouched";
        }

        static string LaunchPreview()
        {
            SwimPath path = NewPath(Vector3.zero);
            path.Plan(Screw.Solve(path.Present, path.Present.frame, 0.7f, 0.1f, Vector3.zero, 1), 0.7f);
            path.Advance(0.13f);
            var ordinary = new List<PathPoint>(path.Future);
            var past = new List<PathPoint>(path.Past);
            PathPoint start = path.Present;
            float travelled = path.Travelled;
            var planner = new DolphinJumpPlanner(new DolphinJumpSettings(), BodyLength, 0.37f);
            PathPoint Track(float s, Vector3 heading, Vector3 origin) => WaveTarget(s, heading, origin, 0f);

            DolphinJumpPlanner.RouteCandidate Preview()
            {
                Require(planner.TryCreateBeginCandidate(path, 0f, Track, out var candidate), "feasible launch proposal was rejected");
                return candidate;
            }
            var blocked = Preview();
            Require(SameBits(ordinary, path.Future) && SameBits(past, path.Past) && SameBits(start, path.Present)
                && path.Travelled == travelled && planner.ApexHeight == 0f && planner.RecoveryEnd == 0f
                && planner.ContactFrameBlendDistance == 0f, "launch replaced the ordinary route/state before clearance");
            Require(SameBits(start, blocked.Start) && blocked.Samples.Any(p => p.position.y > 0.5f),
                "launch did not expose the start and samples needed to find the low ceiling");

            // With the ceiling absent, a freshly swept candidate can publish its exact samples.
            var clear = Preview();
            var otherPlanner = new DolphinJumpPlanner(new DolphinJumpSettings(), BodyLength, 0.37f);
            SwimPath otherPath = NewPath(start.position);
            otherPath.Plan(Screw.Solve(otherPath.Present, otherPath.Present.frame, 0.7f, 0.1f, Vector3.zero, 1), 0.7f);
            otherPath.Advance(0.13f); // Same revision, but a different path.
            Require(!planner.TryCommitCandidate(otherPath, clear) && !otherPlanner.TryCommitCandidate(path, clear),
                "a launch candidate could be committed by the wrong planner or on the wrong path");
            Require(planner.TryCommitCandidate(path, clear) && SameBits(clear.Samples, path.Future)
                && planner.ApexS == clear.ApexS && planner.ApexHeight == clear.ApexHeight
                && planner.RecoveryEnd == clear.RecoveryEnd,
                "clear launch did not publish the exact swept route and stage knots");
            Require(!planner.TryCommitCandidate(path, blocked) && SameBits(clear.Samples, path.Future)
                && SameBits(start, path.Present) && SameBits(past, path.Past) && path.Travelled == travelled,
                "committing launch or rejecting its stale sibling rewrote path history or geometry");
            return "ceiling veto left ordinary travel intact; clear candidate published exactly once";
        }

        static string LaunchReachOptions()
        {
            SwimPath path = NewPath(new Vector3(0f, -0.035f, 0f));
            var tuning = new DolphinJumpSettings { apexHeightBL = 1.12f };
            var planner = new DolphinJumpPlanner(tuning, BodyLength, 0.23f);
            var past = path.Past.ToArray();
            PathPoint Track(float s, Vector3 heading, Vector3 origin)
            {
                Vector3 position = origin + 2.2f * BodyLength * heading;
                position.y = -0.035f;
                return new PathPoint { position = position, frame = Quaternion.LookRotation(heading), weight = 1f };
            }

            bool longer = planner.TryCreateBeginCandidate(path, 0f, Track, 1.12f, out var stretched);
            bool shorter = planner.TryCreateBeginCandidate(path, 0f, Track, out var baseline);
            Require(longer && shorter && path.Future.Count == 0 && SameBits(past, path.Past),
                "previewing launch alternatives committed a path or lost a feasible option");
            float limit = 1.001f / (tuning.minRadiusBL * BodyLength);
            Require(stretched.ApexHeight == baseline.ApexHeight
                && stretched.Sample(stretched.ApexS).Ahead.y == baseline.Sample(baseline.ApexS).Ahead.y
                && stretched.RecoveryTarget.position.z > baseline.RecoveryTarget.position.z + 0.1f
                && stretched.Samples.Concat(baseline.Samples).All(p => p.Curvature <= limit),
                "stretched reach changed height/tangent, did not extend the route or exceeded curvature");
            Require(planner.TryCommitCandidate(path, baseline) && !planner.TryCommitCandidate(path, stretched)
                && SameBits(baseline.Samples, path.Future) && SameBits(past, path.Past),
                "committing the clear base did not invalidate its stretched sibling");
            return $"same exact apex, base/stretched end {baseline.RecoveryTarget.position.z:F3}/{stretched.RecoveryTarget.position.z:F3} m";
        }

        static string SteeringPreview(Api api)
        {
            SwimPath path = NewPath(Vector3.zero);
            var planner = (DolphinJumpPlanner)Started(api, path);
            path.Advance(0.22f);
            var clear = new List<PathPoint>(path.Future);
            var past = new List<PathPoint>(path.Past);
            PathPoint start = path.Present, target = planner.RecoveryTarget;
            Vector3 heading = planner.SteeringHeading;
            float end = planner.RecoveryEnd, apex = planner.ApexS, travelled = path.Travelled;

            DolphinJumpPlanner.RouteCandidate Preview(Vector3 requested)
            {
                Require(planner.TryCreateSteerCandidate(path, requested, 0.3f, out var candidate), "feasible steering proposal was rejected");
                return candidate;
            }
            var blocked = Preview(Vector3.right);
            Require(SameBits(clear, path.Future) && SameBits(heading, planner.SteeringHeading)
                && SameBits(target, planner.RecoveryTarget) && planner.RecoveryEnd == end && planner.ApexS == apex,
                "steering replaced the clear route/state before clearance");
            Require(!clear.Exists(p => p.position.x > 0.05f) && blocked.Samples.Any(p => p.position.x > 0.05f),
                "fixture did not distinguish the obstructed steer from the clear live route");
            Require(SameBits(start, blocked.Start) && SameBits(past, path.Past)
                && SameBits(start, path.Present) && path.Travelled == travelled,
                "steering preview moved the start or changed travelled history");

            var stale = Preview(Vector3.left);
            path.Advance(0.019f);
            var advanced = new List<PathPoint>(path.Future);
            start = path.Present;
            past = new List<PathPoint>(path.Past);
            travelled = path.Travelled;
            Require(!planner.TryCommitCandidate(path, stale) && SameBits(advanced, path.Future)
                && SameBits(start, path.Present) && SameBits(past, path.Past) && path.Travelled == travelled
                && SameBits(heading, planner.SteeringHeading) && SameBits(target, planner.RecoveryTarget)
                && planner.RecoveryEnd == end && planner.ApexS == apex,
                "stale steering committed after Advance or changed the still-clear route/state");

            var approved = Preview(Vector3.left);
            Require(planner.TryCommitCandidate(path, approved) && SameBits(approved.Samples, path.Future)
                && planner.SteeringHeading.x < 0f && SameBits(past, path.Past) && SameBits(start, path.Present)
                && SameBits(planner.SteeringHeading, approved.SteeringHeading)
                && SameBits(planner.RecoveryTarget, approved.RecoveryTarget),
                "clear steering did not install the swept samples, accepted heading and recovery target");
            return "rightward proposal vetoed; stale leftward proposal rejected; fresh leftward route committed";
        }

        static string Determinism(Api api)
        {
            SwimPath a = NewPath(new Vector3(0.1f, -0.2f, 0.3f));
            SwimPath b = NewPath(new Vector3(0.1f, -0.2f, 0.3f));
            object pa = Started(api, a);
            object pb = Started(api, b);
            a.Advance(0.173f);
            b.Advance(0.173f);
            api.Steer(pa, a, new Vector3(0.8f, 0f, 1f), 1f / 60f);
            api.Steer(pb, b, new Vector3(0.8f, 0f, 1f), 1f / 60f);

            Require(SameBits(a.Past, b.Past) && SameBits(a.Future, b.Future) && SameBits(a.Present, b.Present),
                "path samples differ bitwise for identical inputs");
            foreach (string property in new[] { "ApexS", "ApexHeight", "LaunchEnd", "AirborneEnd", "ReentryEnd", "RecoveryEnd" })
                Require(FloatBits(api.Float(pa, property)) == FloatBits(api.Float(pb, property)), $"{property} differs for identical inputs");
            Require(SameBits(api.Vector(pa, "SteeringHeading"), api.Vector(pb, "SteeringHeading")),
                "accepted steering headings differ bitwise");
            return $"{a.Past.Count + 1 + a.Future.Count} PathPoints and all boundaries are bit-identical";
        }

        static string CollisionRejoin(Api api)
        {
            SwimPath path = NewPath(Vector3.zero);
            object planner = Started(api, path);
            path.Advance(0.6f);

            PathPoint beforeContact = path.Present;
            Vector3 actualPosition = beforeContact.position + new Vector3(0.12f, -0.03f, 0.025f);
            Vector3 actualAhead = (beforeContact.Ahead + new Vector3(0.08f, -0.03f, 0f)).normalized;
            PathPoint actual = new PathPoint
            {
                position = actualPosition,
                frame = PathPoint.Facing(actualAhead, false, beforeContact.frame),
                weight = beforeContact.weight,
                roll = beforeContact.roll,
            };
            (actual.frame * Quaternion.Inverse(beforeContact.frame)).ToAngleAxis(out float angle, out Vector3 axis);
            actual.turn = axis * (angle * Mathf.Deg2Rad / Vector3.Distance(beforeContact.position, actual.position));
            RecordContact(path, actual);
            PathPoint contactPresent = path.Present;
            var contactHistory = new List<PathPoint>(path.Past);
            float contactTravelled = path.Travelled;
            Require(SameBits(contactPresent.position, actual.position) && SameBits(contactPresent.frame, actual.frame),
                "caller-recorded actual contact did not become the factual Present");
            bool recordedPreContact = false;
            for (int i = 0; i < contactHistory.Count; i++)
                recordedPreContact |= SameBits(contactHistory[i].position, beforeContact.position);
            Require(recordedPreContact,
                "caller-recorded contact did not retain the pre-contact Present anywhere in history");
            PathPoint safeEntry = new PathPoint
            {
                position = OnSurface(actualPosition + Horizontal(actualAhead) * 2.2f),
                frame = FacingDown(actualAhead, 30f, actual.frame),
                weight = 1f,
            };

            Require(api.TryShorten(planner, path, safeEntry), "feasible collision connector was rejected");

            Require(SameBits(path.Present, contactPresent), "planner snapped Present away from actual displaced chest");
            Require(SameBits(contactHistory, path.Past), "planner rewrote caller-recorded contact history");
            Require(path.Travelled == contactTravelled, "planner changed Travelled while generating the collision connector");
            Require(path.Future.Count > 1, "planner generated no collision-rejoin future");
            PathPoint first = path.Future[0];
            Require(Vector3.Distance(contactPresent.position, first.position) < 1.5f * first.s, "rejoin future does not start at actual chest");
            float limit = 1f / (0.45f * BodyLength);
            float tangentJump = Vector3.Angle(contactPresent.Ahead, first.Ahead);
            Require(tangentJump < 2f, $"rejoin tangent snaps {tangentJump:F3}° at actual chest");
            Vector3 incomingCurvature = CurvatureVector(path.Past[path.Past.Count - 1], contactPresent);
            Vector3 outgoingCurvature = CurvatureVector(contactPresent, first);
            float curvatureJump = Vector3.Distance(incomingCurvature, outgoingCurvature);
            Require(curvatureJump < 0.05f * limit,
                $"Present-to-first-future curvature jumps {curvatureJump:F4}/m (in {V(incomingCurvature)}, out {V(outgoingCurvature)})");

            float connectorEnd = api.Float(planner, "CollisionConnectorEnd");
            float connectorLength = connectorEnd - api.Float(planner, "RouteProgress");
            Require(connectorLength >= 1.8f * BodyLength - 1e-4f,
                $"collision connector is {connectorLength:F4} m, shorter than {1.8f * BodyLength:F4} m");
            Require(connectorEnd <= api.Float(planner, "RecoveryEnd"), "collision connector ends after Recovery");
            float sharpestConnector = MaxGeometricCurvatureFine(path, 0f, connectorLength, 0.001f);
            float sharpestFuture = MaxGeometricCurvature(path, 0f, path.FutureLength);
            Require(sharpestConnector <= limit * 1.02f, $"connector geometric curvature {sharpestConnector:F4}/m exceeds {limit:F4}/m");
            Require(sharpestFuture <= limit * 1.02f, $"generated future geometric curvature {sharpestFuture:F4}/m exceeds {limit:F4}/m");
            PathPoint reachedEntry = path.Sample(connectorLength);
            Require(Vector3.Distance(reachedEntry.position, safeEntry.position) < 1e-4f,
                $"connector end misses safe entry by {Vector3.Distance(reachedEntry.position, safeEntry.position):E2} m");
            Require(FrameError(reachedEntry.frame, safeEntry.frame) < 0.1f,
                $"connector end frame misses by {FrameError(reachedEntry.frame, safeEntry.frame):F3}°");
            float seamCurvature = MaxGeometricCurvatureFine(
                path, Mathf.Max(0f, connectorLength - 0.02f), Mathf.Min(path.FutureLength, connectorLength + 0.02f), 0.001f,
                out float seamAt);
            Require(seamCurvature <= limit * 1.02f,
                $"connector end seam curvature {seamCurvature:F4}/m at {seamAt:F4}/{connectorLength:F4} m exceeds {limit:F4}/m");
            return $"actual chest seam Δκ {curvatureJump:F4}/m; {connectorLength:F3} m connector curvature {sharpestConnector:F3}/m <= {limit:F3}/m";
        }

        static string CollisionEntryTurn(Api api)
        {
            SwimPath path = NewPath(Vector3.zero);
            object planner = Started(api, path);
            path.Advance(0.6f);
            PathPoint before = path.Present;
            PathPoint actual = new PathPoint
            {
                position = before.position + new Vector3(0.08f, -0.02f, 0.02f),
                frame = before.frame,
                weight = before.weight,
            };
            RecordContact(path, actual);
            Vector3 horizontal = Horizontal(actual.Ahead);
            PathPoint safeEntry = new PathPoint
            {
                position = OnSurface(actual.position + horizontal * 2.2f),
                frame = FacingDown(horizontal, 30f, actual.frame),
                turn = Vector3.right * 0.35f,
                weight = 1f,
            };
            Require(api.TryShorten(planner, path, safeEntry), "curved-entry collision route was rejected");
            float progress = api.Float(planner, "RouteProgress");
            float connector = api.Float(planner, "CollisionConnectorEnd") - progress;
            const float H = 0.002f;
            PathPoint beforeEntry = path.Sample(connector - H);
            PathPoint entry = path.Sample(connector);
            PathPoint afterEntry = path.Sample(connector + H);
            Vector3 incoming = CurvatureVector(beforeEntry, entry);
            Vector3 outgoing = CurvatureVector(entry, afterEntry);
            float limit = 1f / (0.45f * BodyLength);
            Require(Vector3.Distance(incoming, outgoing) < 0.05f * limit,
                $"collision recovery discarded 0.35/m entry turn: seam {V(incoming)} -> {V(outgoing)}, Δ {Vector3.Distance(incoming, outgoing):F4}/m");
            PathPoint reentryEnd = path.Sample(api.Float(planner, "ReentryEnd") - progress);
            float depth = entry.position.y - reentryEnd.position.y;
            Require(depth >= 0.35f * BodyLength - 1e-4f,
                $"entry-turn carry reached only {depth:F5} m of configured {0.35f * BodyLength:F5} m depth");
            PathPoint recovery = path.Sample(api.Float(planner, "RecoveryEnd") - progress);
            Require(Mathf.Abs(recovery.position.y) < 1e-4f,
                $"entry-turn carry shifted recovery endpoint off the surface track by {recovery.position.y:F5} m");
            return $"carried 0.35/m entry turn with seam Δκ {Vector3.Distance(incoming, outgoing):F4}/m, minimum depth and exact recovery height";
        }

        static string InfeasibleCollision(Api api)
        {
            SwimPath path = NewPath(Vector3.zero);
            object planner = Started(api, path);
            path.Advance(0.4f);
            PathPoint before = path.Present;
            PathPoint actual = new PathPoint
            {
                position = before.position + before.Ahead * 0.02f,
                frame = before.frame,
                weight = before.weight,
            };
            RecordContact(path, actual);
            PathPoint safeEntry = new PathPoint
            {
                position = OnSurface(actual.position + Horizontal(actual.Ahead) * 0.05f),
                frame = FacingDown(actual.Ahead, 75f, actual.frame),
                weight = 1f,
            };
            PathPoint present = path.Present;
            var past = new List<PathPoint>(path.Past);
            var future = new List<PathPoint>(path.Future);
            float travelled = path.Travelled;
            float recovery = api.Float(planner, "RecoveryEnd");
            float connector = api.Float(planner, "CollisionConnectorEnd");

            Require(!api.TryShorten(planner, path, safeEntry), "infeasible short connector reported success");
            Require(Same(path.Present, present) && Same(path.Past, past) && Same(path.Future, future)
                && path.Travelled == travelled, "failed connector mutated the path");
            Require(api.Float(planner, "RecoveryEnd") == recovery
                && api.Float(planner, "CollisionConnectorEnd") == connector,
                "failed connector mutated planner boundaries");
            return "over-curved, too-short connector rejected without mutation";
        }

        static string CollisionRouteOwnership(Api api)
        {
            SwimPath path = NewPath(Vector3.zero);
            object planner = Started(api, path);
            path.Advance(api.Float(planner, "LaunchEnd") + 0.08f);
            PathPoint before = path.Present;
            PathPoint actual = new PathPoint
            {
                position = before.position + new Vector3(0.06f, -0.02f, 0.03f),
                frame = PathPoint.Facing((before.Ahead + new Vector3(0.03f, -0.02f, 0f)).normalized, false, before.frame),
                weight = before.weight,
            };
            RecordContact(path, actual);
            float at = api.Float(planner, "RouteProgress");
            string stageBefore = api.Stage(planner, at);
            Vector3 horizontal = Vector3.ProjectOnPlane(actual.Ahead, Vector3.up).normalized;
            PathPoint safeEntry = new PathPoint
            {
                position = OnSurface(actual.position + horizontal * 2.2f),
                frame = FacingDown(horizontal, 30f, actual.frame),
                weight = 1f,
            };
            Require(api.TryShorten(planner, path, safeEntry), "feasible late collision route was rejected");
            string stageAfter = api.Stage(planner, at);
            Require(StageRank(stageAfter) >= StageRank(stageBefore),
                $"collision rewound stage {stageBefore} -> {stageAfter}");
            var route = new List<PathPoint>(path.Future);
            float protectedLength = ((DolphinJumpPlanner)planner).CollisionConnectorEnd - at;
            api.Steer(planner, path, Vector3.right, 1f);
            for (int i = 0; i < route.Count && route[i].s <= protectedLength; i++)
                Require(SameBits(route[i], path.Future[i]), "Steer rewrote the approved collision connector");
            Require(((DolphinJumpPlanner)planner).ApexAbandoned, "steering restored the abandoned apex");
            return $"stage stayed {stageBefore}->{stageAfter}; steering could not modify the approved connector";
        }

        static string HistoricalStages(Api api)
        {
            SwimPath path = NewPath(Vector3.zero);
            object planner = Started(api, path);
            float launch = api.Float(planner, "LaunchEnd");
            float[] crossed = { 0.5f * launch, launch + 0.03f, launch + 0.07f };
            string[] before = Array.ConvertAll(crossed, at => api.Stage(planner, at));
            path.Advance(launch + 0.12f);
            PathPoint actual = new PathPoint
            {
                position = path.Present.position + new Vector3(0.04f, -0.015f, 0.03f),
                frame = PathPoint.Facing((path.Present.Ahead + new Vector3(0.02f, -0.01f, 0f)).normalized, false, path.Present.frame),
                weight = path.Present.weight,
            };
            RecordContact(path, actual);
            Vector3 horizontal = Vector3.ProjectOnPlane(actual.Ahead, Vector3.up).normalized;
            PathPoint safeEntry = new PathPoint
            {
                position = OnSurface(actual.position + horizontal * 2.1f),
                frame = FacingDown(horizontal, 28f, actual.frame),
                weight = 1f,
            };
            Require(api.TryShorten(planner, path, safeEntry), "historical-stage collision route was rejected");
            for (int i = 0; i < crossed.Length; i++)
                Require(api.Stage(planner, crossed[i]) == before[i],
                    $"crossed stage at {crossed[i]:F3} m changed {before[i]} -> {api.Stage(planner, crossed[i])}");
            return $"preserved {string.Join(", ", before)} for three crossed distances";
        }

        static string RepeatedReroutes(Api api)
        {
            SwimPath path = NewPath(Vector3.zero);
            object planner = Started(api, path);
            float originalApex = api.Float(planner, "ApexS");
            path.Advance(0.22f);
            PathPoint now = path.Present;
            Vector3 horizontal = Horizontal(now.Ahead);
            PathPoint earlyEntry = new PathPoint
            {
                position = OnSurface(now.position + horizontal * 1.35f),
                frame = FacingDown(horizontal, 28f, now.frame),
                weight = 1f,
            };
            Require(api.TryShorten(planner, path, earlyEntry), "first early-entry reroute was rejected");
            Require(api.Bool(planner, "ApexAbandoned"), "first reroute did not abandon the apex");
            float historicalAt = api.Float(planner, "LaunchEnd") + 0.04f;
            string historicalStage = api.Stage(planner, historicalAt);
            Require(historicalStage == "Airborne",
                $"first reroute fixture stage is {historicalStage}, expected Airborne");

            float secondAt = historicalAt + 0.06f;
            Require(path.Travelled + path.FutureLength > secondAt,
                $"first reroute ends at {path.Travelled + path.FutureLength:F3}, before second contact {secondAt:F3}");
            path.Advance(secondAt - path.Travelled);
            PathPoint beforeContact = path.Present;
            PathPoint actual = new PathPoint
            {
                position = beforeContact.position + new Vector3(0.04f, -0.015f, 0.02f),
                frame = beforeContact.frame,
                weight = beforeContact.weight,
            };
            RecordContact(path, actual);
            horizontal = Horizontal(actual.Ahead);
            PathPoint safeEntry = new PathPoint
            {
                position = OnSurface(actual.position + horizontal * 0.50f),
                frame = FacingDown(horizontal, 28f, actual.frame),
                weight = 1f,
            };
            Require(api.TryShorten(planner, path, safeEntry), "second collision reroute was rejected");
            Require(api.Stage(planner, historicalAt) == historicalStage,
                $"second reroute changed crossed stage at {historicalAt:F3} m from {historicalStage} to {api.Stage(planner, historicalAt)}");
            Require(api.Bool(planner, "ApexAbandoned"),
                $"second reroute after original apex {originalApex:F3} m cleared ApexAbandoned");
            return $"retained {historicalStage} at {historicalAt:F3} m and latched abandonment of the {originalApex:F3} m apex";
        }

        static string ShortenedEntry(Api api)
        {
            SwimPath path = NewPath(Vector3.zero);
            object planner = Started(api, path);
            float originalApex = api.Float(planner, "ApexS");
            float originalEnd = api.Float(planner, "RecoveryEnd");
            float apexHeight = api.Float(planner, "ApexHeight");
            path.Advance(0.22f);
            PathPoint now = path.Present;
            var past = new List<PathPoint>(path.Past);
            float travelled = path.Travelled;
            Vector3 horizontal = Vector3.ProjectOnPlane(now.Ahead, Vector3.up).normalized;
            PathPoint safeEntry = new PathPoint
            {
                position = OnSurface(now.position + horizontal * 1.35f),
                frame = FacingDown(horizontal, 28f, now.frame),
                weight = 1f,
            };

            Require(api.TryShorten(planner, path, safeEntry), "feasible safe-entry fallback was rejected");

            Require(Same(path.Present, now), "safe-entry fallback moved Present");
            Require(Same(path.Past, past), "safe-entry fallback rewrote Past");
            Require(path.Travelled == travelled, "safe-entry fallback changed Travelled");
            Require(api.Bool(planner, "ApexAbandoned"), "fallback did not mark the unvisited apex abandoned");
            Require(api.Float(planner, "AirborneEnd") < originalApex, "fallback did not enter before the original apex");
            Require(api.Float(planner, "RecoveryEnd") < originalEnd, "fallback did not shorten the unsafe route");
            float highest = path.Present.position.y;
            foreach (PathPoint point in path.Future) highest = Mathf.Max(highest, point.position.y);
            Require(highest < apexHeight - 1e-3f, "fallback still visits the abandoned apex");
            float entryAt = api.Float(planner, "AirborneEnd") - path.Travelled;
            Require(entryAt > 0f, "safe entry is not in the future");
            PathPoint reached = path.Sample(entryAt);
            Require(Vector3.Distance(reached.position, safeEntry.position) < 1e-3f,
                $"fallback misses supplied entry by {Vector3.Distance(reached.position, safeEntry.position):E2} m");
            Require(FrameError(reached.frame, safeEntry.frame) < 0.25f,
                $"fallback entry frame differs by {FrameError(reached.frame, safeEntry.frame):F3}°");
            Require(reached.Ahead.y < -0.1f, $"safe entry tangent is not downward ({reached.Ahead.y:F3})");

            float positionSpan, tangentJump;
            MeasureContinuity(path, out positionSpan, out tangentJump,
                api.Float(planner, "AirborneEnd") - travelled,
                api.Float(planner, "ReentryEnd") - travelled);
            Require(positionSpan < 0.00625f, $"fallback boundary position span is {positionSpan:E2} m");
            Require(tangentJump < 1.5f, $"fallback boundary tangent changes {tangentJump:F3}°");
            Require(Vector3.Distance(now.position, path.Future[0].position) < 1.5f * path.Future[0].s,
                "fallback future does not start continuously at Present");
            Require(Vector3.Angle(now.Ahead, path.Future[0].Ahead) < 1f, "fallback tangent jumps at Present");
            float limit = 1f / (0.45f * BodyLength);
            float sharpest = MaxGeometricCurvature(path, 0f, path.FutureLength);
            Require(sharpest <= limit * 1.02f, $"fallback geometric curvature {sharpest:F4}/m exceeds {limit:F4}/m");
            return $"reaches supplied early entry within {Vector3.Distance(reached.position, safeEntry.position):E2} m; curvature {sharpest:F3}/m";
        }

        static string BoundarySamples(Api api)
        {
            object settings = api.NewSettings();
            api.SetFloat(settings, "launchLengthBL", 1.40000625f); // 1.120005 m: deliberately near the 1 cm grid.
            SwimPath path = NewPath(Vector3.zero);
            object planner = api.NewPlanner(settings);
            Require(api.Begin(planner, path), "near-grid feasible jump was rejected");
            float launch = api.Float(planner, "LaunchEnd");
            float nearest = float.PositiveInfinity;
            float smallest = float.PositiveInfinity;
            for (int i = 0; i < path.Future.Count; i++)
            {
                nearest = Mathf.Min(nearest, Mathf.Abs(path.Future[i].s - launch));
                if (i > 0) smallest = Mathf.Min(smallest, path.Future[i].s - path.Future[i - 1].s);
            }
            Require(nearest < 1e-7f, $"exact launch knot is absent by {nearest:E2} m");
            Require(smallest >= 1e-4f, $"near-duplicate future samples are only {smallest:E2} m apart");
            return $"exact boundary retained; nearest distinct samples are {smallest:E2} m apart";
        }

        static string FineGeometry(Api api)
        {
            object settings = api.NewSettings();
            api.SetFloat(settings, "launchLengthBL", 1.40000625f);
            SwimPath path = NewPath(Vector3.zero);
            object planner = api.NewPlanner(settings);
            Require(api.Begin(planner, path), "fine-geometry baseline was rejected");
            float limit = 1f / (0.45f * BodyLength);
            const float Fine = 0.002f;
            float firstSeam = MaxGeometricCurvatureFine(path, 0f, Mathf.Min(0.03f, path.FutureLength), Fine);
            Require(firstSeam <= limit * 1.02f,
                $"Present-to-first interpolation curvature {firstSeam:F4}/m exceeds {limit:F4}/m");
            float worstKnot = 0f, worstAt = 0f;
            string worstName = null;
            foreach (string property in new[] { "LaunchEnd", "ApexS", "AirborneEnd", "ReentryEnd", "RecoveryEnd" })
            {
                float knot = api.Float(planner, property);
                float local = MaxGeometricCurvatureFine(
                    path, Mathf.Max(0f, knot - 0.02f), Mathf.Min(path.FutureLength, knot + 0.02f), Fine, out float localAt);
                if (local <= worstKnot) continue;
                worstKnot = local;
                worstAt = localAt;
                worstName = property;
            }
            Require(worstKnot <= limit * 1.02f,
                $"fine interpolation curvature around {worstName} at {worstAt:F4} m is {worstKnot:F4}/m ({FineDetail(path, worstAt, Fine)}), limit {limit:F4}/m");
            return $"Present seam {firstSeam:F3}/m; sharpest fine knot {worstKnot:F3}/m";
        }

        static string SubEpsilonApexAdvance(Api api)
        {
            const float SmallBody = 0.1f;
            const float Before = 0.48e-7f;
            const float Budget = 0.031f;
            SwimPath path = NewPath(Vector3.zero);
            object planner = Started(api, path, SmallBody);
            float apex = api.Float(planner, "ApexS");
            PathPoint expectedApex = path.Sample(apex);
            path.Advance(apex - Before);
            float[] steps = api.SplitAdvance(planner, path, Budget);
            float sum = 0f;
            bool exact = false;
            for (int i = 0; i < steps.Length; i++)
            {
                sum += steps[i];
                path.Advance(steps[i]);
                if (FloatBits(path.Travelled) != FloatBits(apex)) continue;
                exact = true;
                Require(SameBits(path.Present.position, expectedApex.position)
                    && SameBits(path.Present.frame, expectedApex.frame)
                    && SameBits(path.Present.turn, expectedApex.turn),
                    $"sub-epsilon traversal reached ApexS but not the bit-exact apex PathPoint (position delta {Vector3.Distance(path.Present.position, expectedApex.position):E2} m, frame {FrameError(path.Present.frame, expectedApex.frame):E2}°)");
                Require(Mathf.Abs(path.Present.position.y - api.Float(planner, "ApexHeight")) < 1e-5f,
                    $"sub-epsilon knot reached Travelled bits but Present missed apex height by {path.Present.position.y - api.Float(planner, "ApexHeight"):E2} m");
                Require(Mathf.Abs(path.Present.Ahead.y) < 1e-4f,
                    $"sub-epsilon knot Present tangent y is {path.Present.Ahead.y:E2}");
            }
            Require(exact, $"split did not expose exact apex from {Before * 1e6:F3} µm before it");
            Require(Mathf.Abs(sum - Budget) < 1e-8f,
                $"sub-epsilon split lost {Budget - sum:E2} m of its budget");
            return $"landed exactly from {Before * 1e6:F3} µm before apex and retained {Budget:F3} m budget";
        }

        static string FalseApexCounterexample(Api api)
        {
            const float Pitch = 10.53f, PitchRate = -0.253f;
            Quaternion frame = Quaternion.AngleAxis(-Pitch, Vector3.right);
            SwimPath path = NewPath(Vector3.back * 0.137f);
            var supplied = new PathPoint { s = 0.137f, position = Vector3.zero, frame = frame,
                turn = -PitchRate * Vector3.right, weight = 1f };
            typeof(SwimPath).GetMethod("ReplaceFuture", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(path, new object[] { new[] { supplied } });
            path.Advance(supplied.s);
            Require(SameBits(path.Present.turn, supplied.turn), "counterexample did not retain the specified incoming turn");
            object settings = api.NewSettings();
            api.SetFloat(settings, "apexHeightBL", 0.08f);
            object planner = api.NewPlanner(settings);
            if (api.Begin(planner, path))
            {
                float highest = path.Present.position.y, highestAt = 0f;
                for (float s = 0f; s < path.FutureLength; s += 0.001f)
                {
                    float y = path.Sample(s).position.y;
                    if (y > highest) { highest = y; highestAt = s; }
                }
                throw new InvalidOperationException($"accepted an infeasible low target: actual maximum {highest:F6} m at {highestAt:F4} m, declared {api.Float(planner, "ApexHeight"):F6} m at {api.Float(planner, "ApexS"):F4} m");
            }
            return "rejected the rising seam instead of publishing an earlier, higher crest";
        }

        static string SteerNearApex(Api api)
        {
            SwimPath path = NewPath(Vector3.zero);
            object planner = Started(api, path);
            float apex = api.Float(planner, "ApexS");
            PathPoint oldApex = path.Sample(apex);
            path.Advance(apex - 0.5e-6f);
            float toApex = apex - path.Travelled;
            Require(toApex > 0f && toApex < 1e-6f, $"not within 1 µm of apex ({toApex:E2} m)");
            var past = new List<PathPoint>(path.Past);
            Require(api.TrySteer(planner, path, Vector3.right, FixedDeltaTime), "feasible near-apex steering was rejected");
            Require(SameBits(past, path.Past), "replanning near apex rewrote history");
            Require(path.Future[0].s == toApex, $"steering dropped the exact apex knot {toApex:E2} m ahead; first knot is {path.Future[0].s:E2} m away");
            Require(SameBits(path.Future[0].position, oldApex.position) && SameBits(path.Future[0].frame, oldApex.frame),
                "steering changed the already-frozen near apex");
            path.Advance(api.SplitAdvance(planner, path, 0.03f)[0]);
            Require(SameBits(path.Present.position, oldApex.position) && SameBits(path.Present.frame, oldApex.frame),
                "the exact apex was not actually traversed");
            return $"retained and traversed the exact {toApex * 1e6:F2} µm knot";
        }

        // A deterministic ordinary track. The horizontal reference is local to the recovery start; the wave
        // advances in absolute metres from the original swim origin, independent of the jump's changing length.
        static PathPoint WaveTarget(float travelled, Vector3 heading, Vector3 origin, float surface)
        {
            float phase = 0.37f + 2.4f * travelled;
            float slope = -0.048f * Mathf.Sin(phase);
            Vector3 ahead = (heading + slope * Vector3.up).normalized;
            Vector3 axis = Vector3.Cross(Vector3.up, heading);
            float roll = 7f + 3f * Mathf.Sin(phase);
            Vector3 position = origin + 2.25f * heading;
            position.y = surface - 0.045f + 0.02f * Mathf.Cos(phase);
            return new PathPoint
            {
                position = position,
                frame = PathPoint.Facing(ahead, false, Quaternion.identity) * Quaternion.AngleAxis(roll, Vector3.forward),
                turn = axis * (0.1152f * Mathf.Cos(phase) / Mathf.Pow(1f + slope * slope, 1.5f))
                    + ahead * (7.2f * Mathf.Deg2Rad * Mathf.Cos(phase)),
                weight = 0.78f,
                roll = roll,
            };
        }

        static string WaterAndPhase(Api api)
        {
            const float Surface = 1.7f;
            SwimPath path = NewPath(new Vector3(0.2f, Surface - 0.18f, -0.14f));
            path.Advance(0.61f);
            object planner = api.NewPlanner(api.NewSettings());
            Require(api.Begin(planner, path, Surface, (s, heading, origin) => WaveTarget(s, heading, origin, Surface)),
                "feasible water-relative wave jump was rejected");
            CheckWaterAndTrack(api, planner, path, Surface);
            path.Advance(0.35f);
            Require(api.TrySteer(planner, path, Vector3.right, 0.2f), "feasible synthetic-wave steering was rejected");
            CheckWaterAndTrack(api, planner, path, Surface);
            return "after launch and after steering, crossed water descending, reached exact depth, and matched phase-dependent position/frame/turn";
        }

        static void CheckWaterAndTrack(Api api, object planner, SwimPath path, float surface)
        {
            float sinceLaunch = api.Float(planner, "RouteProgress");
            float crossing = api.Float(planner, "AirborneEnd") - sinceLaunch;
            float recovery = api.Float(planner, "ReentryEnd") - sinceLaunch;
            // The local knot is authoritative when subtracting two public float accumulators would
            // put the probe a fraction of a micrometre onto SwimPath's straight extrapolation.
            float end = path.FutureLength;
            Require(Mathf.Abs(end - (api.Float(planner, "RecoveryEnd") - sinceLaunch)) < 1e-6f,
                "reported RecoveryEnd diverged from the actual handoff knot");
            PathPoint water = path.Sample(crossing);
            PathPoint deep = path.Sample(recovery);
            Require(Mathf.Abs(water.position.y - surface) < 1e-5f && water.Ahead.y < -0.1f,
                $"Reentry starts at {water.position.y:F6} m with tangent y={water.Ahead.y:F3}; surface is {surface:F6} m");
            Require(path.Sample(crossing - 0.002f).position.y > surface && path.Sample(crossing + 0.002f).position.y < surface,
                "Reentry does not straddle the descending water crossing");
            Require(surface - deep.position.y >= 0.35f * BodyLength - 1e-5f,
                $"Recovery started before the configured water-relative depth ({surface - deep.position.y:F6} m)");
            PathPoint expected = api.Point(planner, "RecoveryTarget");
            AssertTrackSeam(expected, path.Sample(end), path.Sample(end - 0.002f));
        }

        static void AssertTrackSeam(PathPoint expected, PathPoint end, PathPoint before)
        {
            Require(Vector3.Distance(expected.position, end.position) < 1e-5f
                && FrameError(expected.frame, end.frame) < 0.02f
                && Vector3.Distance(expected.turn, end.turn) < 1e-4f,
                $"recovery did not match track at final cumulative distance: position Δ {Vector3.Distance(expected.position, end.position):E2}, frame Δ {FrameError(expected.frame, end.frame):E2}°, turn Δ {Vector3.Distance(expected.turn, end.turn):E2}/m");
            Require(Mathf.Abs(Vector3.Distance(end.position, before.position) / 0.002f - 1f) < 0.01f
                && FrameError(before.frame, end.frame) < 0.12f
                && Vector3.Distance(before.turn, end.turn) < 0.08f,
                "recovery snapped to the phase endpoint");
        }

        static string SmoothYawEnvelope(Api api)
        {
            object settings = api.NewSettings();
            api.SetFloat(settings, "steerRateDeg", 180f);
            SwimPath path = NewPath(Vector3.zero);
            object planner = api.NewPlanner(settings);
            Require(api.Begin(planner, path), "envelope fixture did not begin");
            Require(api.TrySteer(planner, path, Vector3.right, 1f), "initial yaw to the limit was rejected");
            float activeAt = 0f, largest = 0f;
            foreach (PathPoint point in path.Future)
            {
                float heading = Vector3.SignedAngle(Vector3.forward, Horizontal(point.Ahead), Vector3.up);
                if (heading < 8f || heading > 18f || point.turn.y <= largest) continue;
                activeAt = point.s;
                largest = point.turn.y;
            }
            Require(largest > 0.15f, "fixture did not carry active yaw toward the envelope");
            path.Advance(activeAt);
            Require(api.TrySteer(planner, path, Vector3.left, 0.01f), "slight reversal from active yaw was rejected");
            float worstJump = 0f, maxYaw = 0f;
            const float H = 0.004f;
            Vector3 beforeTurn = CurvatureVector(path.Present, path.Sample(H));
            for (float s = H; s < 1.5f; s += H)
            {
                PathPoint point = path.Sample(s), next = path.Sample(s + H);
                Vector3 afterTurn = CurvatureVector(point, next);
                worstJump = Mathf.Max(worstJump, Mathf.Abs(afterTurn.y - beforeTurn.y));
                beforeTurn = afterTurn;
                maxYaw = Mathf.Max(maxYaw, Mathf.Abs(Vector3.SignedAngle(Vector3.forward, Horizontal(point.Ahead), Vector3.up)));
            }
            Require(maxYaw <= 22.01f && maxYaw >= 19f, $"fixture did not exercise the 22° envelope (went to {maxYaw:F3}°)");
            Require(worstJump < 0.11f, $"yaw curvature jumped {worstJump:F4}/m over 4 mm near the envelope");
            return $"reached {maxYaw:F3}° with maximum 4 mm yaw-curvature change {worstJump:F4}/m";
        }

        static string CollisionPreview(Api api)
        {
            const float Surface = -0.04f;
            SwimPath path = NewPath(new Vector3(0f, Surface - 0.10f, 0f));
            var planner = new DolphinJumpPlanner(new DolphinJumpSettings(), BodyLength, 0.37f);
            Require(BeginFixture(planner, path, Surface, (s, heading, origin) => WaveTarget(s, heading, origin, Surface)), "rejoin fixture did not begin");
            float anchor = planner.ApexS - 0.38f;
            PathPoint originalJoin = path.Sample(anchor);
            PathPoint originalLater = path.Sample(anchor + 0.12f);
            path.Advance(0.38f);
            Require(planner.TryCreateSteerCandidate(path, Vector3.right, 0.3f, out var unswept),
                "feasible steer needed for contact invalidation was rejected");
            PathPoint contact = path.Present;
            contact.turn = contact.turnChange = Vector3.zero;
            PathPoint backwards = contact;
            backwards.position -= 0.016f * contact.Ahead;
            contact.position += 0.025f * Vector3.right + 0.01f * contact.Ahead;
            RecordContact(path, backwards, contact);
            Require(!planner.TryCommitCandidate(path, unswept) && path.Future.Count == 0,
                "recording actual contact did not expire the earlier steering candidate");
            var past = new List<PathPoint>(path.Past);
            var future = new List<PathPoint>(path.Future);
            float oldEnd = planner.RecoveryEnd;
            const float RemainingBlend = 0.35f;
            Quaternion carried = Quaternion.AngleAxis(4f, Vector3.up) * path.Present.frame;
            Require(planner.TryCreateRejoinCandidate(path, anchor, RemainingBlend, carried, out var candidate),
                "rejoin candidate rejected fixture");
            float connector = candidate.CollisionConnectorEnd - planner.RouteProgress;
            Require(connector >= 1.8f * BodyLength && connector > RemainingBlend, $"rejoin connector too short ({connector:F4} m)");
            PathPoint blended = candidate.Sample(candidate.ContactBlendEnd - planner.RouteProgress);
            Require(FrameError(blended.frame, carried) < 0.03f, "outstanding contact frame was not transported before rejoin");
            Require(FrameError(candidate.Sample(0.001f).frame, path.Present.frame) < 0.3f,
                "candidate snapped to the pending contact correction");
            PathPoint join = candidate.Sample(connector);
            PathPoint later = candidate.Sample(connector + 0.12f);
            Require(Vector3.Distance(join.position, originalJoin.position) < 2e-5f
                && FrameError(join.frame, originalJoin.frame) < 0.03f
                && Vector3.Distance(join.turn, originalJoin.turn) < 1e-4f,
                "candidate did not rejoin original position/frame/turn");
            Require(Vector3.Distance(later.position, originalLater.position) < 2e-5f, "candidate discarded the remaining original route");
            Require(!candidate.ApexAbandoned
                && Mathf.Abs(candidate.Sample(candidate.ApexS - planner.RouteProgress).position.y - planner.ApexHeight) < 1e-5f,
                "rejoin discarded a feasible unvisited apex");
            Require(SameBits(past, path.Past) && SameBits(future, path.Future) && planner.RecoveryEnd == oldEnd,
                "candidate creation changed the live route before clearance");
            Require(candidate.Samples.Count > 20, "no sweepable samples");
            Require(planner.TryCommitCandidate(path, candidate), "validated connector could not be committed");
            Require(SameBits(past, path.Past) && SameBits(candidate.Samples, path.Future),
                "commit changed history or geometry tested by the sweep");
            CheckWaterAndTrack(api, planner, path, Surface);
            return $"recorded backwards contact, expired the steer, rejoined {connector:F3} m ahead and committed the swept samples";
        }

        static string SafeEntryPreview(Api api)
        {
            const float Surface = 0.09f;
            SwimPath path = NewPath(new Vector3(0f, Surface - 0.04f, 0f));
            var planner = new DolphinJumpPlanner(new DolphinJumpSettings(), BodyLength, 0.37f);
            Require(BeginFixture(planner, path, Surface, (s, heading, origin) => WaveTarget(s, heading, origin, Surface)), "safe-entry fixture did not begin");
            path.Advance(0.83f);
            var past = new List<PathPoint>(path.Past);
            var future = new List<PathPoint>(path.Future);
            float oldEnd = planner.RecoveryEnd;
            PathPoint entry = new PathPoint { position = new Vector3(0.06f, Surface, path.Present.position.z + 1.4f),
                frame = FacingDown(Vector3.forward, 30f, path.Present.frame), turn = Vector3.right * 0.25f, weight = 1f };
            Require(planner.TryCreateSafeEntryCandidate(path, entry, 0f, default, out var candidate), "safe-entry candidate rejected fixture");
            Require(candidate.ApexAbandoned, "safe entry did not abandon the unvisited apex");
            Require(candidate.RecoveryEnd < oldEnd, "safe entry did not shorten the route");
            Require(SameBits(past, path.Past) && SameBits(future, path.Future) && planner.RecoveryEnd == oldEnd,
                "uncommitted safe-entry candidate mutated live state");
            Require(planner.TryCreateSafeEntryCandidate(path, entry, 0f, default, out var stale), "sibling candidate rejected fixture");
            Require(planner.TryCommitCandidate(path, candidate), "feasible shortened entry could not be committed");
            Require(!planner.TryCommitCandidate(path, stale), "sibling collision candidate was committable after the route changed");
            Require(SameBits(candidate.Samples, path.Future),
                "failed stale commit changed the route");
            CheckWaterAndTrack(api, planner, path, Surface);
            var shortened = new List<PathPoint>(path.Future);
            if (planner.TryCreateSteerCandidate(path, Vector3.right, 0.1f, out var turn))
            {
                Require(turn.ApexAbandoned && turn.LaunchEnd == candidate.LaunchEnd
                    && turn.AirborneEnd == candidate.AirborneEnd,
                    "steering the shortened route revived its apex or changed a factual flight knot");
                bool deepestPassed = candidate.ReentryEnd <= planner.RouteProgress + 1e-5f;
                Require(deepestPassed ? turn.ReentryEnd == candidate.ReentryEnd
                        : turn.ReentryEnd > planner.RouteProgress && turn.ReentryEnd < turn.RecoveryEnd,
                    "steering did not preserve a passed minimum or refit an untravelled minimum");
                Require(planner.TryCommitCandidate(path, turn), "dynamic shortened-route steer did not commit");
            }
            else Require(SameBits(shortened, path.Future) && planner.ApexAbandoned,
                "rejected shortened-route steer changed the last clear route or revived its apex");
            CheckWaterAndTrack(api, planner, path, Surface);
            return "retargeted or retained the early-entry route without reviving the abandoned apex";
        }

        static string SteeringAfterRejoin(Api api)
        {
            const float Surface = 0.16f;
            SwimPath path = NewPath(new Vector3(0f, Surface - 0.1f, 0f));
            var settings = new DolphinJumpSettings();
            var planner = new DolphinJumpPlanner(settings, BodyLength, 0.37f);
            Require(BeginFixture(planner, path, Surface, (s, h, o) => WaveTarget(s, h, o, Surface)), "fixture did not launch");
            path.Advance(0.38f);
            PathPoint contact = path.Present;
            contact.position += 0.018f * Vector3.right + 0.004f * contact.Ahead;
            contact.turn = contact.turnChange = Vector3.zero;
            RecordContact(path, contact);
            float at = planner.RouteProgress, travelled = path.Travelled;
            Require(planner.TryCreateRejoinCandidate(path, planner.ApexS, 0f, default, out var join)
                && planner.TryCommitCandidate(path, join), "fixture did not commit a collision route");
            var history = new List<PathPoint>(path.Past);
            var route = new List<PathPoint>(path.Future);
            var progressStage = planner.StageAt(at);
            Require(planner.TryCreateSteerCandidate(path, Vector3.right, 0.2f, out var steer),
                "a clear rate-limited turn after the rejoin was disabled");
            Require(SameBits(route, path.Future) && SameBits(history, path.Past) && planner.RouteProgress == at
                && path.Travelled == travelled, "preview wrote the live route or its clocks");
            float protectedLength = join.CollisionConnectorEnd - at;
            for (int i = 0; i < route.Count && route[i].s <= protectedLength; i++)
                Require(SameBits(route[i], steer.Samples[i]), "steering removed part of the committed connector");
            Require(steer.ApexS == join.ApexS && steer.ApexHeight == join.ApexHeight && !steer.ApexAbandoned
                && steer.AirborneEnd == join.AirborneEnd && steer.ReentryEnd == join.ReentryEnd,
                "steering changed geometric stage stations");
            float accepted = Vector3.Angle(Vector3.forward, steer.SteeringHeading);
            Require(accepted > 2f && accepted <= settings.steerRateDeg * 0.2f + 0.01f
                && Vector3.Distance(steer.RecoveryTarget.position, join.RecoveryTarget.position) > 0.04f,
                "the successor did not apply a bounded geometric turn");
            PathPoint oldEntry = join.Sample(join.AirborneEnd - at);
            PathPoint entry = steer.Sample(steer.AirborneEnd - at);
            Require(Vector3.Angle(Horizontal(oldEntry.Ahead), Horizontal(entry.Ahead)) > 2f
                && Mathf.Abs(oldEntry.Ahead.y - entry.Ahead.y) < 1e-5f,
                "the post-connector approach did not steer before entry or changed its entry pitch");
            Require(planner.TryCommitCandidate(path, steer) && planner.StageAt(at) == progressStage
                && SameBits(history, path.Past), "the cleared candidate rewound a stage or changed history");
            CheckWaterAndTrack(api, planner, path, Surface);
            return $"turned {accepted:F2}° without modifying the connector or rephasing the water handoff";
        }

        static string RecoverySteeringEnvelope()
        {
            const float Surface = 0.12f, Limit = 22f;
            var results = new List<string>();
            float worstCurvature = 0f;
            foreach (bool reverse in new[] { false, true })
            {
                SwimPath path = NewPath(new Vector3(0f, Surface - 0.08f, 0f));
                var settings = new DolphinJumpSettings { steerAngleDeg = Limit, steerRateDeg = 360f, rejoinLengthBL = 0.3f };
                var planner = new DolphinJumpPlanner(settings, BodyLength, 0.37f);
                Require(BeginFixture(planner, path, Surface, (s, h, o) => WaveTarget(s, h, o, Surface)), "yaw fixture did not launch");
                if (reverse)
                {
                    Vector3 toward = Quaternion.AngleAxis(13f, Vector3.up) * Vector3.forward;
                    Require(planner.TryCreateSteerCandidate(path, toward, 1f, out var turn)
                        && planner.TryCommitCandidate(path, turn), "could not set up the incoming turn before its reversal");
                }
                path.Advance(planner.ReentryEnd + 0.11f);
                path.RecordContactMotion(Array.Empty<PathPoint>());
                Require(planner.TryCreateRejoinCandidate(path, planner.ReentryEnd + 0.43f, 0f, default, out var join)
                    && planner.TryCommitCandidate(path, join), "could not commit the wet collision connector");
                var before = path.Future.ToArray();
                Vector3 heading = planner.SteeringHeading;
                float progress = planner.RouteProgress, travelled = path.Travelled;
                if (planner.TryCreateSteerCandidate(path, reverse ? Vector3.left : Vector3.right, 1f, out var candidate))
                {
                    float max = candidate.Samples.Max(p => p.Curvature);
                    float end = Vector3.SignedAngle(Vector3.forward,
                        Horizontal(candidate.RecoveryTarget.Ahead), Vector3.up);
                    worstCurvature = Mathf.Max(worstCurvature, max);
                    Require(Mathf.Abs(Mathf.DeltaAngle(end, reverse ? -90f : 90f)) < 0.1f,
                        $"recovery endpoint faced {end:F2}°");
                    results.Add($"{(reverse ? "reversal" : "maximum")}: {end:F1}°, κ {max:F3}/m");
                }
                else
                    results.Add($"{(reverse ? "reversal" : "maximum")}: vetoed");
                Require(SameBits(before, path.Future) && SameBits(heading, planner.SteeringHeading) && path.Travelled == travelled
                    && planner.RouteProgress == progress && planner.StageAt(progress) == DolphinJumpStage.Recovery,
                    "a recovery preview modified the clear path, heading, or stage");
            }
            string report = string.Join("; ", results);
            Require(worstCurvature <= 1.001f / (0.45f * BodyLength),
                $"a generated recovery exceeded its curvature bound; {report}");
            return report;
        }

        static string ContactIsNotProgress()
        {
            SwimPath path = NewPath(Vector3.zero);
            // Isolate the route clock from the change in recovery wave phase.
            var planner = (DolphinJumpPlanner)Started(new Api(), path);
            path.Advance(0.22f);
            PathPoint start = path.Present, excursion = start;
            excursion.position -= planner.AirborneEnd * start.Ahead;
            path.RecordContactMotion(new[] { excursion, start });
            Require(path.Travelled > planner.AirborneEnd && path.Present.position == start.position && path.Future.Count == 0,
                "fixture did not record a zero-net excursion longer than the unvisited crossing");
            Vector3 heading = Horizontal(start.Ahead);
            var entry = new PathPoint
            {
                position = OnSurface(start.position + heading * 1.35f),
                frame = FacingDown(heading, 28f, start.frame),
                weight = 1f,
            };
            Require(planner.TryCreateSafeEntryCandidate(path, entry, 0f, default, out var candidate),
                "the solver treated the unvisited crossing as already passed");
            Require(candidate.ApexAbandoned && candidate.AirborneEnd < path.Travelled,
                "the solver did not identify the apex as unvisited");
            return $"factual arc {path.Travelled:F3} m, forward route 0.22 m; early entry still available";
        }

        static string CrossingRejoin(Api api)
        {
            const float Surface = 0.13f;
            SwimPath path = NewPath(new Vector3(0f, Surface - 0.10f, 0f));
            var planner = new DolphinJumpPlanner(new DolphinJumpSettings(), BodyLength, 0.37f);
            Require(BeginFixture(planner, path, Surface, (s, heading, origin) => WaveTarget(s, heading, origin, Surface)), "crossing rejoin fixture did not begin");
            float apex = planner.ApexS;
            float joinAt = planner.AirborneEnd + 0.24f;
            PathPoint oldJoin = path.Sample(joinAt);
            path.Advance(apex + 0.045f);
            PathPoint contact = path.Present;
            contact.position += 0.02f * Vector3.right + 0.007f * contact.Ahead;
            contact.turn = contact.turnChange = Vector3.zero;
            RecordContact(path, contact);
            Require(planner.TryCreateRejoinCandidate(path, joinAt, 0f, default, out var candidate),
                "a smooth rejoin straddling the original water crossing was rejected");
            PathPoint joined = candidate.Sample(candidate.CollisionConnectorEnd - planner.RouteProgress);
            Require(Vector3.Distance(joined.position, oldJoin.position) < 1e-5f
                && Vector3.Distance(joined.turn, oldJoin.turn) < 1e-4f, "connector did not meet the original reentry path");
            Require(candidate.ApexS == apex && !candidate.ApexAbandoned, "already-travelled apex changed");
            Require(planner.TryCommitCandidate(path, candidate), "crossing connector could not commit");
            Require(planner.StageAt(planner.RouteProgress) == DolphinJumpStage.Airborne, "reroute advanced the current stage prematurely");
            CheckWaterAndTrack(api, planner, path, Surface);
            return "connected to the original underwater suffix and recomputed the descending crossing on the connector";
        }

        static string WaypointPreview()
        {
            SwimPath path = NewPath(Vector3.zero);
            var planner = new DolphinJumpPlanner(new DolphinJumpSettings(), BodyLength, 0.37f);
            Require(BeginFixture(planner, path, 0f, (s, heading, origin) => WaveTarget(s, heading, origin, 0f)), "bypass fixture did not begin");
            PathPoint waypoint = path.Sample(0.8f);
            waypoint.position += 0.08f * Vector3.right;
            path.Advance(0.20f);
            var live = new List<PathPoint>(path.Future);
            Require(planner.TryCreateRejoinCandidate(path, planner.ApexS - 0.18f, waypoint, 0f, default, out var candidate),
                "a clearance waypoint with space to rejoin was rejected");
            bool found = false;
            foreach (PathPoint point in candidate.Samples)
                found |= SameBits(waypoint.position, point.position) && SameBits(waypoint.frame, point.frame);
            Require(found && SameBits(live, path.Future), "preview missed its waypoint or published before sweep");
            path.Advance(0.01f);
            var advanced = new List<PathPoint>(path.Future);
            Require(!planner.TryCommitCandidate(path, candidate) && SameBits(advanced, path.Future),
                "candidate could be committed from a different Present");
            return "preview passed the lateral waypoint exactly and was stale after a 1 cm advance";
        }

        static string RejectedRecoveryReplan()
        {
            var planner = new DolphinJumpPlanner(new DolphinJumpSettings(), BodyLength, 0.37f);
            SwimPath path = NewPath(Vector3.zero);
            int steeredQueries = 0;
            Require(BeginFixture(planner, path, 0f, (s, heading, origin) =>
            {
                Vector3 position = origin + 3.5f * heading;
                if (heading.x > 0.01f) steeredQueries++;
                position.y = heading.x > 0.01f ? 1.25f * BodyLength : 0f;
                return new PathPoint { position = position, frame = Quaternion.LookRotation(heading, Vector3.up) };
            }), "initial valid jump was rejected");
            path.Advance(0.22f);
            PathPoint present = path.Present, target = planner.RecoveryTarget;
            var past = new List<PathPoint>(path.Past);
            var future = new List<PathPoint>(path.Future);
            float travelled = path.Travelled, end = planner.RecoveryEnd;
            Vector3 headingBefore = planner.SteeringHeading;
            Require(!planner.TryCreateSteerCandidate(path, Vector3.right, 0.3f, out _) && steeredQueries > 0,
                "steering published a recovery endpoint as high as the apex (or never evaluated it)");
            Require(SameBits(path.Present, present) && SameBits(path.Past, past) && SameBits(path.Future, future)
                && path.Travelled == travelled && planner.RecoveryEnd == end && SameBits(planner.RecoveryTarget, target)
                && SameBits(planner.SteeringHeading, headingBefore), "rejected recovery attempt changed committed state");
            return "evaluated an infeasible steered target and retained all path and planner state";
        }

        static string TrajectoryBridgeBoundaries()
        {
            const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
            Type bridge = typeof(DolphinJumpPlanner).Assembly.GetType("OtterLocomotion.TrajectoryBridge", throwOnError: true);
            MethodInfo sampleAt = bridge.GetMethod("Sample", Instance);
            MethodInfo carry = bridge.GetMethod("Carry", BindingFlags.Static | BindingFlags.NonPublic);
            const float span = 0.71f;
            var entry = new Vector3(0.1f, -0.3f, 0.27f);
            var velocity = new Vector3(0.43f, -1.2f, 0.12f);
            var acceleration = new Vector3(-0.29f, 0.9f, 0.37f);
            var exit = new Vector3(-0.37f, 0.04f, 0.32f);
            var exitVelocity = new Vector3(0.1f, 0.2f, 0.3f);
            var exitAccel = new Vector3(0.8f, 0.1f, 0.5f);
            object sample = Create(span, entry, velocity, acceleration, exit, exitVelocity, exitAccel);
            Match(sample, 0f, entry, velocity, acceleration);
            Match(sample, span, exit, exitVelocity, exitAccel);

            var (retarget, speed, bend) = At(sample, 0.23f);
            object reverse = Create(0.88f, retarget, speed, bend, entry, Vector3.zero, Vector3.zero);
            Match(reverse, 0f, retarget, speed, bend);
            Match(reverse, 0.88f, entry, Vector3.zero, Vector3.zero);

            var start = new Vector3(entry.x, velocity.x, acceleration.x);
            Require(Vector3.Distance(Carry(0f), start) < 1e-5f && Carry(span) == Vector3.zero && Carry(2f * span) == Vector3.zero,
                "offset and its derivatives must disappear at the target");
            return "matched value, rate and bend at arbitrary 3D endpoints and at an in-flight retarget";

            Vector3 Carry(float t) => (Vector3)carry.Invoke(null, new object[] { t, span, start });

            object Create(params object[] args) => Activator.CreateInstance(bridge, Instance, null, args, null);

            (Vector3, Vector3, Vector3) At(object curve, float t)
            {
                object[] args = { t, Vector3.zero, Vector3.zero, Vector3.zero };
                sampleAt.Invoke(curve, args);
                return ((Vector3)args[1], (Vector3)args[2], (Vector3)args[3]);
            }

            void Match(object curve, float at, Vector3 value, Vector3 rate, Vector3 second)
            {
                var (p, v, a) = At(curve, at);
                Require(Vector3.Distance(p, value) < 2e-5f && Vector3.Distance(v, rate) < 2e-5f
                    && Vector3.Distance(a, second) < 2e-4f, $"boundary jet mismatch at {at} ({p}, {v}, {a})");
            }
        }

        static string RibbonEntryBridge()
        {
            float entryError = 0f, retargetError = 0f, curvature = 0f;
            int retargets = 0;
            var settings = new DolphinJumpSettings();
            MethodInfo ribbonBegin = typeof(DolphinJumpPlanner).GetMethod("TryCreateRibbonBeginCandidate", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (float size in new[] { 0.44f, 1.4f })
            foreach (float degrees in new[] { -155f, 0f, 155f })
            {
                const float surface = 1.3f;
                float h = 0.0003f * size;
                var path = NewPath(new Vector3(0.15f, surface - 0.18f * size, 0.12f));
                var planner = new DolphinJumpPlanner(settings, size, 0.37f);
                object[] args = { path, path.Present, surface, size, false, 1f, null };
                Require((bool)ribbonBegin.Invoke(planner, args)
                    && planner.TryCommitCandidate(path, (DolphinJumpPlanner.RouteCandidate)args[6]), "production ribbon fixture did not launch");
                Vector3 aim = Quaternion.AngleAxis(degrees, Vector3.up) * Vector3.forward;
                if (degrees != 0f)
                {
                    path.Advance(planner.AirborneEnd - 0.025f * size);
                    Require(planner.TryCreateSteerCandidate(path, aim, 0.02f, out var steer)
                        && planner.TryCommitCandidate(path, steer), "production ribbon did not preview entry steering");
                }
                float crossing = planner.AirborneEnd - planner.RouteProgress;
                PathPoint wet = path.Sample(crossing), dry = path.Sample(crossing - h), under = path.Sample(crossing + h);
                Require(Mathf.Abs(wet.position.y - surface) < 0.0001f && dry.position.y > surface
                    && under.position.y < surface, "the bridge changed the actual descending waterline");
                entryError = Mathf.Max(entryError, Vector3.Distance(FrameRate(dry, wet, h), FrameRate(wet, under, h)) * size);
                path.Advance(crossing + 0.20f * size);
                var oldPast = new List<PathPoint>(path.Past);
                Vector3 reverse = Quaternion.AngleAxis(degrees < 0f ? 155f : -155f, Vector3.up) * Vector3.forward;
                if (planner.TryCreateSteerCandidate(path, reverse, 0.02f, out var change))
                {
                    retargets++;
                    PathPoint now = path.Present;
                    retargetError = Mathf.Max(retargetError, Vector3.Distance(now.turn, FrameRate(now, change.Sample(h), h)) * size);
                    Require(planner.TryCommitCandidate(path, change) && SameBits(oldPast, path.Past), "retarget rewrote history");
                }
                for (float s = 0f; s < path.FutureLength; s += 0.003f * size)
                    curvature = Mathf.Max(curvature, path.Sample(s).Curvature * size);
            }
            Require(entryError < 0.06f, $"actual frame-rate jump at entry {entryError:F3} rad/BL");
            Require(retargets >= 2 && retargetError < 0.08f, $"actual frame-rate error on {retargets} wet retargets: {retargetError:F3} rad/BL");
            Require(curvature < 1.06f / settings.minRadiusBL, $"between-knot curvature exceeded radius ({curvature:F3} rad/BL)");
            return $"actual frame-rate gaps: waterline {entryError:F4}, wet retarget {retargetError:F4} rad/BL; peak bend {curvature:F3} rad/BL";

            Vector3 FrameRate(PathPoint a, PathPoint b, float h)
            {
                Quaternion q = b.frame * Quaternion.Inverse(a.frame);
                return new Vector3(q.x, q.y, q.z) * (2f * (q.w < 0f ? -1f : 1f) / h);
            }
        }

        static string DenseInterpolation(Api api)
        {
            SwimPath path = NewPath(Vector3.zero);
            object planner = Started(api, path);
            Require(api.TrySteer(planner, path, Vector3.right, 0.6f), "dense geometry fixture did not steer");
            float maxDifference = 0f, maxCurvature = 0f;
            const float H = 0.0015f;
            for (float at = H; at < path.FutureLength - H; at += 0.0011f)
            {
                PathPoint a = path.Sample(at - H), b = path.Sample(at), c = path.Sample(at + H);
                maxDifference = Mathf.Max(maxDifference, Vector3.Distance(CurvatureVector(a, c),
                    Vector3.ProjectOnPlane(b.turn, b.Ahead)));
                maxCurvature = Mathf.Max(maxCurvature, ThreePointCurvature(a.position, b.position, c.position));
                Require(Vector3.Distance((c.position - a.position) / (2f * H), b.Ahead) < 0.005f,
                    $"interpolated position derivative disagrees with the frame at {at:F5} m");
            }
            Require(maxDifference < 0.035f && maxCurvature <= 1f / (0.45f * BodyLength) * 1.02f,
                $"dense path samples disagree on turn by {maxDifference:F4}/m (position curvature {maxCurvature:F4}/m)");
            return $"dense positions, tangents and turn agreed (max turn error {maxDifference:F4}/m)";
        }

        // These geometry fixtures have no obstacles; production callers sweep before explicit commit.
        static bool BeginFixture(DolphinJumpPlanner planner, SwimPath path, float surfaceY, Func<float, Vector3, Vector3, PathPoint> track) =>
            planner.TryCreateBeginCandidate(path, surfaceY, track, out var candidate) && planner.TryCommitCandidate(path, candidate);

        static void RecordContact(SwimPath path, params PathPoint[] measured)
        {
            PathPoint start = path.Present;
            int first = path.Past.Count;
            path.RecordContactMotion(measured);
            Require(path.Future.Count == 0 && path.Past.Count > first && SamePose(path.Past[first], start),
                "contact did not clear stale Future or retain the exact pre-contact Present");
            int next = 0;
            for (int i = first + 1; i < path.Past.Count && next < measured.Length - 1; i++)
                if (SamePose(path.Past[i], measured[next])) next++;
            Require(next == measured.Length - 1 && SamePose(path.Present, measured[next]),
                "contact did not retain all exact measured positions and display frames in order");

            bool SamePose(PathPoint a, PathPoint b) => SameBits(a.position, b.position) && SameBits(a.frame, b.frame);
        }

        static object Started(Api api, SwimPath path, float bodyLength = BodyLength)
        {
            object planner = api.NewPlanner(api.NewSettings(), bodyLength);
            Require(api.Begin(planner, path), "Begin rejected a feasible jump");
            Require(path.Future.Count > 0, "Begin produced no future samples");
            return planner;
        }

        static SwimPath NewPath(Vector3 start)
        {
            var path = new SwimPath(2.5f);
            path.Reset(start, PathPoint.Facing(Vector3.forward, false, Quaternion.identity), 1f);
            return path;
        }

        static SwimPath DolphinWavePath()
        {
            const float Length = 1f;
            var path = new SwimPath(2.5f);
            Quaternion startFrame = PathPoint.Facing(Vector3.forward, false, Quaternion.identity);
            Vector3 targetAhead = new Vector3(0f, Mathf.Sin(20f * Mathf.Deg2Rad), Mathf.Cos(20f * Mathf.Deg2Rad));
            Quaternion targetFrame = PathPoint.Facing(targetAhead, false, startFrame);
            path.Reset(Vector3.zero, startFrame, 1f);
            path.Plan(Screw.Solve(path.Present, targetFrame, Length, 0.05f, Vector3.zero, 1), Length);
            float bestAt = 0.01f, bestScore = float.PositiveInfinity;
            for (float at = 0.01f; at < Length - 0.01f; at += 0.001f)
            {
                PathPoint point = path.Sample(at);
                float score = Mathf.Abs(Mathf.Abs(point.Ahead.y) - 0.204f)
                    + 0.2f * Mathf.Abs(point.Curvature - 0.64f);
                if (score >= bestScore) continue;
                bestScore = score;
                bestAt = at;
            }
            path.Advance(bestAt);
            return path;
        }

        static Quaternion FacingDown(Vector3 ahead, float degrees, Quaternion previous)
        {
            Vector3 horizontal = Vector3.ProjectOnPlane(ahead, Vector3.up).normalized;
            Vector3 down = Quaternion.AngleAxis(degrees, Vector3.Cross(Vector3.up, horizontal).normalized) * horizontal;
            return PathPoint.Facing(down, false, previous);
        }

        static Vector3 OnSurface(Vector3 point) => new Vector3(point.x, 0f, point.z);

        static float MaxGeometricCurvature(SwimPath path, float from, float to)
        {
            float result = 0f;
            float step = SwimPath.Spacing;
            PathPoint previous = path.Sample(from);
            PathPoint current = path.Sample(Mathf.Min(from + step, to));
            result = Mathf.Max(result, CurvatureVector(previous, current).magnitude);
            for (float at = from + 2f * step; at <= to + 1e-5f; at += step)
            {
                PathPoint next = path.Sample(Mathf.Min(at, to));
                result = Mathf.Max(result, ThreePointCurvature(previous.position, current.position, next.position));
                result = Mathf.Max(result, CurvatureVector(current, next).magnitude);
                previous = current;
                current = next;
            }
            return result;
        }

        static float MaxGeometricCurvatureFine(SwimPath path, float from, float to, float step)
        {
            return MaxGeometricCurvatureFine(path, from, to, step, out _);
        }

        static float MaxGeometricCurvatureFine(SwimPath path, float from, float to, float step, out float sharpestAt)
        {
            sharpestAt = from;
            if (to <= from + 1e-8f) return 0f;
            int count = Mathf.Max(1, Mathf.CeilToInt((to - from) / step));
            float spacing = (to - from) / count;
            PathPoint previous = path.Sample(from);
            float currentAt = from + spacing;
            PathPoint current = path.Sample(currentAt);
            float result = CurvatureVector(previous, current).magnitude;
            sharpestAt = currentAt;
            for (int i = 2; i <= count; i++)
            {
                float nextAt = from + i * spacing;
                PathPoint next = path.Sample(nextAt);
                float geometric = ThreePointCurvature(previous.position, current.position, next.position);
                float framed = CurvatureVector(current, next).magnitude;
                if (geometric > result)
                {
                    result = geometric;
                    sharpestAt = currentAt;
                }
                if (framed > result)
                {
                    result = framed;
                    sharpestAt = nextAt;
                }
                previous = current;
                current = next;
                currentAt = nextAt;
            }
            return result;
        }

        static Vector3 CurvatureVector(PathPoint a, PathPoint b)
        {
            float distance = Vector3.Distance(a.position, b.position);
            if (distance < 1e-7f) return Vector3.zero;
            float angle = Mathf.Atan2(Vector3.Cross(a.Ahead, b.Ahead).magnitude, Vector3.Dot(a.Ahead, b.Ahead));
            Vector3 axis = Vector3.Cross(a.Ahead, b.Ahead);
            return axis.sqrMagnitude > 1e-12f ? axis.normalized * (angle / distance) : Vector3.zero;
        }

        static float ThreePointCurvature(Vector3 a, Vector3 b, Vector3 c)
        {
            float ab = Vector3.Distance(a, b), bc = Vector3.Distance(b, c), ac = Vector3.Distance(a, c);
            float denominator = ab * bc * ac;
            return denominator > 1e-12f ? 2f * Vector3.Cross(b - a, c - a).magnitude / denominator : 0f;
        }

        static string FineDetail(SwimPath path, float at, float h)
        {
            PathPoint a = path.Sample(at - h), b = path.Sample(at), c = path.Sample(at + h);
            return $"three {ThreePointCurvature(a.position, b.position, c.position):F3}, frame {CurvatureVector(a, b).magnitude:F3}/{CurvatureVector(b, c).magnitude:F3}, stored {b.Curvature:F3}";
        }

        static void MeasureContinuity(SwimPath path, out float worstDistance, out float worstAngle, params float[] boundaries)
        {
            const float h = 0.0025f;
            worstDistance = 0f;
            worstAngle = 0f;
            foreach (float at in boundaries)
            {
                PathPoint before = path.Sample(at - h);
                PathPoint after = path.Sample(at + h);
                worstDistance = Mathf.Max(worstDistance, Vector3.Distance(before.position, after.position));
                worstAngle = Mathf.Max(worstAngle, Vector3.Angle(before.Ahead, after.Ahead));
            }
        }

        static float FrameError(Quaternion a, Quaternion b) =>
            Mathf.Max(Vector3.Angle(a * Vector3.forward, b * Vector3.forward), Vector3.Angle(a * Vector3.down, b * Vector3.down));

        static bool Same(IReadOnlyList<PathPoint> a, IReadOnlyList<PathPoint> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (!Same(a[i], b[i])) return false;
            return true;
        }

        static bool Same(PathPoint a, PathPoint b) =>
            a.s == b.s && a.position == b.position && a.frame == b.frame && a.turn == b.turn
            && a.turnChange == b.turnChange && a.weight == b.weight && a.roll == b.roll;

        static bool SameBits(IReadOnlyList<PathPoint> a, IReadOnlyList<PathPoint> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (!SameBits(a[i], b[i])) return false;
            return true;
        }

        static bool SameBits(PathPoint a, PathPoint b) =>
            FloatBits(a.s) == FloatBits(b.s)
            && SameBits(a.position, b.position)
            && SameBits(a.frame, b.frame)
            && SameBits(a.turn, b.turn)
            && SameBits(a.turnChange, b.turnChange)
            && FloatBits(a.weight) == FloatBits(b.weight)
            && FloatBits(a.roll) == FloatBits(b.roll);

        static bool SameBits(Vector3 a, Vector3 b) =>
            FloatBits(a.x) == FloatBits(b.x)
            && FloatBits(a.y) == FloatBits(b.y)
            && FloatBits(a.z) == FloatBits(b.z);

        static bool SameBits(Quaternion a, Quaternion b) =>
            FloatBits(a.x) == FloatBits(b.x)
            && FloatBits(a.y) == FloatBits(b.y)
            && FloatBits(a.z) == FloatBits(b.z)
            && FloatBits(a.w) == FloatBits(b.w);

        static int FloatBits(float value) => BitConverter.ToInt32(BitConverter.GetBytes(value), 0);

        static int StageRank(string stage) => Array.IndexOf(new[] { "Launch", "Airborne", "Reentry", "Recovery" }, stage);

        static Vector3 Horizontal(Vector3 value)
        {
            Vector3 horizontal = Vector3.ProjectOnPlane(value, Vector3.up);
            return horizontal.sqrMagnitude > 1e-8f ? horizontal.normalized : Vector3.forward;
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        static string V(Vector3 value) => $"({value.x:F3}, {value.y:F3}, {value.z:F3})";
    }
}
