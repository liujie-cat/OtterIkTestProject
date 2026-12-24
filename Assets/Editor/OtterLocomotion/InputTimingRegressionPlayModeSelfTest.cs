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

        sealed class TimedInput : OtterControls.IInput, OtterControls.IKeyDownInput, OtterControls.IJumpInput,
            OtterControls.IFlipInput, OtterControls.IBallInput
        {
            public bool Go { get; set; }
            public bool Back { get; set; }
            public bool Dive { get; set; }
            public bool GoDown { get; set; }
            public bool BackDown { get; set; }
            public bool DiveDown { get; set; }
            public bool JumpDown { get; set; }
            public bool FlipDown { get; set; }
            public bool GrabDown { get; set; }
            public bool ThrowDown { get; set; }
            public Vector2 InitialPointer { get; set; }
            public Vector3? AimOffset { get; set; }
            // The root can advance before Update reads this input. Project
            // relative drags at read time, as the live camera's anchor does.
            public Vector2 ScreenPosition => AimOffset.HasValue
                ? (Vector2)controls.PointerCamera.WorldToScreenPoint(controls.SurfaceAimOrigin + AimOffset.Value)
                : InitialPointer;
        }

        static OtterControls controls;
        static OtterLocomotionBrain brain;
        static PathRider rider;
        static Rigidbody body;
        static TimedInput input;
        static Transform chest, spine, tail, cruiseHead;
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
        static float minRecoveryElbow, maxRecoveryFlex, pressAlignment;
        static int recoveryMask, pressSamples;
        static Vector3 priorChestWrist;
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
        static float gripError, heldSquare, maxLoadedBend, maxFreeBend, ballLandHeight, throwHeight, wetStrokePeak;
        static bool blockedThrow;
        static Water water;
        static AdvancedTwoBoneIK[] ballForeChains;
        static System.Reflection.MethodInfo effectiveForeStroke;
        static AdvancedTwoBoneIK[] sweepChains;
        static System.Reflection.MethodInfo lastSolvedPaw, foreSlip, braceWeight;
        static readonly float[] sweepHind = new float[4], sweepFore = new float[2], sweepBrace = new float[2];
        static float traceError, rearGap, settledSlip, settledBrace;
        static int solvedPawMask;
        static int cruiseSamples;
        static float cruiseSpeed, cruiseTarget, cruiseHindDrive, cruisePitch, smallProneStroke, smallDolphinStroke, smallDolphinBank;
        static float smallProneFin, smallDolphinFin, hardDolphinStroke, relaxedDolphinStroke, straightPawGap;
        static float hardProneStroke, smallProneSpeed, cruisePaceLow, cruisePaceHigh;
        const System.Reflection.BindingFlags HiddenInstance = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        static TailRudder swimTail;
        static int pushSamples, recoverySamples;
        static Transform[] kickSpine;
        static float pushWidth, recoveryWidth, kickBendLow, kickBendHigh, lumbarLow, lumbarHigh, tailLiftLow, tailLiftHigh;
        static float leftTwist, rightTwist, maxTailOverlap;
        static float kickStartAt, kickStartCycle, cruiseKickHz, maxKickWavePhaseError, upperKickPitch, chestLow, chestHigh;
        static bool SurfaceStroke => mode == 20 || UnevenSurfaceStroke;
        static bool UnevenSurfaceStroke => mode == 21;
        static readonly System.Reflection.MethodInfo surfaceHip = typeof(PathRider).GetMethod("TrySurfaceHipFrame", HiddenInstance),
            surfaceRoll = typeof(PathRider).GetMethod("SurfaceStrokeRoll", HiddenInstance),
            surfaceKickPitch = typeof(PathRider).GetMethod("SurfaceKickPitch", HiddenInstance);
        static readonly System.Reflection.FieldInfo kickWavePhase = typeof(PathRider).GetField("strokePhase", HiddenInstance);
        static bool SurfaceSteering => mode == 15;
        static bool CruiseReversal => mode == 16 || mode == 17;
        static bool ShapeTransition => mode == 18 || InterruptedSurface || StraightSurface;
        static bool InterruptedSurface => mode == 24;
        static bool StraightSurface => mode == 29;
        static bool TurningFlip => mode == 19;
        static bool DolphinBack => mode == 25 || BankedDolphinBack || HoldDolphinBrake || SlowerDolphinBack;
        static bool BankedDolphinBack => mode == 26;
        static bool HoldDolphinBrake => mode == 27;
        static bool SlowerDolphinBack => mode == 28;
        static float backEntryPace, backMinPace, backPaceStep, backBank, backStation, backHistoryDrift, backFixedAt;
        static float backMinAdvance, backStationAt, backAdvanceAt, backSettledAt;
        static float backRollRadius, backWavePeak, backWaveLast, backWaveRise;
        static readonly System.Reflection.FieldInfo turnoverPlanner = typeof(PathRider).GetField("planner", HiddenInstance);
        static readonly System.Reflection.MethodInfo turnoverCoilAt = typeof(ManeuverPlanner).GetMethod("CoilAt", HiddenInstance);
        static readonly System.Reflection.PropertyInfo swimCurveActive = typeof(OtterControls).GetProperty("SwimCurveActive", HiddenInstance);
        static readonly System.Reflection.PropertyInfo ribbonEntry = typeof(OtterControls).GetProperty("RibbonEntryId", HiddenInstance);
        static bool SubmergedDolphin => mode == 30 || SubmergedHandoff;
        static bool SubmergedHandoff => mode == 31;
        static bool DivePace => mode == 32;
        static bool CruiseBackstrokeDive => mode == 6;
        static bool BackstrokeDive => mode == 33 || CruiseBackstrokeDive;
        static float deepKickPitch, descentKick, ascentKick, exitPitch;
        static float lastJoinPitch, joinPitchStep;
        static float midRollDepth, rollRebound, joinDepth;
        static float diveStarted, descentTime, ascentTime, surfaceTime, divePeakPace, diveFloorGap;
        static Vector3 levelStart;
        static float levelAt, levelPace;
        static int diveRibbonEntry, diveLostRoute, diveLostFluke;
        static float diveMinPace, diveLeftBank, diveRightBank, diveWaveLow, diveWaveHigh, diveMaxDepth;
        static float diveWaveFrom, expectedDiveAmplitude;
        static float diveCruiseShare, diveVerticalStep, previousDiveVertical;
        static readonly System.Reflection.PropertyInfo turnoverWaveAmplitude = typeof(Coil).GetProperty("TurnoverWaveAmplitude", HiddenInstance);
        static int backEntryPostureChanges;
        static bool sawDolphinBrake, rolledBeforeBrake;
        static Vector3 backVelocity, backPast;
        static SwimPath backPath;
        static bool ProneEntryTurn => mode == 22;
        static bool ForeRest => mode == 23;
        static bool CruiseFlip => mode == 5 || TurningFlip;
        static Transform[] transitionBones;
        static Quaternion[] transitionPoses, transitionSteps;
        static float[] transitionPeak;
        static bool transitionSampled, transitionHasStep, transitionWasManeuvering;
        static float transitionBank, transitionEndedAt, flipExitPeak, proneReturnPeak;
        static float dolphinSeenAt, lastPaceAt, lastPaceBL, peakPaceTick, minShiftPace;
        static int dolphinShifts, proneShifts;
        static Gait lastSurfaceGait;
        static float maxViewAnchorError, maxViewHeightError, maxViewAngleError, maxPointerError, viewY;
        static bool validRibbonPointer;
        static readonly System.Reflection.MethodInfo projectRibbonPointer = typeof(OtterCamera).GetMethod("TryRibbonPointer",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        static int flipExits;
        static int lastHandoffPhase;
        static float handoffVerticalStep, handoffRelativeStep, previousVerticalPace;
        static float proneReturnAt, proneReturnRise, proneEntryRise, proneExtraRise;
        static float handoffPastAt, handoffPastDrift;
        static Vector3 handoffPastPoint;
        static Quaternion previousChestHip;
        static float surfaceEntryAt, entryTurnBank, entryTurnError, restWristBend, restWristSide, restElbowSide, restWristDrop;
        static float sprintTuckDrift, restTuckShift, restAsymmetry, restWristTwist;
        static float fingerAft, earlyTuck, sprintAft;
        static int foreRestSamples, sprintRestSamples;
        static Vector3 restSideLocal, restUpLocal;
        static readonly Vector3[] proneWristLocal = new Vector3[2], sprintWristLocal = new Vector3[2];
        static readonly Quaternion[] restWristBind = new Quaternion[2];
        static AdvancedTwoBoneIK[] restArms, restLegs;
        static float minArmOpening, minLegOpening, maxLegOpening;
        static bool UnevenRender => mode == 17;
        static Vector3 lastStationPoint;
        static float cruiseStartHeight, lastStation, cruiseCourseError, lastCruiseError, steadyNeckStep;
        static float rightCatchAt, leftCatchAt, headLead, headOriginDrift;
        static NeckLook cruiseNeck;
        static System.Reflection.FieldInfo surfaceGaze;
        static bool heldCruise;
        static bool CheckPawSweeps => mode == 13 || mode == 14;
        static bool Reversals => mode == 11 || CheckPawSweeps;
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
        [MenuItem("Tools/Otter Locomotion/Self-Test Cruise Backstroke into Dive")]
        public static void RunCruiseBackstrokeDive() => EnterPlay(6);

        [MenuItem("Tools/Otter Locomotion/Self-Test Dolphin Curve Turn")]
        public static void RunDolphinTurn() => EnterPlay(8);
        public static void RunDolphinTurnJump() => EnterPlay(9);
        public static void RunDolphinTurnFromStop() => EnterPlay(10);
        public static void RunDolphinDragReversals() => EnterPlay(11);
        [MenuItem("Tools/Otter Locomotion/Self-Test Float Ball and Forepaw Steering")]
        public static void RunFloatBall() => EnterPlay(12);
        [MenuItem("Tools/Otter Locomotion/Self-Test Four Paw Paths")]
        public static void RunPawSweeps() => EnterPlay(13);
        public static void RunPawSweepsWithBrace() => EnterPlay(14);

        [MenuItem("Tools/Otter Locomotion/Self-Test Surface Cruise and Fin Steering")]
        public static void RunSurfaceSteering() => EnterPlay(15);
        [MenuItem("Tools/Otter Locomotion/Self-Test Surface Cruise Curve Reversals")]
        public static void RunCruiseReversals() => EnterPlay(16);
        public static void RunCruiseUnevenFrames() => EnterPlay(17);
        [MenuItem("Tools/Otter Locomotion/Self-Test Swim Shape Transitions")]
        public static void RunShapeTransitions() => EnterPlay(18);
        public static void RunTurningFlip() => EnterPlay(19);
        [MenuItem("Tools/Otter Locomotion/Self-Test Surface Kick and Spine Wave")]
        public static void RunSurfaceStroke() => EnterPlay(20);
        public static void RunSurfaceStrokeUnevenFrames() => EnterPlay(21);
        [MenuItem("Tools/Otter Locomotion/Self-Test Immediate Prone Turn")]
        public static void RunProneEntryTurn() => EnterPlay(22);
        [MenuItem("Tools/Otter Locomotion/Self-Test Forepaw Tuck")]
        public static void RunForeRest() => EnterPlay(23);

        // Reuse the keyboard sequence but collect only three poses, without the
        // regression sampler. Generated data stays outside the scene.
        static readonly bool swimStudy = Application.isBatchMode &&
            Environment.GetCommandLineArgs().Contains("-otterSwimStudy");
        static bool kickSaved;
        static void SampleSwimStudy()
        {
            if (EditorApplication.timeSinceStartup >= deadline) { EditorApplication.Exit(1); return; }
            if (StepToCruise()) return;
            PointAt(body.transform.forward, 0f);
            var hind = brain.Rhythm.limbs[(int)LimbId.HL];
            string name;
            if (phase == 7)
            {
                if (PostureSeam || Elapsed < 3.4f || controls.Gears.Gait != Gait.ProneTogether) return;
                float fraction = hind.phase / Mathf.Max(.01f,hind.powerFraction);
                if (!kickSaved && (fraction < .72f || fraction > .97f)) return;
                if (kickSaved && (hind.phase < .57f || hind.phase > .77f)) return;
                name = kickSaved ? "recovery" : "kick";
            }
            else
            {
                if (controls.Gears.Gait != Gait.Dolphin || Elapsed < .8f || strokeAnimator.Fluke < .98f) return;
                name = "sprint";
            }
            var skin = controls.GetComponentsInChildren<SkinnedMeshRenderer>().First(s => s.enabled);
            const string folder = "Library/OtterSkinReview/SwimStudy/";
            System.IO.Directory.CreateDirectory(folder);
            OtterSkinReview.SavePose(controls, skin, folder+name+".txt");
            Debug.Log($"[SwimStudy] {name} {controls.Gears.Gait} phase={hind.phase:F3} drive={strokeAnimator.Fluke:F3}");
            if (!kickSaved) { kickSaved=true; return; }
            if (phase==7) { Next(true); return; }
            SessionState.EraseInt(State);
            mode=0;
            EditorApplication.Exit(0);
        }
        [MenuItem("Tools/Otter Locomotion/Self-Test Rapid Surface Handoffs")]
        public static void RunInterruptedSurface() => EnterPlay(24);
        [MenuItem("Tools/Otter Locomotion/Self-Test Dolphin S to Backstroke")]
        public static void RunDolphinBack() => EnterPlay(25);
        public static void RunBankedDolphinBack() => EnterPlay(26);
        public static void RunDolphinBrakeHold() => EnterPlay(27);
        public static void RunSlowerDolphinBack() => EnterPlay(28);
        public static void RunStraightDolphinToProne() => EnterPlay(29);
        [MenuItem("Tools/Otter Locomotion/Self-Test Dolphin Swim Through Depth")]
        public static void RunSubmergedDolphin() => EnterPlay(30);
        [MenuItem("Tools/Otter Locomotion/Self-Test Submerged Dolphin-to-Prone Handoff")]
        public static void RunSubmergedHandoff() => EnterPlay(31);
        [MenuItem("Tools/Otter Locomotion/Self-Test Cruise Dive and Surface Pace")]
        public static void RunDivePace() => EnterPlay(32);
        [MenuItem("Tools/Otter Locomotion/Self-Test Backstroke Turn into Dive")]
        public static void RunBackstrokeDive() => EnterPlay(33);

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
            input.InitialPointer = controls.PointerCamera != null
                ? controls.PointerCamera.WorldToScreenPoint(controls.HeadPoint + body.transform.forward * (2f * controls.BodyLength))
                : Vector2.zero;
            chest = OtterRig.FindActiveBone(body.transform, OtterRig.Chest);
            spine = OtterRig.FindActiveBone(body.transform, OtterRig.Hip);
            tail = OtterRig.TailBones(body.transform).Last();
            if (BackstrokeDive)
            {
                water = UnityEngine.Object.FindFirstObjectByType<Water>();
                midRollDepth = rollRebound = joinDepth = 0f;
                lastJoinPitch = float.NaN;
                joinPitchStep = 0f;
                descentTime = float.PositiveInfinity;
            }
            if (DivePace)
            {
                water = UnityEngine.Object.FindFirstObjectByType<Water>();
                strokeAnimator = body.GetComponent<LimbStrokeAnimator>();
                deepKickPitch = descentKick = ascentKick = exitPitch = 0f;
                diveLostRoute = diveLostFluke = 0;
                divePeakPace = descentTime = ascentTime = 0f;
                levelAt = levelPace = 0f;
                diveFloorGap = surfaceTime = float.PositiveInfinity;
            }
            if (SubmergedDolphin)
            {
                SetUpTurnBones();
                diveRibbonEntry = diveLostRoute = diveLostFluke = 0;
                diveMinPace = diveWaveLow = float.PositiveInfinity;
                diveWaveHigh = float.NegativeInfinity;
                diveWaveFrom = float.NaN;
                diveLeftBank = diveRightBank = diveMaxDepth = 0f;
                diveCruiseShare = 1f;
                diveVerticalStep = 0f;
                previousDiveVertical = float.NaN;
            }
            if (ShapeTransition || CruiseFlip || ProneEntryTurn || DolphinBack)
            {
                var head = OtterRig.FindActiveBone(body.transform, OtterRig.Head);
                transitionBones = InterruptedSurface || StraightSurface || DolphinBack ? new[] { chest, spine, head, tail } : new[] { chest, spine, head };
                transitionPoses = new Quaternion[transitionBones.Length];
                transitionSteps = new Quaternion[transitionBones.Length];
                transitionPeak = new float[transitionBones.Length];
                transitionSampled = transitionHasStep = transitionWasManeuvering = false;
                transitionBank = flipExitPeak = proneReturnPeak = 0f;
                transitionEndedAt = float.NegativeInfinity;
                flipExits = 0;
            }
            if (ProneEntryTurn)
            {
                surfaceEntryAt = -1f;
                entryTurnBank = 0f;
                entryTurnError = 180f;
                turnAim = Vector3.zero;
            }
            if (DolphinBack)
            {
                water = UnityEngine.Object.FindFirstObjectByType<Water>();
                backPath = null;
                backMinPace = backMinAdvance = float.PositiveInfinity;
                backEntryPace = backPaceStep = backBank = backHistoryDrift = 0f;
                backEntryPostureChanges = 0;
                backSettledAt = float.PositiveInfinity;
                backRollRadius = backWavePeak = backWaveLast = backWaveRise = 0f;
                if (SlowerDolphinBack) controls.gears.sprintSpeedBL = 1.55f;
                sawDolphinBrake = rolledBeforeBrake = false;
                turnAim = Vector3.zero;
            }
            if (ForeRest)
            {
                strokeAnimator = body.GetComponent<LimbStrokeAnimator>();
                fingerAft = sprintAft = float.PositiveInfinity;
                earlyTuck = 0f;
                var chains = OtterRig.FindLimbChains(body.transform);
                restArms = chains.Take(2).ToArray();
                restLegs = chains.Skip(2).Take(2).ToArray();
                minArmOpening = minLegOpening = 180f;
                maxLegOpening = 0f;
                for (int i = 0; i < restArms.Length; i++) restWristBind[i] = restArms[i].end.bone.localRotation;
                restSideLocal = chest.InverseTransformDirection(body.transform.right);
                restUpLocal = chest.InverseTransformDirection(body.transform.up);
                restWristBend = restWristTwist = sprintTuckDrift = restTuckShift = restAsymmetry = 0f;
                restWristSide = restElbowSide = restWristDrop = float.PositiveInfinity;
                foreRestSamples = sprintRestSamples = 0;
            }
            if (ShapeTransition)
            {
                dolphinShifts = proneShifts = 0;
                lastPaceAt = dolphinSeenAt = float.NaN;
                minShiftPace = float.PositiveInfinity;
                peakPaceTick = maxViewAnchorError = maxViewHeightError = maxViewAngleError = maxPointerError = 0f;
                lastSurfaceGait = Gait.ProneTogether;
                viewY = float.NaN;
                validRibbonPointer = true;
                water = UnityEngine.Object.FindFirstObjectByType<Water>();
                lastHandoffPhase = -1;
                handoffVerticalStep = handoffRelativeStep = 0f;
                previousVerticalPace = float.NaN;
                handoffPastAt = float.NaN;
                handoffPastDrift = 0f;
                proneReturnAt = float.PositiveInfinity;
                proneReturnRise = proneEntryRise = proneExtraRise = 0f;
                turnAim = Vector3.zero;
            }
            if (Reversals || CruiseReversal) SetUpTurnBones();
            if (CheckPawSweeps || CruiseReversal) SetUpPawSweeps();
            if (CruiseReversal)
            {
                heldCruise = true;
                lastStation = float.NegativeInfinity;
                cruiseCourseError = lastCruiseError = steadyNeckStep = headLead = headOriginDrift = 0f;
                rightCatchAt = leftCatchAt = float.PositiveInfinity;
                cruiseNeck = body.GetComponent<NeckLook>();
                surfaceGaze = typeof(NeckLook).GetField("gazeYaw",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            }
            if (SurfaceSteering)
            {
                strokeAnimator = body.GetComponent<LimbStrokeAnimator>();
                cruiseHead = OtterRig.FindActiveBone(body.transform, OtterRig.Head);
                cruiseSamples = 0;
                cruiseSpeed = cruiseTarget = cruiseHindDrive = cruisePitch = smallProneStroke = smallDolphinStroke = smallDolphinBank = 0f;
                smallProneFin = smallDolphinFin = hardDolphinStroke = relaxedDolphinStroke = straightPawGap = 0f;
                hardProneStroke = 0f;
                smallProneSpeed = cruisePaceLow = float.PositiveInfinity;
                cruisePaceHigh = 0f;
            }
            if (SurfaceStroke)
            {
                strokeAnimator = body.GetComponent<LimbStrokeAnimator>();
                swimTail = body.GetComponent<TailRudder>();
                kickSpine = rider.composer.decoupler.spineJoints;
                pushSamples = recoverySamples = 0;
                pushWidth = recoveryWidth = leftTwist = rightTwist = maxTailOverlap = 0f;
                kickStartAt = float.NaN;
                cruiseKickHz = maxKickWavePhaseError = upperKickPitch = 0f;
                kickBendLow = lumbarLow = chestLow = tailLiftLow = float.PositiveInfinity;
                kickBendHigh = lumbarHigh = chestHigh = tailLiftHigh = float.NegativeInfinity;
            }
            if (mode == 12)
            {
                strokeAnimator = body.GetComponent<LimbStrokeAnimator>();
                ballForeChains = OtterRig.FindLimbChains(body.transform).Take(2).ToArray();
                effectiveForeStroke = typeof(LimbStrokeAnimator).GetMethod("EffectiveForeStroke",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                water = UnityEngine.Object.FindObjectOfType<Water>();
                gripError = heldSquare = maxLoadedBend = maxFreeBend = ballLandHeight = wetStrokePeak = 0f;
                throwHeight = -1f;
                blockedThrow = false;
            }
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

        static void SetUpPawSweeps()
        {
            var type = typeof(LimbStrokeAnimator);
            type.GetField("drawSolvedPawPaths")?.SetValue(strokeAnimator, true);
            type.GetField("insideBraceStrength")?.SetValue(strokeAnimator, mode == 14 ? 0.65f : 0f);
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            lastSolvedPaw = type.GetMethod("TryLastSolvedPaw", flags);
            foreSlip = type.GetMethod("ForeSlip", flags);
            braceWeight = type.GetMethod("InsideBraceWeight", flags);
            // Chains may not be enabled until Start; find them during the first measured turn.
            sweepChains = null;
            minRecoveryElbow = 180f;
            maxRecoveryFlex = pressAlignment = 0f;
            recoveryMask = pressSamples = 0;
            Array.Clear(sweepHind, 0, sweepHind.Length);
            Array.Clear(sweepFore, 0, sweepFore.Length);
            Array.Clear(sweepBrace, 0, sweepBrace.Length);
            traceError = settledSlip = settledBrace = 0f;
            rearGap = float.PositiveInfinity;
            solvedPawMask = 0;
        }

        static float ReadSweep(System.Reflection.MethodInfo method, LimbId limb) =>
            method == null ? 0f : (float)method.Invoke(strokeAnimator, new object[] { limb });

        static void MeasurePawSweeps()
        {
            sweepChains ??= OtterRig.FindLimbChains(body.transform);
            for (int i = 0; i < sweepChains.Length; i++)
            {
                var args = new object[] { (LimbId)i, Vector3.zero };
                if (sweepChains[i] != null && lastSolvedPaw != null && (bool)lastSolvedPaw.Invoke(strokeAnimator, args))
                {
                    solvedPawMask |= 1 << i;
                    traceError = Mathf.Max(traceError, Vector3.Distance((Vector3)args[1], sweepChains[i].end.bone.position) / length);
                }
            }
            if (sweepChains[2] != null && sweepChains[3] != null)
            {
                Vector3 left = sweepChains[2].end.bone.position, right = sweepChains[3].end.bone.position;
                rearGap = Mathf.Min(rearGap, Vector3.Dot(right - left, spine.right) / length);
            }
            if (phase == 10)
            {
                settledSlip = Mathf.Max(ReadSweep(foreSlip, LimbId.FL), ReadSweep(foreSlip, LimbId.FR)) / length;
                settledBrace = Mathf.Max(ReadSweep(braceWeight, LimbId.FL), ReadSweep(braceWeight, LimbId.FR));
                return;
            }
            int direction = phase == 9 ? 1 : 0;
            LimbId outer = direction == 0 ? LimbId.FL : LimbId.FR;
            LimbId inner = direction == 0 ? LimbId.FR : LimbId.FL;
            sweepFore[direction] = Mathf.Max(sweepFore[direction], ReadSweep(foreSlip, outer) / length);
            sweepBrace[direction] = Mathf.Max(sweepBrace[direction], ReadSweep(braceWeight, inner));
            for (int i = 0; i < 2; i++)
                sweepHind[2 * direction + i] = Mathf.Max(sweepHind[2 * direction + i], strokeAnimator.HindSweepBend((LimbId)(i + 2)) / length);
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
                    if (sampledNeck)
                    {
                        float step = Quaternion.Angle(priorNeck[i], frame);
                        if (UnevenRender) step *= Time.fixedDeltaTime / Mathf.Max(1e-4f, Time.deltaTime);
                        maxNeckTurn = Mathf.Max(maxNeckTurn, step);
                        if (CruiseReversal && Elapsed > 0.35f) steadyNeckStep = Mathf.Max(steadyNeckStep, step);
                    }
                }
                priorNeck[i] = frame;
            }
            sampledNeck = true;
        }

        // A smooth wrist path alone can't reveal a curled paw. Check the actual
        // forearm / finger angle on return and the pad against travel on push.
        static void MeasureCruisePaw(LimbId paw, float engagement, Vector3 palm)
        {
            var arm = sweepChains[(int)paw];
            var wrist = arm.end.bone;
            Vector3 current = chest.InverseTransformPoint(wrist.position);
            Vector3 travel = current - priorChestWrist;
            priorChestWrist = current;
            if (engagement < .9f) return;

            if (strokeAnimator.ForeSquare(paw) < .15f)
            {
                recoveryMask |= 1 << (int)paw;
                minRecoveryElbow = Mathf.Min(minRecoveryElbow, Opening(arm));
                float flex = Vector3.Angle(wrist.position - arm.mid.bone.position, wrist.GetChild(0).position - wrist.position);
                maxRecoveryFlex = Mathf.Max(maxRecoveryFlex, flex);
            }
            var beat = brain.Rhythm.limbs[(int)paw];
            if (!priorPaddleEngaged || priorPaw != paw || !beat.InPower
                || beat.phase < .25f * beat.powerFraction || beat.phase > .75f * beat.powerFraction) return;
            pressAlignment += Vector3.Dot(palm, travel.normalized);
            pressSamples++;
        }

        static void MeasureDolphinPaddle(LimbId paw, ref float power, ref float wristBend, ref float palmRelease)
        {
            Vector4 state = strokeAnimator.ForePaddleState(paw);
            Vector2 wrist = new Vector2(state.x, state.y) * (0.01f / length);
            Vector3 palm = chest.InverseTransformDirection(strokeAnimator.ForePalm(paw));
            if (CruiseReversal) MeasureCruisePaw(paw, state.w, palm);
            bool engaged = state.w > 0.5f;
            if (priorPaddleEngaged && engaged && priorPaw == paw)
            {
                maxWristStep = Mathf.Max(maxWristStep, Vector2.Distance(wrist, priorWrist));
                float step = Vector3.Angle(palm, priorPalm);
                if (UnevenRender) step *= Time.fixedDeltaTime / Mathf.Max(1e-4f, Time.deltaTime);
                maxPalmStep = Mathf.Max(maxPalmStep, step);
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
            trace.Add($"f{Time.frameCount} t{Time.time:F3} p{phase} W={(input != null && input.Go ? 1 : 0)} S={(input != null && input.Back ? 1 : 0)} E↓={(input != null && input.JumpDown ? 1 : 0)} "
                + $"{controls?.Gears.Gear}/{controls?.Gears.Gait} posture={brain?.Posture.Current} "
                + $"flip={brain?.Posture.FlipProgress:F3} maneuver={rider?.Maneuvering} seam={PostureSeam}: {message}");

        static void Tick()
        {
            if (mode == 0 || !EditorApplication.isPlaying || controls == null) return;
            if (Time.frameCount == lastFrame && EditorApplication.timeSinceStartup < deadline) return;
            lastFrame = Time.frameCount;
            input.GoDown = input.BackDown = false;
            input.JumpDown = false;
            input.FlipDown = false;
            input.DiveDown = false;
            input.GrabDown = input.ThrowDown = false;
            if (sustainedSprint && controls.PointerCamera != null)
                PointAt(body.transform.forward);
            if (ForeRest && swimStudy) { SampleSwimStudy(); return; }
            Measure();
            if ((ShapeTransition || CruiseFlip || DolphinBack) && phase >= 8) MeasureShapeTransition();
            if (!sawActive && rider.JumpActive) launchAt = Time.time;
            sawActive |= rider.JumpActive;
            sawApex |= rider.JumpActive && rider.JumpApexVisited;
            bool timedOut = EditorApplication.timeSinceStartup >= deadline;
            bool done = SubmergedDolphin ? StepSubmergedDolphin()
                : DivePace ? StepDivePace()
                : BackstrokeDive ? StepBackstrokeDive()
                : DolphinBack ? StepDolphinBack() : ProneEntryTurn ? StepProneEntryTurn() : ForeRest ? StepForeRest() : SurfaceStroke ? StepSurfaceStroke()
                : ShapeTransition ? StepShapeTransitions() : SurfaceSteering ? StepSurfaceSteering() : CruiseReversal ? StepCruiseReversals()
                : mode == 12 ? StepFloatBall() : CruiseFlip ? StepCruiseFlip() : mode >= 8 ? StepDolphinTurn()
                : mode == 2 ? StepProne() : mode == 4 ? StepExpiredSeam() : StepJump(mode == 1);
            if (!done && !timedOut) return;
            Finish(!timedOut);
        }

        static bool StepBackstrokeDive()
        {
            int entry = CruiseBackstrokeDive ? 8 : 4;
            PointAt(phase <= entry ? body.transform.forward : turnAim);
            if (phase < entry)
            {
                if (StepToCruise() || PostureSeam || brain.Posture.SupineFraction > .05f) return false;
                input.FlipDown = true;
                Next(false);
                return false;
            }
            if (phase == entry)
            {
                if (Elapsed <= 1.6f || PostureSeam || brain.Posture.SupineFraction < .95f || !controls.BackstrokeSteering) return false;
                turnAim = Quaternion.AngleAxis(65f, Vector3.up) * body.transform.forward;
                input.Dive = input.DiveDown = true;
                diveStarted = Time.time;
                Next(false);
                return false;
            }
            if (Elapsed >= Tap) input.Dive = false;
            // Until the handoff, the maneuver owns depth and DivePath still reads zero.
            if (rider.Maneuvering)
            {
                float back = brain.Posture.SupineFraction;
                if (back > .25f && back < .75f)
                    midRollDepth = Mathf.Max(midRollDepth, water.SurfaceY - chest.position.y);
                if (midRollDepth > 0f)
                    rollRebound = Mathf.Max(rollRebound, rider.Path.Present.Ahead.y);
            }
            var dive = controls.DivePath;
            if (dive.Under && joinDepth == 0f) joinDepth = dive.Depth;
            float pitch = Mathf.Asin(Mathf.Clamp(rider.Path.Present.Ahead.y, -1f, 1f)) * Mathf.Rad2Deg;
            if (dive.Under && dive.DivingOrSurfacing && !float.IsNaN(lastJoinPitch))
                joinPitchStep = Mathf.Max(joinPitchStep, Mathf.Abs(pitch - lastJoinPitch));
            lastJoinPitch = pitch;
            if (Elapsed > 5f) return true;
            if (!dive.Under || dive.DivingOrSurfacing || dive.Depth < controls.dive.depth - .015f) return false;
            turnError = Vector3.Angle(turnAim, Vector3.ProjectOnPlane(body.transform.forward, Vector3.up));
            descentTime = Time.time - diveStarted;
            return true;
        }

        // Send the actual Space gestures through the controller. A depth profile
        // advanced by a synthetic constant distance would hide a stalled ascent.
        static bool StepDivePace()
        {
            PointAt(phase >= 14 ? turnAim : body.transform.forward);
            if (StepToCruise()) return false;
            var dive = controls.DivePath;
            // Tap during entry, hold at depth and keep S pressed across the waterline.
            input.Back = phase == 9 && Elapsed < Tap || phase == 10 && Elapsed < .55f
                || phase == 12 || phase == 13 && Elapsed < .18f;
            if (phase >= 8)
            {
                if (!(bool)swimCurveActive.GetValue(controls) || (int)ribbonEntry.GetValue(controls) != diveRibbonEntry)
                    diveLostRoute++;
                if (!controls.Gears.Selected || controls.Gears.Braking || controls.Gears.Gear != Gear.Cruise
                    || controls.Gears.Gait != Gait.ProneTogether || strokeAnimator.Fluke > 0.05f
                    || controls.BackstrokeSteering || brain.Posture.SupineFraction > .05f) diveLostFluke++;
                if (dive.Depth > .2f && dive.Depth < .55f)
                {
                    float kick = Mathf.Abs((float)surfaceKickPitch.Invoke(rider, new object[] { 0 }));
                    if (phase == 9) descentKick = Mathf.Max(descentKick, kick);
                    if (phase == 12) ascentKick = Mathf.Max(ascentKick, kick);
                }
                if (phase == 13 && Elapsed < .32f)
                    exitPitch = Mathf.Max(exitPitch, Mathf.Asin(Mathf.Clamp(rider.Path.Present.Ahead.y, -1f, 1f)) * Mathf.Rad2Deg);
                var velocity = body.GetPointVelocity(body.position);
                divePeakPace = Mathf.Max(divePeakPace, Vector3.ProjectOnPlane(velocity, Vector3.up).magnitude / length);
                diveFloorGap = Mathf.Min(diveFloorGap, Mathf.Min(body.position.y, chest.position.y) - water.FloorY);
            }

            switch (phase)
            {
                case 7 when Elapsed >= 4.8f && !PostureSeam:
                    diveRibbonEntry = (int)ribbonEntry.GetValue(controls);
                    diveStarted = Time.time;
                    input.Dive = input.DiveDown = true;
                    break;
                case 8 when Elapsed >= Tap:
                case 11 when Elapsed >= Tap:
                    input.Dive = false;
                    input.FlipDown = true; // F during the descent or ascent must be spent.
                    break;
                case 9 when dive.Under && !dive.DivingOrSurfacing && dive.Depth >= controls.dive.depth - .015f:
                    descentTime = Time.time - diveStarted;
                    break;
                case 10:
                    // Let the entry momentum decay, then measure actual travel
                    // over several kicks in the same units as GearSettings.
                    if (Elapsed < 2f) return false;
                    if (levelAt == 0f)
                    {
                        input.FlipDown = true; // Also try F at level depth.
                        levelAt = Time.time;
                        levelStart = body.position;
                    }
                    deepKickPitch = Mathf.Max(deepKickPitch, Mathf.Abs((float)surfaceKickPitch.Invoke(rider, new object[] { 0 })));
                    if (Time.time - levelAt < 4f) return false;
                    levelPace = Vector3.ProjectOnPlane(body.position - levelStart, Vector3.up).magnitude
                        / ((Time.time - levelAt) * controls.BodyLength);
                    diveStarted = Time.time;
                    input.Dive = input.DiveDown = true;
                    break;
                case 12:
                    if (dive.Depth <= .14f && float.IsPositiveInfinity(surfaceTime)) surfaceTime = Time.time;
                    if (dive.Under) return Elapsed > 8f;
                    ascentTime = Time.time - diveStarted;
                    surfaceTime = Time.time - surfaceTime;
                    break;
                case 13 when Elapsed > .9f && chest.position.y > water.SurfaceY - .08f:
                    turnAim = Quaternion.AngleAxis(55f, Vector3.up) * body.transform.forward;
                    input.Dive = input.DiveDown = true;
                    break;
                case 14:
                    if (Elapsed < 2.5f)
                        turnError = Vector3.Angle(turnAim, Vector3.ProjectOnPlane(body.transform.forward, Vector3.up));
                    if (Elapsed < 11f) return false;
                    input.Dive = false;
                    break;
                case 15 when Elapsed > .4f:
                    return true;
                default:
                    return Elapsed > 13f;
            }
            Next(false);
            return false;
        }

        static bool StepSubmergedDolphin()
        {
            if (StepToCruise()) return false;
            var dive = controls.DivePath;
            if (phase >= 8)
            {
                if (!(bool)swimCurveActive.GetValue(controls)
                    || (int)ribbonEntry.GetValue(controls) != diveRibbonEntry) diveLostRoute++;
                if ((!SubmergedHandoff || phase <= 11 || phase >= 14)
                    && (controls.Gears.Gait != Gait.Dolphin || strokeAnimator.Fluke < 0.8f)) diveLostFluke++;
                diveMaxDepth = Mathf.Max(diveMaxDepth, dive.Depth);
                diveMinPace = Mathf.Min(diveMinPace, Vector3.ProjectOnPlane(body.velocity, Vector3.up).magnitude / length);
                MeasureTurnBones();
            }
            if (SubmergedHandoff && phase >= 12 && phase <= 13)
            {
                float vertical = body.velocity.y / length;
                if (!float.IsNaN(previousDiveVertical))
                    diveVerticalStep = Mathf.Max(diveVerticalStep, Mathf.Abs(vertical - previousDiveVertical));
                previousDiveVertical = vertical;
            }
            if (phase <= 9) PointAt(body.transform.forward);
            // The plunge switches to Level at the start of braking. Sample a
            // steady wave only after the depth has settled, before steering.
            if (phase == 9 && dive.Under && !dive.DivingOrSurfacing
                && Mathf.Abs(dive.Depth - dive.LevelsAt) < .015f && Mathf.Abs(dive.ClimbRate) < .04f)
            {
                if (float.IsNaN(diveWaveFrom))
                {
                    diveWaveFrom = rider.Path.Travelled;
                    // The difference of two samples on the same sinusoid has
                    // amplitude 2 A sin(pi * station separation / stride).
                    float span = Vector3.Distance(chest.position, spine.position);
                    expectedDiveAmplitude = 2f * rider.rise * Mathf.Sin(Mathf.PI * span / rider.Stride) / length;
                }
                float wave = (chest.position.y - spine.position.y) / length;
                diveWaveLow = Mathf.Min(wave, diveWaveLow);
                diveWaveHigh = Mathf.Max(wave, diveWaveHigh);
            }
            if (phase == 10 || phase == 11)
            {
                PointAt(turnAim);
                diveRightBank = Mathf.Max(diveRightBank, controls.DolphinBank);
                diveLeftBank = Mathf.Max(diveLeftBank, -controls.DolphinBank);
                if (phase == 10) MeasureDolphinPaddle(LimbId.FL, ref rightTurnPaddle, ref rightWristBend, ref rightPalmRelease);
                else MeasureDolphinPaddle(LimbId.FR, ref leftTurnPaddle, ref leftWristBend, ref leftPalmRelease);
            }
            if (phase >= 12) PointAt(body.transform.forward);
            switch (phase)
            {
                case 7 when controls.Gears.Gait == Gait.Dolphin && strokeAnimator.Fluke > 0.95f:
                    diveRibbonEntry = (int)ribbonEntry.GetValue(controls);
                    input.Dive = input.DiveDown = true;
                    AdvanceHeld();
                    break;
                case 8 when Elapsed >= Tap:
                    input.Dive = false;
                    AdvanceHeld();
                    break;
                case 9 when !float.IsNaN(diveWaveFrom) && rider.Path.Travelled - diveWaveFrom >= rider.Stride:
                    turnAim = Quaternion.AngleAxis(135f, Vector3.up) * body.transform.forward;
                    AdvanceHeld();
                    break;
                case 10 when Elapsed > 0.58f:
                    turnAim = Quaternion.AngleAxis(-125f, Vector3.up) * body.transform.forward;
                    AdvanceHeld();
                    break;
                case 11 when Elapsed > 0.80f:
                    if (SubmergedHandoff) { Next(false); break; }
                    input.Dive = input.DiveDown = true;
                    AdvanceHeld();
                    break;
                case 12 when SubmergedHandoff:
                    if (dive.Under && controls.Gears.Gait == Gait.ProneTogether)
                        diveCruiseShare = Mathf.Min(diveCruiseShare, strokeAnimator.Fluke);
                    if (diveCruiseShare < 0.02f) Next(true);
                    break;
                case 13 when SubmergedHandoff:
                    if (dive.Under && controls.Gears.Gait == Gait.Dolphin && strokeAnimator.Fluke > 0.95f) AdvanceHeld();
                    break;
                case 14 when SubmergedHandoff:
                    return Elapsed > 0.35f && dive.Under && !dive.DivingOrSurfacing;
                case 12 when Elapsed >= Tap:
                    input.Dive = false;
                    AdvanceHeld();
                    break;
                case 13:
                    return !dive.Under && dive.Weight < 0.001f && Elapsed > 0.4f;
            }
            return false;
        }

        static bool StepProneEntryTurn()
        {
            if (phase >= 5)
            {
                if (turnAim == Vector3.zero) turnAim = Quaternion.AngleAxis(125f, Vector3.up) * body.transform.forward;
                PointAt(turnAim);
            }
            if (StepToCruise()) return false;
            Time.captureDeltaTime = (Time.frameCount & 1) == 0 ? 1f / 90f : 1f / 45f;
            float bank = Mathf.Abs(controls.DolphinBank);
            if (surfaceEntryAt < 0f && bank > 0.05f)
            {
                surfaceEntryAt = Time.time;
                Trace("surface bank took over");
            }
            if (surfaceEntryAt < 0f || Time.time - surfaceEntryAt < 0.38f) MeasureShapeTransition();
            if (surfaceEntryAt < 0f)
            {
                // Keep the previous displayed pose so the first banked frame is
                // measured, but do not grade rotations inside the roll itself.
                Array.Clear(transitionPeak, 0, transitionPeak.Length);
                return false;
            }
            entryTurnBank = Mathf.Max(entryTurnBank, bank);
            entryTurnError = Vector3.Angle(turnAim, body.transform.forward);
            return Time.time - surfaceEntryAt > 2.2f;
        }

        static bool StepForeRest()
        {
            if (StepToCruise()) return false;
            PointAt(body.transform.forward, 0f);
            if (phase == 7)
            {
                if (PostureSeam || Elapsed < 3.4f) return false;
                // Entry can still be finishing a one-sided paddle after the
                // spine has settled. Sample rest only after both paws release.
                if (strokeAnimator.ForePaddleState(LimbId.FL).w > .001f ||
                    strokeAnimator.ForePaddleState(LimbId.FR).w > .001f) return false;
                ReadForeRest(false);
                if (foreRestSamples >= 16) Next(true);
                return false;
            }
            // Read the solved wrists in chest space during the live handoff.
            // The old pose stayed fixed while the drive and hind kick ramped up.
            if (strokeAnimator.Fluke > 0f && strokeAnimator.Fluke <= .65f)
                earlyTuck = Mathf.Max(earlyTuck, Mathf.Min(WristAft(0), WristAft(1)));
            // Gear selection can precede the first rendered frame of dolphin drive.
            // Measure steady drift only after the same handoff sampled above.
            if (controls.Gears.Gait != Gait.Dolphin || Elapsed < 1.4f || (sprintRestSamples == 0 && strokeAnimator.Fluke < .98f)) return false;
            ReadForeRest(true);
            return sprintRestSamples >= 30;
        }

        static float WristAft(int i) => Vector3.Dot(
            chest.InverseTransformPoint(restArms[i].end.bone.position) - proneWristLocal[i],
            Vector3.Cross(restUpLocal, restSideLocal)) / length;

        // Endpoint distance conceals a surprising amount of flex near full reach.
        static float Opening(AdvancedTwoBoneIK chain) => Vector3.Angle(
            chain.root.bone.position - chain.mid.bone.position,
            chain.end.bone.position - chain.mid.bone.position);

        static void ReadForeRest(bool sprint)
        {
            Vector3 left = Vector3.zero;
            for (int i = 0; i < restArms.Length; i++)
            {
                var arm = restArms[i];
                if (sprint)
                {
                    float knee = Opening(restLegs[i]);
                    minArmOpening = Mathf.Min(minArmOpening, Opening(arm));
                    minLegOpening = Mathf.Min(minLegOpening, knee);
                    maxLegOpening = Mathf.Max(maxLegOpening, knee);
                }
                int side = OtterRig.Side((LimbId)i);
                Vector3 wrist = chest.InverseTransformPoint(arm.end.bone.position);
                Vector3 elbow = chest.InverseTransformPoint(arm.mid.bone.position);
                Vector3 shoulder = chest.InverseTransformPoint(arm.root.bone.position);
                Transform hand = arm.end.bone;
                Vector3 fingers = hand.GetChild(0).position - hand.position;
                Quaternion neutral = hand.parent.rotation * restWristBind[i];
                Quaternion swing = Quaternion.FromToRotation(neutral * hand.InverseTransformDirection(fingers), fingers);
                fingerAft = Mathf.Min(fingerAft, Vector3.Dot(chest.InverseTransformDirection(fingers.normalized),
                    Vector3.Cross(restUpLocal, restSideLocal)));
                restWristTwist = Mathf.Max(restWristTwist, Quaternion.Angle(swing * neutral, hand.rotation));
                restWristBend = Mathf.Max(restWristBend, Vector3.Angle(fingers, arm.end.bone.position - arm.mid.bone.position));
                restWristDrop = Mathf.Min(restWristDrop, Vector3.Dot(shoulder - wrist, restUpLocal) / length);
                restWristSide = Mathf.Min(restWristSide, side * Vector3.Dot(wrist, restSideLocal) / length);
                restElbowSide = Mathf.Min(restElbowSide, side * Vector3.Dot(elbow - wrist, restSideLocal) / length);
                if (i == 0) left = wrist;
                else restAsymmetry = Mathf.Max(restAsymmetry, Vector3.Distance(Vector3.Reflect(left, restSideLocal), wrist) / length);
                if (sprint)
                {
                    sprintAft = Mathf.Min(sprintAft, WristAft(i));
                    if (sprintRestSamples == 0) sprintWristLocal[i] = wrist;
                    restTuckShift = Mathf.Max(restTuckShift, Vector3.Distance(proneWristLocal[i], wrist) / length);
                    sprintTuckDrift = Mathf.Max(sprintTuckDrift, Vector3.Distance(sprintWristLocal[i], wrist) / length);
                    if (sprintRestSamples == 0)
                        Trace($"sprint {i}: shoulder {shoulder:F3}, elbow {elbow:F3}, wrist {wrist:F3}, fingers angle {restWristBend:F1}");
                }
                else
                {
                    // Measure the handoff from the last cruise pose before W.
                    proneWristLocal[i] = wrist;
                    if (foreRestSamples == 0)
                        Trace($"prone {i}: shoulder {shoulder:F3}, elbow {elbow:F3}, wrist {wrist:F3}, fingers angle {restWristBend:F1}");
                }
            }
            if (sprint) sprintRestSamples++;
            else foreRestSamples++;
        }

        static bool StepShapeTransitions()
        {
            if (StepToCruise()) return false;
            if (!StraightSurface)
                Time.captureDeltaTime = (Time.frameCount & 1) == 0 ? 1f / 90f : 1f / (InterruptedSurface ? 32f : 45f);
            if (StraightSurface)
            {
                if (turnAim == Vector3.zero) turnAim = body.transform.forward;
                PointAt(turnAim);
            }
            else if (InterruptedSurface)
            {
                if (lastHandoffPhase != phase)
                {
                    lastHandoffPhase = phase;
                    turnAim = Quaternion.AngleAxis(phase == 7 ? 0f : (phase & 1) == 0 ? 158f : -145f, Vector3.up)
                        * body.transform.forward;
                }
                PointAt(turnAim);
            }
            else
            {
                int cycle = Mathf.Clamp((phase - 8) / 2, 0, 2);
                PointAt(Quaternion.AngleAxis(phase == 7 ? 0f : cycle == 1 ? -68f : 68f, Vector3.up) * body.transform.forward);
            }
            Gait gait = controls.Gears.Gait;
            if (phase == 7 && Elapsed >= 1f && !PostureSeam && controls.Gears.Gait == Gait.ProneTogether)
                Next(true);
            else if (phase >= 8)
            {
                MeasureSurfaceHandoffs(gait);
                if (phase == 14) return Elapsed >= 0.55f;
                if ((phase & 1) == 0)
                {
                    if (gait != Gait.Dolphin) return false;
                    if (float.IsNaN(dolphinSeenAt)) dolphinSeenAt = Time.time;
                    float settle = StraightSurface ? 1.05f + ((phase - 8) / 2) * 0.28f : InterruptedSurface ? 0.08f : 0.20f;
                    if (Time.time - dolphinSeenAt < settle
                        || !StraightSurface && !InterruptedSurface && Mathf.Abs(controls.DolphinBank) < 20f) return false;
                    dolphinSeenAt = float.NaN;
                    Next(false);
                }
                else if (gait == Gait.ProneTogether && Elapsed >= controls.gestures.releaseTime
                    && (!StraightSurface || Time.fixedTime - proneReturnAt >= 0.85f))
                    Next(phase != 13);
            }
            return false;
        }

        static void MeasureSurfaceHandoffs(Gait gait)
        {
            if (InterruptedSurface && !float.IsNaN(handoffPastAt))
            {
                float station = handoffPastAt - rider.Path.Travelled;
                if (station > -rider.Path.PastLength)
                    handoffPastDrift = Mathf.Max(handoffPastDrift,
                        Vector3.Distance(handoffPastPoint, rider.Path.Sample(station).position) / length);
            }
            if (gait != lastSurfaceGait)
            {
                if (gait == Gait.Dolphin) dolphinShifts++;
                if (gait == Gait.ProneTogether)
                {
                    proneShifts++;
                    proneReturnAt = Time.fixedTime;
                    proneEntryRise = Mathf.Max(0f, body.velocity.y / length);
                }
                lastSurfaceGait = gait;
                if (InterruptedSurface)
                {
                    float behind = -0.30f * length;
                    handoffPastAt = rider.Path.Travelled + behind;
                    handoffPastPoint = rider.Path.Sample(behind).position;
                }
            }
            if (lastPaceAt != Time.fixedTime)
            {
                Vector3 v = body.GetPointVelocity(body.position);
                float pace = new Vector2(v.x, v.z).magnitude / length;
                bool returningStraight = StraightSurface && gait == Gait.ProneTogether
                    && Time.fixedTime - proneReturnAt <= 0.85f;
                if (returningStraight)
                {
                    proneReturnRise = Mathf.Max(proneReturnRise, v.y / length);
                    proneExtraRise = Mathf.Max(proneExtraRise, v.y / length - proneEntryRise);
                }
                if ((InterruptedSurface || returningStraight) && !float.IsNaN(previousVerticalPace))
                {
                    float step = Mathf.Abs(v.y / length - previousVerticalPace) * Time.fixedDeltaTime / (Time.fixedTime - lastPaceAt);
                    if (step > handoffVerticalStep)
                    {
                        handoffVerticalStep = step;
                        if (step > (StraightSurface ? 0.065f : 0.25f))
                            Trace($"vertical pace {previousVerticalPace:F2}->{v.y / length:F2} BL/s, step {step:F3}");
                    }
                }
                previousVerticalPace = v.y / length;
                if (!float.IsNaN(lastPaceAt))
                {
                    float step = Mathf.Abs(pace - lastPaceBL) * Time.fixedDeltaTime / (Time.fixedTime - lastPaceAt);
                    if (step > peakPaceTick)
                    {
                        peakPaceTick = step;
                        if (step > 0.25f)
                        {
                            var webs = body.GetComponent<WebThrust>();
                            Trace($"pace {lastPaceBL:F2}->{pace:F2} BL/s, fore push {webs.Push(LimbId.FL):F1}/{webs.Push(LimbId.FR):F1} N, "
                                + $"hind push {webs.Push(LimbId.HL):F1}/{webs.Push(LimbId.HR):F1} N");
                        }
                    }
                }
                if (pace < minShiftPace && pace < 0.57f)
                {
                    var webs = body.GetComponent<WebThrust>();
                    var beat = brain.Rhythm.limbs[(int)LimbId.HL];
                    Trace($"pace trough {pace:F3} BL/s, hind {beat.phase:F2}/{beat.powerFraction:F2} at {beat.drive:F2}, "
                        + $"web push {webs.Push(LimbId.HL):F2}/{webs.Push(LimbId.HR):F2} N");
                }
                minShiftPace = Mathf.Min(minShiftPace, pace);
                lastPaceAt = Time.fixedTime;
                lastPaceBL = pace;
            }

            Camera camera = controls.PointerCamera;
            var follow = camera.GetComponent<OtterCamera>();
            float actualY = camera.transform.position.y;
            if (float.IsNaN(viewY)) viewY = actualY;
            Vector3 root = body.transform.position;
            root.y = water.SurfaceY;
            Vector3 viewPoint = camera.WorldToViewportPoint(root);
            maxViewAnchorError = Mathf.Max(maxViewAnchorError, Vector2.Distance(viewPoint, new Vector2(0.52f, 0.54f)));
            maxViewHeightError = Mathf.Max(maxViewHeightError, Mathf.Abs(actualY - viewY));
            maxViewAngleError = Mathf.Max(maxViewAngleError, Quaternion.Angle(camera.transform.rotation, Quaternion.Euler(26.7437f, -90f, 0f)));
            Vector3 cursorTarget = root + length * (0.9f * Vector3.right + 0.6f * Vector3.forward);
            Vector3 raisedRoot = root + Vector3.up * (0.25f * length);
            object[] args = { (Vector2)camera.WorldToScreenPoint(cursorTarget), raisedRoot, Vector3.zero, false };
            validRibbonPointer &= (bool)projectRibbonPointer.Invoke(follow, args) && !(bool)args[3];
            maxPointerError = Mathf.Max(maxPointerError, Vector3.Distance((Vector3)args[2], cursorTarget + (raisedRoot - root)));
            args = new object[] { (Vector2)camera.WorldToScreenPoint(root), raisedRoot, Vector3.zero, false };
            validRibbonPointer &= (bool)projectRibbonPointer.Invoke(follow, args) && (bool)args[3];
        }

        static void MeasureShapeTransition()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (InterruptedSurface)
            {
                Quaternion chestHip = Quaternion.Inverse(chest.rotation) * spine.rotation;
                if (transitionSampled)
                {
                    float step = Quaternion.Angle(previousChestHip, chestHip) * 0.02f / dt;
                    if (step > handoffRelativeStep)
                    {
                        handoffRelativeStep = step;
                        if (step > 10f) Trace($"chest/hip relative step {step:F2}°");
                    }
                }
                previousChestHip = chestHip;
            }
            if (transitionWasManeuvering && !rider.Maneuvering)
            {
                transitionEndedAt = Time.time;
                flipExits++;
                Trace("end maneuver");
            }
            transitionBank = Mathf.Max(transitionBank, Mathf.Abs(controls.DolphinBank));
            for (int i = 0; i < transitionBones.Length; i++)
            {
                var pose = transitionBones[i].rotation;
                if (transitionSampled)
                {
                    // Compare angular steps at the same 20 ms duration, so a long
                    // render frame isn't mistaken for a discontinuity in the pose.
                    var step = pose * Quaternion.Inverse(transitionPoses[i]);
                    step.ToAngleAxis(out float angle, out Vector3 axis);
                    var normalized = Quaternion.AngleAxis(Mathf.DeltaAngle(0f, angle) * 0.02f / dt, axis);
                    if (transitionHasStep)
                    {
                        float impulse = Quaternion.Angle(normalized, transitionSteps[i]);
                        if (Time.time - transitionEndedAt < 0.22f)
                            flipExitPeak = Mathf.Max(flipExitPeak, impulse);
                        // The chest can already be prone while the hips are still on
                        // the flip. Include the later frame where the old seam clears.
                        if (TurningFlip && phase == 10)
                        {
                            if (impulse > 8f && impulse > proneReturnPeak)
                                Trace($"prone return {transitionBones[i].name} impulse {impulse:F2}°");
                            proneReturnPeak = Mathf.Max(proneReturnPeak, impulse);
                        }
                        if (impulse > transitionPeak[i] && (!StraightSurface || controls.Gears.Gait == Gait.ProneTogether))
                        {
                            transitionPeak[i] = impulse;
                            if (impulse > 5f)
                                Trace($"{transitionBones[i].name} impulse {impulse:F2}°, "
                                    + $"step {Quaternion.Angle(Quaternion.identity, normalized):F2}°, "
                                    + $"rolled/weight {rider.Path.Present.roll:F1}°/{rider.Path.Present.weight:F3}, "
                                    + $"ride {rider.Riding:F3}, bank {controls.DolphinBank:F1}°");
                        }
                    }
                    transitionSteps[i] = normalized;
                }
                transitionPoses[i] = pose;
            }
            transitionWasManeuvering = rider.Maneuvering;
            transitionHasStep = transitionSampled;
            transitionSampled = true;
        }

        static Vector3 ballStart, lastBall;
        static float maxPickupStep, contactGap, contactAt, preContactDrift, minArmGap, maxPadError;
        static readonly Quaternion[] lastGripPalms = new Quaternion[2];
        static Transform gripHead;
        static float minHeadGap;
        static float caughtAt, maxGripPalmStep, maxGripWrist, maxGripElbow, minGripElbow;
        static bool sampledCradle, cradleLine;
        static readonly bool settledPickup = Application.isBatchMode &&
            Environment.GetCommandLineArgs().Contains("-otterSettledPickup");

        // Work in the chest frame so that a bank, roll or dive does not look like a bent wrist.
        static void MeasureGrip(bool start)
        {
            if (start)
            {
                maxGripPalmStep = maxGripWrist = maxGripElbow = 0f;
                minGripElbow = 180f;
                caughtAt = float.PositiveInfinity;
                sampledCradle = false;
                cradleLine = true;
            }
            if (controls.HoldingBall) caughtAt = Mathf.Min(caughtAt, Time.time);
            for (int i = 0; i < ballForeChains.Length; i++)
            {
                var chain = ballForeChains[i];
                var chest = OtterRig.Girdle(chain.root.bone);
                var palm = Quaternion.Inverse(chest.rotation) * chain.end.bone.rotation;
                if (!start)
                {
                    maxGripPalmStep = Mathf.Max(maxGripPalmStep, Quaternion.Angle(lastGripPalms[i], palm));
                    Vector3 upper = chain.mid.bone.position - chain.root.bone.position;
                    Vector3 lower = chain.end.bone.position - chain.mid.bone.position;
                    Vector3 paw = chain.end.bone.GetChild(0).position - chain.end.bone.position;
                    float elbow = Vector3.Angle(-upper, lower);
                    minGripElbow = Mathf.Min(minGripElbow, elbow);
                    maxGripElbow = Mathf.Max(maxGripElbow, elbow);
                    maxGripWrist = Mathf.Max(maxGripWrist, Vector3.Angle(lower, paw));
                    if (Time.time - caughtAt > .27f)
                    {
                        // Side view: upper arm slopes caudally, forearm rises, paw tips up further.
                        float Slope(Vector3 v) => Mathf.Atan2(Vector3.Dot(v, chest.up), Vector3.Dot(v, chest.forward)) * Mathf.Rad2Deg;
                        sampledCradle = true;
                        cradleLine &= Slope(upper) < -15f && Slope(lower) > 5f && Slope(paw) > Slope(lower) + 8f
                            && elbow > 85f && elbow < 140f;
                    }
                }
                lastGripPalms[i] = palm;
            }
        }

        static bool StepFloatBall()
        {
            if (phase == 0)
            {
                if (Elapsed < (settledPickup ? 2f : .2f) || !controls.HasFloatBall) return false;
                length = controls.BodyLength;
                ballStart = lastBall = controls.FloatBallPosition;
                gripHead = OtterRig.FindActiveBone(controls.transform, OtterRig.Head);
                minHeadGap = float.PositiveInfinity;
                MeasureGrip(true);
                maxPickupStep = contactGap = contactAt = preContactDrift = 0f;
                minArmGap = float.PositiveInfinity;
                maxPadError = 0f;
                input.GrabDown = true;
                Next(false);
                return false;
            }
            Vector3 position = controls.FloatBallPosition;
            if (phase == 1 || controls.HoldingBall) MeasureGrip(false);
            if (controls.HoldingBall)
            {
                minHeadGap = Mathf.Min(minHeadGap, Vector3.Distance(position, gripHead.position) / length - .082f);
                // The distal pad should meet the sphere while the whole elbow-to-wrist segment stays outside.
                foreach (var chain in ballForeChains)
                {
                    Vector3 elbow = chain.mid.bone.position, wrist = chain.end.bone.position;
                    Vector3 arm = wrist - elbow;
                    float t = Mathf.Clamp01(Vector3.Dot(position - elbow, arm) / Mathf.Max(1e-8f, arm.sqrMagnitude));
                    float gap = Vector3.Distance(elbow + t * arm, position) / length - .082f;
                    minArmGap = Mathf.Min(minArmGap, gap);
                    float tip = Vector3.Distance(chain.end.bone.GetChild(0).position, position) / length;
                    maxPadError = Mathf.Max(maxPadError, Mathf.Abs(tip - .082f));
                }
            }
            if (phase == 1)
            {
                maxPickupStep = Mathf.Max(maxPickupStep, Vector3.Distance(position, lastBall) / length);
                lastBall = position;
                if (!controls.HoldingBall)
                    preContactDrift = Mathf.Max(preContactDrift, Vector3.Distance(position, ballStart) / length);
                if (controls.HoldingBall && contactAt == 0f)
                {
                    contactAt = Elapsed;
                    contactGap = ballForeChains.Max(c => Vector3.Distance(c.end.bone.GetChild(0).position, ballStart)) / length;
                    input.ThrowDown = true; // The paws have made contact, but the ball is still being gathered.
                }
                if (Elapsed < 0.3f) return false;
                if (!controls.HoldingBall || !controls.Gears.Selected) return true;
                gripError = ballForeChains.Max(c => Vector3.Distance(c.end.bone.position, controls.FloatBallPosition)) / length;
                Next(false);
                return false;
            }
            if (StepToCruise()) return false;
            if (phase == 7)
            {
                if (controls.Gears.Gait != Gait.Dolphin || PostureSeam) return false;
                turnAim = Quaternion.Euler(0f, 170f, 0f) * body.transform.forward;
                AdvanceHeld();
            }
            if (phase == 8)
            {
                PointAt(turnAim);
                heldDolphin &= controls.HoldingBall && controls.Gears.Gait == Gait.Dolphin;
                turnBank = Mathf.Max(turnBank, controls.DolphinBank);
                maxLoadedBend = Mathf.Max(maxLoadedBend, 1f / controls.DolphinTurnRadiusBL);
                heldSquare = Mathf.Max(heldSquare, Mathf.Max(strokeAnimator.ForeSquare(LimbId.FL), strokeAnimator.ForeSquare(LimbId.FR)));
                if (!blockedThrow && !controls.CanThrowBall)
                {
                    input.ThrowDown = true;
                    blockedThrow = true; // The next frame must still be holding.
                }
                else if (Elapsed > 0.9f && controls.CanThrowBall)
                {
                    input.ThrowDown = true;
                    AdvanceHeld();
                }
                else if (Elapsed > 3f) return true;
                return false;
            }
            if (phase == 9)
            {
                if (controls.HoldingBall && Elapsed > 0.06f) return true;
                if (controls.LastBallThrowSpeed <= 0f) return false;
                throwHeight = Mathf.Max(throwHeight, controls.FloatBallPosition.y - water.SurfaceY);
                if (Elapsed > 0.4f)
                {
                    turnAim = Quaternion.Euler(0f, -165f, 0f) * body.transform.forward;
                    AdvanceHeld();
                }
                return false;
            }
            if (phase == 10)
            {
                PointAt(turnAim);
                wetStrokePeak = Mathf.Max(wetStrokePeak, (float)effectiveForeStroke.Invoke(strokeAnimator, new object[] { LimbId.FR }));
                maxFreeBend = Mathf.Max(maxFreeBend, 1f / controls.DolphinTurnRadiusBL);
                if (controls.LastBallThrowDistance > 0f)
                    ballLandHeight = (controls.FloatBallPosition.y - water.SurfaceY) / length;
                return Elapsed > 2f;
            }
            return false;
        }

        static void PointAt(Vector3 dir) => PointAt(dir, 4f);

        static void PointAt(Vector3 dir, float distance) => input.AimOffset = dir * (distance * length);

        static bool StepSurfaceSteering()
        {
            if (StepToCruise()) return false;
            float angle = phase switch { 8 => 15f, 9 => -70f, 11 or 13 => -18f, 12 => -115f, _ => 0f };
            PointAt(Quaternion.Euler(0f, angle, 0f) * body.transform.forward);
            var left = strokeAnimator.ForePaddleState(LimbId.FL);
            var right = strokeAnimator.ForePaddleState(LimbId.FR);
            switch (phase)
            {
                case 7:
                    if (Elapsed > 3f && controls.Gears.Gear == Gear.Cruise && controls.Gears.Gait == Gait.ProneTogether && cruiseHead != null)
                    {
                        cruiseSamples++;
                        cruiseSpeed += brain.State.surge / length;
                        float pace = Vector3.ProjectOnPlane(body.GetPointVelocity(body.position), Vector3.up).magnitude / length;
                        cruisePaceLow = Mathf.Min(cruisePaceLow, pace);
                        cruisePaceHigh = Mathf.Max(cruisePaceHigh, pace);
                        cruiseTarget = controls.Gears.SpeedBL;
                        cruiseHindDrive += brain.Rhythm.limbs[(int)LimbId.HL].drive;
                        Vector3 hipToHead = cruiseHead.position - spine.position;
                        cruisePitch += Mathf.Atan2(hipToHead.y, Vector3.ProjectOnPlane(hipToHead, Vector3.up).magnitude) * Mathf.Rad2Deg;
                        straightPawGap = (left.y - right.y) * 0.01f / length;
                    }
                    if (Elapsed >= 5f) Next(false);
                    break;
                case 8:
                    smallProneStroke = Mathf.Max(smallProneStroke, Mathf.Max(left.w, right.w));
                    smallProneSpeed = Mathf.Min(smallProneSpeed, brain.State.surge / length);
                    if (Elapsed <= 0.20f)
                        smallProneFin = Mathf.Max(smallProneFin, (left.y - right.y) * 0.01f / length - straightPawGap);
                    if (Elapsed >= 0.8f) Next(false);
                    break;
                case 9:
                    hardProneStroke = Mathf.Max(hardProneStroke, right.w * strokeAnimator.ForeSquare(LimbId.FR));
                    if (Elapsed >= 1.2f) Next(true);
                    break;
                case 10:
                    if (Elapsed >= 0.7f && controls.Gears.Gait == Gait.Dolphin && !PostureSeam)
                    {
                        straightPawGap = (right.y - left.y) * 0.01f / length;
                        AdvanceHeld();
                    }
                    break;
                case 11:
                    smallDolphinStroke = Mathf.Max(smallDolphinStroke, left.w, right.w);
                    smallDolphinBank = Mathf.Max(smallDolphinBank, Mathf.Abs(controls.DolphinBank));
                    smallDolphinFin = Mathf.Max(smallDolphinFin, (right.y - left.y) * 0.01f / length - straightPawGap);
                    if (Elapsed >= 1.2f) AdvanceHeld();
                    break;
                case 12:
                    hardDolphinStroke = Mathf.Max(hardDolphinStroke, right.w * strokeAnimator.ForeSquare(LimbId.FR));
                    if (Elapsed >= 1.4f) AdvanceHeld();
                    break;
                case 13:
                    relaxedDolphinStroke = Mathf.Max(left.w, right.w);
                    return Elapsed >= 1.8f;
            }
            return false;
        }

        static bool StepSurfaceStroke()
        {
            if (StepToCruise()) return false;
            if (UnevenSurfaceStroke) Time.captureDeltaTime = (Time.frameCount & 1) == 0 ? 1f / 90f : 1f / 45f;
            float heading = phase == 8 ? -72f : phase == 9 ? 72f : 0f;
            PointAt(Quaternion.AngleAxis(heading, Vector3.up) * body.transform.forward);
            if (PostureSeam || controls.Gears.Gait != Gait.ProneTogether || Elapsed < 0.9f) return false;
            object[] hip = { Quaternion.identity };
            if (!(bool)surfaceHip.Invoke(rider, hip)) return false;
            if (phase == 7)
            {
                MeasureCruiseBeat();
                for (int i = 0; i < kickSpine.Length; i++)
                {
                    float pitch = (float)surfaceKickPitch.Invoke(rider, new object[] { i });
                    switch (kickSpine[i].name)
                    {
                        case OtterRig.Hip:
                            kickBendLow = Mathf.Min(kickBendLow, pitch);
                            kickBendHigh = Mathf.Max(kickBendHigh, pitch);
                            break;
                        case "spine_01.x": // Anatomical lumbar
                            lumbarLow = Mathf.Min(lumbarLow, pitch);
                            lumbarHigh = Mathf.Max(lumbarHigh, pitch);
                            break;
                        default:
                            upperKickPitch = Mathf.Max(upperKickPitch, Mathf.Abs(pitch));
                            break;
                    }
                }
                if (Elapsed > 2f)
                {
                    float height = kickSpine[kickSpine.Length - 1].position.y / length;
                    chestLow = Mathf.Min(chestLow, height);
                    chestHigh = Mathf.Max(chestHigh, height);
                }
                tailLiftLow = Mathf.Min(tailLiftLow, swimTail.TipLift);
                tailLiftHigh = Mathf.Max(tailLiftHigh, swimTail.TipLift);
                foreach (LimbId limb in new[] { LimbId.HL, LimbId.HR })
                {
                    var st = brain.Rhythm.limbs[(int)limb];
                    if (!st.active || st.parking) continue;
                    float beat = Mathf.Repeat(st.phase + st.rate * (Time.time - Time.fixedTime), 1f);
                    float width = strokeAnimator.FlipperState(limb).z;
                    // VisibleWebStrokePlayModeSelfTest measures the separate
                    // skinned-web alignment against the actual water sweep.
                    if (beat < 0.82f * st.powerFraction)
                    {
                        pushSamples++;
                        pushWidth += width;
                    }
                    else if (beat > st.powerFraction + 0.09f && beat < 0.8f)
                    {
                        recoverySamples++;
                        recoveryWidth += width;
                    }
                }
                if (Elapsed >= 7f) Next(false);
            }
            else
            {
                float twist = (float)surfaceRoll.Invoke(rider, new object[] { 0f });
                if (phase == 8) leftTwist = Mathf.Max(leftTwist, twist);
                else rightTwist = Mathf.Max(rightTwist, -twist);
                if (Elapsed >= 1.65f)
                {
                    if (phase == 9) return true;
                    Next(false);
                }
            }
            if (!float.IsNaN(swimTail.LegOverlap)) maxTailOverlap = Mathf.Max(maxTailOverlap, swimTail.LegOverlap);
            return false;
        }

        static void MeasureCruiseBeat()
        {
            var kick = brain.Rhythm.limbs[(int)LimbId.HL];
            if (!kick.active || kick.parking) return;
            float ahead = Time.time - Time.fixedTime;
            float cycle = kick.strokes + kick.phase + kick.rate * ahead;
            if (float.IsNaN(kickStartAt))
            {
                kickStartAt = Time.time;
                kickStartCycle = cycle;
            }
            else if (Time.time > kickStartAt)
                cruiseKickHz = (cycle - kickStartCycle) / (Time.time - kickStartAt);

            // The localized lumbar/hip wave must keep the same beat as the feet.
            float phase = kick.phase + kick.rate * ahead;
            float wavePhase = (float)kickWavePhase.GetValue(rider);
            maxKickWavePhaseError = Mathf.Max(maxKickWavePhaseError, Mathf.Abs(Mathf.DeltaAngle(360f * phase, 360f * wavePhase)) / 360f);
        }

        static bool StepDolphinTurn()
        {
            if (StepToCruise()) return false;
            if (Reversals && phase == 10)
            {
                heldDolphin &= controls.Gears.Gait == Gait.Dolphin;
                PointAt(body.transform.forward);
                settledPaddle = Mathf.Max(strokeAnimator.ForePaddleState(LimbId.FL).w, strokeAnimator.ForePaddleState(LimbId.FR).w);
                if (CheckPawSweeps) MeasurePawSweeps();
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
            float aimDistance = Reversals && phase == 9 ? Mathf.Lerp(0f, 0.35f, Mathf.Clamp01(Elapsed / 0.12f)) : 4f;
            PointAt(turnAim, aimDistance);
            turnError = Vector3.Angle(body.transform.forward, turnAim);
            if (Elapsed > 0.15f)
                minTurnSpeedBL = Mathf.Min(minTurnSpeedBL, Vector3.ProjectOnPlane(body.velocity, Vector3.up).magnitude / length);
            float bank = -Mathf.DeltaAngle(0f, swimPath.Present.roll);
            turnBank = Mathf.Max(turnBank, bank);
            if (phase == 9) turnLeftBank = Mathf.Max(turnLeftBank, -bank);
            if (Reversals)
            {
                MeasureTurnBones();
                if (phase == 8) MeasureDolphinPaddle(LimbId.FL, ref rightTurnPaddle, ref rightWristBend, ref rightPalmRelease);
                if (phase == 9) MeasureDolphinPaddle(LimbId.FR, ref leftTurnPaddle, ref leftWristBend, ref leftPalmRelease);
                if (CheckPawSweeps) MeasurePawSweeps();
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
            if (Reversals && phase == 8 && Elapsed > 1.5f && turnError < 8f)
            {
                turnAim = Quaternion.Euler(0f, -160f, 0f) * body.transform.forward;
                AdvanceHeld();
                return false;
            }
            bool finished = (Elapsed > 1.5f && turnError < 8f) || Elapsed > 4f;
            if (finished && Reversals && phase == 9)
            {
                AdvanceHeld();
                return false;
            }
            return finished;
        }

        static bool StepCruiseReversals()
        {
            if (StepToCruise()) return false;
            if (UnevenRender && phase >= 8)
                Time.captureDeltaTime = (Time.frameCount & 1) == 0 ? 1f / 90f : 1f / 45f;
            if (phase == 7)
            {
                PointAt(body.transform.forward);
                if (Elapsed < 2f || controls.Gears.Gait != Gait.ProneTogether || PostureSeam) return false;
                swimPath = rider.Path;
                if (swimPath == null) return false;
                // Moving the IK head must not move the origin used to interpret the pointer.
                Transform head = neckJoints.Last();
                Vector3 position = head.position, origin = controls.SurfaceAimOrigin;
                head.position += body.transform.right * length * 0.2f;
                headOriginDrift = Vector3.Distance(origin, controls.SurfaceAimOrigin);
                head.position = position;
                cruiseStartHeight = swimPath.Present.position.y;
                turnAim = Quaternion.Euler(0f, 168f, 0f) * body.transform.forward;
                Next(false);
                return false;
            }
            heldCruise &= controls.Gears.Gear == Gear.Cruise && controls.Gears.Gait == Gait.ProneTogether && !PostureSeam;
            float behind = lastStation - swimPath.Travelled;
            if (behind >= -swimPath.PastLength && behind < 0f)
                historyDrift = Mathf.Max(historyDrift, Vector3.Distance(lastStationPoint, swimPath.Sample(behind).position));
            lastStation = swimPath.Travelled - 0.25f * length;
            lastStationPoint = swimPath.Sample(-0.25f * length).position;
            MeasurePawSweeps();
            Vector3 facing = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Vector3.up).normalized;
            if (phase == 10)
            {
                PointAt(facing);
                settledPaddle = Mathf.Max(strokeAnimator.ForePaddleState(LimbId.FL).w, strokeAnimator.ForePaddleState(LimbId.FR).w);
                return Elapsed >= 0.65f;
            }

            float distance = phase == 8 ? 4f : Mathf.Lerp(0f, 0.32f, Mathf.Clamp01(Elapsed / 0.12f));
            PointAt(turnAim, distance);
            turnError = Vector3.Angle(facing, turnAim);
            Vector3 velocity = Vector3.ProjectOnPlane(body.GetPointVelocity(body.position), Vector3.up);
            if (Elapsed > 0.15f)
            {
                float pace = velocity.magnitude / length;
                if (pace < minTurnSpeedBL && pace < 0.9f)
                {
                    var webs = body.GetComponent<WebThrust>();
                    var hind = brain.Rhythm.limbs[(int)LimbId.HL];
                    Trace($"turn pace {pace:F3} BL/s, hind {hind.phase:F2}/{hind.powerFraction:F2}, "
                        + $"web {webs.Push(LimbId.HL):F2}/{webs.Push(LimbId.HR):F2} N, bank {controls.DolphinBank:F1}°");
                }
                minTurnSpeedBL = Mathf.Min(minTurnSpeedBL, pace);
                cruiseCourseError = Mathf.Max(cruiseCourseError, Vector3.Angle(facing, velocity));
            }
            float bank = -Mathf.DeltaAngle(0f, swimPath.Present.roll);
            if (phase == 8)
            {
                turnBank = Mathf.Max(turnBank, bank);
                MeasureDolphinPaddle(LimbId.FL, ref rightTurnPaddle, ref rightWristBend, ref rightPalmRelease);
                if (rightTurnPaddle > 0.5f) rightCatchAt = Mathf.Min(rightCatchAt, Elapsed);
            }
            else
            {
                turnLeftBank = Mathf.Max(turnLeftBank, -bank);
                MeasureDolphinPaddle(LimbId.FR, ref leftTurnPaddle, ref leftWristBend, ref leftPalmRelease);
                if (leftTurnPaddle > 0.5f) leftCatchAt = Mathf.Min(leftCatchAt, Elapsed);
            }
            headLead = Mathf.Max(headLead, Mathf.Abs((float)surfaceGaze.GetValue(cruiseNeck)));
            turnDip = Mathf.Min(turnDip, (swimPath.Present.position.y - cruiseStartHeight) / length);
            MeasureTurnBones();
            if (Elapsed < 1.2f || (turnError >= 8f && Elapsed < 4.5f)) return false;
            if (phase == 8)
            {
                lastCruiseError = turnError;
                turnAim = Quaternion.Euler(0f, -165f, 0f) * facing;
            }
            Next(false);
            return false;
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

        static bool StepDolphinBack()
        {
            if (StepToCruise()) return false;
            if (BankedDolphinBack)
                Time.captureDeltaTime = (Time.frameCount & 1) == 0 ? 1f / 90f : 1f / 45f;
            Vector3 facing = body.rotation * Vector3.forward;
            if (phase == 7)
            {
                if (controls.Gears.Gait != Gait.Dolphin || PostureSeam)
                {
                    PointAt(facing);
                    return false;
                }
                if (turnAim == Vector3.zero)
                {
                    turnAim = Quaternion.AngleAxis(BankedDolphinBack ? 122f : 0f, Vector3.up) * facing;
                    dolphinAt = Time.time;
                }
                PointAt(turnAim);
                backBank = controls.DolphinBank;
                if (Time.time - dolphinAt < 0.16f || BankedDolphinBack && Mathf.Abs(backBank) < 30f)
                    return false;
                backPath = rider.Path;
                backStation = backStationAt = backPath.Travelled;
                backPast = backPath.Sample(-0.28f * length).position;
                backVelocity = body.velocity / length;
                backEntryPace = Vector3.ProjectOnPlane(backVelocity, Vector3.up).magnitude;
                backFixedAt = Time.fixedTime;
                backAdvanceAt = Time.time;
                backEntryPostureChanges = postureChanges;
                input.BackDown = input.Back = true;
                AdvanceHeld();
                input.Go = !BankedDolphinBack; // S with W still held, and S as W is released.
                Trace($"S press at {backEntryPace:F2} BL/s and {backBank:F1}° bank");
                return false;
            }
            PointAt(Elapsed < 0.24f ? turnAim : facing);
            if (HoldDolphinBrake)
            {
                input.Back = Elapsed < 2.4f;
                sawDolphinBrake |= controls.Gears.Braking;
                rolledBeforeBrake |= !sawDolphinBrake && controls.Gears.Gait == Gait.SupineAlternate;
                if (controls.Gears.Braking && Vector3.ProjectOnPlane(body.velocity, Vector3.up).magnitude < 0.1f * length)
                    backSettledAt = Mathf.Min(backSettledAt, Elapsed);
                return Elapsed >= 3f;
            }
            input.Back = Elapsed < Tap;
            if (rider.Maneuvering)
            {
                Coil coil = (Coil)turnoverCoilAt.Invoke(turnoverPlanner.GetValue(rider), new object[] { rider.Path });
                if (coil.On)
                {
                    float waveBL = (float)turnoverWaveAmplitude.GetValue(coil) / length;
                    if (backRollRadius == 0f) Trace($"turnover coil radius={coil.radius / length:F3} BL, initial wave={waveBL:F3} BL");
                    else backWaveRise = Mathf.Max(backWaveRise, waveBL - backWaveLast);
                    backRollRadius = Mathf.Max(backRollRadius, coil.radius / length);
                    backWavePeak = Mathf.Max(backWavePeak, waveBL);
                    backWaveLast = waveBL;
                }
            }
            if (brain.Posture.SupineFraction > 0.95f && !PostureSeam)
                backSettledAt = Mathf.Min(backSettledAt, Elapsed);
            // Path stations are recorded on render frames or taken from a fixed
            // arc depending on the owner. Compare over several ticks so render
            // interpolation doesn't look like backwards motion at the handoff.
            if (float.IsPositiveInfinity(backSettledAt) && Time.time - backAdvanceAt >= 0.08f)
            {
                float station = rider.Path.Travelled;
                float advance = (station - backStationAt) / ((Time.time - backAdvanceAt) * length);
                backMinAdvance = Mathf.Min(backMinAdvance, advance);
                backStationAt = station;
                backAdvanceAt = Time.time;
                if (Elapsed < 0.28f || advance <= 0.45f) Trace($"exit advance={advance:F2} BL/s, station={station / length:F3} BL");
            }
            if (Time.fixedTime > backFixedAt && float.IsPositiveInfinity(backSettledAt))
            {
                Vector3 velocity = body.velocity / length;
                float pace = Vector3.ProjectOnPlane(velocity, Vector3.up).magnitude;
                float physicsDt = Time.fixedTime - backFixedAt;
                backMinPace = Mathf.Min(backMinPace, pace);
                float paceStep = (velocity - backVelocity).magnitude * Time.fixedDeltaTime / physicsDt;
                if (paceStep > 0.28f && paceStep > backPaceStep)
                {
                    var buoyancy = body.GetComponent<Buoyancy>();
                    Trace($"velocity step={paceStep:F3} BL/s, velocity={velocity}, path ahead={rider.Path.Present.Ahead}, "
                        + $"root/chest y={(body.position.y - water.SurfaceY) / length:F2}/{(rider.Path.Present.position.y - water.SurfaceY) / length:F2} BL, "
                        + $"submerged={buoyancy.Submerged:F2}");
                }
                backPaceStep = Mathf.Max(backPaceStep, paceStep);
                if (Elapsed < 0.28f)
                    backHistoryDrift = Mathf.Max(backHistoryDrift, Vector3.Distance(backPast, rider.Path.Sample(backStation - rider.Path.Travelled - 0.28f * length).position) / length);
                backVelocity = velocity;
                backFixedAt = Time.fixedTime;
            }
            return Elapsed >= 6f;
        }

        static bool StepCruiseFlip()
        {
            if (StepToCruise()) return false;
            if (TurningFlip)
            {
                Time.captureDeltaTime = (Time.frameCount & 1) == 0 ? 1f / 90f : 1f / 45f;
                PointAt(Quaternion.AngleAxis(30f, Vector3.up) * body.transform.forward);
            }
            switch (phase)
            {
                case 7:
                    if (Elapsed < 0.25f || PostureSeam || brain.Posture.Current != Posture.Prone) break;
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
                    if (Elapsed >= controls.gestures.releaseTime + 0.03f)
                        Next(!DivePace && !ForeRest && !ProneEntryTurn && !SurfaceStroke && !ShapeTransition && !CruiseFlip && !SurfaceSteering && !CruiseReversal && ((mode != 2 && mode < 5) || mode >= 8));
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
                if (CruiseFlip && Vector3.Distance(priorChest, chestAt) >= 0.20f * length)
                    Trace($"chest step {Vector3.Distance(priorChest, chestAt):F4} m, velocity {body.velocity:F3}, track tangent {rider.Path.Present.Ahead:F3}");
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
            if (!completed && CruiseFlip && rider.Path != null)
                Trace($"timeout: coil rolled={rider.CoilRolled:F3}, route tangent={rider.Path.Present.Ahead}");
            float positionLimit = 0.25f * length;
            bool pass;
            string detail;
            if (BackstrokeDive)
            {
                pass = completed && controls.Gears.Gear == Gear.Cruise && controls.Gears.Gait == Gait.ProneTogether
                    && !controls.BackstrokeSteering && midRollDepth > .1f && joinDepth > midRollDepth && rollRebound < .02f
                    && turnError < 12f && descentTime < 3.2f && brain.Posture.SupineFraction < .05f;
                detail = $"depth mid-roll {midRollDepth:F3}m, join {joinDepth:F3}m, peak upward tangent {rollRebound:F3}, "
                    + $"turn error {turnError:F1}°, dive {descentTime:F2}s, join pitch step {joinPitchStep:F1}°";
                pass &= joinPitchStep < 8f;
            }
            else if (DivePace)
            {
                float floorTarget = water.SurfaceY - water.FloorY - controls.dive.floorClearance;
                float cruise = controls.gears.surfaceProneCruiseSpeedBL;
                pass = completed && phase == 15 && diveLostRoute == 0 && diveLostFluke == 0 && turnError < 15f
                    && deepKickPitch > 1f && Mathf.Abs(levelPace - cruise) < .10f * cruise
                    && Mathf.Min(descentKick, ascentKick) > 1f && exitPitch < 4f
                    && descentTime < 2.7f && ascentTime < 2.4f && surfaceTime < .8f
                    && divePeakPace < 2.6f && diveFloorGap > 0f && Mathf.Abs(controls.DivePath.Depth - floorTarget) < .02f;
                detail = $"down {descentTime:F2}s up {ascentTime:F2}s last 14cm {surfaceTime:F2}s, "
                    + $"level cruise {levelPace:F2}/{cruise:F2} BL/s, kick pitch {deepKickPitch:F2}°, "
                    + $"descent/ascent kick {descentKick:F2}/{ascentKick:F2}°, exit pitch {exitPitch:F2}°, "
                    + $"route gaps {diveLostRoute}, gait errors {diveLostFluke}, turn error {turnError:F1}°, peak {divePeakPace:F2} BL/s, "
                    + $"depth {controls.DivePath.Depth:F2}/{floorTarget:F2}m, floor gap {diveFloorGap:F3}m";
            }
            else if (SubmergedDolphin)
            {
                float amplitude = .5f * (diveWaveHigh - diveWaveLow);
                pass = completed && diveLostRoute == 0 && diveLostFluke == 0
                    && diveMinPace > (SubmergedHandoff ? 0.65f : 1f) && Mathf.Min(diveLeftBank, diveRightBank) > 15f
                    && diveMaxDepth > 0.55f && amplitude > 0.05f && amplitude < 0.25f
                    && Mathf.Abs(amplitude - expectedDiveAmplitude) < .025f && maxNeckTurn < 15f && maxNeckLengthError < 0.002f
                    && Mathf.Min(rightTurnPaddle, leftTurnPaddle) > 0.4f && Mathf.Min(rightWristBend, leftWristBend) > 0.005f;
                detail = $"route gaps={diveLostRoute}, fluke interruptions={diveLostFluke}, minimum pace={diveMinPace:F2} BL/s, "
                    + $"depth={diveMaxDepth:F2} m, chest-to-hip amplitude={amplitude:F3}/{expectedDiveAmplitude:F3} BL, "
                    + $"bank={diveLeftBank:F1}/{diveRightBank:F1}°, "
                    + $"neck step={maxNeckTurn:F1}°, length error={maxNeckLengthError:F4} m, "
                    + $"paw catch={rightTurnPaddle:F2}/{leftTurnPaddle:F2}, wrist bend={rightWristBend:F3}/{leftWristBend:F3} BL";
                if (SubmergedHandoff)
                {
                    pass &= diveCruiseShare < 0.02f && diveVerticalStep < 0.23f;
                    detail += $", cruise fluke share={diveCruiseShare:F3}, max handoff vertical pace step={diveVerticalStep:F3} BL/s";
                }
            }
            else if (HoldDolphinBrake)
            {
                pass = completed && sawDolphinBrake && !rolledBeforeBrake && backSettledAt < 2.4f
                    && controls.Gears.Gear == Gear.Park && !controls.Gears.Selected && !controls.Gears.Braking;
                detail = $"braked={sawDolphinBrake}, rolled before brake={rolledBeforeBrake}, stop at={backSettledAt:F2}s, "
                    + $"end={controls.Gears.Gear}, selected={controls.Gears.Selected}";
            }
            else if (DolphinBack)
            {
                pass = completed && backPath == rider.Path && controls.Gears.Gait == Gait.SupineAlternate
                    && controls.Gears.Gear == Gear.Slow && controls.BackstrokeSteering
                    && (SlowerDolphinBack ? backRollRadius > 0.20f && backRollRadius < 0.29f
                        : backRollRadius > (BankedDolphinBack ? 0.26f : 0.29f))
                    && backWavePeak > 0.04f && backWaveLast < 0.001f && backWaveRise < 0.0001f
                    && postureChanges == backEntryPostureChanges + 1 && brain.Posture.SupineFraction > 0.95f && !PostureSeam && controls.Gears.Selected
                    && !controls.Gears.Accelerating && !brain.Rhythm.HindTogether && backSettledAt < 5f
                    && backEntryPace > 1.4f && backMinPace > 0.55f && backMinAdvance > 0.45f
                    && backPaceStep < 0.40f && backHistoryDrift < 0.01f
                    && transitionPeak.Max() < 14f;
                detail = $"end={controls.Gears.Gear}/{controls.Gears.Gait}, coil radius={backRollRadius:F3} BL, posture changes={postureChanges - backEntryPostureChanges} after S, "
                    + $"wave peak/last={backWavePeak:F3}/{backWaveLast:F3} BL, "
                    + $"supine={brain.Posture.SupineFraction:F3}, seam={PostureSeam}, entry bank={backBank:F1}°, "
                    + $"entry/min speed={backEntryPace:F2}/{backMinPace:F2} BL/s, minimum advance={backMinAdvance:F2} BL/s, "
                    + $"velocity step={backPaceStep:F3} BL/s, history drift={backHistoryDrift:F5} BL, settled at={backSettledAt:F2}s, "
                    + $"pose impulses={BankList(transitionPeak)}";
            }
            else if (ProneEntryTurn)
            {
                pass = completed && entryTurnBank > 8f && entryTurnError < 10f
                    && transitionPeak[0] < 8f && transitionPeak[1] < 7f && transitionPeak[2] < 9f;
                detail = $"entry={surfaceEntryAt:F3}s, bank={entryTurnBank:F1}°, aim error={entryTurnError:F1}°, pose impulses={BankList(transitionPeak)}";
            }
            else if (ForeRest)
            {
                pass = completed && foreRestSamples >= 16 && sprintRestSamples >= 30 && restWristBend < 35f && restWristTwist < 65f
                    && minArmOpening > 130f && minLegOpening > 150f && maxLegOpening < 175f
                    && restWristSide > 0.025f && restElbowSide > 0.015f && restWristDrop > 0.035f
                    && fingerAft > .55f && sprintAft > .006f && earlyTuck > .004f
                    && sprintTuckDrift < 0.012f && restAsymmetry < 0.012f && restTuckShift < 0.02f;
                detail = $"sprint elbow min={minArmOpening:F1}°, knees={minLegOpening:F1}..{maxLegOpening:F1}°, "
                    + $"cruise/sprint samples={foreRestSamples}/{sprintRestSamples}, worst wrist bend/twist={restWristBend:F1}°/{restWristTwist:F1}°, "
                    + $"wrist side/drop={restWristSide:F3}/{restWristDrop:F3} BL, elbow outside wrist={restElbowSide:F3} BL, "
                    + $"min aft finger dot={fingerAft:F2}, early/sprint wrist travel={earlyTuck:F4}/{sprintAft:F4} BL, "
                    + $"asymmetry/tuck shift/sprint drift={restAsymmetry:F4}/{restTuckShift:F4}/{sprintTuckDrift:F4} BL";
            }
            else if (SurfaceStroke)
            {
                float spread = pushWidth / Mathf.Max(1, pushSamples), fold = recoveryWidth / Mathf.Max(1, recoverySamples);
                float chestRange = chestHigh - chestLow;
                pass = completed && pushSamples >= 12 && recoverySamples >= 30
                    && spread > 1.1f && spread - fold > 0.22f && kickBendLow < -1.2f && kickBendHigh > 1.2f
                    && lumbarLow < -0.8f && lumbarHigh > 0.8f && upperKickPitch < 0.1f && chestRange >= 0f && chestRange < 0.008f
                    && tailLiftHigh - tailLiftLow > 2f && leftTwist > 2f && rightTwist > 2f
                    && cruiseKickHz >= 1.25f && cruiseKickHz <= 2.1f && maxKickWavePhaseError < 0.005f
                    && maxTailOverlap < 0.008f && maxTailStep < positionLimit;
                detail = $"samples push/recovery={pushSamples}/{recoverySamples}, width={spread:F2}/{fold:F2}, "
                    + $"hip/lumbar bend={kickBendLow:F1}°..{kickBendHigh:F1}°/{lumbarLow:F1}°..{lumbarHigh:F1}°, "
                    + $"upper kick pitch={upperKickPitch:F2}°, chest range={chestRange:F5} BL, tail lift={tailLiftLow:F1}°..{tailLiftHigh:F1}°, "
                    + $"left/right body twist={leftTwist:F1}°/{rightTwist:F1}°, tail overlap={maxTailOverlap:F4} m, "
                    + $"cruise kick={cruiseKickHz:F2} Hz, wave phase error={maxKickWavePhaseError:F4} cycles";
            }
            else if (ShapeTransition)
            {
                pass = completed && (StraightSurface || transitionBank > 20f) && controls.Gears.Gait == Gait.ProneTogether
                    && dolphinShifts == 3 && proneShifts == 3 && peakPaceTick < 0.26f && minShiftPace > 0.55f
                    && transitionPeak[0] < 10f && transitionPeak[1] < 9f && transitionPeak[2] < 8f
                    && validRibbonPointer && maxViewAnchorError < 0.001f && maxViewHeightError < 0.0001f
                    && maxViewAngleError < 0.1f && maxPointerError < 0.001f;
                detail = $"switches Dolphin/prone={dolphinShifts}/{proneShifts}, bank={transitionBank:F1}°, pose impulses={BankList(transitionPeak)}, "
                    + $"min pace={minShiftPace:F2} BL/s, peak pace step={peakPaceTick:F3} BL/s, "
                    + $"view anchor/height/angle drift={maxViewAnchorError:F5}/{maxViewHeightError:F5} m/{maxViewAngleError:F2}°, "
                    + $"pointer valid={validRibbonPointer}, error={maxPointerError:F5} m";
                if (InterruptedSurface)
                {
                    // Same motion budget as the ordinary replay, plus vertical
                    // impulse and a direct measure of rear twisting against the chest.
                    pass &= transitionPeak[3] < 11f && handoffVerticalStep < 0.32f && handoffRelativeStep < 12f && handoffPastDrift < 0.001f;
                    detail += $", vertical pace step={handoffVerticalStep:F3} BL/s, chest/hip relative step={handoffRelativeStep:F1}°, "
                        + $"retained history drift={handoffPastDrift:F5} BL";
                }
                if (StraightSurface)
                {
                    // Existing ascent from the Dolphin wave should be carried,
                    // not mistaken for a new spike generated at the gait switch.
                    pass &= handoffVerticalStep < 0.08f && proneExtraRise < 0.32f
                        && transitionPeak[0] < 6f && transitionPeak[1] < 6f && transitionPeak[2] < 6f && transitionPeak[3] < 7f;
                    detail += $", return vertical pace step/rise/added rise={handoffVerticalStep:F3}/{proneReturnRise:F3}/{proneExtraRise:F3} BL/s";
                }
            }
            else if (SurfaceSteering)
            {
                float actual = cruiseSpeed / Mathf.Max(1, cruiseSamples);
                float hind = cruiseHindDrive / Mathf.Max(1, cruiseSamples);
                float pitch = cruisePitch / Mathf.Max(1, cruiseSamples);
                pass = completed && phase == 13 && cruiseSamples > 20 && actual >= 1.28f && actual < 1.60f
                    && cruisePaceHigh - cruisePaceLow > 0.1f
                    && pitch > -8f && pitch < 4f
                    && smallProneFin > 0.008f && smallProneStroke < 0.1f && smallProneSpeed > 1f && hardProneStroke > 0.5f
                    && smallDolphinFin > 0.008f && smallDolphinBank > 5f && smallDolphinStroke < 0.1f
                    && hardDolphinStroke > 0.5f && relaxedDolphinStroke < 0.1f;
                detail = $"phase={phase}, cruise actual/target={actual:F2}/{cruiseTarget:F2} BL/s, "
                    + $"kick/glide pace={cruisePaceLow:F2}–{cruisePaceHigh:F2} BL/s, hind drive={hind:F2}, hip-to-head pitch={pitch:F1}°, "
                    + $"small cruise fin/stroke={smallProneFin:F3} BL/{smallProneStroke:F2}, min turn speed={smallProneSpeed:F2} BL/s, "
                    + $"hard cruise stroke={hardProneStroke:F2}, "
                    + $"small Dolphin fin/bank/stroke={smallDolphinFin:F3} BL/{smallDolphinBank:F1}°/{smallDolphinStroke:F2}, "
                    + $"hard and relaxed Dolphin stroke={hardDolphinStroke:F2}/{relaxedDolphinStroke:F2}";
            }
            else if (CruiseReversal)
            {
                float ratio = controls.RibbonLength / controls.BodyLength;
                float meanPress = pressAlignment / Mathf.Max(1, pressSamples);
                pass = completed && phase == 10 && heldCruise && lastCruiseError < 8f && turnError < 8f
                    && ratio > 1.25f && turnBank > 25f && turnLeftBank > 25f && turnDip * length / controls.RibbonLength < -0.17f
                    && historyDrift < 0.005f * length && cruiseCourseError < 5f && minTurnSpeedBL > 0.85f
                    && maxTailStep < positionLimit && maxNeckTurn < 13f && maxNeckLengthError < 0.005f
                    && steadyNeckStep < 10f && headOriginDrift < 1e-5f && headLead > 12f && headLead < 24f
                    && rightBank.Min() > 25f && leftBank.Min() > 25f
                    && rightTurnPaddle > 0.5f && leftTurnPaddle > 0.5f && settledPaddle < 0.15f
                    && rightCatchAt < 0.9f && leftCatchAt < 0.9f
                    && rightWristBend > 0.006f && leftWristBend > 0.006f
                    && maxWristStep < 0.15f && maxPalmStep < 18f
                    && recoveryMask == 3 && minRecoveryElbow > 78f && maxRecoveryFlex < 55f && meanPress > .8f
                    && sweepHind.Min() > 0.002f && sweepFore.Min() > 0.001f && settledSlip < 0.002f
                    && rearGap > 0.03f && solvedPawMask == 15 && traceError < 0.002f;
                detail = $"prone held={heldCruise}, ribbon/gait scale={ratio:F3}, errors={lastCruiseError:F1}°/{turnError:F1}°, "
                    + $"peak course vs heading={cruiseCourseError:F1}°, min speed={minTurnSpeedBL:F2} BL/s, "
                    + $"bank={turnBank:F1}°/{turnLeftBank:F1}°, dip={turnDip:F3} BL, retained history drift={historyDrift / length:F4} BL, "
                    + $"chest/neck/head bank R={BankList(rightBank)} L={BankList(leftBank)}, "
                    + $"tail step={maxTailStep / length:F3} BL, neck step/steady={maxNeckTurn:F1}°/{steadyNeckStep:F1}°, "
                    + $"neck length error={maxNeckLengthError:F4}, head lead={headLead:F1}°, aim origin drift={headOriginDrift:F4} m, "
                    + $"fore stroke={rightTurnPaddle:F2}/{leftTurnPaddle:F2}, catch={rightCatchAt:F2}/{leftCatchAt:F2} s, "
                    + $"released={settledPaddle:F2}, wrist bend={rightWristBend:F3}/{leftWristBend:F3} BL, "
                    + $"wrist/palm step={maxWristStep:F3} BL/{maxPalmStep:F1}°, fore slip={SweepList(sweepFore)}/{settledSlip:F3} BL, "
                    + $"recovery mask={recoveryMask}, min elbow={minRecoveryElbow:F1}°, max wrist flex={maxRecoveryFlex:F1}°, push alignment={meanPress:F2}, "
                    + $"hind bends={SweepList(sweepHind)} BL, rear gap={rearGap:F3} BL, "
                    + $"solved paw mask={solvedPawMask}, trace error={traceError:F4} BL";
            }
            else if (mode == 12)
            {
                float neutralBend = 1f / (0.85f + 0.2f * controls.gears.sprintSpeedBL * length / controls.RibbonLength);
                pass = completed && phase == 10 && heldDolphin && blockedThrow && gripError > 0f && gripError < 0.17f
                    && contactAt >= 0.08f && preContactDrift < 0.001f && maxPickupStep < 0.06f && contactGap < 0.105f
                    && minArmGap > .015f && maxPadError < .024f && minHeadGap >= .129f
                    && sampledCradle && cradleLine && maxGripPalmStep < 50f && maxGripWrist < 66f
                    && minGripElbow > 44f && maxGripElbow < 160f
                    && heldSquare < 0.01f && turnBank > 43f && maxLoadedBend <= neutralBend + 0.08f
                    && wetStrokePeak > 0.08f && maxFreeBend > maxLoadedBend + 0.05f && throwHeight > 0.082f * length
                    && controls.LastBallThrowDistance > 0.3f * length && Mathf.Abs(ballLandHeight - 0.082f) < 0.001f;
                detail = $"contact={contactAt:F3}s, distal pad radius={contactGap:F3} BL, min arm gap={minArmGap:F3} BL, max pad error={maxPadError:F3} BL, "
                    + $"cradle={sampledCradle && cradleLine}, elbow={minGripElbow:F1}..{maxGripElbow:F1}°, wrist={maxGripWrist:F1}°, palm step={maxGripPalmStep:F1}°, head joint gap={minHeadGap:F3} BL, "
                    + $"drift before catch={preContactDrift:F4} BL, max pickup step={maxPickupStep:F3} BL, "
                    + $"phase={phase}, blocked underwater={blockedThrow}, grip error={gripError:F3} BL, held square={heldSquare:F3}, "
                    + $"Dolphin held={heldDolphin}, bank={turnBank:F1}°, carry/free radius={1f / maxLoadedBend:F2}/{1f / maxFreeBend:F2} BL, "
                    + $"wet free stroke={wetStrokePeak:F3}, throw speed={controls.LastBallThrowSpeed:F2} m/s, "
                    + $"peak={throwHeight / length:F3} BL, landed height={ballLandHeight:F3} BL, range={controls.LastBallThrowDistance / length:F2} BL";
            }
            else if (mode == 9)
            {
                pass = completed && heldDolphin && turnBank > 20f && jumps == 1 && sawApex;
                detail = $"Dolphin held={heldDolphin}, bank={turnBank:F1}°, jumps={jumps}, apex={sawApex}, reject={JumpReject}";
            }
            else if (mode == 8 || mode == 10 || Reversals)
            {
                pass = completed && heldDolphin && turnError < 8f && turnBank > 28f && turnBank <= 35.1f && turnDip < -0.12f
                    && historyDrift < 0.025f * length && maxTailStep < positionLimit
                    && (mode < 10 || minTurnSpeedBL > 0.8f)
                    && (mode != 10 || turnCommandFromRest > 0.8f)
                    && (!Reversals || (phase == 10 && turnLeftBank > 28f
                        && rightBank.Min() > 27f && leftBank.Min() > 27f && rightBank.Max() < 45f && leftBank.Max() < 45f
                        && maxNeckTurn < 13f && maxNeckLengthError < 0.005f
                        && rightTurnPaddle > 0.5f && leftTurnPaddle > 0.5f && settledPaddle < 0.15f
                        && rightWristBend > 0.006f && leftWristBend > 0.006f && rightWristBend < 0.12f && leftWristBend < 0.12f
                        && rightPalmRelease > 35f && leftPalmRelease > 35f && maxWristStep < 0.15f && maxPalmStep < 18f));
                detail = $"Dolphin held={heldDolphin}, body heading error={turnError:F1}°, bank={turnBank:F1}°, "
                    + $"Coil dip={turnDip:F3} BL, retained history drift={historyDrift:F4} m, max tail step={maxTailStep:F4} m, "
                    + $"minimum speed={minTurnSpeedBL:F2} BL/s" + (Reversals ? $", left bank={turnLeftBank:F1}°" : "")
                    + (mode == 10 ? $", commanded from zero={turnCommandFromRest:F2} BL/s" : "")
                    + (Reversals ? $", chest/neck/head bank R={BankList(rightBank)} L={BankList(leftBank)}, "
                        + $"max neck step={maxNeckTurn:F1}°, max segment error={maxNeckLengthError:F4} m, "
                        + $"paddle on right turn/left turn/settled={rightTurnPaddle:F2}/{leftTurnPaddle:F2}/{settledPaddle:F2}, "
                        + $"wrist curve R/L={rightWristBend:F3}/{leftWristBend:F3} BL, palm release={rightPalmRelease:F1}°/{leftPalmRelease:F1}°, "
                        + $"max wrist/palm step={maxWristStep:F3} BL/{maxPalmStep:F1}°" : "");
            }
            else if (CruiseFlip)
            {
                pass = completed && controls.Gears.Gear == Gear.Cruise && controls.Gears.Posture == Posture.Prone
                    && !controls.DivePath.Under
                    && shifts == 1 && postureChanges == 3 && maneuverStarts >= 2
                    && maxChestStep < positionLimit && maxSpineStep < positionLimit && maxTailStep < positionLimit
                    && flipExits == 2 && flipExitPeak < 12f
                    && (!TurningFlip || proneReturnPeak < 14f);
                detail = $"gear={controls.Gears.Gear}, under={controls.DivePath.Under}, shifts={shifts}, posture changes={postureChanges}, "
                    + $"maneuvers={maneuverStarts}, max chest/hip/tail step={maxChestStep:F4}/{maxSpineStep:F4}/{maxTailStep:F4} m"
                    + $", pose impulses={BankList(transitionPeak)}; flip exits={flipExits}, exit impulse={flipExitPeak:F1}°"
                    + (TurningFlip ? $", prone return impulse={proneReturnPeak:F1}°" : "");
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
            if (CheckPawSweeps)
            {
                pass &= solvedPawMask == 15 && traceError < 0.001f && rearGap > 0.035f
                    && sweepHind.Min() > 0.005f && sweepHind.Max() < 0.10f
                    && sweepFore.Min() > 0.001f && sweepFore.Max() < 0.06f && settledSlip < 0.002f
                    && (mode == 14 ? sweepBrace.Min() > 0.12f : sweepBrace.Max() < 0.001f) && settledBrace < 0.03f;
                detail += $"; paw traces={solvedPawMask:X}, trace error={traceError:F4} BL, rear gap={rearGap:F3} BL"
                    + $", hind bends={SweepList(sweepHind)} BL, fore slip={SweepList(sweepFore)}/{settledSlip:F3} BL"
                    + $", inside brace={SweepList(sweepBrace)}/{settledBrace:F3}";
            }
            string name = CruiseBackstrokeDive ? "CruiseBackstrokeDive" : BackstrokeDive ? "BackstrokeDive" : DivePace ? "DivePace"
                : SubmergedHandoff ? "SubmergedHandoff" : SubmergedDolphin ? "SubmergedDolphin"
                : mode == 1 ? "EarliestDolphinJump" : mode == 2 ? "ProneRepeat"
                : mode == 5 ? "CruiseFlip"
                : mode == 4 ? "ExpiredDolphinSeamJump" : mode == 8 ? "DolphinCurveTurn" : mode == 9 ? "DolphinCurveTurnJump"
                : mode == 10 ? "DolphinCurveTurnFromStop" : mode == 11 ? "DolphinDragReversals"
                : mode == 12 ? "FloatBall" : mode == 13 ? "PawSweeps" : mode == 14 ? "PawSweepsWithBrace" : SurfaceSteering ? "SurfaceSteering"
                : ProneEntryTurn ? "ProneEntryTurn" : ForeRest ? "ForeRest"
                : UnevenSurfaceStroke ? "SurfaceStrokeUnevenFrames" : SurfaceStroke ? "SurfaceStroke"
                : StraightSurface ? "StraightDolphinToProne" : InterruptedSurface ? "InterruptedSurface"
                : ShapeTransition ? "ShapeTransitions" : TurningFlip ? "TurningFlip"
                : CruiseReversal ? (UnevenRender ? "CruiseUnevenFrames" : "CruiseReversals")
                : HoldDolphinBrake ? "DolphinBrakeHold" : SlowerDolphinBack ? "SlowerDolphinBack"
                : DolphinBack ? (BankedDolphinBack ? "BankedDolphinBack" : "DolphinBack")
                : sustainedSprint ? "SustainedSprintJump" : "LaterDolphinJump";
            string message = $"[{name}] {(pass ? "GREEN" : "RED")}: {detail}\nTRACE\n{string.Join("\n", trace)}";
            if (pass) Debug.Log(message);
            else Debug.LogError(message);
            controls.InputOverride = null;
            controls.Gestured -= OnGesture;
            controls.Control -= OnControl;
            brain.Posture.Changed -= OnPosture;
            SessionState.EraseInt(State);
            Time.captureDeltaTime = 0f;
            mode = 0;
            EditorApplication.isPlaying = false;
            if (Application.isBatchMode) EditorApplication.Exit(pass ? 0 : 1);
        }

        static string SweepList(float[] values) => string.Join("/", values.Select(value => $"{value:F3}"));
    }
}
