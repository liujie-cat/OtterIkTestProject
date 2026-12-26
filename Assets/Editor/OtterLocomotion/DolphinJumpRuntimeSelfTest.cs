using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
            public readonly Water water;
            public readonly DolphinJumpSettings tuning = new DolphinJumpSettings { apexHeightBL = ApexBL };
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
                water = waterObject.AddComponent<Water>();
                var otter = ObjectInScene("Otter");
                otter.transform.position = new Vector3(FixtureX, Surface - 0.035f, 0f);
                body = otter.AddComponent<Rigidbody>();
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
                typeof(OtterControls).GetField("dolphinJump")?.SetValue(controls, tuning);
                typeof(PathRider).GetField("dolphinJump")?.SetValue(rider, tuning);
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

            public BoxCollider Box(Vector3 position, Vector3 size)
            {
                GameObject obstacle = ObjectInScene("Clearance obstruction");
                obstacle.transform.position = position;
                var collider = obstacle.AddComponent<BoxCollider>();
                collider.size = size;
                Physics.SyncTransforms();
                return collider;
            }

            public MeshCollider Wall(Mesh mesh)
            {
                var obstacle = ObjectInScene("Non-convex clearance obstruction");
                obstacle.transform.position = body.position;
                var collider = obstacle.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                Physics.SyncTransforms();
                return collider;
            }

            public void SetForwardPoolEdge(float edge)
            {
                water.transform.position = new Vector3(FixtureX, Surface - 4f, edge - 40f);
                Physics.SyncTransforms();
            }

            public GearBody GearBody() => (GearBody)Call(controls, "Body");

            public void Input(params GestureKind[] input)
            {
                time += 0.11f;
                var gestures = Array.ConvertAll(input, kind => new Gesture { kind = kind, time = time });
                StepInput(new List<Gesture>(gestures), false);
            }

            public void PressJump()
            {
                time += 0.11f;
                StepInput(new List<Gesture>(), true);
            }

            void StepInput(List<Gesture> gestures, bool jumpPressed)
            {
                foreach (var gesture in gestures)
                {
                    if (gesture.kind == GestureKind.GoPress) Set(controls, "<GoHeld>k__BackingField", true);
                    if (gesture.kind == GestureKind.GoRelease) Set(controls, "<GoHeld>k__BackingField", false);
                }
                var events = new List<ControlEvent>();
                controls.Gears.Step(controls.gears, gestures, time, Vector3.forward * 10f, true, GearBody(), events, jumpPressed);
                var handler = (Action<ControlEvent>)typeof(OtterControls).GetField("Control", Instance).GetValue(controls);
                foreach (var e in events) handler?.Invoke(e);
            }

            public void Request(float? launchPaceBL = null)
            {
                int before = Requests;
                Input(GestureKind.GoPress, GestureKind.GoHoldBegin);
                Require(controls.Gears.Gait == Gait.Dolphin, "fixture did not enter Dolphin");
                Call(rider, "StartRequestedJump");
                Require(!Active, "holding the sprint press started a jump");
                PressJump();
                Require(Requests == before + 1, "W held plus one E press did not emit exactly one Jump");
                if (launchPaceBL is float pace) body.velocity = Vector3.forward * (pace * length);
                Call(rider, "StartRequestedJump");
            }

            public Buoyancy SetFlotation(bool afloat)
            {
                var buoyancy = body.gameObject.AddComponent<Buoyancy>();
                Set(buoyancy, "body", body);
                Set(buoyancy, "rider", rider);
                Set(buoyancy, "water", water);
                // This skinless fixture bypasses MeasureHull. Supply the same
                // initial hull sample before declaring buoyancy ready.
                Set(buoyancy, "<SurfaceHeight>k__BackingField", water.HeightAt(body.position));
                Set(buoyancy, "started", true);
                buoyancy.enabled = afloat;
                Call(buoyancy, "Float", afloat);
                Call(rider, "Awake");
                return buoyancy;
            }

            public void RepeatPress()
            {
                PressJump();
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
            public DolphinJumpPlanner Planner => (DolphinJumpPlanner)Jump.GetType().GetField("planner", Instance).GetValue(Jump);
            public Vector3 Steering => Planner.SteeringHeading;

            public void Begin(float? launchPaceBL = null)
            {
                Request(launchPaceBL);
                Require(Active && Stage == DolphinJumpStage.Launch && path.Future.Count > 0,
                    "the emitted Jump was never consumed into a committed Launch");
            }

            public void BeginWithAim(Vector3 direction)
            {
                Input(GestureKind.GoPress, GestureKind.GoHoldBegin);
                Call(rider, "StartRequestedJump");
                PressJump();
                Set(controls.Gears, "<Heading>k__BackingField", direction.normalized);
                Call(rider, "StartRequestedJump");
                Require(Active && Stage == DolphinJumpStage.Launch && path.Future.Count > 0,
                    "the aimed launch was never consumed into a committed Launch");
            }

            public void Step()
            {
                Presolve();
                Physics.Simulate(dt);
                Call(rider, "FinishJumpStep");
            }

            public void Presolve()
            {
                Call(drag, "FixedUpdate");
                Call(controls, "FixedUpdate");
                Call(webs, "FixedUpdate");
                if (Active) Call(rider, "StepJump", dt);
                else Call(rider, "FixedUpdate");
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
                Check("air steering responds before the ordinary body-heading delay", ImmediateAirSteering);
                Check("an unchanged pre-launch pointer does not become a recovery turn", UnchangedLaunchAim);
                Check("Space held before wet entry selects underwater recovery", DiveHeldBeforeWetEntry);
                Check("Space during surfacing replaces only the future and joins DivePath", DiveDuringSurfacing);
                Check("light Space tap during surfacing branches to cruising dive", DiveTapDuringSurfacing);
                Check("post-entry whip triggers 3D bulge coil, inside-shoulder bank, and surface turn", RibbonWhipCoilAndBank);
                Check("PathRider.Lay preserves ribbon bank across chest and hips without inversion", RibbonSpineRollNotInverted);
                Check("an airborne Space tap released before entry is consumed", AirborneDiveTapConsumed);
                Check("recovery bounds chest hip tail frame and semantic-roll deltas", RecoveryBodySampleDeltas);
                Check("active jump cannot retrigger or queue another jump", NoRetrigger);
                Check("pending seam jumps cancel on invalid state and timeout", PendingCancellation);
                Check("handoff preserves position, velocity, phase and travelled spine history", Handoff);
                Check("launch is anchored on actual chest without modifying prior history", LaunchSeam);
                Check("exact physical apex also has horizontal velocity", ApexTangent);
                Check("clearance includes the historical tail and the head past the endpoint", WholeEnvelope);
                Check("late recovery contact waits, then returns to the wave from the actual pose", LateRecovery);
                Check("clear late recovery with no feasible connector hands off at its factual pose", LateRecoveryNoConnector);
                Check("a separating non-convex overlap is allowed, but not a second face", ConcaveEscape);
                Check("only the post-physics ownership boundary can release", FixedBoundary);
                Check("buoyancy toggles preserve the saved state and cancel safely", RestoreOnDisable);
                Check("destroyed water cancels safely on the fixed boundary", LostWater);
                Check("the controller owns the jump tuning snapshot", ControllerSetting);
                Check("ordinary fixed steps carry the seam phase and tangent without Update", PostReleaseWave);
                Check("post-rejoin steering remains subject to the runtime clearance veto", SteerRejoined);
                Check("water drag does not submit a cancelling force pair", NoDragSubmission);
                Check("wet stroke intent changes curve pace, not launch or physical impulse", WetPace);
                Check("limbs recover their stroke by individual immersion", PerLimbImmersion);
                Check("handoff follows the buoyancy mode left selected", BuoyancyModeAtHandoff);
                Check("a tail-only convex overlap can be left without chest contact", TailOnlyEscape);
                Check("non-contact drift preserves route, history and unvisited milestones", NonContactDrift);
                Check("contact after drift measures only the contact step", ContactAfterDrift);
                Check("launch preserves the rendered spine and tail across the anchor", RenderedLaunchSeam);
                Check("a blocked non-contact correction uses a clear route without false progress", BlockedCorrection);
                Check("an airborne blocked reroute retains control across later ticks in both buoyancy modes", ObstructedCorrection);
                Check("a changing wave under the future handoff cannot swallow E", () => TroughAtTakeoff(false));
                Check("a steady trough at arrival still requires a wet handoff", () => TroughAtTakeoff(true));
                Check("a dry late recovery cannot hand off; it finds a nearby wet exit", DryRecoveryExit);
                Check("a dry wave at the footprint edge cannot strand the jump", () => FootprintEdge(dry: true));
                Check("a wet chest at the footprint edge still needs room for the handoff", () => FootprintEdge(dry: false));
                Check("a dry recovery wave on open water previews a wet exit without snapping", OpenWaterDryWave);
                Check("an unsafe pace extension at the pool edge falls back to a clear base route", FootprintPaceFallback);
                Check("late transient contact can release inside the launch's shoreline reservation", TransientContactAtPoolEdge);
                Check("stationary Park finishes recovery and releases heave", () => StoppedRecoveryHeave(upright: false));
                Check("stationary Periscope finishes recovery and takes over heave", () => StoppedRecoveryHeave(upright: true));
                Check("dive on the first ordinary tick preserves the heave baseline and takes over", ImmediateDiveHandoff);
                Check("posture on the first ordinary tick replans from the heave seam", ImmediatePostureHandoff);
                Check("rear-only non-convex overlaps can separate without chest contact", RearMeshEscape);
                Check("takeoff pace changes reach while preserving the physical apex", PaceSetsReach);
                Check("a blocked pace extension retries the clear base launch", ObstructedPaceExtension);
                Check("releasing W cancels a takeoff that was waiting for a compatible wave phase", CancelWaveRetry);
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
            return "only the held-W E press committed a launch, with translation deferred to physics";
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
                    f.tuning.apexHeightBL *= 2f;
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
            Require(!f.rider.JumpPending && f.rider.LastJumpBlockedAt == Time.time,
                "a blocked launch must be distinguishable from a pending wet stroke");
            UnityEngine.Object.DestroyImmediate(obstacle);
            Call(f.rider, "StartRequestedJump");
            Require(!f.Active, "removing an obstacle replayed its rejected takeoff");
            f.Request();
            Require(f.Active, "the same launch remained rejected with the obstacle removed");
            return "rejected an obstacle beside the chest centerline before commit";
        }

        static string CancelWaveRetry()
        {
            using var f = new Fixture();
            PathPoint original = f.path.Present, overCurved = original;
            overCurved.turn = Vector3.right * (2f / (f.tuning.minRadiusBL * f.length));
            Set(f.path, "present", overCurved);
            f.Request();
            Require(!f.Active && (bool)typeof(PathRider).GetField("jumpRequested", Instance).GetValue(f.rider),
                "an incompatible takeoff frame did not retain the edge");

            // Observe the raw key release before the debounced GoRelease gesture.
            Set(f.controls, "<GoHeld>k__BackingField", false);
            Require(f.controls.Gears.JumpEligible, "the gear gate was already closed before the key release");
            Set(f.path, "present", original);
            Call(f.rider, "StartRequestedJump");
            Require(!f.Active && !(bool)typeof(PathRider).GetField("jumpRequested", Instance).GetValue(f.rider),
                "releasing W let the pending jump survive");
            f.Request();
            Require(f.Active, "a fresh E press could not launch after cancelling the previous one");
            return "one rejected stroke waited; releasing W consumed it; a fresh E launched";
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

        static string PendingCancellation()
        {
            void Pending(Fixture f)
            {
                Set(f.rider, "maneuvering", true);
                f.Input(GestureKind.GoPress, GestureKind.GoHoldBegin);
                f.PressJump();
                Require(f.Requests == 1, "posture seam did not publish one Jump");
                Call(f.rider, "StartRequestedJump");
                Require((bool)typeof(PathRider).GetField("jumpRequested", Instance).GetValue(f.rider),
                    "the sole posture rejection was not retained");
            }

            void RequireConsumed(Fixture f, string state)
            {
                Require(!(bool)typeof(PathRider).GetField("jumpRequested", Instance).GetValue(f.rider),
                    $"{state} left a pending request");
                Set(f.rider, "maneuvering", false);
                Call(f.rider, "StartRequestedJump");
                Require(!f.Active, $"{state} replayed a pending request");
            }

            using (var f = new Fixture())
            {
                Pending(f);
                f.Input(GestureKind.BackPress, GestureKind.BackRelease);
                Call(f.rider, "StartRequestedJump");
                RequireConsumed(f, "back");
            }
            using (var f = new Fixture())
            {
                Pending(f);
                f.Input(GestureKind.DivePress);
                Call(f.rider, "StartRequestedJump");
                RequireConsumed(f, "dive");
            }
            using (var f = new Fixture())
            {
                Pending(f);
                Set(f.rider, "jumpRequestedAt", Time.time - 3f);
                Call(f.rider, "StartRequestedJump");
                RequireConsumed(f, "timeout");
            }
            using (var f = new Fixture())
            {
                f.Begin();
                f.DriveTo(DolphinJumpStage.Airborne);
                Set(f.rider, "jumpRequested", true);
                Set(f.rider, "jumpRequestedAt", Time.time);
                Call(f.rider, "StartRequestedJump");
                Require(!(bool)typeof(PathRider).GetField("jumpRequested", Instance).GetValue(f.rider),
                    "airborne jump retained a pending request");
                f.DriveTo(DolphinJumpStage.Recovery);
                Set(f.rider, "jumpRequested", true);
                Set(f.rider, "jumpRequestedAt", Time.time);
                Call(f.rider, "StartRequestedJump");
                Require(!(bool)typeof(PathRider).GetField("jumpRequested", Instance).GetValue(f.rider),
                    "recovery retained a pending request");
            }
            return "back, dive, timeout, airborne and recovery each consumed the request without replay";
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
            Require(widest <= 22.02f && largestChange <= 60f * 0.017f + 0.02f,
                $"steer angle {widest:F2}° or fixed-step delta {largestChange:F3}° exceeded the settings");
            return $"left/right and post-apex reversal; max {widest:F2}° and {largestChange:F3}°/step";
        }

        static string ImmediateAirSteering()
        {
            using var f = new Fixture(dt: 0.02f);
            f.controls.gears.headLead = 0.5f;
            f.Begin();
            f.Guide(Vector3.right);
            f.Step();
            float accepted = Vector3.SignedAngle(Vector3.forward, f.Steering, Vector3.up);
            Require(accepted > 0.1f,
                $"air steering waited for BodyHeading instead of using live aim ({accepted:F3}°)");
            Require(accepted <= f.tuning.steerRateDeg * f.dt + 0.02f,
                $"live aim bypassed the steering rate limit ({accepted:F3}°)");
            return $"live aim changed the accepted curve by {accepted:F3}° before the 0.5 s body delay";
        }

        static string UnchangedLaunchAim()
        {
            using var f = new Fixture();
            f.BeginWithAim(Vector3.right);
            f.Step();
            float flight = Vector3.SignedAngle(Vector3.forward, f.Steering, Vector3.up);
            float recovery = Vector3.SignedAngle(Vector3.forward,
                Vector3.ProjectOnPlane(f.Planner.RecoveryTarget.Ahead, Vector3.up).normalized, Vector3.up);
            Require(Mathf.Abs(flight) < 0.1f && Mathf.Abs(recovery) < 0.1f,
                $"unchanged launch aim became flight/recovery steering {flight:F2}°/{recovery:F2}°");
            float endpointDepth = f.water.Depth(f.Planner.RecoveryTarget.position);
            float endpointPitch = Mathf.Asin(Mathf.Clamp(f.Planner.RecoveryTarget.Ahead.y, -1f, 1f)) * Mathf.Rad2Deg;
            Require(endpointDepth >= 0f && endpointDepth <= 0.01f * f.length && Mathf.Abs(endpointPitch) < 1f,
                $"no-input curve ends {endpointDepth / f.length:F2} BL below the surface at {endpointPitch:F1}° instead of surfacing level");
            f.DriveTo(DolphinJumpStage.Recovery);
            int ticks = 0;
            while (f.Active && ticks++ < 240) f.Step();
            float depth = f.water.Depth(f.body.position);
            Require(!f.Active && ticks < 160 && depth <= 0.01f * f.length,
                $"no-input recovery stayed active/deep after {ticks} ticks (active={f.Active}, depth={depth / f.length:F2} BL)");
            return $"the takeoff aim stayed neutral and the curve surfaced level in {ticks} recovery ticks";
        }

        static string DiveHeldBeforeWetEntry()
        {
            using var f = new Fixture();
            Set(f.rider, "dive", f.controls.DivePath);
            f.Begin();
            f.DriveTo(DolphinJumpStage.Airborne);
            f.Input(GestureKind.DivePress, GestureKind.DiveHoldBegin);
            f.DriveTo(DolphinJumpStage.Recovery);
            float endpointDepth = f.water.Depth(f.Planner.RecoveryTarget.position);
            Require(f.controls.Gears.Diving && f.controls.Gears.Descending,
                "Space held before wet entry was consumed instead of selecting remain-underwater recovery");
            Require(endpointDepth > 0.15f * f.length && !f.controls.DivePath.Under,
                $"held-entry recovery joined DivePath before its Screw endpoint (endpoint depth {endpointDepth / f.length:F2} BL)");
            f.Input(GestureKind.DiveRelease);
            Require(f.Active && f.controls.Gears.Diving && !f.controls.Gears.Descending,
                "releasing Space before handoff kept the held descent latched");
            for (int i = 0; i < 500 && f.Active; i++) f.Step();
            Require(!f.Active && f.controls.DivePath.Under && !f.controls.Gears.Descending,
                "held-entry recovery did not join DivePath at its exact endpoint");
            PathPoint endpoint = f.path.Present;
            float height = f.body.position.y - Surface - f.rider.middle;
            float expectedPitch = Mathf.Asin(Mathf.Clamp(endpoint.Ahead.y, -1f, 1f));
            float joinedPitch = Mathf.Atan2(f.controls.DivePath.Height(0.02f) - f.controls.DivePath.Height(0f), 0.02f);
            Require(Mathf.Abs(f.controls.DivePath.Height(0f) - height) < 0.02f
                && Mathf.Abs(joinedPitch - expectedPitch) < 0.01f,
                "held-entry endpoint did not preserve DivePath position and pitch");
            return $"underwater endpoint {endpointDepth / f.length:F2} BL joined continuously after the Screw";
        }

        static string DiveDuringSurfacing()
        {
            using var f = new Fixture();
            Set(f.rider, "dive", f.controls.DivePath);
            f.Begin();
            f.DriveTo(DolphinJumpStage.Recovery);
            for (int i = 0; i < 8 && f.Active; i++) f.Step();
            var past = f.path.Past.ToArray();
            PathPoint present = f.path.Present;
            float progress = f.Progress;
            float oldEnd = f.Planner.RecoveryEnd;
            Vector3 incoming = f.body.velocity;
            f.Input(GestureKind.DivePress, GestureKind.DiveHoldBegin);
            f.Presolve();
            Require(f.controls.Gears.Diving,
                "Space pressed during surfacing did not select the rising-to-diving recovery");
            Require(f.path.Past.SequenceEqual(past) && f.path.Present.Equals(present) && f.Progress == progress,
                "surfacing-to-dive retarget changed Past, Present, or consumed a crossed stage knot");
            Require(f.Planner.RecoveryEnd != oldEnd
                && f.water.Depth(f.Planner.RecoveryTarget.position) > 0.25f * f.length
                && f.Planner.RecoveryTarget.position.y < present.position.y - 0.1f,
                "surfacing-to-dive retarget did not replace the future suffix with a descending endpoint");
            Require(!f.controls.DivePath.Under,
                "surfacing-to-dive retarget joined DivePath before the replacement Screw endpoint");
            FinishBranchStep(f, progress, incoming);
            for (int i = 0; i < 500 && f.Active; i++) f.Step();
            PathPoint endpoint = f.path.Present;
            float expectedPitch = Mathf.Asin(Mathf.Clamp(endpoint.Ahead.y, -1f, 1f));
            float joinedPitch = Mathf.Atan2(f.controls.DivePath.Height(0.02f) - f.controls.DivePath.Height(0f), 0.02f);
            Require(!f.Active && f.controls.DivePath.Under
                && Mathf.Abs(f.controls.DivePath.Height(0f) - (f.body.position.y - Surface - f.rider.middle)) < 0.02f
                && Mathf.Abs(joinedPitch - expectedPitch) < 0.01f,
                "rising-to-diving Screw did not hand off continuously to DivePath");
            return "Past stayed exact, the branch kept swimming on the same tick, and DivePath joined continuously";
        }

        static string DiveTapDuringSurfacing()
        {
            using var f = new Fixture();
            Set(f.rider, "dive", f.controls.DivePath);
            f.Begin();
            f.DriveTo(DolphinJumpStage.Recovery);
            for (int i = 0; i < 8 && f.Active; i++) f.Step();
            var past = f.path.Past.ToArray();
            PathPoint present = f.path.Present;
            float progress = f.Progress;
            float oldEnd = f.Planner.RecoveryEnd;
            Vector3 incoming = f.body.velocity;
            f.Input(GestureKind.DivePress, GestureKind.DiveRelease);
            f.Presolve();
            bool diveRec = (bool)f.Jump.GetType().GetProperty("DiveRecovery", Instance).GetValue(f.Jump);
            Require(diveRec && f.controls.Gears.Diving && !f.controls.Gears.Descending,
                $"light Space tap during surfacing did not select level cruise dive (diveRec={diveRec}, diving={f.controls.Gears.Diving}, desc={f.controls.Gears.Descending})");
            Require(f.path.Past.SequenceEqual(past) && f.path.Present.Equals(present) && f.Progress == progress,
                "light Space tap changed Past, Present, or consumed a crossed stage knot");
            Require(f.Planner.RecoveryEnd != oldEnd
                && f.water.Depth(f.Planner.RecoveryTarget.position) > 0.25f * f.length
                && f.Planner.RecoveryTarget.position.y < present.position.y - 0.1f,
                "light Space tap did not replace the future suffix with an underwater cruise endpoint");
            FinishBranchStep(f, progress, incoming);
            for (int i = 0; i < 500 && f.Active; i++) f.Step();
            PathPoint endpoint = f.path.Present;
            float expectedPitch = Mathf.Asin(Mathf.Clamp(endpoint.Ahead.y, -1f, 1f));
            float joinedPitch = Mathf.Atan2(f.controls.DivePath.Height(0.02f) - f.controls.DivePath.Height(0f), 0.02f);
            Require(!f.Active && f.controls.DivePath.Under
                && Mathf.Abs(f.controls.DivePath.Height(0f) - (f.body.position.y - Surface - f.rider.middle)) < 0.02f
                && Mathf.Abs(joinedPitch - expectedPitch) < 0.01f,
                "light Space tap dive did not hand off continuously to DivePath");
            return $"tapped dive switched without hold (Descending=False) and joined DivePath at depth {f.water.Depth(endpoint.position) / f.length:F2} BL";
        }

        static void FinishBranchStep(Fixture f, float progress, Vector3 incoming)
        {
            Require(Vector3.Dot(f.body.velocity, incoming.normalized) > 0.8f * incoming.magnitude,
                "committing a dive branch stopped or reversed the current motion");
            Physics.Simulate(f.dt);
            Call(f.rider, "FinishJumpStep");
            Require(f.Progress > progress, "the cleared dive branch did not advance in the same solver tick");
        }

        static string RibbonWhipCoilAndBank()
        {
            var basePosition = typeof(DolphinJumpPlanner).GetMethod("BasePosition", BindingFlags.Static | BindingFlags.NonPublic);
            float leftBank = 0f, rightBank = 0f, smallestBulge = float.PositiveInfinity;
            foreach (float targetYaw in new[] { -170f, 170f })
            {
                using var f = new Fixture(dt: 0.017f);
                f.Begin();
                f.DriveTo(DolphinJumpStage.Reentry);
                Vector3 aim = Quaternion.AngleAxis(targetYaw, Vector3.up) * Vector3.forward;
                float peakWorldRoll = 0f, bulge = 0f, dip = 0f;
                for (int i = 0; i < 400 && f.Active; i++)
                {
                    f.Guide(aim);
                    f.Step();
                    PathPoint p = f.path.Present;
                    Vector3 baseline = (Vector3)basePosition.Invoke(null, new object[] { p });
                    bulge = Mathf.Max(bulge, Vector3.Distance(baseline, p.position) / f.length);
                    dip = Mathf.Max(dip, (baseline.y - p.position.y) / f.length);
                    Vector3 sky = Vector3.ProjectOnPlane(Vector3.up, p.Ahead);
                    if (sky.sqrMagnitude > 1e-4f)
                    {
                        float wr = Vector3.SignedAngle(sky, p.frame * Vector3.up, p.Ahead);
                        if (Mathf.Abs(wr) > Mathf.Abs(peakWorldRoll)) peakWorldRoll = wr;
                    }
                }
                Require(!f.Active, $"whip {targetYaw:F0}° did not complete recovery");
                Require(bulge > 0.07f && dip > 0.04f,
                    $"whip {targetYaw:F0}° did not swim below its base route (bulge {bulge:F3}, dip {dip:F3} BL)");
                Require(Mathf.Abs(peakWorldRoll) >= 20f && Mathf.Abs(peakWorldRoll) <= 36f,
                    $"whip {targetYaw:F0}° bank {peakWorldRoll:F1}° outside 20..36°");
                // In Unity, turning right (+yaw) dips right shoulder down => negative Z worldRoll;
                // turning left (-yaw) dips left shoulder down => positive Z worldRoll.
                Require(targetYaw > 0f ? peakWorldRoll < -18f : peakWorldRoll > 18f,
                    $"whip {targetYaw:F0}° banked the wrong shoulder (peak worldRoll {peakWorldRoll:F1}°)");
                float endDepth = f.water.Depth(f.body.position);
                float endErr = Vector3.Angle(Vector3.ProjectOnPlane(f.path.Present.Ahead, Vector3.up).normalized, aim);
                Require(endDepth >= 0f && endDepth <= 0.01f * f.length && endErr < 3f,
                    $"whip {targetYaw:F0}° ended at depth {endDepth / f.length:F3} BL, heading error {endErr:F2}°");
                if (targetYaw < 0f) leftBank = peakWorldRoll;
                else rightBank = peakWorldRoll;
                smallestBulge = Mathf.Min(smallestBulge, bulge);
            }
            return $"±170° whips swam {smallestBulge:F2} BL off the base line; world roll {leftBank:F1}°/{rightBank:F1}°";
        }

        static string RibbonSpineRollNotInverted()
        {
            using var f = new Fixture(dt: 0.017f);
            var parent = f.body.transform;
            Transform Node(string name, Transform p, float back)
            {
                var t = new GameObject(name).transform;
                t.SetParent(p, false);
                t.localPosition = new Vector3(0f, 0f, -back * f.length);
                t.localRotation = Quaternion.identity;
                return t;
            }
            var hip = Node(OtterRig.Hip, parent, 0.36f);
            var torso = Node("Torso shadow", parent, 0.18f);
            var chest = Node(OtterRig.Chest, parent, 0f);
            var decoupler = parent.gameObject.AddComponent<SpineDecouplerWithShadows>();
            decoupler.spineJoints = Array.Empty<Transform>();
            decoupler.shadowNodes.AddRange(new[] { hip, torso, chest });
            var composer = parent.gameObject.AddComponent<SpineComposer>();
            composer.decoupler = decoupler;
            f.rider.composer = composer;
            Call(composer, "Start");
            Call(f.rider, "Start");
            Set(f.rider, "water", f.water);
            Set(f.rider, "laid", 1f);

            f.Begin();
            f.DriveTo(DolphinJumpStage.Reentry);
            Vector3 aim = Quaternion.AngleAxis(170f, Vector3.up) * Vector3.forward;
            float bestRibbonBank = 0f, chestShadowBank = 0f, hipShadowBank = 0f;
            var basePoses = (Quaternion[])typeof(SpineComposer).GetField("basePose", Instance).GetValue(composer);
            for (int tick = 0; tick < 120 && f.Active; tick++)
            {
                f.Guide(aim);
                f.Step();
                Call(f.rider, "Lay", true);
                hip.localRotation = basePoses[0] * Quaternion.Euler(0f, 0f, f.rider.RollAt(0));
                torso.localRotation = basePoses[1] * Quaternion.Euler(0f, 0f, f.rider.RollAt(1));
                chest.localRotation = basePoses[2] * Quaternion.Euler(0f, 0f, f.rider.RollAt(2));
                PathPoint p = f.path.Present;
                Vector3 sky = Vector3.ProjectOnPlane(Vector3.up, p.Ahead);
                float ribbonRightDown = sky.sqrMagnitude > 1e-4f
                    ? -Vector3.SignedAngle(sky, p.frame * Vector3.up, p.Ahead) : 0f;
                if (ribbonRightDown > bestRibbonBank)
                {
                    bestRibbonBank = ribbonRightDown;
                    chestShadowBank = ShadowRightDown(chest);
                    hipShadowBank = ShadowRightDown(hip);
                }
            }
            Require(bestRibbonBank > 18f, $"right whip never reached >18° bank ({bestRibbonBank:F1}°)");
            Require(Mathf.Abs(chestShadowBank - bestRibbonBank) < 4f && hipShadowBank > 15f,
                $"PathRider.Lay cancelled or inverted ribbon bank: ribbon={bestRibbonBank:F1}°, chest={chestShadowBank:F1}°, hip={hipShadowBank:F1}°");
            return $"ribbon bank {bestRibbonBank:F1}° -> chest shadow {chestShadowBank:F1}°, hip shadow {hipShadowBank:F1}°";

            static float ShadowRightDown(Transform shadow)
            {
                Vector3 axis = shadow.forward;
                Vector3 top = Vector3.ProjectOnPlane(shadow.up, axis);
                Vector3 sky = Vector3.ProjectOnPlane(Vector3.up, axis);
                return -Vector3.SignedAngle(sky, top, axis);
            }
        }

        static string AirborneDiveTapConsumed()
        {
            using var f = new Fixture();
            Set(f.rider, "dive", f.controls.DivePath);
            f.Begin();
            f.DriveTo(DolphinJumpStage.Airborne);
            f.Input(GestureKind.DivePress, GestureKind.DiveRelease);
            f.DriveTo(DolphinJumpStage.Recovery);
            Require(!f.controls.Gears.Diving && !f.controls.Gears.Descending && !f.controls.DivePath.Under,
                "airborne Space tap replayed after wet entry");
            return "press and release were spent before the wet crossing";
        }

        static string RecoveryBodySampleDeltas()
        {
            using var f = new Fixture(dt: 0.017f);
            f.Begin();
            f.DriveTo(DolphinJumpStage.Recovery);
            float[] stations = { 0f, -0.36f * f.length, -f.length };
            PathPoint[] previous = stations.Select(f.path.Sample).ToArray();
            float[] previousRibbon = previous.Select(RibbonRoll).ToArray();
            float[] maxFrame = new float[stations.Length], maxRoll = new float[stations.Length];
            float[] maxRibbon = new float[stations.Length];
            float maxTwist = 0f;
            for (int tick = 0; tick < 500 && f.Active; tick++)
            {
                float yaw = (tick & 1) == 0 ? 140f : -140f;
                f.Guide(Quaternion.AngleAxis(yaw, Vector3.up) * Vector3.forward);
                f.Step();
                for (int i = 0; i < stations.Length; i++)
                {
                    PathPoint sample = f.path.Sample(stations[i]);
                    maxFrame[i] = Mathf.Max(maxFrame[i], Quaternion.Angle(previous[i].frame, sample.frame));
                    maxRoll[i] = Mathf.Max(maxRoll[i], Mathf.Abs(Mathf.DeltaAngle(previous[i].roll, sample.roll)));
                    float ribbonRoll = RibbonRoll(sample);
                    maxRibbon[i] = Mathf.Max(maxRibbon[i], Mathf.Abs(Mathf.DeltaAngle(previousRibbon[i], ribbonRoll)));
                    previousRibbon[i] = ribbonRoll;
                    previous[i] = sample;
                }
                maxTwist = Mathf.Max(maxTwist, maxRibbon.Select((_, i) =>
                    Mathf.Abs(Mathf.DeltaAngle(previousRibbon[0], previousRibbon[i]))).Max());
            }
            string frames = string.Join("/", maxFrame.Select(v => v.ToString("F2")));
            string rolls = string.Join("/", maxRoll.Select(v => v.ToString("F2")));
            string ribbonDeltas = string.Join("/", maxRibbon.Select(v => v.ToString("F2")));
            Require(!f.Active && f.Progress - f.Planner.AirborneEnd <= 8.01f * f.length,
                "continuous mouse reversals kept postponing the wet handoff");
            Require(maxFrame.All(v => v < 6f),
                $"chest/hip/tail frame deltas were unbounded: {frames}°");
            Require(maxRoll.All(v => v < 0.1f),
                $"geometry bank changed chest/hip/tail semantic roll: {rolls}°");
            // Signed world-roll is ill-conditioned near a vertical tangent; the invariant checks are the
            // quaternion frame delta and the roll span across the body-length ribbon.
            Require(maxTwist < 35f,
                $"recovery ribbon twisted across the body: roll Δ {ribbonDeltas}°, body span {maxTwist:F2}°");
            return $"max frame Δ {frames}°, ribbon-roll Δ {ribbonDeltas}°/span {maxTwist:F2}°, semantic-roll Δ {rolls}°";

            static float RibbonRoll(PathPoint point)
            {
                Vector3 level = Vector3.ProjectOnPlane(Vector3.up, point.Ahead);
                return level.sqrMagnitude < 1e-6f ? point.roll
                    : Vector3.SignedAngle(level, point.frame * Vector3.up, point.Ahead);
            }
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

        static string LaunchSeam()
        {
            using var f = new Fixture();
            f.path.Shift(Vector3.down * 0.07f);
            Vector3 prior = f.path.Past[0].position, actual = f.body.position;
            float[] stations = { -0.015f, -0.009f, -0.005f, -0.0001f };
            PathPoint[] history = stations.Select(f.path.Sample).ToArray();
            f.Begin();
            Require(f.path.Past[0].position == prior && f.path.Travelled == 0f, "takeoff rewrote or invented travelled history");
            Require(Vector3.Distance(f.path.Present.position, actual) < 1e-5f, "launch committed a different start from the physical chest");
            Require(Mathf.Abs(f.rider.JumpApexHeight - (actual.y + ApexBL * f.length)) < 1e-5f,
                "apex height was measured from the virtual swim track");
            for (int i = 0; i < stations.Length; i++)
                Require(history[i].Equals(f.path.Sample(stations[i])), $"takeoff changed interpolated history at {stations[i]:F5} m");
            for (int i = 0; i < 20; i++)
            {
                Vector3 before = f.body.position;
                f.Step();
                Require(Vector3.Distance(f.path.Present.position, f.body.position) < 1e-4f
                    && Vector3.Distance(before, f.body.position) < 2.5f * 1.8f * f.length * f.dt,
                    "the followed target stretched or disagreed with the recorded route during launch");
                for (int j = 0; j < stations.Length; j++)
                {
                    Vector3 change = f.path.Sample(stations[j] - f.Progress).position - history[j].position;
                    Require(change.magnitude < 2e-6f,
                        $"growth of the new branch changed old history by {change:G8} m at station {stations[j]} (tick {i})");
                }
            }
            return "same chest, route and history on each of the first 20 solver ticks";
        }

        static string ApexTangent()
        {
            var heights = new List<string>();
            foreach (float height in new[] { 0.45f, 1.25f, 3f })
            {
                using var f = new Fixture(dt: 0.055f);
                f.tuning.apexHeightBL = height;
                float expected = f.body.position.y + height * f.length;
                f.Begin();
                for (int i = 0; i < 300 && !f.ApexVisited; i++) f.Step();
                Require(f.ApexVisited && Mathf.Abs(f.body.position.y - expected) < 1e-5f
                    && Mathf.Abs(f.path.Present.Ahead.y) < 1e-5f && Mathf.Abs(f.body.velocity.y) < 1e-5f,
                    $"{height} BL: apex={f.body.position.y:F6}/{expected:F6} m, Y velocity={f.body.velocity.y:F6} m/s");
                heights.Add($"{f.body.position.y:F6}");
            }
            return $"min/default/max physical apex {string.Join("/", heights)} m with zero vertical velocity";
        }

        static string WholeEnvelope()
        {
            bool tail, head, front, ceiling;
            Vector3 end, peak, direction;
            using (var clear = new Fixture())
            {
                clear.Begin(1.2f);
                end = clear.path.Sample(clear.path.FutureLength).position;
                peak = clear.path.Sample(clear.Planner.ApexS).position;
                direction = clear.path.Sample(clear.path.FutureLength).Ahead;
            }
            using (var f = new Fixture())
            {
                f.Box(end + 0.51f * f.length * direction, f.length * new Vector3(0.13f, 0.3f, 0.04f));
                f.Request(1.2f);
                head = !f.Active;
            }
            using (var f = new Fixture())
            {
                f.Box(f.body.position - Vector3.forward * (0.83f * f.length), f.length * new Vector3(0.25f, 0.2f, 0.12f));
                f.Request();
                tail = !f.Active;
            }
            using (var f = new Fixture())
            {
                f.Box(f.body.position + Vector3.forward * (0.8f * f.length), f.length * new Vector3(1f, 2f, 0.08f));
                f.Request();
                front = !f.Active;
            }
            using (var f = new Fixture())
            {
                f.Box(peak + Vector3.up * (0.28f * f.length), f.length * new Vector3(1f, 0.05f, 0.55f));
                f.Request(1.2f);
                ceiling = !f.Active;
            }
            Require(tail && head && front && ceiling, $"blocked: historical tail={tail}, head lead={head}, front={front}, low ceiling={ceiling}");
            return "all four candidates rejected before changing ownership";
        }

        static void ToLateRecovery(Fixture f)
        {
            f.Begin();
            f.DriveTo(DolphinJumpStage.Recovery);
            for (int i = 0; i < 300 && f.Active && f.path.FutureLength > 0.29f * f.length; i++) f.Step();
            Require(f.Active && f.path.FutureLength > 0f && f.path.FutureLength < 0.3f * f.length, "missed late recovery");
        }

        static string LateRecovery()
        {
            using var f = new Fixture();
            ToLateRecovery(f);
            float progress = f.Progress, travelled = f.path.Travelled;
            Vector3 contact = f.body.position - Vector3.forward * (0.015f * f.length);
            var wall = f.Box(contact + Vector3.forward * (0.3f * f.length), f.length * new Vector3(4f, 2f, 0.08f));
            f.body.position = contact;
            Call(f.Jump, "RecordContact", new[] { contact }, Vector3.back);
            for (int i = 0; i < 24; i++) f.Step();
            Require(f.Active && f.Progress == progress && f.path.Travelled > travelled,
                "persistent obstacle was crossed or spent contact as forward route progress");
            wall.enabled = false;
            float largest = 0f, curvature = 0f;
            for (int i = 0; i < 400 && f.Active; i++)
            {
                Vector3 before = f.body.position;
                f.Step();
                largest = Mathf.Max(largest, Vector3.Distance(before, f.body.position));
                foreach (PathPoint p in f.path.Future) curvature = Mathf.Max(curvature, p.Curvature);
            }
            Require(!f.Active && largest < 0.1f * f.length && curvature <= 1.001f / (f.tuning.minRadiusBL * f.length),
                $"late recovery stranded or snapped: active={f.Active}, max step={largest:F4}, curvature={curvature:F4}");
            return $"24 blocked ticks, then clean handoff; max step {largest:F4} m";
        }

        static string ConcaveEscape()
        {
            (bool finished, float progress) TryEscape(bool secondFace)
            {
                using var f = new Fixture();
                ToLateRecovery(f);
                float p = f.Progress, l = f.length;
                var mesh = new Mesh();
                try
                {
                    var vertices = new List<Vector3>();
                    var triangles = new List<int>();
                    void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
                    {
                        int n = vertices.Count;
                        vertices.AddRange(new[] { a * l, b * l, c * l, d * l });
                        triangles.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
                    }
                    // The tail also starts beside the wall. Shortening the wall behind the chest
                    // would require the tail to enter a *new* overlap, which is not separation.
                    Quad(new Vector3(0.28f, -1, -1.6f), new Vector3(0.28f, -1, 0.05f),
                        new Vector3(0.28f, 1, 0.05f), new Vector3(0.28f, 1, -1.6f));
                    if (secondFace)
                        Quad(new Vector3(-2, -1, 0.64f), new Vector3(-2, 1, 0.64f),
                            new Vector3(2, 1, 0.64f), new Vector3(2, -1, 0.64f));
                    mesh.SetVertices(vertices);
                    mesh.SetTriangles(triangles, 0);
                    f.Wall(mesh);
                    Call(f.Jump, "RecordContact", new[] { f.body.position }, Vector3.left);
                    for (int i = 0; i < 250 && f.Active; i++) f.Step();
                    return (!f.Active, f.Progress - p);
                }
                finally { UnityEngine.Object.DestroyImmediate(mesh); }
            }
            var clear = TryEscape(false);
            var blocked = TryEscape(true);
            Require(clear.finished && !blocked.finished && blocked.progress < 0.025f,
                $"non-convex escape={clear.finished}, crossing second face={blocked.progress:F4} m");
            return "left the initial overlap, but rejected another face of the same mesh";
        }

        static string LateRecoveryNoConnector()
        {
            using var f = new Fixture();
            // A valid recovery can take longer than the history ring (normally 1.5 BL on the rig).
            f.tuning.recoveryLengthBL = 3.5f;
            ToLateRecovery(f);
            f.body.position -= Vector3.up * (0.12f * f.length);
            Vector3 chest = f.body.position;
            Call(f.Jump, "RecordContact", new[] { chest }, Vector3.back);
            PathPoint at = f.path.Present;
            // Model a connector that cannot carry its remaining contact-frame correction within a legal span.
            Set(f.Jump, "remainingFrameBlend", 2000f);
            Set(f.Jump, "contactFrame", at.frame);
            float progress = f.Progress, phase = f.Phase;
            for (int i = 0; i < 30 && f.Active; i++) f.Step();
            Require(!f.Active && f.Progress == progress && Vector3.Distance(chest, f.body.position) < 0.001f,
                "no-connector recovery remained active or snapped to a new position");
            Require(Vector3.Angle(f.path.Present.Ahead, at.Ahead) < 0.01f && Mathf.Abs(Mathf.DeltaAngle(f.Phase * 360f, phase * 360f)) < 0.01f
                && Mathf.Abs(f.rider.Height(f.body.position) - (at.position.y - Surface)) < 0.001f,
                "fallback reset the phase, position, or frame at release");
            Require(f.body.velocity.sqrMagnitude < 1e-8f && Mathf.Abs((float)Call(f.rider, "RecoveryHold", 12f)) < 0.01f,
                "the stopped fallback launched or immediately pulled back toward the old wave");
            // Feed ordinary forward motion without render updates. Outliving the old history must
            // not end the seam while its off-wave correction still has distance left to blend.
            float swum = 0f;
            while (swum < f.path.PastLength + 0.15f * f.length)
            {
                Vector3 before = f.body.position;
                f.body.position += 0.028f * f.path.Present.Ahead;
                swum += Vector3.Distance(before, f.body.position);
                float previous = f.Phase;
                Call(f.rider, "FinishJumpStep");
                Require(Mathf.DeltaAngle(previous * 360f, f.Phase * 360f) > 0.1f,
                    "off-wave recovery stopped tracking its phase before the seam finished");
            }
            return "returned ownership in place and carried the off-wave seam beyond the old history window";
        }

        static string FixedBoundary()
        {
            using var f = new Fixture();
            ToLateRecovery(f);
            bool final = false;
            for (int i = 0; i < 180 && !final; i++)
            {
                f.Presolve();
                float pending = (float)f.Jump.GetType().GetField("pending", Instance).GetValue(f.Jump);
                final = pending > 0f && pending == f.path.FutureLength && f.water.Depth(f.path.Sample(pending).position) >= 0f;
                Physics.Simulate(f.dt);
                if (!final) Call(f.rider, "FinishJumpStep");
            }
            Require(final && f.Active && !f.body.useGravity, "could not stage the completed solver pose");
            Call(f.controls, "FixedUpdate"); // No Update between the two fixed ticks.
            Require(f.Active && !f.body.useGravity && f.body.drag == 0f, "controls released partway through a fixed tick");
            Call(f.rider, "FinishJumpStep");
            Require(!f.Active && f.body.useGravity && f.body.drag == 4f, "fixed ownership boundary did not restore the entire body");
            return "no force owner changed until the post-solver boundary";
        }

        static string RestoreOnDisable()
        {
            using var f = new Fixture();
            var constraints = RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY;
            f.body.constraints = constraints;
            var buoyancy = f.body.gameObject.AddComponent<Buoyancy>();
            Set(buoyancy, "body", f.body);
            Set(buoyancy, "rider", f.rider);
            Physics.SyncTransforms();
            f.Request();
            Require(f.Active, $"configuration fixture did not launch: physical {f.body.position:F4}, shown {f.body.transform.position:F4}, "
                + $"track {f.path.Present.position:F4}, constraints {f.body.constraints}, gravity {f.body.useGravity}");
            f.DriveTo(DolphinJumpStage.Airborne);
            Vector3 command = f.body.velocity;
            Call(buoyancy, "Float", true);
            Call(buoyancy, "Float", false);
            Require(f.body.velocity == command && !f.body.useGravity, "buoyancy toggle disturbed the active command");
            Call(f.rider, "CancelJump");
            Require(!f.Active && f.body.useGravity && f.body.constraints == constraints && f.body.drag == 4f
                && f.body.angularDrag == 3f, "cancel did not restore the original rigidbody configuration");
            Require(Mathf.Abs(f.body.velocity.y) < 1e-5f && f.body.velocity.z > 0.01f,
                $"cancel left a stale vertical command or erased the safe tangent: {f.body.velocity}");
            return "both toggles left the command intact; cancel restored the snapshot and safe planar motion";
        }

        static string LostWater()
        {
            using var f = new Fixture();
            f.Begin();
            f.DriveTo(DolphinJumpStage.Airborne);
            UnityEngine.Object.DestroyImmediate(f.water);
            f.Step();
            Require(!f.Active && f.body.useGravity && Mathf.Abs(f.body.velocity.y) < 1e-5f, "destroyed water left the route active");
            return "safe cancellation on the next fixed boundary";
        }

        static string ControllerSetting()
        {
            using var f = new Fixture();
            Require(typeof(OtterControls).GetField("dolphinJump") != null && typeof(PathRider).GetField("dolphinJump") == null,
                "the serialized settings still live on PathRider");
            f.tuning.apexHeightBL = 1.58f;
            f.Begin();
            float apex = f.rider.JumpApexHeight;
            f.tuning.apexHeightBL = 2.5f;
            Require(Mathf.Abs(apex - (f.body.position.y + 1.58f * f.length)) < 1e-5f && f.rider.JumpApexHeight == apex,
                "controller tuning was not snapshotted");
            return "controller tuning is applied once per takeoff";
        }

        static string PostReleaseWave()
        {
            using var f = new Fixture();
            f.Begin();
            for (int i = 0; i < 500 && f.Active; i++) f.Step();
            Require(!f.Active, "could not reach the wave seam");
            PathPoint seam = f.path.Present;
            float phase = f.Phase;
            for (int i = 0; i < 2; i++)
            {
                Physics.Simulate(f.dt);
                Call(f.rider, "FinishJumpStep"); // No render Update between the two solver steps.
            }
            PathPoint now = f.path.Present;
            float phaseDelta = Mathf.DeltaAngle(phase * 360f, f.Phase * 360f);
            Require(phaseDelta > 0f && phaseDelta < 30f && Vector3.Distance(seam.position, now.position) > 0.01f
                && Vector3.Angle(seam.Ahead, now.Ahead) < 20f, "ordinary fixed steps froze or reset the wave at the seam");
            Require(Mathf.Abs(f.rider.Height(f.body.position) - (now.position.y - Surface)) < 0.001f,
                "the force/pose height does not use the recorded wave");
            return $"two fixed steps; phase moved {phaseDelta:F2}°, tangent changed {Vector3.Angle(seam.Ahead, now.Ahead):F2}°";
        }

        static string SteerRejoined()
        {
            using var f = new Fixture();
            f.Begin();
            f.DriveTo(DolphinJumpStage.Airborne);
            Vector3 at = f.body.position;
            Call(f.Jump, "RecordContact", new[] { at - 0.01f * Vector3.right, at }, Vector3.right);
            Require(f.Planner.TryCreateRejoinCandidate(f.path, f.Planner.ApexS, 0f, default, out var rejoin)
                && (bool)Call(f.Jump, "CommitIfClear", rejoin), "could not set up a clear rejoin at the apex");
            float progress = f.Progress, phase = f.Phase;
            PathPoint[] before = f.path.Future.ToArray();
            Require(f.Planner.TryCreateSteerCandidate(f.path, Vector3.right, 0.24f, out var turn),
                "limited steering was disabled on a committed rejoin");
            var block = f.Box(turn.RecoveryTarget.position, f.length * new Vector3(0.1f, 0.5f, 0.1f));
            Require(!(bool)Call(f.Jump, "CommitIfClear", turn) && f.path.Future.SequenceEqual(before)
                && f.Progress == progress && f.Phase == phase, "blocked steer replaced the clear committed route");
            block.enabled = false;
            Require((bool)Call(f.Jump, "CommitIfClear", turn) && f.Stage == DolphinJumpStage.Airborne
                && f.Progress == progress && f.Phase == phase, "clear steer did not commit or advanced a stage during the preview");
            f.Guide(Vector3.right);
            for (int i = 0; i < 550 && f.Active; i++) f.Step();
            Require(!f.Active && f.ApexVisited && Vector3.Angle(f.Steering, Vector3.forward) > 3f,
                "the steered rejoin did not finish through its physical apex and wet stages");
            return "blocked and then accepted the same turn; rejoin, phase and physical apex survived";
        }

        static string NoDragSubmission()
        {
            using var f = new Fixture();
            f.Begin();
            f.DriveTo(DolphinJumpStage.Recovery);
            var drag = f.body.GetComponent<WaterDrag>();
            drag.SetCoefficients(1e10f, 0f);
            f.body.velocity = Vector3.forward;
            f.body.AddForce(Vector3.forward * f.body.mass, ForceMode.Force);
            Call(drag, "FixedUpdate");
            Physics.Simulate(f.dt);
            Require(Mathf.Abs(f.body.velocity.z - (1f + f.dt)) < 1e-4f,
                $"the cancelling pair erased an existing solver contribution: vz={f.body.velocity.z:F5}");
            return "a previously accumulated force survived an inactive drag producer";
        }

        static string WetPace()
        {
            (float air, float wet) Run(float drive)
            {
                using var f = new Fixture();
                var brain = f.body.GetComponent<OtterLocomotionBrain>();
                brain.Rhythm.limbs[(int)LimbId.HL] = new LimbStroke { active = true, drive = drive, powerFraction = 0.4f };
                f.Begin();
                f.DriveTo(DolphinJumpStage.Airborne);
                for (int i = 0; i < 10; i++) f.Step();
                float airborne = f.Progress;
                f.DriveTo(DolphinJumpStage.Recovery);
                float before = f.Progress;
                for (int i = 0; i < 14 && f.Active; i++) f.Step();
                Require(f.Active && f.ApexVisited && Vector3.Distance(f.body.position, f.path.Present.position) < 1e-4f,
                    "wet propulsion left the approved geometry");
                return (airborne, f.Progress - before);
            }
            var coast = Run(0f);
            var drive = Run(1f);
            Require(coast.air == drive.air && drive.wet > coast.wet + 0.004f,
                $"wet propulsion was not curve-owned pace intent (coast {coast.wet:F4} m, drive {drive.wet:F4} m)");
            return $"same airborne route clock; wet arc {coast.wet:F4} → {drive.wet:F4} m in fourteen ticks";
        }

        static string PerLimbImmersion()
        {
            using var f = new Fixture();
            f.Begin();
            f.DriveTo(DolphinJumpStage.Reentry);
            for (int i = 0; i < 8; i++) f.Step();
            var animator = f.rider.animator;
            Set(animator, "track", f.rider);
            Vector3 point = f.body.position;
            float Tuck(float height)
            {
                point.y = Surface + height;
                return (float)(Call(animator, "TuckAt", point) ?? Property(animator, "Streamline"));
            }
            float dry = Tuck(0.1f), dipping = Tuck(-0.03f), wet = Tuck(-0.3f);
            Require(dry > dipping + 0.01f && dipping > wet + 0.01f,
                $"dry, dipping and immersed limbs had tuck {dry:F3}/{dipping:F3}/{wet:F3}");
            return $"immersion faded each limb independently ({dry:F3}/{dipping:F3}/{wet:F3})";
        }

        static string BuoyancyModeAtHandoff()
        {
            foreach (bool afloatAtLaunch in new[] { true, false })
            {
                using var f = new Fixture();
                var buoyancy = f.body.gameObject.AddComponent<Buoyancy>();
                Set(buoyancy, "body", f.body);
                Set(buoyancy, "rider", f.rider);
                Set(buoyancy, "water", f.water);
                Set(buoyancy, "started", true);
                var unrelated = RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezeRotationZ;
                f.body.constraints = unrelated;
                buoyancy.enabled = afloatAtLaunch;
                Call(buoyancy, "Float", afloatAtLaunch);
                Physics.SyncTransforms();
                f.Begin();
                f.DriveTo(DolphinJumpStage.Airborne);
                Vector3 command = f.body.velocity;
                buoyancy.enabled = !afloatAtLaunch;
                Call(buoyancy, "Float", !afloatAtLaunch);
                Require(!f.body.useGravity && f.body.velocity == command, "the toggle changed the route's active command");
                for (int i = 0; i < 600 && f.Active; i++) f.Step();
                var expected = unrelated | (afloatAtLaunch ? RigidbodyConstraints.FreezePositionY : RigidbodyConstraints.None);
                Require(!f.Active && f.body.useGravity == !afloatAtLaunch && f.body.constraints == expected
                    && f.body.drag == 4f && f.body.angularDrag == 3f
                    && (!afloatAtLaunch || Mathf.Abs(f.body.velocity.y) < 1e-5f),
                    $"launch afloat={afloatAtLaunch}: released with gravity={f.body.useGravity}, constraints={f.body.constraints}");
            }
            return "both final component states restored compatible heave and preserved unrelated body settings";
        }

        static string TailOnlyEscape()
        {
            using var f = new Fixture();
            Vector3 tail = f.path.Sample(-f.length).position;
            f.Box(tail - 0.24f * f.length * Vector3.forward, f.length * new Vector3(0.14f, 0.22f, 0.05f));
            f.Begin();
            float before = f.path.Travelled;
            for (int i = 0; i < 24; i++) f.Step();
            Require(f.Active && f.Progress > 0.1f * f.length && Mathf.Abs(f.path.Travelled - before - f.Progress) < 1e-5f,
                "a separating tail overlap stalled or needed fabricated chest contact");
            return "swept the tail out of its initial clearance margin with no contact history";
        }

        static string NonContactDrift()
        {
            using var f = new Fixture();
            f.Begin();
            f.DriveTo(DolphinJumpStage.Airborne);
            var old = f.path.Future.ToArray();
            float progress = f.Progress, travelled = f.path.Travelled, phase = f.Phase;
            f.Presolve();
            f.body.AddForce(new Vector3(7f, 1f, 0f), ForceMode.VelocityChange);
            Physics.Simulate(f.dt);
            Call(f.rider, "FinishJumpStep");
            Require(f.Active && f.path.Future.SequenceEqual(old) && f.path.Travelled == travelled
                && f.Progress == progress && f.Phase == phase && !f.ApexVisited && f.Stage == DolphinJumpStage.Airborne,
                "non-contact solver drift was published as collision history or consumed a route knot");
            float command = 0f;
            for (int i = 0; i < 60 && f.Progress <= progress; i++)
            {
                f.Presolve();
                float proposed = f.body.velocity.magnitude;
                Physics.Simulate(f.dt);
                Call(f.rider, "FinishJumpStep");
                // The first accepted route step resumes the carried takeoff pace.
                // Only the steps that actually align to the route should be limited as corrections.
                if (f.Progress <= progress) command = Mathf.Max(command, proposed);
            }
            Require(f.Progress > progress && command > 0f && command <= 3f * f.length && f.path.Travelled - travelled == f.Progress - progress,
                $"did not rejoin within a bounded command ({command:F3} m/s) or fabricated distance");
            f.DriveTo(DolphinJumpStage.Reentry);
            Require(f.ApexVisited && Mathf.Abs(f.body.position.y - Surface) < 0.001f, "the retained knots were not reached after correction");
            return $"bounded correction {command:F3} m/s, then the original apex and descending water crossing";
        }

        static string ContactAfterDrift()
        {
            using var f = new Fixture();
            f.Begin();
            f.DriveTo(DolphinJumpStage.Airborne);
            float travelled = f.path.Travelled, progress = f.Progress;
            PathPoint behind = f.path.Sample(-0.005f);
            f.Presolve();
            f.body.AddForce(Vector3.right * 7f, ForceMode.VelocityChange);
            Physics.Simulate(f.dt);
            Call(f.rider, "FinishJumpStep");
            Vector3 beforeContact = f.body.position;
            f.Presolve();
            Vector3 afterContact = beforeContact + Vector3.forward * 0.015f;
            // Supply the same pre/post-solver measurements as the qualified PhysX callback.
            var positions = (List<Vector3>)f.Jump.GetType().GetField("contactPositions", Instance).GetValue(f.Jump);
            positions.Add(beforeContact);
            f.body.position = afterContact;
            Set(f.Jump, "hasContact", true);
            Set(f.Jump, "contactNormal", Vector3.back);
            Call(f.rider, "FinishJumpStep");
            float recorded = f.path.Travelled - travelled;
            Require(f.Progress == progress && Mathf.Abs(recorded - 0.015f) < 1e-5f
                && f.path.Present.position.Equals(afterContact) && f.path.Future.Count == 0
                && Vector3.Distance(f.path.Sample(-0.005f - recorded).position, behind.position) < 2e-6f,
                $"contact step recorded {recorded:F4} m instead of its own movement, or changed the preceding route");
            return $"recorded {recorded:F4} m of contact, excluding the earlier drift";
        }

        static string RenderedLaunchSeam()
        {
            using var f = new Fixture();
            Transform Node(string name, Transform parent, float behind)
            {
                var t = new GameObject(name).transform;
                t.SetParent(parent, false);
                t.localPosition = Vector3.back * (behind * f.length);
                return t;
            }

            var parent = f.body.transform;
            var hip = Node(OtterRig.Hip, parent, 0.36f);
            var torso = Node("Torso shadow", parent, 0.18f);
            var chest = Node(OtterRig.Chest, parent, 0f);
            var tailRoot = Node(OtterRig.TailRoot, hip, 0.10f);
            Node("c_tail_01.x", tailRoot, 0.21f);
            var decoupler = parent.gameObject.AddComponent<SpineDecouplerWithShadows>();
            decoupler.spineJoints = Array.Empty<Transform>();
            decoupler.shadowNodes.AddRange(new[] { hip, torso, chest });
            var composer = parent.gameObject.AddComponent<SpineComposer>();
            composer.decoupler = decoupler;
            f.rider.composer = composer;
            Call(composer, "Start");
            Call(f.rider, "Start");
            Set(f.rider, "water", f.water);
            Set(f.rider, "laid", 1f);
            var tail = parent.gameObject.AddComponent<TailRudder>();
            tail.track = f.rider;
            Call(tail, "Start");
            var tailGoal = (Vector3[])typeof(TailRudder).GetField("goal", Instance).GetValue(tail);
            Vector3[] Pose()
            {
                Call(f.rider, "Lay", true);
                Call(composer, "LateUpdate");
                Call(tail, "Shape", 0f, true, 0f);
                return new[] { torso.position, hip.position, tailGoal[tailGoal.Length - 1] };
            }

            f.path.Shift(new Vector3(0.04f, -0.19f * f.length, 0f));
            PathPoint tip = f.path.Sample(-0.001f);
            Vector3[] before = Pose();
            f.Begin();
            Vector3[] after = Pose();
            Require(tip.Equals(f.path.Sample(-0.001f)), "the pose bridge rewrote factual history");
            float first = before.Zip(after, Vector3.Distance).Max(), largest = 0f;
            for (int tick = 0; tick < 48; tick++)
            {
                f.Step();
                before = after;
                after = Pose();
                largest = Mathf.Max(largest, before.Zip(after, Vector3.Distance).Max());
            }
            Require(first < 0.004f * f.length && largest < 0.12f * f.length,
                $"anchor changed torso/hips/tail before any physics by {first:F4} m; max crossing step={largest:F4} m");
            return $"takeoff shift {first:F5} m, max rendered crossing step {largest:F4} m with unchanged factual history";
        }

        static string BlockedCorrection()
        {
            var results = new List<string>();
            foreach (bool early in new[] { true, false })
            {
                using var f = new Fixture();
                if (early)
                {
                    f.Begin();
                    f.DriveTo(DolphinJumpStage.Airborne);
                }
                else ToLateRecovery(f);

                float progress = f.Progress, travelled = f.path.Travelled, phase = f.Phase;
                bool visited = f.ApexVisited;
                DolphinJumpStage stage = f.Stage;
                Vector3 approved = f.path.Present.position;
                f.Presolve();
                f.body.AddForce(Vector3.right * (0.96f * f.length / f.dt), ForceMode.VelocityChange);
                Physics.Simulate(f.dt);
                Call(f.rider, "FinishJumpStep");
                Vector3 actual = f.body.position;
                Require(f.Progress == progress && f.path.Travelled == travelled && f.path.Present.position.Equals(approved),
                    "the injected solver drift was recorded as contact");
                float barrierX = 0.5f * (approved.x + actual.x);
                var wall = f.Box(new Vector3(barrierX, actual.y, actual.z), f.length * new Vector3(0.035f, 4f, 4f));
                int ticks = 0;
                while (f.Active && approved.Equals(f.path.Present.position) && ticks++ < 40)
                {
                    f.Step();
                    Require(f.body.position.x > wall.bounds.max.x + 0.22f * f.length, "drift correction crossed the barrier");
                }
                Require(!f.Active || !f.path.Present.position.Equals(approved),
                    $"blocked {stage} correction remained on the unreachable route after {ticks} ticks");
                Require(f.Progress == progress && f.path.Travelled == travelled && f.Phase == phase
                    && f.ApexVisited == visited && (!f.Active || f.Stage == stage)
                    && Vector3.Distance(f.body.position, f.path.Present.position) < 0.001f,
                    "recovering from drift snapped the body or counted the untraversed distance");
                results.Add($"{stage}: {(f.Active ? "clear route" : "atomic release")} after {ticks} ticks");
                if (f.Active)
                {
                    for (int i = 0; i < 12 && f.Progress == progress; i++) f.Step();
                    Require(f.Progress > progress && f.body.position.x > wall.bounds.max.x + 0.22f * f.length,
                        "the new connector did not resume forward travel on the safe side of the barrier");
                }
            }
            return string.Join("; ", results);
        }

        static string ObstructedCorrection()
        {
            foreach (bool afloat in new[] { false, true })
            {
                using var f = new Fixture();
                var buoyancy = f.SetFlotation(afloat);
                var constraints = f.body.constraints;
                f.Begin();
                f.DriveTo(DolphinJumpStage.Airborne);
                float progress = f.Progress, travelled = f.path.Travelled;
                Vector3 approved = f.path.Present.position;
                f.Presolve();
                f.body.AddForce(Vector3.right * (0.96f * f.length / f.dt), ForceMode.VelocityChange);
                Physics.Simulate(f.dt);
                Call(f.rider, "FinishJumpStep");
                Vector3 held = f.body.position;
                var correctionWall = f.Box(new Vector3(0.5f * (approved.x + held.x), held.y, held.z),
                    f.length * new Vector3(0.035f, 4f, 4f));
                var exitWall = f.Box(held + 0.20f * f.length * Vector3.forward, f.length * new Vector3(20f, 20f, 0.05f));
                for (int i = 0; i < 16; i++)
                {
                    // Exercise the would-be ordinary producers both during failed repair and on the ticks after it.
                    Call(buoyancy, "FixedUpdate");
                    f.Step();
                    Require(f.Active && f.Stage == DolphinJumpStage.Airborne && f.GearBody().airborne
                        && !f.body.useGravity && (f.body.constraints & RigidbodyConstraints.FreezePositionY) == 0
                        && f.body.drag == 0f && f.Progress == progress && f.path.Travelled == travelled
                        && Vector3.Distance(f.body.position, held) < 0.001f,
                        $"blocked airborne correction relinquished ownership or moved at tick {i + 1} (buoyancy {afloat})");
                }
                correctionWall.enabled = exitWall.enabled = false;
                for (int i = 0; i < 650 && f.Active; i++) f.Step();
                Require(!f.Active && f.water.Depth(f.body.position) >= 0f
                    && f.body.constraints == constraints && f.body.useGravity == afloat && f.body.drag == 4f,
                    $"did not restore ordinary ownership at a clear water exit (buoyancy {afloat})");
                float release = f.body.position.y;
                for (int i = 0; i < 4; i++)
                {
                    Call(buoyancy, "FixedUpdate");
                    f.Step();
                    Require(!f.Active && f.body.useGravity == afloat && f.body.constraints == constraints
                        && (afloat ? Mathf.Abs(f.body.position.y - release) < 0.12f * f.length : f.body.position.y == release),
                        $"ordinary physics did not resume cleanly after the wet exit (buoyancy {afloat})");
                }
            }
            return "held 16 blocked ticks, then restored each flotation mode at a clear wet exit and stepped ordinary physics";
        }

        sealed class Trough : IWaterSurface
        {
            public float drop;
            public float Height(Vector3 point, float secondsAhead = 0f) =>
                Surface - (point.z > 1f ? drop : 0f);
        }

        static string TroughAtTakeoff(bool persistent)
        {
            using var f = new Fixture();
            var trough = new Trough { drop = .012f };
            f.water.Surface = trough;
            f.Begin();
            var exit = f.path.Sample(f.path.FutureLength).position;
            Require(f.water.Depth(exit) < 0f, "fixture did not put a trough at recovery");
            // In both cases the actual handoff still needs live water.
            if (!persistent) trough.drop = 0f;
            for (int i = 0; i < 600 && f.Active; i++) f.Step();
            Require(f.Requests == 1 && !f.Active && f.water.Depth(f.body.position) >= 0f,
                $"one E should finish wet: requests={f.Requests}, active={f.Active}, " +
                $"depth={f.water.Depth(f.body.position):F4}, travelled={f.path.Travelled:F3}");
            return $"one press, 12 mm trough, persistent={persistent}, wet release";
        }

        static string DryRecoveryExit()
        {
            using var f = new Fixture();
            f.SetFlotation(false);
            ToLateRecovery(f);
            // The previously approved wave is now dry. Contact invalidates its residual future,
            // and a clearance-only check of the dry pose must not hand back ordinary physics.
            f.water.transform.position -= 0.36f * f.length * Vector3.up;
            Physics.SyncTransforms();
            Call(f.Jump, "RecordContact", new[] { f.body.position }, Vector3.back);
            Vector3 start = f.body.position;
            Require(f.water.Depth(start) < -0.15f * f.length, "fixture recovery was not suspended above the new water level");
            float largest = 0f, bend = 0f;
            for (int i = 0; i < 500 && f.Active; i++)
            {
                Vector3 previous = f.body.position;
                f.Step();
                largest = Mathf.Max(largest, Vector3.Distance(previous, f.body.position));
                foreach (PathPoint p in f.path.Future) bend = Mathf.Max(bend, p.Curvature);
            }
            Require(!f.Active && f.water.Depth(f.body.position) >= 0f
                && f.body.position.z > start.z && largest < 0.1f * f.length && bend <= 1.001f / (f.tuning.minRadiusBL * f.length),
                $"dry recovery did not use a bounded nearby water exit: active={f.Active}, depth={f.water.Depth(f.body.position):F4} m, step={largest:F4} m");
            float y = f.body.position.y;
            for (int i = 0; i < 4; i++) f.Step();
            Require(f.body.position.y == y && !f.body.useGravity
                && (f.body.constraints & RigidbodyConstraints.FreezePositionY) != 0, "ordinary ticks froze at the wrong height");
            return $"followed a bounded wet exit (depth {f.water.Depth(f.body.position):F3} m, max step {largest:F4} m)";
        }

        static string FootprintEdge(bool dry)
        {
            using var f = new Fixture();
            f.rider.rise = 0f;
            f.rider.middle = dry ? 0.02f : -0.035f;
            var planner = new DolphinJumpPlanner(f.tuning, f.length, LaunchPhase);
            Require(planner.TryCreateBeginCandidate(f.path, Surface, (_, heading, origin) => new PathPoint
            {
                position = new Vector3(origin.x, Surface + f.rider.middle, origin.z) + f.tuning.recoveryLengthBL * f.length * heading,
                frame = Quaternion.LookRotation(heading),
                weight = 1f
            }, out var openRoute), "could not plan the reference route on open water");
            float edge = openRoute.RecoveryTarget.position.z + 0.18f * f.length;
            // Keep the launch and both entry knots over the pool; only the recovery's forward room is missing.
            f.SetForwardPoolEdge(edge);
            Require((f.water.Depth(openRoute.RecoveryTarget.position) < 0f) == dry
                && f.water.Depth(openRoute.Sample(openRoute.ReentryEnd).position) > 0f
                && float.IsNegativeInfinity(f.water.Depth(openRoute.RecoveryTarget.Straight(0.24f * f.length).position)),
                "fixture must leave the endpoint only 0.18 BL inside the footprint");

            Vector3 start = f.body.position;
            f.Request(1.2f);
            if (!f.Active)
            {
                Require(f.path.Future.Count == 0 && f.path.Travelled == 0f && f.body.position.Equals(start)
                    && f.body.useGravity && f.body.drag == 4f, "rejected launch still changed the route or Rigidbody ownership");
                return "unsafe route rejected before committing at 0.18 BL from the edge";
            }

            for (int i = 0; i < 600 && f.Active; i++) f.Step();
            Require(!f.Active && f.water.Depth(f.body.position) >= 0f
                && !float.IsNegativeInfinity(f.water.Depth(f.path.Present.Straight(0.24f * f.length).position)),
                $"accepted an edge route without a wet handoff: active={f.Active}, chest depth={f.water.Depth(f.body.position):F3} m, "
                + $"room ahead={(edge - f.body.position.z) / f.length:F3} BL");
            return $"completed at a wet exit with room for the handoff ({(edge - f.body.position.z) / f.length:F3} BL from edge)";
        }

        static string OpenWaterDryWave()
        {
            using var f = new Fixture();
            f.rider.rise = 0f;
            f.rider.middle = 0.02f;
            f.Begin(1.2f);
            Require(f.water.Depth(f.path.Sample(f.path.FutureLength).position) > 0f,
                "the accepted route still expects to finish at the dry wave");
            for (int i = 0; i < 600 && f.Active; i++) f.Step();
            float depth = f.water.Depth(f.body.position);
            Require(!f.Active && depth > 0f && Mathf.Abs(f.rider.Height(f.body.position) + depth) < 0.001f,
                "the wet route did not finish or the ordinary heave target skipped its release pose");
            return $"previewed and reached a wet exit ({depth:F3} m below surface) with a continuous heave target";
        }

        static string FootprintPaceFallback()
        {
            Vector3 baseEnd = FlatWaveExtent(1.2f), longEnd = FlatWaveExtent(2f);
            using var f = new Fixture();
            f.rider.rise = 0f;
            f.SetForwardPoolEdge(longEnd.z + 0.18f * f.length);
            f.Begin(2f);
            Require(Vector3.Distance(f.path.Sample(f.path.FutureLength).position, baseEnd) < 0.001f,
                "accepted the pace-stretched recovery without room ahead");
            for (int i = 0; i < 600 && f.Active; i++) f.Step();
            Require(!f.Active && f.water.Depth(f.body.position) > 0f, "base recovery did not hand off over water");
            return "rejected the unsafe stretch and completed the shorter recovery";
        }

        static string TransientContactAtPoolEdge()
        {
            const float pace = 1.2f;
            Vector3 end = FlatWaveExtent(pace);
            using var f = new Fixture();
            f.rider.rise = 0f;
            float edge = end.z + 0.90f * f.length;
            f.SetForwardPoolEdge(edge);
            f.Begin(pace);
            Require(Vector3.Distance(f.path.Sample(f.path.FutureLength).position, end) < 0.001f,
                "the near-edge launch did not reserve the reference exit");
            f.DriveTo(DolphinJumpStage.Recovery);
            for (int i = 0; f.Active && f.path.FutureLength > 0.065f * f.length && i < 300; i++) f.Step();
            Require(f.Active && f.path.FutureLength > 0f && f.path.FutureLength < 0.07f * f.length,
                "fixture missed the last few centimetres of recovery");

            float progress = f.Progress, travelled = f.path.Travelled;
            // Supply the measured contact displacement, as in the runtime contact-history tests.
            Vector3 contact = f.body.position - 0.01f * f.length * Vector3.forward;
            var wall = f.Box(contact + 0.45f * f.length * Vector3.forward, f.length * new Vector3(5f, 2f, 0.06f));
            f.body.position = contact;
            Call(f.Jump, "RecordContact", new[] { contact }, Vector3.back);
            for (int i = 0; i < 15; i++) f.Step();
            Require(f.Active && f.Progress == progress && f.path.Travelled > travelled,
                "the blocked contact spent route progress, lost contact arc, or released before clearance");

            wall.enabled = false;
            for (int i = 0; f.Active && i < 40; i++) f.Step();
            Require(!f.Active && Vector3.Distance(contact, f.body.position) < 0.001f && f.Progress == progress
                && f.water.Depth(f.body.position) > 0f,
                $"removing the obstacle did not release at the measured wet pose: active={f.Active}, "
                + $"room={(edge - contact.z) / f.length:F3} BL, progress={progress:F4}->{f.Progress:F4} m");
            return $"stopped handoff with {(edge - contact.z) / f.length:F3} BL to the edge and unchanged route progress";
        }

        static string StoppedRecoveryHeave(bool upright)
        {
            float originalDt = Time.fixedDeltaTime;
            try
            {
                using var f = new Fixture(dt: upright ? 0.01f : 0.02f);
                Time.fixedDeltaTime = f.dt;
                var buoyancy = f.SetFlotation(true);
                f.rider.rise = 0f;
                ToLateRecovery(f);
                f.rider.middle -= 0.22f * f.length;
                for (int i = 0; f.Active && i < 120; i++) f.Step();
                Require(!f.Active && f.body.useGravity, "did not reach the ordinary heave seam with flotation on");

                Periscope periscope = null;
                if (upright)
                {
                    f.Input(GestureKind.BackPress, GestureKind.BackRelease);
                    f.Input(GestureKind.BackPress, GestureKind.BackRelease);
                    periscope = f.body.gameObject.AddComponent<Periscope>();
                    Set(periscope, "body", f.body);
                    Set(periscope, "buoyancy", buoyancy);
                    Set(periscope, "track", f.rider);
                    Set(periscope, "water", f.water);
                    Set(periscope, "chest", f.body.transform);
                    // The edit-mode fixture has no render ticks to play the stand animation.
                    Set(periscope, "<Weight>k__BackingField", 1f);
                    Call(f.rider, "Awake");
                }
                else f.Input(GestureKind.BackPress, GestureKind.BackHoldBegin, GestureKind.BackRelease);
                Require(f.controls.Gears.Gear == Gear.Park && f.controls.Gears.Upright == upright, "did not enter the intended parked mode");
                Set(f.rider.animator, "<Fluke>k__BackingField", 0f);
                f.body.constraints |= RigidbodyConstraints.FreezePosition;
                f.body.velocity = Vector3.zero;
                Vector3 at = f.body.position;
                float travelled = f.path.Travelled;
                float phase = f.Phase, target = f.rider.Height(at), largestStep = 0f, elapsed = 0f, previousLift = 0f;
                var blending = typeof(PathRider).GetField("blendingJumpHeave", Instance);
                Require((bool)blending.GetValue(f.rider), "fixture did not begin with recovery owning heave");
                for (int i = 0; i < Mathf.CeilToInt(4f / f.dt) && (bool)blending.GetValue(f.rider); i++)
                {
                    if (upright)
                    {
                        Call(periscope, "FixedUpdate");
                        Require(i == 0 ? periscope.Lift == 0f : periscope.Lift >= previousLift - 1e-4f,
                            "Periscope did not take heave progressively from the recovery servo");
                        previousLift = periscope.Lift;
                    }
                    f.Step();
                    elapsed += f.dt;
                    float next = f.rider.Height(at);
                    largestStep = Mathf.Max(largestStep, Mathf.Abs(next - target));
                    target = next;
                }
                Require(!(bool)blending.GetValue(f.rider), $"recovery still drove heave after {elapsed:F2} s with zero travel");
                Require(f.body.position.Equals(at) && f.path.Travelled == travelled && f.Phase == phase
                    && largestStep < 0.015f && Mathf.Abs(target - f.rider.middle) < 0.001f,
                    $"recovery fabricated travel/phase or skipped the height blend (max step {largestStep:F4} m)");

                // Let the ordinary owner move Y for one tick, while X/Z remain parked. With no
                // mesh hull in this fixture, Buoyancy submits zero lift and gravity is measurable.
                f.body.constraints &= ~RigidbodyConstraints.FreezePositionY;
                f.body.drag = 0f;
                f.body.velocity = Vector3.zero;
                Call(buoyancy, "FixedUpdate");
                if (upright) Call(periscope, "FixedUpdate");
                float lift = upright ? periscope.Lift : 0f;
                f.Step();
                float expected = f.dt * (Physics.gravity.y + (lift + buoyancy.Push) / f.body.mass);
                Require((upright ? lift > f.body.mass * -Physics.gravity.y : lift == 0f)
                    && Mathf.Abs(f.body.velocity.y - expected) < 0.001f,
                    "an extra recovery force interfered with the ordinary heave producer");
                return $"released in {elapsed:F2} s at zero travel, max target step {largestStep:F4} m";
            }
            finally { Time.fixedDeltaTime = originalDt; }
        }

        static string ImmediateDiveHandoff()
        {
            using var f = new Fixture();
            f.SetFlotation(true);
            f.rider.rise = 0f;
            Set(f.rider, "dive", f.controls.DivePath);
            ToLateRecovery(f);
            f.rider.middle -= 0.22f * f.length;
            Set(f.controls, "lastPosition", f.body.position - 0.3f * f.length * Vector3.forward);
            for (int i = 0; f.Active && i < 60; i++) f.Step();
            Require(!f.Active, "did not reach the ordinary heave seam");
            float before = f.rider.Height(f.body.position), previous = before, previousWay = 0f, largestBaselineStep = 0f;
            float releasePace = f.body.velocity.z;
            // Bound the added baseline motion separately from the steep dive's natural vertical travel.
            float span = (float)typeof(PathRider).GetField("recoveryBaselineLength", Instance).GetValue(f.rider);
            float maxBaselineSlope = 1.875f * Mathf.Abs(f.rider.middle - before) / span;
            // Space consumes a simultaneous S. Release the launch W to dive off the wave.
            f.Input(GestureKind.GoRelease, GestureKind.DivePress);
            Set(f.rider.animator, "<Fluke>k__BackingField", 0f);
            Require(f.controls.Gears.Diving && f.controls.Gears.Gait != Gait.Dolphin, "first ordinary input did not request a dive off-gait");
            for (int i = 0; i < 65; i++)
            {
                if (i == 0) Call(f.controls, "StepDive", f.dt);
                else f.controls.DivePath.Step(f.controls.dive, true, false, releasePace * f.dt, 0f, 8f, f.dt);
                f.body.velocity = new Vector3(0f, f.body.velocity.y, releasePace);
                Vector3 position = f.body.position;
                f.Step();
                float height = f.rider.Height(f.body.transform.position);
                float way = f.controls.DivePath.Height(0f);
                float baselineStep = Mathf.Abs((height - way) - (previous - previousWay));
                largestBaselineStep = Mathf.Max(largestBaselineStep, baselineStep);
                if (i == 0)
                    Require(Mathf.Abs(height - before) < 0.008f && f.controls.DivePath.Under && way == 0f
                        && Mathf.Abs(f.body.velocity.y) < 0.08f && f.path.Present.Ahead.y > -0.1f,
                        $"first dive tick skipped the heave seam: target {before:F4}->{height:F4} m, dive={way:F4} m, vy={f.body.velocity.y:F3} m/s");
                Require(baselineStep <= maxBaselineSlope * Vector3.Distance(position, f.body.position) + 0.001f,
                    $"baseline skipped at dive tick {i + 1}: {baselineStep:F4} m of heave outside the distance blend");
                previous = height;
                previousWay = way;
            }
            float ordinaryTarget = f.rider.middle + f.controls.DivePath.Height(0f);
            Require(f.controls.DivePath.OverCrest && Mathf.Abs(previous - ordinaryTarget) < 0.015f
                && f.body.position.y < Surface - 0.2f * f.length,
                $"the ordinary dive did not take over smoothly: target={previous:F4}/{ordinaryTarget:F4} m, max baseline step={largestBaselineStep:F4} m");
            return $"first tick preserved the launch baseline, then handed to the ordinary dive (max baseline step {largestBaselineStep:F4} m)";
        }

        static string ImmediatePostureHandoff()
        {
            using var f = new Fixture();
            f.SetFlotation(true);
            f.rider.rise = 0f;
            ToLateRecovery(f);
            f.rider.middle -= 0.22f * f.length;
            for (int i = 0; f.Active && i < 60; i++) f.Step();
            Require(!f.Active, "did not reach the ordinary heave seam");
            float before = f.rider.Height(f.body.position), releaseY = f.body.position.y;
            PathPoint seam = f.path.Present;
            PathPoint old = f.path.Sample(-0.08f);
            float travelled = f.path.Travelled;
            f.Input(GestureKind.BackPress, GestureKind.BackRelease);
            // Resolve the single tap on the input clock before the first physics step.
            for (float wait = 0f; wait <= f.controls.gears.lookoutWindow; wait += .11f) f.Input();
            var brain = f.body.GetComponent<OtterLocomotionBrain>();
            brain.Posture.Step(f.controls.Gears.Posture, "first ordinary tick", 0f);
            Require(brain.Posture.Current == Posture.Supine, "did not request the next posture");
            f.Step();
            Require(f.rider.Maneuvering && f.path.Future.Count > 0
                && Mathf.Abs(f.rider.Height(f.body.position) - before) < 0.01f && Mathf.Abs(f.body.position.y - releaseY) < 0.01f,
                "posture neither replanned immediately nor kept the heave seam on its first tick");
            float ds = f.path.Travelled - travelled;
            PathPoint carried = f.path.Sample(-ds);
            Require(Vector3.Distance(carried.position, seam.position) < 0.001f && Vector3.Angle(carried.Ahead, seam.Ahead) < 0.1f
                && Vector3.Distance(f.path.Sample(-0.08f - ds).position, old.position) < 2e-6f,
                "the posture replan discarded or re-anchored the jump's recorded pose");
            return $"new maneuver planned on the first ordinary tick, with the same height, tangent and target baseline";
        }

        static string RearMeshEscape()
        {
            foreach (bool readable in new[] { true, false })
            {
                using var f = new Fixture();
                var mesh = new Mesh();
                try
                {
                    // A folded, open mesh lies wholly behind the tail probe; the first face
                    // overlaps even the uninflated hull. Moving forward only increases the gap.
                    var offsets = new[] { new Vector3(-0.16f, -0.2f, -1.16f), new Vector3(0.16f, -0.2f, -1.16f),
                        new Vector3(0.16f, 0.2f, -1.16f), new Vector3(-0.16f, 0.2f, -1.16f),
                        new Vector3(-0.16f, -0.2f, -1.32f), new Vector3(-0.16f, 0.2f, -1.32f) };
                    mesh.vertices = offsets.Select(p => p * f.length).ToArray();
                    mesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 4, 0, 3, 4, 3, 5 };
                    var wall = f.Wall(mesh);
                    if (!readable) mesh.UploadMeshData(true);
                    Require(!wall.convex && wall.sharedMesh.isReadable == readable, "rear mesh setup did not preserve its read mode");
                    f.Request();
                    Require(f.Active, $"a separating rear-only {(readable ? "readable" : "unreadable")} mesh vetoed takeoff");
                    for (int i = 0; i < 18; i++) f.Step();
                    Require(f.Progress > 0.32f * f.length && f.Progress == f.path.Travelled,
                        "the rear overlap stalled or was recorded as chest contact");
                }
                finally { UnityEngine.Object.DestroyImmediate(mesh); }
            }
            return "left both readable and unreadable rear mesh overlaps while retaining factual route progress";
        }

        static string PaceSetsReach()
        {
            (float horizontal, float apex, int ticks) TakeoffAt(float paceBL)
            {
                using var f = new Fixture();
                f.Input(GestureKind.GoPress, GestureKind.GoHoldBegin);
                f.PressJump();
                f.body.velocity = Vector3.forward * (paceBL * f.length);
                Call(f.rider, "StartRequestedJump");
                Require(f.Requests == 1 && f.Active, $"could not launch at {paceBL:F2} BL/s");
                Vector3 start = f.body.position;
                float expected = start.y + f.tuning.apexHeightBL * f.length;
                Vector3 plannedEntry = f.path.Sample(f.Planner.AirborneEnd).position;
                float maxBend = f.path.Future.Max(p => p.Curvature);
                int ticks = 0;
                while (!f.ApexVisited && f.Active && ticks++ < 400) f.Step();
                float apex = f.body.position.y;
                Require(f.ApexVisited && Mathf.Abs(apex - expected) < 1e-5f
                    && Mathf.Abs(f.body.velocity.y) < 1e-5f && maxBend <= 1.001f / (f.tuning.minRadiusBL * f.length),
                    "pace changed the physical apex, its tangent, or the radius bound");
                f.DriveTo(DolphinJumpStage.Reentry);
                Require(Vector3.Distance(f.body.position, plannedEntry) < 0.001f,
                    "physical water crossing did not match the committed route");
                return (f.body.position.z - start.z, apex, ticks);
            }
            var slow = TakeoffAt(1.2f);
            var fast = TakeoffAt(2f);
            Require(fast.horizontal > slow.horizontal + 0.12f && fast.ticks < slow.ticks && fast.apex == slow.apex,
                $"same height yielded reaches {slow.horizontal:F3}/{fast.horizontal:F3} m and apex ticks {slow.ticks}/{fast.ticks}");
            Require(typeof(DolphinJumpSettings).GetFields().Where(p => !p.IsStatic && p.FieldType == typeof(float)
                && !p.IsDefined(typeof(HideInInspector), false)).Select(p => p.Name)
                .SequenceEqual(new[] { nameof(DolphinJumpSettings.apexHeightBL) }), "derived geometry appeared as a primary controller setting");
            return $"water crossing reach {slow.horizontal:F3} → {fast.horizontal:F3} m; apex in {slow.ticks} → {fast.ticks} ticks";
        }

        static string ObstructedPaceExtension()
        {
            Vector3 baseEnd = FlatWaveExtent(1.2f), longEnd = FlatWaveExtent(2f);
            // Block the stretched hull's exit, while leaving room past the base route for its full handoff.
            Vector3 obstacle = longEnd + 0.18f * Vector3.forward;
            Require(longEnd.z - baseEnd.z > 0.5f * 0.8f, "fixture did not create distinct route extents");
            using (var slow = new Fixture())
            {
                slow.rider.rise = 0f;
                slow.Box(obstacle, slow.length * new Vector3(4f, 4f, 0.03f));
                slow.Begin(1.2f);
            }
            using var fast = new Fixture();
            fast.rider.rise = 0f;
            fast.Box(obstacle, fast.length * new Vector3(4f, 4f, 0.03f));
            fast.Request(2f);
            Require(fast.Active && fast.Requests == 1 && fast.path.Travelled == 0f,
                "clear base reach existed but the blocked pace-stretched route rejected the gesture");
            float accepted = fast.path.Sample(fast.path.FutureLength).position.z;
            float expectedApex = fast.body.position.y + ApexBL * fast.length;
            fast.DriveTo(DolphinJumpStage.Reentry);
            Require(accepted < obstacle.z && accepted >= baseEnd.z - 1e-5f
                && fast.ApexVisited && fast.rider.JumpApexHeight == expectedApex
                && fast.path.Past.Max(p => p.Curvature) <= 1.001f / (fast.tuning.minRadiusBL * fast.length),
                "fallback changed the apex, curvature, or water-entry feasibility");
            for (int i = 0; i < 600 && fast.Active; i++) fast.Step();
            Require(!fast.Active && fast.water.Depth(fast.body.position) > 0f, "the clear base route did not hand off");
            return $"base/stretch/accepted extent {baseEnd.z:F3}/{longEnd.z:F3}/{accepted:F3} m; exact apex {expectedApex:F4} m";
        }

        static Vector3 FlatWaveExtent(float pace)
        {
            using var f = new Fixture();
            f.rider.rise = 0f;
            f.Begin(pace);
            return f.path.Sample(f.path.FutureLength).position;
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
