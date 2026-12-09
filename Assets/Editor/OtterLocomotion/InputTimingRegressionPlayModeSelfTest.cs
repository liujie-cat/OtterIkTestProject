using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    /// <summary>Production-prefab regressions driven through OtterControls and ControlGestures at keyboard timings.</summary>
    [InitializeOnLoad]
    static class InputTimingRegressionPlayModeSelfTest
    {
        const string State = "OtterLocomotion.InputTimingRegressionPlayModeSelfTest";
        const float Tap = 0.08f;

        sealed class TimedInput : OtterControls.IInput, OtterControls.IKeyDownInput, OtterControls.IJumpInput, OtterControls.IFlipInput
        {
            public bool Go { get; set; }
            public bool Back => false;
            public bool Dive { get; set; }
            public bool GoDown { get; set; }
            public bool BackDown => false;
            public bool DiveDown { get; set; }
            public bool JumpDown { get; set; }
            public bool FlipDown { get; set; }
            public Vector2 ScreenPosition { get; set; }
        }

        static OtterControls controls;
        static OtterLocomotionBrain brain;
        static PathRider rider;
        static Rigidbody body;
        static TimedInput input;
        static Transform chest, spine, tail;
        static readonly List<string> trace = new List<string>();
        static int mode, phase, jumps, shifts, postureChanges, maneuverStarts, lastFrame;
        static float phaseAt, dolphinAt, requestAt, expiredAt, length, maxBodyStep, maxChestStep, maxSpineStep, maxTailStep;
        static float maxBodyTurn, maxSpineTurn, maxTailTurn;
        static Vector3 turnAim, historyPoint;
        static float historyDistance, historyDrift, turnBank, turnDip, turnError;
        static float minTurnSpeedBL, turnLeftBank, turnCommandFromRest;
        static Transform[] neckJoints;
        static Quaternion[] bindToChest, priorNeck;
        static float[] rightBank, leftBank, neckLengths;
        static float maxNeckTurn, maxNeckLengthError, rightTurnPaddle, leftTurnPaddle, settledPaddle;
        static float rightWristBend, leftWristBend, rightPalmRelease, leftPalmRelease;
        static float maxWristStep, maxPalmStep;
        static LimbId priorPaw;
        static bool priorPaddleEngaged;
        static Vector2 priorWrist;
        static Vector3 priorPalm;
        static LimbStrokeAnimator strokeAnimator;
        static System.Reflection.MethodInfo paddleBend;
        static bool heldDolphin, sampledNeck;
        static SwimPath swimPath;
        static bool priorManeuver, sawActive, sawApex, sustainedSprint;
        static float launchAt;
        static Vector3 priorBody, priorChest, priorSpine, priorTail, priorSpineDirection, priorTailDirection;
        static Quaternion priorRotation;
        static double deadline;
        static bool PostureSeam => (bool)typeof(PathRider).GetProperty("OnPostureManeuver",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(rider);
        static object JumpReject => typeof(PathRider).GetProperty("LastJumpReject",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(rider);

        static InputTimingRegressionPlayModeSelfTest() => EditorApplication.update += Tick;

        [MenuItem("Tools/Otter Locomotion/Self-Test Earliest Dolphin Jump")]
        public static void RunEarliest() => EnterPlay(1);

        [MenuItem("Tools/Otter Locomotion/Self-Test Prone Repeat Input")]
        public static void RunProneRepeat() => EnterPlay(2);

        [MenuItem("Tools/Otter Locomotion/Self-Test Later Dolphin Jump")]
        public static void RunLater() => EnterPlay(3);

        [MenuItem("Tools/Otter Locomotion/Self-Test Sustained Sprint Jump")]
        public static void RunSustainedSprint() => EnterPlay(7);

        [MenuItem("Tools/Otter Locomotion/Self-Test Expired Dolphin Seam Jump")]
        public static void RunExpiredSeam() => EnterPlay(4);

        [MenuItem("Tools/Otter Locomotion/Self-Test Cruise Flip")]
        public static void RunCruiseFlip() => EnterPlay(5);
        public static void RunDeepCruiseFlip() => EnterPlay(6);

        [MenuItem("Tools/Otter Locomotion/Self-Test Dolphin Curve Turn")]
        public static void RunDolphinTurn() => EnterPlay(8);
        public static void RunDolphinTurnJump() => EnterPlay(9);
        public static void RunDolphinTurnFromStop() => EnterPlay(10);
        public static void RunDolphinDragReversals() => EnterPlay(11);

        static void EnterPlay(int run)
        {
            EditorSceneManager.OpenScene(OtterTestSceneSetup.ScenePath);
            SessionState.SetInt(State, run);
            EditorApplication.isPlaying = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void SetUp()
        {
            mode = SessionState.GetInt(State, 0);
            if (mode == 0) return;
            sustainedSprint = mode == 7;
            if (sustainedSprint) mode = 3;
            Application.runInBackground = true;
            Time.captureFramerate = Mathf.RoundToInt(1f / Time.fixedDeltaTime);
            body = OtterTestSceneSetup.FindBody();
            controls = body.GetComponent<OtterControls>();
            brain = body.GetComponent<OtterLocomotionBrain>();
            rider = body.GetComponent<PathRider>();
            input = new TimedInput();
            controls.InputOverride = input;
            input.ScreenPosition = controls.PointerCamera != null
                ? controls.PointerCamera.WorldToScreenPoint(controls.HeadPoint + body.transform.forward * (2f * controls.BodyLength))
                : Vector2.zero;
            chest = OtterRig.FindActiveBone(body.transform, OtterRig.Chest);
            spine = OtterRig.FindActiveBone(body.transform, OtterRig.Hip);
            tail = OtterRig.TailBones(body.transform).Last();
            if (mode == 11) SetUpTurnBones();
            length = brain.BodyLength > 0f ? brain.BodyLength : controls.BodyLength;
            phase = jumps = shifts = postureChanges = maneuverStarts = lastFrame = 0;
            phaseAt = Time.time;
            dolphinAt = requestAt = expiredAt = -1f;
            maxBodyStep = maxChestStep = maxSpineStep = maxTailStep = 0f;
            maxBodyTurn = maxSpineTurn = maxTailTurn = 0f;
            heldDolphin = true;
            historyDrift = turnBank = turnDip = 0f;
            minTurnSpeedBL = float.PositiveInfinity;
            turnLeftBank = turnCommandFromRest = 0f;
            turnError = 180f;
            priorManeuver = PostureSeam;
            sawActive = sawApex = false;
            launchAt = -1f;
            trace.Clear();
            controls.Gestured += OnGesture;
            controls.Control += OnControl;
            brain.Posture.Changed += OnPosture;
            deadline = EditorApplication.timeSinceStartup + 45.0;
        }

        static void SetUpTurnBones()
        {
            neckJoints = OtterRig.Neck.Select(n => OtterRig.FindActiveBone(body.transform, n)).Prepend(chest).ToArray();
            var skin = body.GetComponentsInChildren<SkinnedMeshRenderer>()
                .First(r => r.sharedMesh != null && neckJoints.All(r.bones.Contains));
            var poses = skin.sharedMesh.bindposes;
            var bones = skin.bones;
            Matrix4x4 chestBind = poses[Array.IndexOf(bones, chest)];
            var rest = neckJoints.Select(j => chestBind * poses[Array.IndexOf(bones, j)].inverse).ToArray();
            bindToChest = rest.Select(m => Quaternion.Inverse(m.rotation)).ToArray();
            neckLengths = rest.Skip(1).Select((m, i) => Vector3.Distance(m.GetColumn(3), rest[i].GetColumn(3))).ToArray();
            priorNeck = new Quaternion[neckJoints.Length];
            rightBank = new float[neckJoints.Length];
            leftBank = new float[neckJoints.Length];
            maxNeckTurn = maxNeckLengthError = 0f;
            rightTurnPaddle = leftTurnPaddle = settledPaddle = 0f;
            rightWristBend = leftWristBend = rightPalmRelease = leftPalmRelease = 0f;
            maxWristStep = maxPalmStep = 0f;
            priorPaddleEngaged = false;
            strokeAnimator = body.GetComponent<LimbStrokeAnimator>();
            paddleBend = typeof(LimbStrokeAnimator).GetMethod("DolphinPaddleBend",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            sampledNeck = false;
        }

        static void MeasureTurnBones()
        {
            for (int i = 0; i < neckJoints.Length; i++)
            {
                Quaternion frame = neckJoints[i].rotation * bindToChest[i];
                Vector3 ahead = frame * Vector3.up;
                float bank = -Vector3.SignedAngle(Vector3.ProjectOnPlane(Vector3.up, ahead), frame * Vector3.back, ahead);
                rightBank[i] = Mathf.Max(rightBank[i], bank);
                if (phase == 9) leftBank[i] = Mathf.Max(leftBank[i], -bank);
                if (i > 0)
                {
                    float lengthError = Mathf.Abs(Vector3.Distance(neckJoints[i - 1].position, neckJoints[i].position) - neckLengths[i - 1]);
                    maxNeckLengthError = Mathf.Max(maxNeckLengthError, lengthError);
                    if (sampledNeck) maxNeckTurn = Mathf.Max(maxNeckTurn, Quaternion.Angle(priorNeck[i], frame));
                }
                priorNeck[i] = frame;
            }
            sampledNeck = true;
        }

        static void MeasureDolphinPaddle(LimbId paw, ref float power, ref float wristBend, ref float palmRelease)
        {
            Vector4 state = strokeAnimator.ForePaddleState(paw);
            Vector2 wrist = new Vector2(state.x, state.y) * (0.01f / length);
            Vector3 palm = chest.InverseTransformDirection(strokeAnimator.ForePalm(paw));
            bool engaged = state.w > 0.5f;
            if (priorPaddleEngaged && engaged && priorPaw == paw)
            {
                maxWristStep = Mathf.Max(maxWristStep, Vector2.Distance(wrist, priorWrist));
                maxPalmStep = Mathf.Max(maxPalmStep, Vector3.Angle(palm, priorPalm));
            }
            priorPaw = paw;
            priorPaddleEngaged = engaged;
            priorWrist = wrist;
            priorPalm = palm;
            float pressing = state.w * strokeAnimator.ForeSquare(paw);
            power = Mathf.Max(power, pressing);
            if (pressing <= 0.5f) return;
            float bend = paddleBend != null ? (float)paddleBend.Invoke(strokeAnimator, new object[] { paw }) : 0f;
            wristBend = Mathf.Max(wristBend, bend / length);
            palmRelease = Mathf.Max(palmRelease, Vector3.Angle(Vector3.back, palm));
        }

        static void OnGesture(Gesture g) => Trace($"gesture {g.kind}");

        static void OnControl(ControlEvent e)
        {
            if (e.kind == ControlEventKind.Jump) jumps++;
            if (e.kind == ControlEventKind.Shift && phase >= 5) shifts++;
            Trace($"event {e}");
        }

        static void OnPosture(Posture posture, string reason)
        {
            if (phase >= 5) postureChanges++;
            Trace($"posture {posture} ({reason})");
        }

        static void Trace(string message) =>
            trace.Add($"f{Time.frameCount} t{Time.time:F3} p{phase} W={(input != null && input.Go ? 1 : 0)} E↓={(input != null && input.JumpDown ? 1 : 0)} "
                + $"{controls?.Gears.Gear}/{controls?.Gears.Gait} posture={brain?.Posture.Current} "
                + $"flip={brain?.Posture.FlipProgress:F3} maneuver={rider?.Maneuvering} seam={PostureSeam}: {message}");

        static void Tick()
        {
            if (mode == 0 || !EditorApplication.isPlaying || controls == null) return;
            if (Time.frameCount == lastFrame && EditorApplication.timeSinceStartup < deadline) return;
            lastFrame = Time.frameCount;
            input.GoDown = false;
            input.JumpDown = false;
            input.FlipDown = false;
            input.DiveDown = false;
            if (sustainedSprint && controls.PointerCamera != null)
                input.ScreenPosition = controls.PointerCamera.WorldToScreenPoint(controls.HeadPoint + body.transform.forward * (4f * length));
            Measure();
            if (!sawActive && rider.JumpActive) launchAt = Time.time;
            sawActive |= rider.JumpActive;
            sawApex |= rider.JumpActive && rider.JumpApexVisited;
            bool timedOut = EditorApplication.timeSinceStartup >= deadline;
            bool done = mode >= 8 ? StepDolphinTurn() : mode >= 5 ? StepCruiseFlip()
                : mode == 2 ? StepProne() : mode == 4 ? StepExpiredSeam() : StepJump(mode == 1);
            if (!done && !timedOut) return;
            Finish(!timedOut);
        }

        static bool StepDolphinTurn()
        {
            if (StepToCruise()) return false;
            if (mode == 11 && phase == 10)
            {
                heldDolphin &= controls.Gears.Gait == Gait.Dolphin;
                input.ScreenPosition = controls.PointerCamera.WorldToScreenPoint(controls.HeadPoint + body.transform.forward * (4f * length));
                settledPaddle = Mathf.Max(strokeAnimator.ForePaddleState(LimbId.FL).w, strokeAnimator.ForePaddleState(LimbId.FR).w);
                return Elapsed >= 0.6f;
            }
            if (phase == 7)
            {
                input.Go = true;
                if (controls.Gears.Gait != Gait.Dolphin || PostureSeam) return false;
                swimPath = (SwimPath)typeof(PathRider).GetField("path",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(rider);
                if (swimPath == null) return false;
                turnAim = Quaternion.Euler(0f, 165f, 0f) * body.transform.forward;
                if (mode == 10)
                {
                    body.GetComponent<WebThrust>().enabled = false;
                    Vector3 heave = Vector3.up * body.velocity.y;
                    body.velocity = heave;
                    // Sample the controller in the same tick as the lost momentum, before any
                    // other force producer or physics solve has a chance to change the velocity.
                    typeof(OtterControls).GetMethod("FixedUpdate",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(controls, null);
                    turnCommandFromRest = Vector3.ProjectOnPlane(body.velocity, Vector3.up).magnitude / length;
                    body.velocity = heave;
                    Trace("removed horizontal momentum and stroke thrust at the start of the whip");
                }
                historyDistance = swimPath.Travelled - 0.25f * length;
                historyPoint = swimPath.Sample(-0.25f * length).position;
                AdvanceHeld();
            }
            heldDolphin &= controls.Gears.Gait == Gait.Dolphin;
            // Pass over the centre, then hold inside the old selection ring during the return whip.
            float aimDistance = mode == 11 && phase == 9 ? Mathf.Lerp(0f, 0.35f, Mathf.Clamp01(Elapsed / 0.12f)) : 4f;
            input.ScreenPosition = controls.PointerCamera.WorldToScreenPoint(controls.HeadPoint + turnAim * (aimDistance * length));
            turnError = Vector3.Angle(body.transform.forward, turnAim);
            if (Elapsed > 0.15f)
                minTurnSpeedBL = Mathf.Min(minTurnSpeedBL, Vector3.ProjectOnPlane(body.velocity, Vector3.up).magnitude / length);
            float bank = -Mathf.DeltaAngle(0f, swimPath.Present.roll);
            turnBank = Mathf.Max(turnBank, bank);
            if (phase == 9) turnLeftBank = Mathf.Max(turnLeftBank, -bank);
            if (mode == 11)
            {
                MeasureTurnBones();
                if (phase == 8) MeasureDolphinPaddle(LimbId.FL, ref rightTurnPaddle, ref rightWristBend, ref rightPalmRelease);
                if (phase == 9) MeasureDolphinPaddle(LimbId.FR, ref leftTurnPaddle, ref leftWristBend, ref leftPalmRelease);
            }
            var dip = (float)typeof(OtterControls).GetProperty("SwimCurveDip",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(controls);
            turnDip = Mathf.Min(turnDip, dip / length);
            float behind = historyDistance - swimPath.Travelled;
            if (!sawActive && behind >= -swimPath.PastLength)
                historyDrift = Mathf.Max(historyDrift, Vector3.Distance(historyPoint, swimPath.Sample(behind).position));
            if (mode == 9)
            {
                if (requestAt < 0f && turnBank > 20f)
                {
                    input.JumpDown = true;
                    requestAt = Time.time;
                    Trace("E pressed while banked");
                }
                return sawApex || Elapsed > 4f;
            }
            if (mode == 11 && phase == 8 && Elapsed > 1.5f && turnError < 8f)
            {
                turnAim = Quaternion.Euler(0f, -160f, 0f) * body.transform.forward;
                AdvanceHeld();
                return false;
            }
            bool finished = (Elapsed > 1.5f && turnError < 8f) || Elapsed > 4f;
            if (finished && mode == 11 && phase == 9)
            {
                AdvanceHeld();
                return false;
            }
            return finished;
        }

        static bool StepJump(bool earliest)
        {
            if (StepToCruise()) return false;
            switch (phase)
            {
                case 7:
                    input.Go = true;
                    if (controls.Gears.Gait == Gait.Dolphin)
                    {
                        dolphinAt = Time.time;
                        if (earliest) PulseJump();
                        else AdvanceHeld();
                    }
                    break;
                case 8:
                    if (earliest)
                    {
                        if (sawActive) Next(false);
                    }
                    else
                    {
                        if (Time.time - dolphinAt < (sustainedSprint ? 5f : 0.35f) || PostureSeam
                            || controls.Gears.Gait != Gait.Dolphin) break;
                        PulseJump();
                    }
                    break;
                case 9:
                    if (earliest)
                    {
                        if (Elapsed >= controls.gestures.releaseTime + 0.03f) return true;
                    }
                    else if (sawActive)
                    {
                        Next(false);
                    }
                    else if (sustainedSprint && Elapsed > 2.5f) return true;
                    break;
                case 10:
                    if (sustainedSprint ? sawApex || Elapsed > 3f
                        : !earliest && Elapsed >= controls.gestures.releaseTime + 0.03f) return true;
                    break;
            }
            return false;
        }

        static bool StepProne()
        {
            if (StepToCruise()) return false;
            switch (phase)
            {
                case 7:
                    if (Elapsed >= 0.04f) Next(true);
                    break;
                case 8:
                    if (Elapsed >= Tap) Next(false);
                    break;
                case 9:
                    if (Elapsed >= 0.04f) Next(true);
                    break;
                case 10:
                    if (Elapsed >= Tap) Next(false);
                    break;
                case 11:
                    if (Elapsed >= 2.5f && !brain.Posture.IsFlipping && !PostureSeam) return true;
                    break;
            }
            return false;
        }

        static bool StepExpiredSeam()
        {
            if (StepToCruise()) return false;
            switch (phase)
            {
                case 7:
                    input.Go = true;
                    if (controls.Gears.Gait == Gait.Dolphin)
                    {
                        dolphinAt = Time.time;
                        PulseJump();
                        body.velocity = Vector3.zero;
                    }
                    break;
                case 8:
                    if (jumps > 0) Next(false);
                    break;
                case 9:
                    if (expiredAt < 0f && controls.Gears.Gait != Gait.Dolphin) expiredAt = Time.time;
                    if (Elapsed >= 2.5f && !PostureSeam) return true;
                    break;
            }
            return false;
        }

        static bool StepCruiseFlip()
        {
            if (StepToCruise()) return false;
            switch (phase)
            {
                case 7:
                    if (Elapsed < 0.25f || PostureSeam || brain.Posture.Current != Posture.Prone) break;
                    if (mode == 6 && !controls.DivePath.Under)
                    {
                        if (!controls.Gears.Diving) input.Dive = input.DiveDown = true;
                        else input.Dive = false;
                        break;
                    }
                    input.Dive = false;
                    if (controls.DivePath.DivingOrSurfacing) break;
                    input.FlipDown = true;
                    Next(false);
                    break;
                case 8:
                    if (rider.Coiling > 0.2f)
                    {
                        input.FlipDown = true; // A second F during the lap must be spent, not queued.
                        Next(false);
                    }
                    break;
                case 9:
                    if (PostureSeam || brain.Posture.SupineFraction < 0.95f) break;
                    input.FlipDown = true;
                    Next(false);
                    break;
                case 10:
                    return Elapsed > 0.25f && !PostureSeam && brain.Posture.SupineFraction < 0.05f;
            }
            return false;
        }

        // Select, Slow, then Cruise. Returning true means setup is still in progress.
        static bool StepToCruise()
        {
            switch (phase)
            {
                case 0:
                    if (Elapsed >= 0.2f) Next(true);
                    return true;
                case 1:
                    if (Elapsed >= Tap) Next(false);
                    return true;
                case 2:
                    if (Elapsed >= controls.gestures.releaseTime + 0.03f) Next(true);
                    return true;
                case 3:
                    if (Elapsed >= Tap) Next(false);
                    return true;
                case 4:
                    if (Elapsed >= controls.gestures.releaseTime + 0.03f) Next(true);
                    return true;
                case 5:
                    if (Elapsed >= Tap) Next(false);
                    return true;
                case 6:
                    if (Elapsed >= controls.gestures.releaseTime + 0.03f) Next((mode != 2 && mode < 5) || mode >= 8);
                    return true;
                default:
                    return false;
            }
        }

        static float Elapsed => Time.time - phaseAt;

        static void Next(bool go)
        {
            phase++;
            phaseAt = Time.time;
            input.Go = go;
            input.GoDown = go;
            Trace("phase");
        }

        static void AdvanceHeld()
        {
            phase++;
            phaseAt = Time.time;
            input.Go = true;
            Trace("phase (W held)");
        }

        static void PulseJump()
        {
            requestAt = Time.time;
            input.JumpDown = true;
            AdvanceHeld();
        }

        static void Measure()
        {
            Vector3 bodyAt = body.position;
            Vector3 chestAt = body.position + chest.position - body.transform.position;
            Vector3 spineAt = spine.position;
            Vector3 tailAt = tail.position;
            Vector3 spineDirection = chest.position - spine.position;
            Vector3 tailDirection = spine.position - tail.position;
            // The flip check starts with the first F, not the startup shift or the dive used to set up the test.
            if (priorBody != Vector3.zero && (mode < 5 || phase >= 8))
            {
                maxBodyStep = Mathf.Max(maxBodyStep, Vector3.Distance(priorBody, bodyAt));
                maxChestStep = Mathf.Max(maxChestStep, Vector3.Distance(priorChest, chestAt));
                maxSpineStep = Mathf.Max(maxSpineStep, Vector3.Distance(priorSpine, spineAt));
                maxTailStep = Mathf.Max(maxTailStep, Vector3.Distance(priorTail, tailAt));
                maxBodyTurn = Mathf.Max(maxBodyTurn, Quaternion.Angle(priorRotation, body.rotation));
                maxSpineTurn = Mathf.Max(maxSpineTurn, Vector3.Angle(priorSpineDirection, spineDirection));
                maxTailTurn = Mathf.Max(maxTailTurn, Vector3.Angle(priorTailDirection, tailDirection));
                if (mode >= 5 && Vector3.Distance(priorTail, tailAt) >= 0.25f * length)
                    Trace($"tail step {Vector3.Distance(priorTail, tailAt):F4} m");
            }
            bool maneuver = PostureSeam;
            if (maneuver && !priorManeuver)
            {
                maneuverStarts++;
                Trace("maneuver start");
            }
            priorManeuver = maneuver;
            priorBody = bodyAt;
            priorChest = chestAt;
            priorSpine = spineAt;
            priorTail = tailAt;
            priorRotation = body.rotation;
            priorSpineDirection = spineDirection;
            priorTailDirection = tailDirection;
        }

        static string BankList(float[] bank) => string.Join("/", bank.Select(v => $"{v:F1}°"));

        static void Finish(bool completed)
        {
            float positionLimit = 0.25f * length;
            bool pass;
            string detail;
            if (mode == 9)
            {
                pass = completed && heldDolphin && turnBank > 20f && jumps == 1 && sawApex;
                detail = $"Dolphin held={heldDolphin}, bank={turnBank:F1}°, jumps={jumps}, apex={sawApex}, reject={JumpReject}";
            }
            else if (mode == 8 || mode == 10 || mode == 11)
            {
                pass = completed && heldDolphin && turnError < 8f && turnBank > 28f && turnBank <= 35.1f && turnDip < -0.12f
                    && historyDrift < 0.025f * length && maxTailStep < positionLimit
                    && (mode < 10 || minTurnSpeedBL > 0.8f)
                    && (mode != 10 || turnCommandFromRest > 0.8f)
                    && (mode != 11 || (phase == 10 && turnLeftBank > 28f
                        && rightBank.Min() > 27f && leftBank.Min() > 27f && rightBank.Max() < 45f && leftBank.Max() < 45f
                        && maxNeckTurn < 13f && maxNeckLengthError < 0.005f
                        && rightTurnPaddle > 0.5f && leftTurnPaddle > 0.5f && settledPaddle < 0.15f
                        && rightWristBend > 0.006f && leftWristBend > 0.006f && rightWristBend < 0.12f && leftWristBend < 0.12f
                        && rightPalmRelease > 35f && leftPalmRelease > 35f && maxWristStep < 0.15f && maxPalmStep < 18f));
                detail = $"Dolphin held={heldDolphin}, body heading error={turnError:F1}°, bank={turnBank:F1}°, "
                    + $"Coil dip={turnDip:F3} BL, retained history drift={historyDrift:F4} m, max tail step={maxTailStep:F4} m, "
                    + $"minimum speed={minTurnSpeedBL:F2} BL/s" + (mode == 11 ? $", left bank={turnLeftBank:F1}°" : "")
                    + (mode == 10 ? $", commanded from zero={turnCommandFromRest:F2} BL/s" : "")
                    + (mode == 11 ? $", chest/neck/head bank R={BankList(rightBank)} L={BankList(leftBank)}, "
                        + $"max neck step={maxNeckTurn:F1}°, max segment error={maxNeckLengthError:F4} m, "
                        + $"paddle on right turn/left turn/settled={rightTurnPaddle:F2}/{leftTurnPaddle:F2}/{settledPaddle:F2}, "
                        + $"wrist curve R/L={rightWristBend:F3}/{leftWristBend:F3} BL, palm release={rightPalmRelease:F1}°/{leftPalmRelease:F1}°, "
                        + $"max wrist/palm step={maxWristStep:F3} BL/{maxPalmStep:F1}°" : "");
            }
            else if (mode >= 5)
            {
                pass = completed && controls.Gears.Gear == Gear.Cruise && controls.Gears.Posture == Posture.Prone
                    && controls.DivePath.Under == (mode == 6)
                    && shifts == 1 && postureChanges == 3 && maneuverStarts >= 2
                    && maxChestStep < positionLimit && maxSpineStep < positionLimit && maxTailStep < positionLimit;
                detail = $"gear={controls.Gears.Gear}, under={controls.DivePath.Under}, shifts={shifts}, posture changes={postureChanges}, "
                    + $"maneuvers={maneuverStarts}, max chest/hip/tail step={maxChestStep:F4}/{maxSpineStep:F4}/{maxTailStep:F4} m";
            }
            else if (mode == 2)
            {
                bool stable = maxBodyStep < positionLimit && maxChestStep < positionLimit
                    && maxSpineStep < positionLimit && maxTailStep < positionLimit
                    && maxBodyTurn < 18f && maxSpineTurn < 18f && maxTailTurn < 24f;
                pass = completed && controls.Gears.Gear == Gear.Cruise && controls.Gears.Gait == Gait.ProneTogether
                    && shifts == 1 && postureChanges == 1 && maneuverStarts <= 1 && stable;
                detail = $"gear={controls.Gears.Gear}/{controls.Gears.Gait}, shifts={shifts}, posture starts={postureChanges}, "
                    + $"maneuver starts={maneuverStarts}, max body/chest/spine/tail step="
                    + $"{maxBodyStep:F4}/{maxChestStep:F4}/{maxSpineStep:F4}/{maxTailStep:F4} m, "
                    + $"turn={maxBodyTurn:F1}/{maxSpineTurn:F1}/{maxTailTurn:F1} deg, limits={positionLimit:F4} m/18/18/24 deg";
            }
            else if (mode == 4)
            {
                float expiryLimit = requestAt + controls.gears.jumpGrace + 0.15f;
                pass = completed && jumps == 1 && !sawActive
                    && expiredAt > 0f && expiredAt <= expiryLimit;
                detail = $"jumps={jumps}, active={sawActive}, expired={expiredAt:F3}s <= {expiryLimit:F3}s, "
                    + $"seam={PostureSeam}, reject={JumpReject}";
            }
            else
            {
                float delay = launchAt - requestAt;
                pass = completed && jumps == 1 && sawActive && requestAt >= dolphinAt
                    && (!sustainedSprint || (sawApex && delay >= 0f && delay <= 1.04f));
                detail = $"jumps={jumps}, active={sawActive}, reject={JumpReject}, "
                    + $"Dolphin observed at {dolphinAt:F3}s, E requested at {requestAt:F3}s"
                    + (sustainedSprint ? $", launch delay={delay:F3}s, apex={sawApex}" : "");
            }
            string name = mode == 1 ? "EarliestDolphinJump" : mode == 2 ? "ProneRepeat"
                : mode == 5 ? "CruiseFlip" : mode == 6 ? "DeepCruiseFlip"
                : mode == 4 ? "ExpiredDolphinSeamJump" : mode == 8 ? "DolphinCurveTurn" : mode == 9 ? "DolphinCurveTurnJump"
                : mode == 10 ? "DolphinCurveTurnFromStop" : mode == 11 ? "DolphinDragReversals"
                : sustainedSprint ? "SustainedSprintJump" : "LaterDolphinJump";
            string message = $"[{name}] {(pass ? "GREEN" : "RED")}: {detail}\nTRACE\n{string.Join("\n", trace)}";
            if (pass) Debug.Log(message);
            else Debug.LogError(message);
            controls.InputOverride = null;
            controls.Gestured -= OnGesture;
            controls.Control -= OnControl;
            brain.Posture.Changed -= OnPosture;
            SessionState.EraseInt(State);
            mode = 0;
            EditorApplication.isPlaying = false;
            if (Application.isBatchMode) EditorApplication.Exit(pass ? 0 : 1);
        }
    }
}
