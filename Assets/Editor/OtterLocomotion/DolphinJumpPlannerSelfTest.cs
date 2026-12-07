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
    ///   void Steer(SwimPath path, Vector3 requestedHeading, float fixedDeltaTime)
    ///   void RejoinAfterCollision(SwimPath path, PathPoint safeEntry)
    ///   void ShortenForSafeEntry(SwimPath path, PathPoint safeEntry)
    ///   DolphinJumpStage StageAt(float travelled)
    ///   float ApexS/ApexHeight/LaunchEnd/AirborneEnd/ReentryEnd/RecoveryEnd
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
            readonly MethodInfo steer;
            readonly MethodInfo rejoinAfterCollision;
            readonly MethodInfo shortenForSafeEntry;
            readonly MethodInfo stageAt;

            Api(Type plannerType, Type settingsType)
            {
                this.plannerType = plannerType;
                this.settingsType = settingsType;
                constructor = RequireConstructor(plannerType, settingsType, typeof(float), typeof(float));
                begin = RequireMethod(plannerType, "Begin", typeof(SwimPath));
                steer = RequireMethod(plannerType, "Steer", typeof(SwimPath), typeof(Vector3), typeof(float));
                rejoinAfterCollision = RequireMethod(plannerType, "RejoinAfterCollision", typeof(SwimPath), typeof(PathPoint));
                shortenForSafeEntry = RequireMethod(plannerType, "ShortenForSafeEntry", typeof(SwimPath), typeof(PathPoint));
                stageAt = RequireMethod(plannerType, "StageAt", typeof(float));

                RequireProperty<float>("ApexS");
                RequireProperty<float>("ApexHeight");
                RequireProperty<float>("LaunchEnd");
                RequireProperty<float>("AirborneEnd");
                RequireProperty<float>("ReentryEnd");
                RequireProperty<float>("RecoveryEnd");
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

            public object NewPlanner(object settings, float phase = 0.37f) =>
                constructor.Invoke(new[] { settings, (object)BodyLength, phase });

            public bool Begin(object planner, SwimPath path) => (bool)Invoke(begin, planner, path);
            public void Steer(object planner, SwimPath path, Vector3 heading, float dt) => Invoke(steer, planner, path, heading, dt);
            public void Rejoin(object planner, SwimPath path, PathPoint safeEntry) => Invoke(rejoinAfterCollision, planner, path, safeEntry);
            public void Shorten(object planner, SwimPath path, PathPoint safeEntry) => Invoke(shortenForSafeEntry, planner, path, safeEntry);
            public string Stage(object planner, float travelled) => Invoke(stageAt, planner, travelled).ToString();
            public float Float(object planner, string name) => Property(name).GetValue(planner) is float value ? value : float.NaN;
            public bool Bool(object planner, string name) => (bool)Property(name).GetValue(planner);
            public Vector3 Vector(object planner, string name) => (Vector3)Property(name).GetValue(planner);

            static Type FindType(string fullName) =>
                Type.GetType($"{fullName}, {AssemblyName}", false)
                ?? throw new TypeLoadException($"Missing production type {fullName} in {AssemblyName}");

            static ConstructorInfo RequireConstructor(Type type, params Type[] parameters) =>
                type.GetConstructor(BindingFlags.Public | BindingFlags.Instance, null, parameters, null)
                ?? throw new MissingMethodException(type.FullName, $".ctor({Names(parameters)})");

            static MethodInfo RequireMethod(Type type, string name, params Type[] parameters) =>
                type.GetMethod(name, BindingFlags.Public | BindingFlags.Instance, null, parameters, null)
                ?? throw new MissingMethodException(type.FullName, $"{name}({Names(parameters)})");

            void RequireProperty<T>(string name)
            {
                PropertyInfo property = Property(name);
                if (!property.CanRead || property.PropertyType != typeof(T))
                    throw new MissingMemberException($"{plannerType.FullName}.{name} must be a public readable {typeof(T).Name} property");
            }

            PropertyInfo Property(string name) =>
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
            int failed = 0;

            void Check(string name, Func<string> test)
            {
                try
                {
                    string detail = test();
                    lines.Add($"PASS  {name}: {detail}");
                }
                catch (Exception e)
                {
                    failed++;
                    lines.Add($"FAIL  {name}: {e.GetType().Name}: {e.Message}");
                }
            }

            Api api = null;
            Check("production planner API exists", () =>
            {
                api = Api.Load();
                return "DolphinJumpPlanner contract found";
            });

            if (api != null)
            {
                Check("exact apex is measured in body lengths", () => ExactApex(api));
                Check("one apex and strict stage order", () => ApexAndStages(api));
                Check("stage endpoints and tangents are continuous", () => Continuity(api));
                Check("steering clamps and preserves travelled samples", () => Steering(api));
                Check("same inputs produce identical samples", () => Determinism(api));
                Check("collision rejoins from actual chest with bounded future curvature", () => CollisionRejoin(api));
                Check("unsafe future shortens to a safe entry", () => ShortenedEntry(api));
            }
            else
            {
                lines.Add("BLOCKED  exact apex is measured in body lengths");
                lines.Add("BLOCKED  one apex and strict stage order");
                lines.Add("BLOCKED  stage endpoints and tangents are continuous");
                lines.Add("BLOCKED  steering clamps and preserves travelled samples");
                lines.Add("BLOCKED  same inputs produce identical samples");
                lines.Add("BLOCKED  collision rejoins from actual chest with bounded future curvature");
                lines.Add("BLOCKED  unsafe future shortens to a safe entry");
            }

            lines.Insert(0, $"# dolphin jump planner self-test {DateTime.Now:yyyy-MM-dd HH:mm:ss}: {lines.Count - failed}/{lines.Count} non-failing, {failed} failed");
            Directory.CreateDirectory("Logs");
            File.WriteAllLines(LogPath, lines);
            Debug.Log($"[DolphinJumpPlannerSelfTest] {(failed == 0 ? "GREEN" : "RED")} — {failed} failed, see {LogPath}");
            if (Application.isBatchMode) EditorApplication.Exit(failed == 0 ? 0 : 1);
        }

        static string ExactApex(Api api)
        {
            SwimPath path = NewPath(new Vector3(0.25f, -0.4f, -0.3f));
            object planner = Started(api, path);
            float expected = path.Present.position.y + 1.25f * BodyLength;
            float declared = api.Float(planner, "ApexHeight");
            float apexS = api.Float(planner, "ApexS");
            PathPoint apex = path.Sample(apexS);
            float highest = path.Present.position.y;
            foreach (PathPoint point in path.Future) highest = Mathf.Max(highest, point.position.y);

            Require(Mathf.Abs(declared - expected) < 1e-4f, $"declared apex {declared:F6} m, expected {expected:F6} m");
            Require(Mathf.Abs(apex.position.y - expected) < 1e-4f, $"sampled apex {apex.position.y:F6} m, expected {expected:F6} m");
            Require(Mathf.Abs(apex.Ahead.y) < 1e-4f, $"apex tangent y is {apex.Ahead.y:E2}");
            Require(Mathf.Abs(highest - expected) < 1e-4f, $"highest sample {highest:F6} m, expected {expected:F6} m");
            return $"apex {highest:F6} m from start {path.Present.position.y:F3} m at {apexS:F3} m";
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
            PathPoint previous = path.Present;
            foreach (PathPoint point in path.Future)
            {
                if (previous.Ahead.y > 1e-4f && point.Ahead.y <= 1e-4f) apexCount++;
                previous = point;
            }
            Require(apexCount == 1, $"found {apexCount} upward-to-downward tangent crossings");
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

            Require(Same(a.Past, b.Past) && Same(a.Future, b.Future) && Same(a.Present, b.Present), "path samples differ for identical inputs");
            foreach (string property in new[] { "ApexS", "ApexHeight", "LaunchEnd", "AirborneEnd", "ReentryEnd", "RecoveryEnd" })
                Require(FloatBits(api.Float(pa, property)) == FloatBits(api.Float(pb, property)), $"{property} differs for identical inputs");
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
            PathPoint safeEntry = new PathPoint
            {
                position = actualPosition + Vector3.ProjectOnPlane(actualAhead, Vector3.up).normalized * 2.2f + Vector3.down * 0.45f,
                frame = FacingDown(actualAhead, 30f, actual.frame),
                weight = 1f,
            };

            api.Rejoin(planner, path, safeEntry);

            Require(Same(path.Present, contactPresent), "planner snapped Present away from actual displaced chest");
            Require(Same(contactHistory, path.Past), "planner rewrote contact or earlier travelled history");
            Require(path.Future.Count > 1, "planner generated no collision-rejoin future");
            PathPoint first = path.Future[0];
            Require(Vector3.Distance(contactPresent.position, first.position) < 1.5f * first.s, "rejoin future does not start at actual chest");
            Require(Vector3.Angle(contactPresent.Ahead, first.Ahead) < 2f, "rejoin tangent snaps at actual chest");
            float limit = 1f / (0.45f * BodyLength);
            float sharpest = MaxCurvature(path.Future);
            Require(sharpest <= limit * 1.02f, $"generated future curvature {sharpest:F4}/m exceeds {limit:F4}/m");
            Require(path.FutureLength >= 1.8f * BodyLength, $"rejoin future is only {path.FutureLength:F3} m");
            return $"starts at displaced chest {V(contactPresent.position)}, future curvature {sharpest:F3}/m <= {limit:F3}/m";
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
            Vector3 horizontal = Vector3.ProjectOnPlane(now.Ahead, Vector3.up).normalized;
            PathPoint safeEntry = new PathPoint
            {
                position = now.position + horizontal * 1.35f + Vector3.down * 0.2f,
                frame = FacingDown(horizontal, 28f, now.frame),
                weight = 1f,
            };

            api.Shorten(planner, path, safeEntry);

            Require(api.Bool(planner, "ApexAbandoned"), "fallback did not mark the unvisited apex abandoned");
            Require(api.Float(planner, "AirborneEnd") < originalApex, "fallback did not enter before the original apex");
            Require(api.Float(planner, "RecoveryEnd") < originalEnd, "fallback did not shorten the unsafe route");
            float highest = path.Present.position.y;
            foreach (PathPoint point in path.Future) highest = Mathf.Max(highest, point.position.y);
            Require(highest < apexHeight - 1e-3f, "fallback still visits the abandoned apex");
            float entryAt = api.Float(planner, "AirborneEnd") - path.Travelled;
            Require(entryAt > 0f && path.Sample(entryAt).Ahead.y < 0f, "safe entry tangent is not downward");
            return $"early entry at {api.Float(planner, "AirborneEnd"):F3} m, recovery ends {api.Float(planner, "RecoveryEnd"):F3} m";
        }

        static object Started(Api api, SwimPath path)
        {
            object planner = api.NewPlanner(api.NewSettings());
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

        static Quaternion FacingDown(Vector3 ahead, float degrees, Quaternion previous)
        {
            Vector3 horizontal = Vector3.ProjectOnPlane(ahead, Vector3.up).normalized;
            Vector3 down = Quaternion.AngleAxis(degrees, Vector3.Cross(horizontal, Vector3.up).normalized) * horizontal;
            return PathPoint.Facing(down, false, previous);
        }

        static float MaxCurvature(IReadOnlyList<PathPoint> points)
        {
            float result = 0f;
            foreach (PathPoint point in points) result = Mathf.Max(result, point.Curvature);
            return result;
        }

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

        static int FloatBits(float value) => BitConverter.ToInt32(BitConverter.GetBytes(value), 0);

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        static string V(Vector3 value) => $"({value.x:F3}, {value.y:F3}, {value.z:F3})";
    }
}
