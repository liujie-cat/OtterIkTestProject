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

        sealed class TimedInput : OtterControls.IInput, OtterControls.IKeyDownInput
        {
            public bool Go { get; set; }
            public bool Back => false;
            public bool Dive => false;
            public bool GoDown { get; set; }
            public bool BackDown => false;
            public bool DiveDown => false;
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
        static bool priorManeuver, sawActive;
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

        [MenuItem("Tools/Otter Locomotion/Self-Test Expired Dolphin Seam Jump")]
        public static void RunExpiredSeam() => EnterPlay(4);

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
            length = brain.BodyLength > 0f ? brain.BodyLength : controls.BodyLength;
            phase = jumps = shifts = postureChanges = maneuverStarts = lastFrame = 0;
            phaseAt = Time.time;
            dolphinAt = requestAt = expiredAt = -1f;
            maxBodyStep = maxChestStep = maxSpineStep = maxTailStep = 0f;
            maxBodyTurn = maxSpineTurn = maxTailTurn = 0f;
            priorManeuver = PostureSeam;
            sawActive = false;
            trace.Clear();
            controls.Gestured += OnGesture;
            controls.Control += OnControl;
            brain.Posture.Changed += OnPosture;
            deadline = EditorApplication.timeSinceStartup + 45.0;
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
            trace.Add($"f{Time.frameCount} t{Time.time:F3} p{phase} W={(input != null && input.Go ? 1 : 0)} "
                + $"{controls?.Gears.Gear}/{controls?.Gears.Gait} posture={brain?.Posture.Current} "
                + $"flip={brain?.Posture.FlipProgress:F3} maneuver={rider?.Maneuvering} seam={PostureSeam}: {message}");

        static void Tick()
        {
            if (mode == 0 || !EditorApplication.isPlaying || controls == null) return;
            if (Time.frameCount == lastFrame && EditorApplication.timeSinceStartup < deadline) return;
            lastFrame = Time.frameCount;
            input.GoDown = false;
            Measure();
            sawActive |= rider.JumpActive;
            bool timedOut = EditorApplication.timeSinceStartup >= deadline;
            bool done = mode == 2 ? StepProne() : mode == 4 ? StepExpiredSeam() : StepJump(mode == 1);
            if (!done && !timedOut) return;
            Finish(!timedOut);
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
                        if (earliest) Next(false);
                        else Next(true);
                    }
                    break;
                case 8:
                    if (!earliest && (Time.time - dolphinAt < 0.35f || PostureSeam)) break;
                    Next(false);
                    break;
                case 9:
                    if (Elapsed >= controls.gestures.releaseTime + 0.03f) Next(true);
                    break;
                case 10:
                    if (earliest)
                    {
                        if (sawActive || Elapsed >= 2.2f) return true;
                    }
                    else if (Elapsed >= Tap) Next(false);
                    break;
                case 11:
                    if (sawActive || Elapsed >= 2.2f) return true;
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
                        Next(false);
                    }
                    break;
                case 8:
                    if (Elapsed >= controls.gestures.releaseTime + 0.03f)
                    {
                        Next(true);
                        requestAt = Time.time;
                        body.velocity = Vector3.zero;
                    }
                    break;
                case 9:
                    if (Elapsed >= Tap) Next(false);
                    break;
                case 10:
                    if (expiredAt < 0f && controls.Gears.Gait != Gait.Dolphin) expiredAt = Time.time;
                    if (Elapsed >= 2.5f && !PostureSeam) return true;
                    break;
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
                    if (Elapsed >= controls.gestures.releaseTime + 0.03f) Next(mode == 2 ? false : true);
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

        static void Measure()
        {
            Vector3 bodyAt = body.position;
            Vector3 chestAt = body.position + chest.position - body.transform.position;
            Vector3 spineAt = spine.position;
            Vector3 tailAt = tail.position;
            Vector3 spineDirection = chest.position - spine.position;
            Vector3 tailDirection = spine.position - tail.position;
            if (priorBody != Vector3.zero)
            {
                maxBodyStep = Mathf.Max(maxBodyStep, Vector3.Distance(priorBody, bodyAt));
                maxChestStep = Mathf.Max(maxChestStep, Vector3.Distance(priorChest, chestAt));
                maxSpineStep = Mathf.Max(maxSpineStep, Vector3.Distance(priorSpine, spineAt));
                maxTailStep = Mathf.Max(maxTailStep, Vector3.Distance(priorTail, tailAt));
                maxBodyTurn = Mathf.Max(maxBodyTurn, Quaternion.Angle(priorRotation, body.rotation));
                maxSpineTurn = Mathf.Max(maxSpineTurn, Vector3.Angle(priorSpineDirection, spineDirection));
                maxTailTurn = Mathf.Max(maxTailTurn, Vector3.Angle(priorTailDirection, tailDirection));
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

        static void Finish(bool completed)
        {
            float positionLimit = 0.25f * length;
            bool pass;
            string detail;
            if (mode == 2)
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
                pass = completed && jumps == 1 && !sawActive && expiredAt > 0f && expiredAt <= expiryLimit;
                detail = $"jumps={jumps}, active={sawActive}, expired={expiredAt:F3}s <= {expiryLimit:F3}s, "
                    + $"seam={PostureSeam}, reject={JumpReject}";
            }
            else
            {
                pass = completed && jumps == 1 && sawActive;
                detail = $"jumps={jumps}, active={sawActive}, reject={JumpReject}, "
                    + $"Dolphin observed at {dolphinAt:F3}s, repress delay={controls.gestures.releaseTime + 0.03f:F3}s";
            }
            string name = mode == 1 ? "EarliestDolphinJump" : mode == 2 ? "ProneRepeat"
                : mode == 4 ? "ExpiredDolphinSeamJump" : "LaterDolphinJump";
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
