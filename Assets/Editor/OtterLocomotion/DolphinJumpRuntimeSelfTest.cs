using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    /// <summary>Runs the PathRider/control seam and real rigidbody steps, away from scene geometry.</summary>
    static class DolphinJumpRuntimeSelfTest
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const float Surface = 2f, LaunchPhase = 0.23f, ApexBL = 1.12f, FixtureX = 80f;
        const string LogPath = "Logs/DolphinJumpRuntime_SelfTest.txt";

        sealed class Fixture : IDisposable
        {
            readonly GameObject root;
            readonly WebThrust webs;
            readonly WaterDrag drag;
            float time;
            public readonly Rigidbody body;
            public readonly OtterControls controls;
            public readonly PathRider rider;
            public readonly SwimPath path;
            public readonly float length;
            public float dt;
            public int Requests { get; private set; }

            public Fixture(float length = 0.8f, float dt = 0.02f)
            {
                this.length = length;
                this.dt = dt;
                root = new GameObject("DolphinJumpRuntimeFixture");
                var waterObject = ObjectInScene("Water");
                waterObject.transform.SetPositionAndRotation(new Vector3(FixtureX, Surface - 4f, 0f), Quaternion.identity);
                waterObject.transform.localScale = new Vector3(80f, 8f, 80f);
                var water = waterObject.AddComponent<Water>();
                var otter = ObjectInScene("Otter");
                body = otter.AddComponent<Rigidbody>();
                body.position = new Vector3(FixtureX, Surface - 0.035f, 0f);
                body.useGravity = true;
                body.drag = 4f;
                body.angularDrag = 3f;
                body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
                body.velocity = Vector3.forward * (length * 2f);
                controls = otter.AddComponent<OtterControls>();
                var brain = otter.AddComponent<OtterLocomotionBrain>();
                brain.body = body;
                brain.controls = controls;
                controls.brain = brain;
                Set(brain, "<Parameters>k__BackingField", new BodyParameters { bodyLength = length, mass = body.mass });
                Set(controls, "body", body);
                controls.gears.headLead = 0f;
                var animator = otter.AddComponent<LimbStrokeAnimator>();
                animator.brain = brain;
                Set(animator, "<Fluke>k__BackingField", 1f);
                drag = otter.AddComponent<WaterDrag>();
                webs = otter.AddComponent<WebThrust>();
                Set(webs, "body", body);
                rider = otter.AddComponent<PathRider>();
                controls.Gears.Reset(GearBody(), Gear.Cruise);
                controls.Control += e => { if (e.kind == ControlEventKind.Jump) Requests++; };
                Set(rider, "body", body);
                Set(rider, "water", water);
                Set(rider, "brain", brain);
                Set(rider, "recording", true);
                Set(rider, "shadows", new[] { otter.transform, otter.transform });
                Set(rider, "wavePhase", LaunchPhase);
                Set(rider, "waveSize", 1f);
                Set(rider, "waving", 1f);
                rider.animator = animator;
                path = new SwimPath(2.5f * length);
                path.Reset(body.position, Quaternion.identity, 1f);
                Set(rider, "path", path);
                var settings = typeof(PathRider).GetField("dolphinJump");
                settings?.SetValue(rider, new DolphinJumpSettings { apexHeightBL = ApexBL });
                Call(rider, "Awake");
                Call(rider, "OnEnable");
                Call(drag, "Awake");
                Set(drag, "rb", body);
                Set(webs, "track", rider);
                Set(controls, "rider", rider);
                Physics.SyncTransforms();
            }

            GameObject ObjectInScene(string name)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root.transform, true);
                return go;
            }

            public GameObject BlockLaunch()
            {
                var obstacle = ObjectInScene("Off-axis launch obstacle");
                obstacle.transform.position = body.position + new Vector3(0.30f * length, 0f, 0.75f * length);
                obstacle.AddComponent<BoxCollider>().size = new Vector3(0.12f * length, 3f * length, 0.22f * length);
                Physics.SyncTransforms();
                return obstacle;
            }

            public GearBody GearBody() => (GearBody)Call(controls, "Body");

            public void Input(params GestureKind[] input)
            {
                time += 0.11f;
                var gestures = Array.ConvertAll(input, kind => new Gesture { kind = kind, time = time });
                var events = new List<ControlEvent>();
                controls.Gears.Step(controls.gears, new List<Gesture>(gestures), time, Vector3.forward * 10f, true, GearBody(), events);
                var handler = (Action<ControlEvent>)typeof(OtterControls).GetField("Control", Instance).GetValue(controls);
                foreach (var e in events) handler?.Invoke(e);
            }

            public void Request()
            {
                Input(GestureKind.GoPress, GestureKind.GoHoldBegin);
                Require(controls.Gears.Gait == Gait.Dolphin, "fixture did not enter Dolphin");
                Call(rider, "StartRequestedJump");
                Require(!Active, "holding the sprint press started a jump");
                Input(GestureKind.GoRelease);
                Input(GestureKind.GoPress);
                Require(Requests == 1, "release/repress did not emit exactly one Jump");
                Call(rider, "StartRequestedJump");
            }

            public void RepeatPress()
            {
                Input(GestureKind.GoRelease);
                Input(GestureKind.GoPress);
                Call(rider, "StartRequestedJump");
            }

            public void Guide(Vector3 direction)
            {
                time += dt;
                controls.Gears.Step(controls.gears, new List<Gesture>(), time, controls.HeadPoint + direction * 10f,
                    false, GearBody(), new List<ControlEvent>());
            }

            public bool Active => rider.JumpActive;
            public DolphinJumpStage Stage => rider.JumpStage.Value;
            public float Progress => rider.JumpProgress;
            public bool ApexVisited => rider.JumpApexVisited;
            public float Phase => (float)Property(rider, "JumpWavePhase");
            public object Jump => typeof(PathRider).GetField("jump", Instance).GetValue(rider);
            public Vector3 Steering => ((DolphinJumpPlanner)Jump.GetType().GetField("planner", Instance).GetValue(Jump)).SteeringHeading;

            public void Begin()
            {
                Request();
                Require(Active && Stage == DolphinJumpStage.Launch && path.Future.Count > 0,
                    "the emitted Jump was never consumed into a committed Launch");
            }

            public void Step()
            {
                Call(drag, "FixedUpdate");
                Call(controls, "FixedUpdate");
                Call(webs, "FixedUpdate");
                Call(rider, "StepJump", dt);
                Physics.Simulate(dt);
                Call(rider, "FinishJumpStep");
            }

            public void DriveTo(DolphinJumpStage stage)
            {
                for (int i = 0; i < 600 && Active && Stage != stage; i++) Step();
                Require(Active && Stage == stage, $"did not reach {stage}");
            }

            public void Dispose() => UnityEngine.Object.DestroyImmediate(root);
        }

        [MenuItem("Tools/Otter Locomotion/Self-Test Dolphin Jump Runtime")]
        public static void Run()
        {
            int failed = 0;
            var lines = new List<string>();
            void Check(string name, Func<string> test)
            {
                try { lines.Add($"PASS  {name}: {test()}"); }
                catch (Exception e)
                {
                    failed++;
                    lines.Add($"FAIL  {name}: {e.GetBaseException().Message}");
                }
                Debug.Log($"[DolphinJumpRuntimeSelfTest] {lines[lines.Count - 1]}");
            }

            SimulationMode saved = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            try
            {
                Check("controls emit and PathRider consumes one Jump", EventConsumption);
                Check("airborne feedback locks out W and returns on reentry", AirborneLockout);
                Check("factual backtracking cannot advance milestones", ContactHistory);
                Check("the curve owns real movement despite gravity, drag and queued thrust", ForceOwnership);
                Check("the body envelope rejects a launch the chest ray would miss", Envelope);
                Check("physically steered jumps retain the exact apex and yaw limits", Steering);
                Check("active jump cannot retrigger or queue another jump", NoRetrigger);
                Check("handoff preserves position, velocity, phase and travelled spine history", Handoff);
            }
            finally { Physics.simulationMode = saved; }
            lines.Insert(0, $"# dolphin jump runtime: {lines.Count - failed}/{lines.Count} pass");
            Directory.CreateDirectory("Logs");
            File.WriteAllLines(LogPath, lines);
            Debug.Log($"[DolphinJumpRuntimeSelfTest] {(failed == 0 ? "GREEN" : "RED")} — {lines.Count - 1 - failed} passed, {failed} failed");
            if (Application.isBatchMode) EditorApplication.Exit(failed == 0 ? 0 : 1);
        }

        static string EventConsumption()
        {
            using var f = new Fixture();
            Vector3 before = f.body.position;
            f.Begin();
            Require(f.body.position == before && f.path.Travelled == 0f, "event moved the body before a physics step");
            f.Step();
            Require(f.body.position.z > before.z && f.Progress > 0f, "Launch did not drive the rigidbody");
            return "only the re-press committed a launch, with translation deferred to physics";
        }

        static string AirborneLockout()
        {
            using var f = new Fixture();
            f.Begin();
            Require(!f.GearBody().airborne, "initial Launch was reported as airborne");
            f.DriveTo(DolphinJumpStage.Airborne);
            Require(f.GearBody().airborne && f.body.position.y >= Surface, "airborne was not reported back to the controls");
            f.Input(GestureKind.GoRelease, GestureKind.GoPress, GestureKind.DivePress);
            Require(f.Requests == 1 && !f.controls.Gears.Diving, "airborne input escaped lockout");
            f.DriveTo(DolphinJumpStage.Reentry);
            Require(!f.GearBody().airborne && Mathf.Abs(f.body.position.y - Surface) < 0.001f && f.path.Present.Ahead.y < -0.1f,
                "input lockout did not end at the actual head-first water crossing");
            return "Launch wet, Airborne locked, Reentry at the descending water plane";
        }

        static string ContactHistory()
        {
            using var f = new Fixture();
            f.Begin();
            f.DriveTo(DolphinJumpStage.Airborne);
            float progress = f.Progress, travelled = f.path.Travelled;
            PathPoint before = f.path.Present, oldest = f.path.Past[0];
            Vector3 excursion = before.position - before.Ahead * f.path.FutureLength;
            Call(f.Jump, "RecordContact", new[] { excursion, before.position }, Vector3.right);
            Require(f.path.Travelled - travelled > 1.9f * Vector3.Distance(excursion, before.position), "lost the backtrack from factual arc");
            Require(f.path.Present.position == before.position && f.path.Past[0].position == oldest.position
                && f.path.Past[0].frame == oldest.frame && f.path.Future.Count == 0, "contact rewrote history or left a stale future");
            Require(f.Progress == progress && !f.ApexVisited && f.Stage == DolphinJumpStage.Airborne,
                "contact-only travel passed an unvisited apex or the wet crossing");
            return $"recorded {f.path.Travelled - travelled:F3} m of zero-net motion; route held at {progress:F3} m";
        }

        static string ForceOwnership()
        {
            Vector3 saved = Physics.gravity;
            try
            {
                (float height, int steps) Simulate(Vector3 gravity, float length, float dt)
                {
                    Physics.gravity = gravity;
                    using var f = new Fixture(length, dt);
                    float expected = f.body.position.y + length * ApexBL;
                    f.Begin();
                    Require(!f.body.useGravity, "gravity stayed on while the curve owned translation");
                    float highest = f.body.position.y;
                    var web = f.body.GetComponent<WebThrust>();
                    var settings = (DolphinJumpSettings)typeof(PathRider).GetField("dolphinJump").GetValue(f.rider);
                    settings.apexHeightBL *= 2f;
                    int steps = 0;
                    while (f.Active && steps++ < 800)
                    {
                        Set(web, "impulse", new Vector3(3f, -6f, 2f));
                        f.Step();
                        highest = Mathf.Max(highest, f.body.position.y);
                        Require(((Vector3)typeof(WebThrust).GetField("impulse", Instance).GetValue(web)) == Vector3.zero,
                            "airborne thrust remained queued");
                    }
                    Require(!f.Active && Mathf.Abs(highest - expected) <= 0.001f,
                        $"actual apex {highest:F6} m, expected {expected:F6} m");
                    Require(f.body.useGravity && f.body.drag == 4f && f.body.angularDrag == 3f,
                        "pre-jump rigidbody state was not restored");
                    return (highest, steps);
                }

                var reference = Simulate(new Vector3(0f, -9.81f, 0f), 0.8f, 0.02f);
                var varied = Simulate(new Vector3(5f, -30f, -3f), 0.8f, 0.02f);
                var fine = Simulate(Vector3.zero, 0.55f, 0.013f);
                Require(reference == varied, "changed gravity changed actual apex or step count");
                return $"apex {reference.height:F6} m in {reference.steps} steps under both gravities; scaled/fine replay {fine.height:F6} m";
            }
            finally { Physics.gravity = saved; }
        }

        static string Envelope()
        {
            using var f = new Fixture();
            GameObject obstacle = f.BlockLaunch();
            f.Request();
            Require(!f.Active && f.path.Future.Count == 0 && f.body.useGravity,
                "blocked candidate was committed or changed physics ownership");
            UnityEngine.Object.DestroyImmediate(obstacle);
            f.RepeatPress();
            Require(f.Active, "the same launch remained rejected with the obstacle removed");
            return "rejected an obstacle beside the chest centerline before commit";
        }

        static string NoRetrigger()
        {
            using var f = new Fixture();
            f.Begin();
            foreach (DolphinJumpStage stage in Enum.GetValues(typeof(DolphinJumpStage)))
            {
                f.DriveTo(stage);
                float before = f.Progress;
                f.RepeatPress();
                Require(f.Active && f.Progress == before && f.Requests == 1, $"{stage} accepted another W press");
            }
            for (int i = 0; i < 600 && f.Active; i++) f.Step();
            Call(f.rider, "StartRequestedJump");
            Require(!f.Active && f.Requests == 1, "a press was replayed when recovery finished");
            return "extra presses in all four stages were consumed, never replayed";
        }

        static string Steering()
        {
            float widest = 0f, largestChange = 0f;
            foreach (float side in new[] { -1f, 1f })
            {
                using var f = new Fixture(dt: 0.017f);
                f.Begin();
                Vector3 previous = f.Steering;
                float requested = side, maxOnSide = 0f, apex = f.body.position.y;
                for (int i = 0; i < 600 && f.Active; i++)
                {
                    f.Guide(requested * Vector3.right);
                    f.Step();
                    float turn = Vector3.SignedAngle(Vector3.forward, f.Steering, Vector3.up);
                    widest = Mathf.Max(widest, Mathf.Abs(turn));
                    largestChange = Mathf.Max(largestChange, Vector3.Angle(previous, f.Steering));
                    previous = f.Steering;
                    if (!f.ApexVisited) maxOnSide = Mathf.Max(maxOnSide, turn * side);
                    else requested = -side;
                    apex = Mathf.Max(apex, f.body.position.y);
                }
                Require(maxOnSide > 5f && !f.Active && f.ApexVisited && Mathf.Abs(apex - f.rider.JumpApexHeight) <= 0.001f,
                    $"steering side {side}: accepted {maxOnSide:F2}°, actual apex {apex:F6} m, active={f.Active}");
            }
            Require(widest <= 22.02f && largestChange <= 30f * 0.017f + 0.02f,
                $"steer angle {widest:F2}° or fixed-step delta {largestChange:F3}° exceeded the settings");
            return $"left/right and post-apex reversal; max {widest:F2}° and {largestChange:F3}°/step";
        }

        static string Handoff()
        {
            using var f = new Fixture();
            f.Begin();
            f.DriveTo(DolphinJumpStage.Recovery);
            float atReentry = f.path.Travelled;
            float lastDisplacement = 0f;
            float beforePace = 0f;
            for (int i = 0; i < 600 && f.Active; i++)
            {
                Vector3 previous = f.body.position;
                beforePace = f.body.velocity.magnitude;
                f.Step();
                lastDisplacement = Vector3.Distance(previous, f.body.position);
            }
            Require(!f.Active && f.path.Travelled - atReentry > f.length && f.path.Past.Count > 10,
                "recovery did not carry the rest of the body through the entry");
            Require(Vector3.Distance(f.path.Present.position, f.body.position) < 0.001f
                && lastDisplacement < beforePace * f.dt * 1.3f + 0.001f, "handoff snapped instead of following the final span");
            float tangentError = Vector3.Angle(f.body.velocity, f.path.Present.Ahead);
            Require(tangentError < 1f
                && Mathf.Abs(f.body.velocity.magnitude - beforePace) < 0.15f, "handoff injected a velocity impulse");
            float expected = Mathf.Repeat(LaunchPhase + f.path.Travelled / (2.5f * f.length), 1f);
            float phase = f.Phase, finishedAt = f.Progress;
            Require(Mathf.Abs(Mathf.DeltaAngle(phase * 360f, expected * 360f)) < 0.05f, "the wave phase reset at handoff");
            f.path.MoveTo(f.path.Present.Straight(0.1f * f.length));
            Require(f.Progress == finishedAt, "ordinary swimming advanced the completed jump's route clock");
            return $"phase {phase:F5} cycles, release tangent error {tangentError:F3}°";
        }

        static object Call(object target, string name, params object[] args) =>
            target.GetType().GetMethod(name, Instance)?.Invoke(target, args);

        static object Property(object target, string name) =>
            target.GetType().GetProperty(name, Instance)?.GetValue(target);

        static void Set(object target, string name, object value) =>
            target.GetType().GetField(name, Instance)?.SetValue(target, value);

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
