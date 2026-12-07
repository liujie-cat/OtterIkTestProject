using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    /// <summary>
    /// Executable contract for the pure dolphin-jump planner. Reflection keeps this self-test compilable before the
    /// production API exists; once it does, these checks exercise its real SwimPath output. Writes
    /// Logs/DolphinJumpPlanner_SelfTest.txt.
    ///
    /// Wished-for production API:
    ///   DolphinJumpPlanner(DolphinJumpSettings settings, float bodyLength, float dolphinPhase)
    ///   bool Begin(SwimPath path)
    ///   bool Begin(SwimPath path, PathPoint recoveryTarget)
    ///   bool Steer(SwimPath path, Vector3 requestedHeading, float fixedDeltaTime)
    ///   float ClampAdvance(SwimPath path, float requestedDistance)
    ///   float[] SplitAdvance(SwimPath path, float distanceBudget)
    ///   bool TryRejoinAfterCollision(SwimPath path, PathPoint safeEntry)
    ///   bool TryShortenForSafeEntry(SwimPath path, PathPoint safeEntry)
    ///   DolphinJumpStage StageAt(float travelled)
    ///   float ApexS/ApexHeight/LaunchEnd/AirborneEnd/ReentryEnd/RecoveryEnd/CollisionConnectorEnd
    ///   Vector3 SteeringHeading
    ///   bool ApexAbandoned
    ///
    /// Distances exposed by the planner are cumulative metres from Begin. Replanning may replace only SwimPath.Future;
    /// collision contact motion is first recorded by the caller, then rejoin starts at the resulting Present.
    /// </summary>
    static class DolphinJumpPlannerSelfTest
    {
        const float BodyLength = 0.8f;
        const float FixedDeltaTime = 0.1f;
        const string LogPath = "Logs/DolphinJumpPlanner_SelfTest.txt";

        sealed class Api
        {
            const string AssemblyName = "Assembly-CSharp";

            readonly Type plannerType;
            readonly Type settingsType;
            readonly ConstructorInfo constructor;
            readonly MethodInfo begin;
            readonly MethodInfo beginWithRecoveryTarget;
            readonly MethodInfo steer;
            readonly MethodInfo clampAdvance;
            readonly MethodInfo splitAdvance;
            readonly MethodInfo tryRejoinAfterCollision;
            readonly MethodInfo tryShortenForSafeEntry;
            readonly MethodInfo stageAt;

            Api(Type plannerType, Type settingsType)
            {
                this.plannerType = plannerType;
                this.settingsType = settingsType;
                constructor = RequireConstructor(plannerType, settingsType, typeof(float), typeof(float));
                begin = RequireMethod(plannerType, "Begin", typeof(SwimPath));
                beginWithRecoveryTarget = OptionalMethod(plannerType, "Begin", typeof(SwimPath), typeof(PathPoint));
                steer = RequireMethod(plannerType, "Steer", typeof(SwimPath), typeof(Vector3), typeof(float));
                clampAdvance = OptionalMethod(plannerType, "ClampAdvance", typeof(SwimPath), typeof(float));
                splitAdvance = OptionalMethod(plannerType, "SplitAdvance", typeof(SwimPath), typeof(float));
                tryRejoinAfterCollision = OptionalMethod(plannerType, "TryRejoinAfterCollision", typeof(SwimPath), typeof(PathPoint));
                tryShortenForSafeEntry = OptionalMethod(plannerType, "TryShortenForSafeEntry", typeof(SwimPath), typeof(PathPoint));
                stageAt = RequireMethod(plannerType, "StageAt", typeof(float));

                RequireProperty<float>("ApexS");
                RequireProperty<float>("ApexHeight");
                RequireProperty<float>("LaunchEnd");
                RequireProperty<float>("AirborneEnd");
                RequireProperty<float>("ReentryEnd");
                RequireProperty<float>("RecoveryEnd");
                RequireProperty<float>("CollisionConnectorEnd");
                RequireProperty<Vector3>("SteeringHeading");
                RequireProperty<bool>("ApexAbandoned");

                Type stageType = FindType("OtterLocomotion.DolphinJumpStage");
                if (stageAt.ReturnType != stageType)
                    throw new MissingMemberException($"{plannerType.FullName}.StageAt must return {stageType.FullName}");
                foreach (string name in new[] { "Launch", "Airborne", "Reentry", "Recovery" })
                    if (!Enum.IsDefined(stageType, name))
                        throw new MissingMemberException($"{stageType.FullName} must define {name}");
            }

            public static Api Load()
            {
                Type planner = FindType("OtterLocomotion.DolphinJumpPlanner");
                Type settings = FindType("OtterLocomotion.DolphinJumpSettings");
                return new Api(planner, settings);
            }

            public object NewSettings()
            {
                object settings = Activator.CreateInstance(settingsType);
                Set(settings, "apexHeightBL", 1.25f);
                Set(settings, "launchLengthBL", 1.4f);
                Set(settings, "airborneLengthBL", 4f);
                Set(settings, "reentryAngleDeg", 35f);
                Set(settings, "reentryDepthBL", 0.35f);
                Set(settings, "recoveryLengthBL", 2.2f);
                Set(settings, "minRadiusBL", 0.45f);
                Set(settings, "steerAngleDeg", 22f);
                Set(settings, "steerRateDeg", 30f);
                Set(settings, "steerLookAheadBL", 0.4f);
                Set(settings, "clearanceBL", 0.2f);
                Set(settings, "collisionLookAheadBL", 2f);
                Set(settings, "contactFrameBlendBL", 0.8f);
                Set(settings, "rejoinLengthBL", 1.8f);
                Set(settings, "forceBlendBL", 0.5f);
                return settings;
            }

            public object NewPlanner(object settings, float bodyLength = BodyLength, float phase = 0.37f) =>
                constructor.Invoke(new[] { settings, (object)bodyLength, phase });

            public bool Begin(object planner, SwimPath path) => (bool)Invoke(begin, planner, path);
            public bool Begin(object planner, SwimPath path, PathPoint recoveryTarget) =>
                (bool)Invoke(RequireOptional(beginWithRecoveryTarget, "Begin(SwimPath, PathPoint)"), planner, path, recoveryTarget);
            public void Steer(object planner, SwimPath path, Vector3 heading, float dt) => Invoke(steer, planner, path, heading, dt);
            public bool TrySteer(object planner, SwimPath path, Vector3 heading, float dt)
            {
                object result = Invoke(steer, planner, path, heading, dt);
                return result is bool accepted ? accepted : true;
            }
            public float ClampAdvance(object planner, SwimPath path, float requested) =>
                (float)Invoke(RequireOptional(clampAdvance, "ClampAdvance"), planner, path, requested);
            public float[] SplitAdvance(object planner, SwimPath path, float budget) =>
                (float[])Invoke(RequireOptional(splitAdvance, "SplitAdvance"), planner, path, budget);
            public bool TryRejoin(object planner, SwimPath path, PathPoint safeEntry) =>
                (bool)Invoke(RequireOptional(tryRejoinAfterCollision, "TryRejoinAfterCollision"), planner, path, safeEntry);
            public bool TryShorten(object planner, SwimPath path, PathPoint safeEntry) =>
                (bool)Invoke(RequireOptional(tryShortenForSafeEntry, "TryShortenForSafeEntry"), planner, path, safeEntry);
            public string Stage(object planner, float travelled) => Invoke(stageAt, planner, travelled).ToString();
            public float Float(object planner, string name) => Property(name).GetValue(planner) is float value ? value : float.NaN;
            public bool Bool(object planner, string name) => (bool)Property(name).GetValue(planner);
            public Vector3 Vector(object planner, string name) => (Vector3)Property(name).GetValue(planner);
            public PathPoint Point(object planner, string name) => (PathPoint)RequireOptionalProperty(name).GetValue(planner);
            public bool OptionalBool(object planner, string name) => (bool)RequireOptionalProperty(name).GetValue(planner);
            public void SetFloat(object target, string name, float value) => Set(target, name, value);

            static Type FindType(string fullName) =>
                Type.GetType($"{fullName}, {AssemblyName}", false)
                ?? throw new TypeLoadException($"Missing production type {fullName} in {AssemblyName}");

            static ConstructorInfo RequireConstructor(Type type, params Type[] parameters) =>
                type.GetConstructor(BindingFlags.Public | BindingFlags.Instance, null, parameters, null)
                ?? throw new MissingMethodException(type.FullName, $".ctor({Names(parameters)})");

            static MethodInfo RequireMethod(Type type, string name, params Type[] parameters) =>
                type.GetMethod(name, BindingFlags.Public | BindingFlags.Instance, null, parameters, null)
                ?? throw new MissingMethodException(type.FullName, $"{name}({Names(parameters)})");

            static MethodInfo OptionalMethod(Type type, string name, params Type[] parameters) =>
                type.GetMethod(name, BindingFlags.Public | BindingFlags.Instance, null, parameters, null);

            MethodInfo RequireOptional(MethodInfo method, string name) =>
                method ?? throw new MissingMethodException(plannerType.FullName, name);

            void RequireProperty<T>(string name)
            {
                PropertyInfo property = Property(name);
                if (!property.CanRead || property.PropertyType != typeof(T))
                    throw new MissingMemberException($"{plannerType.FullName}.{name} must be a public readable {typeof(T).Name} property");
            }

            PropertyInfo Property(string name) =>
                plannerType.GetProperty(name, BindingFlags.Public | BindingFlags.Instance)
                ?? throw new MissingMemberException(plannerType.FullName, name);

            PropertyInfo RequireOptionalProperty(string name) =>
                plannerType.GetProperty(name, BindingFlags.Public | BindingFlags.Instance)
                ?? throw new MissingMemberException(plannerType.FullName, name);

            static object Invoke(MethodInfo method, object target, params object[] arguments)
            {
                try
                {
                    return method.Invoke(target, arguments);
                }
                catch (TargetInvocationException e) when (e.InnerException != null)
                {
                    throw e.InnerException;
                }
            }

            static void Set(object target, string name, float value)
            {
                Type type = target.GetType();
                FieldInfo field = type.GetField(name, BindingFlags.Public | BindingFlags.Instance);
                if (field != null && field.FieldType == typeof(float))
                {
                    field.SetValue(target, value);
                    return;
                }

                PropertyInfo property = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
                if (property != null && property.CanWrite && property.PropertyType == typeof(float))
                {
                    property.SetValue(target, value);
                    return;
                }

                throw new MissingMemberException(type.FullName, $"public float {name}");
            }

            static string Names(Type[] types) => string.Join(", ", Array.ConvertAll(types, t => t.Name));
        }

        [MenuItem("Tools/Otter Locomotion/Self-Test Dolphin Jump Planner")]
        public static void Run()
        {
            var lines = new List<string>();
            int passed = 0, failed = 0, blocked = 0;

            void Check(string name, Func<string> test)
            {
                try
                {
                    string detail = test();
                    passed++;
                    lines.Add($"PASS  {name}: {detail}");
                }
                catch (Exception e)
                {
                    failed++;
                    lines.Add($"FAIL  {name}: {e.GetType().Name}: {e.Message}");
                }
            }

            void Block(string name)
            {
                blocked++;
                lines.Add($"BLOCKED  {name}: production planner API unavailable");
            }

            Api api = null;
            Check("production planner API exists", () =>
            {
                api = Api.Load();
                return "DolphinJumpPlanner contract found";
            });

            if (api != null)
            {
                Check("exact apex and normalized geometry scale in body lengths", () => ExactApex(api));
                Check("one apex and strict stage order", () => ApexAndStages(api));
                Check("stage endpoints and tangents are continuous", () => Continuity(api));
                Check("recovery returns to the launch-height level track", () => RecoveryEndpoint(api));
                Check("advance clamps to exact geometric knots", () => AdvanceClamp(api));
                Check("advance budget preserves remainder across exact knots", () => AdvanceBudget(api));
                Check("realistic dolphin-wave seam begins continuously", () => DolphinWaveStart(api));
                Check("unavoidable incoming rise cannot miss the declared apex", () => UnavoidableApexRise(api));
                Check("phase recovery target is stored and reached exactly", () => RecoveryTarget(api));
                Check("maximum steering transforms phase recovery continuously", () => SteeredRecoveryTarget(api));
                Check("one-degree reentry reaches recovery without endpoint snap", () => ShallowReentry(api));
                Check("one-degree reentry traverses the configured depth", () => ReentryDepth(api));
                Check("steering clamps and preserves travelled samples", () => Steering(api));
                Check("active steering reversal carries current turn", () => SteeringReversal(api));
                Check("carried yaw remains inside the steering envelope", () => SteeringEnvelope(api));
                Check("infeasible late steering retains the valid future", () => InfeasibleSteering(api));
                Check("combined pitch and yaw obey geometric curvature cap", () => CombinedCurvature(api));
                Check("unchanged steering leaves Future untouched", () => UnchangedSteering(api));
                Check("same inputs produce identical samples", () => Determinism(api));
                Check("collision rejoins from actual chest with bounded future curvature", () => CollisionRejoin(api));
                Check("collision recovery carries the entry turn", () => CollisionEntryTurn(api));
                Check("infeasible collision connector reports failure unchanged", () => InfeasibleCollision(api));
                Check("collision route cannot rewind or be steered away", () => CollisionRouteOwnership(api));
                Check("replanning preserves crossed stage answers", () => HistoricalStages(api));
                Check("repeated reroutes preserve history and apex abandonment", () => RepeatedReroutes(api));
                Check("unsafe future shortens to a safe entry", () => ShortenedEntry(api));
                Check("near-boundary samples are uniquely spaced", () => BoundarySamples(api));
                Check("fine path geometry has no interpolation spikes", () => FineGeometry(api));
                Check("sub-epsilon advance lands on the exact apex", () => SubEpsilonApexAdvance(api));
            }
            else
            {
                Block("exact apex and normalized geometry scale in body lengths");
                Block("one apex and strict stage order");
                Block("stage endpoints and tangents are continuous");
                Block("recovery returns to the launch-height level track");
                Block("advance clamps to exact geometric knots");
                Block("advance budget preserves remainder across exact knots");
                Block("realistic dolphin-wave seam begins continuously");
                Block("unavoidable incoming rise cannot miss the declared apex");
                Block("phase recovery target is stored and reached exactly");
                Block("maximum steering transforms phase recovery continuously");
                Block("one-degree reentry reaches recovery without endpoint snap");
                Block("one-degree reentry traverses the configured depth");
                Block("steering clamps and preserves travelled samples");
                Block("active steering reversal carries current turn");
                Block("carried yaw remains inside the steering envelope");
                Block("infeasible late steering retains the valid future");
                Block("combined pitch and yaw obey geometric curvature cap");
                Block("unchanged steering leaves Future untouched");
                Block("same inputs produce identical samples");
                Block("collision rejoins from actual chest with bounded future curvature");
                Block("collision recovery carries the entry turn");
                Block("infeasible collision connector reports failure unchanged");
                Block("collision route cannot rewind or be steered away");
                Block("replanning preserves crossed stage answers");
                Block("repeated reroutes preserve history and apex abandonment");
                Block("unsafe future shortens to a safe entry");
                Block("near-boundary samples are uniquely spaced");
                Block("fine path geometry has no interpolation spikes");
                Block("sub-epsilon advance lands on the exact apex");
            }

            lines.Insert(0, $"# dolphin jump planner self-test {DateTime.Now:yyyy-MM-dd HH:mm:ss}: {passed} passed, {failed} failed, {blocked} blocked");
            Directory.CreateDirectory("Logs");
            File.WriteAllLines(LogPath, lines);
            Debug.Log($"[DolphinJumpPlannerSelfTest] {(failed == 0 && blocked == 0 ? "GREEN" : "RED")} — {passed} passed, {failed} failed, {blocked} blocked, see {LogPath}");
            if (Application.isBatchMode) EditorApplication.Exit(failed == 0 && blocked == 0 ? 0 : 1);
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
            Quaternion acceptedYaw = Quaternion.AngleAxis(22f, Vector3.up);
            PathPoint expected = target;
            expected.position = start + acceptedYaw * (target.position - start);
            expected.frame = acceptedYaw * target.frame;
            expected.turn = acceptedYaw * target.turn;
            Require(api.TrySteer(planner, path, Vector3.right, 1f), "feasible maximum steering was rejected");

            PathPoint stored = api.Point(planner, "RecoveryTarget");
            Require(Vector3.Distance(stored.position, expected.position) < 1e-4f,
                $"steered recovery target stayed {Vector3.Distance(stored.position, target.position):F4} m from its original position instead of rotating 22° (expected miss {Vector3.Distance(stored.position, expected.position):F4} m)");
            Require(FrameError(stored.frame, expected.frame) < 0.1f,
                $"steered recovery frame missed the rotated phase frame by {FrameError(stored.frame, expected.frame):F3}°");
            PathPoint end = path.Sample(api.Float(planner, "RecoveryEnd"));
            Require(Vector3.Distance(end.position, expected.position) < 1e-4f,
                $"steered recovery endpoint missed transformed target by {Vector3.Distance(end.position, expected.position):F4} m");
            Require(FrameError(end.frame, expected.frame) < 0.1f,
                $"steered endpoint frame missed by {FrameError(end.frame, expected.frame):F3}°");
            float limit = 1f / (0.45f * BodyLength);
            float sharpest = MaxGeometricCurvatureFine(path, 0f, path.FutureLength, 0.002f, out float at);
            Require(sharpest <= limit * 1.02f,
                $"steered custom recovery published {sharpest:F4}/m curvature at {at:F4} m, limit {limit:F4}/m");
            float seam = api.Float(planner, "ReentryEnd");
            PathPoint before = path.Sample(seam - 0.002f);
            PathPoint after = path.Sample(seam + 0.002f);
            Require(Vector3.Distance(before.position, after.position) < 0.005f,
                $"steered custom recovery jumps {Vector3.Distance(before.position, after.position):F4} m at its connector");
            return $"rotated nonflat phase target 22°; curvature {sharpest:F3}/m";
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
            Require(Mathf.Abs(traversed - configured) < 1e-4f,
                $"1° reentry traversed only {traversed:F6} m vertically, configured depth is {configured:F6} m");
            return $"1° reentry traversed configured {configured:F3} m depth";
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
            Require(Mathf.Abs(angle) <= 30f * FixedDeltaTime + 1e-3f, $"heading escaped 30°/s rate clamp: {angle:F3}° in {FixedDeltaTime:F2}s");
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
                worst = Mathf.Max(worst,
                    Mathf.Abs(Vector3.SignedAngle(Vector3.forward, Horizontal(point.Ahead), Vector3.up)));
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
            var future = new List<PathPoint>(path.Future);
            PathPoint present = path.Present;
            Vector3 heading = api.Vector(planner, "SteeringHeading");

            bool accepted = api.TrySteer(planner, path, Vector3.right, 1f);
            Require(!accepted, "22° steering with only 0.015 m remaining reported success");
            Require(SameBits(path.Present, present) && SameBits(path.Future, future),
                "failed late steering replaced the prior valid geometry");
            Require(SameBits(api.Vector(planner, "SteeringHeading"), heading),
                "failed late steering changed the accepted heading");
            return "0.015 m late steering rejected with bit-exact future and heading retention";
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
            api.Steer(planner, path, Vector3.right, 1f);
            float limit = 1f / (1.4f * BodyLength);
            float sharpest = MaxGeometricCurvature(path, 0f, path.FutureLength);
            Require(sharpest <= limit * 1.02f,
                $"combined pitch/yaw curvature {sharpest:F4}/m exceeds {limit:F4}/m");
            return $"combined geometric curvature {sharpest:F3}/m <= {limit:F3}/m";
        }

        static string UnchangedSteering(Api api)
        {
            SwimPath path = NewPath(Vector3.zero);
            object planner = Started(api, path);
            var before = new List<PathPoint>(path.Future);
            IEnumerator<PathPoint> enumerator = ((IEnumerable<PathPoint>)path.Future).GetEnumerator();
            Require(enumerator.MoveNext(), "future is empty before unchanged steering");
            api.Steer(planner, path, api.Vector(planner, "SteeringHeading"), FixedDeltaTime);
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
            path.MoveTo(actual); // The coordinator records factual contact motion before asking the pure planner to rejoin.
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
                position = actualPosition + Vector3.ProjectOnPlane(actualAhead, Vector3.up).normalized * 2.2f + Vector3.down * 0.45f,
                frame = FacingDown(actualAhead, 30f, actual.frame),
                weight = 1f,
            };

            Require(api.TryRejoin(planner, path, safeEntry), "feasible collision connector was rejected");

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
            float connectorLength = connectorEnd - contactTravelled;
            Require(connectorLength >= 1.8f * BodyLength - 1e-4f,
                $"collision connector is {connectorLength:F4} m, shorter than {1.8f * BodyLength:F4} m");
            Require(connectorEnd <= api.Float(planner, "RecoveryEnd"), "collision connector ends after Recovery");
            Require(api.OptionalBool(planner, "RequiresCollisionClearanceCheck"),
                "planner result does not state that coordinator clearance validation remains required");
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
            path.MoveTo(actual);
            Vector3 horizontal = Horizontal(actual.Ahead);
            PathPoint safeEntry = new PathPoint
            {
                position = actual.position + horizontal * 2.2f + Vector3.down * 0.45f,
                frame = FacingDown(horizontal, 30f, actual.frame),
                turn = Vector3.right * 0.35f,
                weight = 1f,
            };
            Require(api.TryRejoin(planner, path, safeEntry), "curved-entry collision route was rejected");
            float connector = api.Float(planner, "CollisionConnectorEnd") - path.Travelled;
            const float H = 0.002f;
            PathPoint beforeEntry = path.Sample(connector - H);
            PathPoint entry = path.Sample(connector);
            PathPoint afterEntry = path.Sample(connector + H);
            Vector3 incoming = CurvatureVector(beforeEntry, entry);
            Vector3 outgoing = CurvatureVector(entry, afterEntry);
            float limit = 1f / (0.45f * BodyLength);
            Require(Vector3.Distance(incoming, outgoing) < 0.05f * limit,
                $"collision recovery discarded 0.35/m entry turn: seam {V(incoming)} -> {V(outgoing)}, Δ {Vector3.Distance(incoming, outgoing):F4}/m");
            PathPoint reentryEnd = path.Sample(api.Float(planner, "ReentryEnd") - path.Travelled);
            float depth = entry.position.y - reentryEnd.position.y;
            Require(Mathf.Abs(depth - 0.35f * BodyLength) < 1e-4f,
                $"entry-turn carry changed configured reentry depth to {depth:F5} m instead of {0.35f * BodyLength:F5} m");
            PathPoint recovery = path.Sample(api.Float(planner, "RecoveryEnd") - path.Travelled);
            Require(Mathf.Abs(recovery.position.y) < 1e-4f,
                $"entry-turn carry shifted recovery endpoint off the surface track by {recovery.position.y:F5} m");
            return $"carried 0.35/m entry turn with seam Δκ {Vector3.Distance(incoming, outgoing):F4}/m, exact depth and recovery height";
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
            path.MoveTo(actual);
            PathPoint safeEntry = new PathPoint
            {
                position = actual.position + Vector3.ProjectOnPlane(actual.Ahead, Vector3.up).normalized * 0.05f,
                frame = FacingDown(actual.Ahead, 75f, actual.frame),
                weight = 1f,
            };
            PathPoint present = path.Present;
            var past = new List<PathPoint>(path.Past);
            var future = new List<PathPoint>(path.Future);
            float travelled = path.Travelled;
            float recovery = api.Float(planner, "RecoveryEnd");
            float connector = api.Float(planner, "CollisionConnectorEnd");

            Require(!api.TryRejoin(planner, path, safeEntry), "infeasible short connector reported success");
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
            path.Advance(api.Float(planner, "AirborneEnd") + 0.08f);
            PathPoint before = path.Present;
            PathPoint actual = new PathPoint
            {
                position = before.position + new Vector3(0.06f, -0.02f, 0.03f),
                frame = PathPoint.Facing((before.Ahead + new Vector3(0.03f, -0.02f, 0f)).normalized, false, before.frame),
                weight = before.weight,
            };
            path.MoveTo(actual);
            float at = path.Travelled;
            string stageBefore = api.Stage(planner, at);
            Vector3 horizontal = Vector3.ProjectOnPlane(actual.Ahead, Vector3.up).normalized;
            PathPoint safeEntry = new PathPoint
            {
                position = actual.position + horizontal * 2.2f + Vector3.down * 0.4f,
                frame = FacingDown(horizontal, 30f, actual.frame),
                weight = 1f,
            };
            Require(api.TryRejoin(planner, path, safeEntry), "feasible late collision route was rejected");
            string stageAfter = api.Stage(planner, at);
            Require(StageRank(stageAfter) >= StageRank(stageBefore),
                $"collision rewound stage {stageBefore} -> {stageAfter}");
            var route = new List<PathPoint>(path.Future);
            api.Steer(planner, path, Vector3.right, 1f);
            Require(Same(route, path.Future), "Steer overwrote the committed collision route");
            return $"stage stayed {stageBefore}->{stageAfter}; collision Future retained steering ownership";
        }

        static string HistoricalStages(Api api)
        {
            SwimPath path = NewPath(Vector3.zero);
            object planner = Started(api, path);
            float launch = api.Float(planner, "LaunchEnd");
            float airborne = api.Float(planner, "AirborneEnd");
            float[] crossed = { 0.5f * launch, 0.5f * (launch + airborne), airborne + 0.03f };
            string[] before = Array.ConvertAll(crossed, at => api.Stage(planner, at));
            path.Advance(airborne + 0.12f);
            PathPoint actual = new PathPoint
            {
                position = path.Present.position + new Vector3(0.04f, -0.015f, 0.03f),
                frame = PathPoint.Facing((path.Present.Ahead + new Vector3(0.02f, -0.01f, 0f)).normalized, false, path.Present.frame),
                weight = path.Present.weight,
            };
            path.MoveTo(actual);
            Vector3 horizontal = Vector3.ProjectOnPlane(actual.Ahead, Vector3.up).normalized;
            PathPoint safeEntry = new PathPoint
            {
                position = actual.position + horizontal * 2.1f + Vector3.down * 0.35f,
                frame = FacingDown(horizontal, 28f, actual.frame),
                weight = 1f,
            };
            Require(api.TryRejoin(planner, path, safeEntry), "historical-stage collision route was rejected");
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
                position = now.position + horizontal * 1.35f + Vector3.down * 0.2f,
                frame = FacingDown(horizontal, 28f, now.frame),
                weight = 1f,
            };
            Require(api.TryShorten(planner, path, earlyEntry), "first early-entry reroute was rejected");
            Require(api.Bool(planner, "ApexAbandoned"), "first reroute did not abandon the apex");
            float historicalAt = api.Float(planner, "AirborneEnd") + 0.04f;
            string historicalStage = api.Stage(planner, historicalAt);
            Require(historicalStage == "Reentry",
                $"first reroute fixture stage is {historicalStage}, expected Reentry");

            float secondAt = originalApex + 0.1f;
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
            path.MoveTo(actual);
            horizontal = Horizontal(actual.Ahead);
            PathPoint safeEntry = new PathPoint
            {
                position = actual.position + horizontal * 2.2f + Vector3.down * 0.35f,
                frame = FacingDown(horizontal, 28f, actual.frame),
                weight = 1f,
            };
            Require(api.TryRejoin(planner, path, safeEntry), "second collision reroute was rejected");
            Require(api.Stage(planner, historicalAt) == historicalStage,
                $"second reroute changed crossed stage at {historicalAt:F3} m from {historicalStage} to {api.Stage(planner, historicalAt)}");
            Require(api.Bool(planner, "ApexAbandoned"),
                $"second reroute after original apex {originalApex:F3} m cleared ApexAbandoned");
            return $"retained {historicalStage} at {historicalAt:F3} m and latched ApexAbandoned across two reroutes";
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
                position = now.position + horizontal * 1.35f + Vector3.down * 0.2f,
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
