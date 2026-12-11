using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using OtterLocomotion.Testing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    /// <summary>Checks the actual rig and player controls on the shipped otter, with unmodified project components.</summary>
    [InitializeOnLoad]
    static class DolphinJumpPlayModeSelfTest
    {
        const string State = "OtterLocomotion.DolphinJumpPlayModeSelfTest";
        static OtterInputPlayback playback;
        static LocomotionTelemetry telemetry;
        static Rigidbody body;
        static PathRider rider;
        static Transform[] anchors;
        static float surface, apex, highest, startY, largestStep;
        static float leftWaterAt, reachedApexAt, enteredWaterAt;
        static int requests, lastFrame;
        static float[] previousY;
        static float previousPoseTime;
        static readonly List<DolphinJumpStage> stages = new List<DolphinJumpStage>();
        static readonly int[] entry = new int[4];
        static readonly float[] entryAt = new float[4];
        static double deadline;
        static bool started, completed, descending;
        static BoxCollider obstruction;
        static bool testContact, lateContact, batchedTicks, observedContact, rejoined, testForces, changedForces, restoredBuoyancy;
        static bool leaveBuoyancyOff, enableBuoyancyLate, diveOnRelease, testReversals, testAirtime;
        static float strongestWetPush, largestSeamShift, largestTailTurn, largestSpineTurn, largestPhaseStep;
        static float actualExitAt, actualEntryAt, launchSpeed, wetSpeed, firstDrySpeed, peakDrySpeed;
        static float reversalSpineTurn, reversalTailTurn, reversalSpineStep, reversalTailStep, deepestBeforeRecovery, widestFlightHeading;
        static bool airbornePositive, airborneNegative, reentryPositive, reentryNegative;
        static Vector3 launchHeading, finalRecoveryHeading, handoffHeading, previousSpinePosition, previousTailPosition;
        static float jumpBuoyancyPush, releaseY, largestReleasedHeave;
        static float priorVerticalSpeed, priorChestY, priorTargetHeight, returnAccel, returnStep, returnTargetStep, returnError;
        static int ordinaryHoldTicks;
        static bool sawRecoveryWave, heldOrdinaryWave;
        static int seamSamples;
        static bool queuedJumpImpulse, observedBatch;
        static Vector3 lastTailDirection, lastSpineDirection;
        static float lastPhase, lastFixedTime;
        static WebThrust webs;
        static LimbStrokeAnimator limbs;
        static DiveAfterJump diveInput;
        static JumpSteeringInput reversalInput;
        static bool measuredFirstDiveStep;
        static float firstDiveBaselineStep, firstDiveAcceleration;
        static readonly FieldInfo queuedImpulse = typeof(WebThrust).GetField("impulse", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo blendingHeave = typeof(PathRider).GetField("blendingJumpHeave", BindingFlags.Instance | BindingFlags.NonPublic);
        static Vector3 originalGravity, lastChest;
        static float obstructionProgress, obstructionTravel, contactArc;
        static int obstructionFrame;
        static Vector3 preContact;
        static bool testReturn, returnHold, returnTurning, sawReturnBlend;
        static int returnHandoffSamples;
        static float returnBlendEnded, returnReleaseAt, returnYaw;
        static float returnTopAccel, returnTopHead, returnTopSpine, returnTopTail;
        static float returnServoAccel, returnServoHead, returnServoSpine, returnServoTail;
        static Vector3 returnPriorHead;
        enum GoReleaseTiming { None, WaterEntry, Surfacing }
        static GoReleaseTiming wetReleaseTiming;
        static ReleaseGoAfterEntry wetReleaseInput;
        static Quaternion[] priorWetRotations;
        static readonly float[] wetRotationSteps = new float[4];
        static float wetProneAt, wetAccel, wetRiseSpeed;
        static int wetProneSamples;

        sealed class ReleaseGoAfterEntry : OtterControls.IInput
        {
            float unlockedAt = -1f;
            public float ReleasedAt { get; private set; } = -1f;
            public DolphinJumpStage? StageAtRelease { get; private set; }
            public bool ReleasedDuringBlend { get; private set; }
            public bool Go
            {
                get
                {
                    if (ReleasedAt >= 0f) return false;
                    if (!rider.JumpActive && unlockedAt < 0f) unlockedAt = Time.time;
                    bool releaseNow = wetReleaseTiming == GoReleaseTiming.WaterEntry
                        ? rider.JumpStage >= DolphinJumpStage.Reentry
                        : unlockedAt >= 0f && Time.time >= unlockedAt + 0.22f;
                    if (releaseNow)
                    {
                        ReleasedAt = Time.time;
                        StageAtRelease = rider.JumpStage;
                        ReleasedDuringBlend = (bool)blendingHeave.GetValue(rider);
                    }
                    return !releaseNow;
                }
            }
            public bool Back => false;
            public bool Dive => false;
            public Vector2 ScreenPosition => playback.ScreenPosition;
        }

        // Feed the normal controls on their very first Update after the solver releases the jump.
        sealed class DiveAfterJump : OtterControls.IInput
        {
            bool Ready => !Sent && !rider.JumpActive;
            public bool Go => !Ready && !Sent && playback.Go;
            public bool Back => Ready;
            public Vector2 ScreenPosition => playback.ScreenPosition;
            public bool Sent { get; private set; }
            public float PressedAt, ReleaseTarget, ReleaseSpeed;
            public bool Dive
            {
                get
                {
                    if (!Ready) return false;
                    Sent = true;
                    PressedAt = Time.fixedTime;
                    ReleaseSpeed = body.velocity.y;
                    ReleaseTarget = rider.Height(anchors[1].position);
                    return true;
                }
            }
        }

        sealed class JumpSteeringInput : OtterControls.IInput
        {
            readonly OtterControls controls;
            readonly float length;
            readonly bool afterRelease;
            public JumpSteeringInput(OtterControls controls, float length, bool afterRelease)
            {
                this.controls = controls;
                this.length = length;
                this.afterRelease = afterRelease;
            }

            public bool Go => playback.Go;
            public bool Back => playback.Back;
            public bool Dive => playback.Dive;
            public float HeadingDeg
            {
                get
                {
                    if (afterRelease) return 120f;
                    if (!rider.JumpActive) return -160f;
                    DolphinJumpStage stage = rider.JumpStage.Value;
                    return stage == DolphinJumpStage.Airborne || stage == DolphinJumpStage.Reentry
                        ? ((Time.frameCount / 2) & 1) == 0 ? 160f : -160f
                        : stage == DolphinJumpStage.Recovery ? -160f : 160f;
                }
            }
            public Vector2 ScreenPosition
            {
                get
                {
                    if (afterRelease && rider.JumpActive) return playback.ScreenPosition;
                    Vector3 point = (afterRelease ? controls.SurfaceAimOrigin : controls.HeadPoint)
                        + Quaternion.Euler(0f, playback.StartYaw + HeadingDeg, 0f) * Vector3.forward * (3f * length);
                    point.y = controls.PointerY;
                    Camera camera = controls.PointerCamera;
                    return camera != null ? (Vector2)camera.WorldToScreenPoint(point) : Vector2.zero;
                }
            }
        }

        static DolphinJumpPlayModeSelfTest() => EditorApplication.update += Tick;

        [MenuItem("Tools/Otter Locomotion/Self-Test Dolphin Jump in Play Mode")]
        public static void Run() => EnterPlay(1);

        [MenuItem("Tools/Otter Locomotion/Self-Test Dolphin Jump Collision in Play Mode")]
        public static void RunContact() => EnterPlay(2);

        [MenuItem("Tools/Otter Locomotion/Self-Test Dolphin Jump Forces in Play Mode")]
        public static void RunForces() => EnterPlay(3);

        public static void RunLateContact() => EnterPlay(4);
        public static void RunBatchedFixed() => EnterPlay(5);
        public static void RunLeaveBuoyancyOff() => EnterPlay(6);
        public static void RunEnableBuoyancyLate() => EnterPlay(7);
        public static void RunDiveOnRelease() => EnterPlay(8);
        public static void RunLargeReversals() => EnterPlay(9);
        [MenuItem("Tools/Otter Locomotion/Self-Test Dolphin Jump Airtime")]
        public static void RunAirtime() => EnterPlay(10);
        public static void RunRecoveryRelease() => EnterPlay(11);
        public static void RunRecoveryHold() => EnterPlay(12);
        public static void RunRecoveryTurn() => EnterPlay(13);
        public static void RunReleaseAtWaterEntry() => EnterPlay(14);
        public static void RunReleaseDuringSurfacing() => EnterPlay(15);

        static void EnterPlay(int mode)
        {
            EditorSceneManager.OpenScene(OtterTestSceneSetup.ScenePath);
            SessionState.SetInt(State, mode);
            EditorApplication.isPlaying = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void SetUp()
        {
            int mode = SessionState.GetInt(State, 0);
            if (mode == 0) return;
            lateContact = mode == 4;
            testContact = mode == 2 || lateContact;
            batchedTicks = mode == 5;
            leaveBuoyancyOff = mode == 6;
            diveOnRelease = mode == 8;
            testReversals = mode == 9;
            testAirtime = mode == 10;
            wetReleaseTiming = mode == 14 ? GoReleaseTiming.WaterEntry : mode == 15 ? GoReleaseTiming.Surfacing : GoReleaseTiming.None;
            wetReleaseInput = null;
            priorWetRotations = null;
            Array.Clear(wetRotationSteps, 0, wetRotationSteps.Length);
            wetProneAt = -1f;
            wetAccel = wetRiseSpeed = 0f;
            wetProneSamples = 0;
            testReturn = mode is 11 or 12 or 13 or 14 or 15;
            returnHold = mode == 12 || wetReleaseTiming != GoReleaseTiming.None;
            returnTurning = mode == 13;
            sawReturnBlend = false;
            returnHandoffSamples = 0;
            returnYaw = 0f;
            returnBlendEnded = returnReleaseAt = -1f;
            returnTopAccel = returnTopHead = returnTopSpine = returnTopTail = 0f;
            returnServoAccel = returnServoHead = returnServoSpine = returnServoTail = 0f;
            returnPriorHead = Vector3.zero;
            enableBuoyancyLate = mode == 7 || diveOnRelease;
            testForces = mode == 3 || leaveBuoyancyOff || enableBuoyancyLate;
            originalGravity = Physics.gravity;
            started = completed = descending = observedContact = rejoined = changedForces = restoredBuoyancy = false;
            leftWaterAt = reachedApexAt = enteredWaterAt = float.NaN;
            actualExitAt = actualEntryAt = float.NaN;
            launchSpeed = wetSpeed = firstDrySpeed = peakDrySpeed = 0f;
            requests = lastFrame = 0;
            largestStep = strongestWetPush = largestSeamShift = largestTailTurn = largestSpineTurn = largestPhaseStep = 0f;
            reversalSpineTurn = reversalTailTurn = reversalSpineStep = reversalTailStep = deepestBeforeRecovery = widestFlightHeading = 0f;
            airbornePositive = airborneNegative = reentryPositive = reentryNegative = false;
            launchHeading = finalRecoveryHeading = handoffHeading = Vector3.zero;
            jumpBuoyancyPush = largestReleasedHeave = 0f;
            returnAccel = returnStep = returnTargetStep = returnError = 0f;
            ordinaryHoldTicks = 0;
            sawRecoveryWave = false;
            heldOrdinaryWave = true;
            diveInput = null;
            reversalInput = null;
            measuredFirstDiveStep = false;
            firstDiveBaselineStep = firstDiveAcceleration = 0f;
            seamSamples = 0;
            queuedJumpImpulse = observedBatch = false;
            lastFixedTime = 0f;
            previousY = null;
            obstruction = null;
            stages.Clear();
            Array.Clear(entry, 0, entry.Length);
            Array.Clear(entryAt, 0, entryAt.Length);
            body = OtterTestSceneSetup.FindBody();
            // A producer that has never run Start must also be ready at the handoff, not
            // await the next render to find and snap to its standalone starting draft.
            if (enableBuoyancyLate) body.GetComponent<Buoyancy>().enabled = false;
            rider = body.GetComponent<PathRider>();
            webs = body.GetComponent<WebThrust>();
            limbs = body.GetComponent<LimbStrokeAnimator>();
            var controls = body.GetComponent<OtterControls>();
            anchors = new[]
            {
                OtterRig.FindActiveBone(body.transform, OtterRig.Head),
                OtterRig.FindActiveBone(body.transform, OtterRig.Chest),
                OtterRig.FindActiveBone(body.transform, OtterRig.Hip),
                OtterRig.TailBones(body.transform).Last(),
            };
            surface = UnityEngine.Object.FindFirstObjectByType<Water>().SurfaceY;
            controls.Control += e => { if (e.kind == ControlEventKind.Jump) requests++; };
            playback = new GameObject("Dolphin jump playback").AddComponent<OtterInputPlayback>();
            playback.controls = controls;
            playback.captureFramerate = Mathf.RoundToInt(1f / Time.fixedDeltaTime);
            // Keep the production setup through the held-W Dolphin wave; specialized scenarios provide the E press
            // and decide whether W remains held through the handoff.
            playback.segments = OtterInputPlayback.JumpScript().Take(4).ToList();
            // The baseline scenario measures ordinary dolphin hold, not the drift to the
            // hull's natural flotation height when the player lets the dolphin gait expire.
            if (testReversals)
            {
                playback.segments.Add(new OtterInputPlayback.Segment("hold W and tap E for reversal jump", 0.30f, OtterInputPlayback.Action.Jump));
                playback.segments.Add(new OtterInputPlayback.Segment("jump: stage-driven raw reversals and final -160", 25f,
                    OtterInputPlayback.Action.Idle));
            }
            else if (enableBuoyancyLate || testAirtime || returnHold)
                playback.segments.Add(new OtterInputPlayback.Segment("hold W, tap E, and hold through handoff", 9.3f, OtterInputPlayback.Action.Jump));
            else
            {
                playback.segments.Add(new OtterInputPlayback.Segment("hold W and tap E for jump", 0.3f, OtterInputPlayback.Action.Jump));
                playback.segments.Add(new OtterInputPlayback.Segment("airborne and recovery", 9f, OtterInputPlayback.Action.Idle));
            }
            telemetry = null;
            if (testContact)
            {
                telemetry = playback.gameObject.AddComponent<LocomotionTelemetry>();
                telemetry.controls = controls;
                telemetry.playback = playback;
                telemetry.drawFootTrails = false;
            }
            deadline = EditorApplication.timeSinceStartup + 120.0;
        }

        static void Tick()
        {
            if (playback == null || SessionState.GetInt(State, 0) == 0 || !EditorApplication.isPlaying) return;
            if (Time.frameCount == lastFrame && !playback.Finished && EditorApplication.timeSinceStartup < deadline) return;
            lastFrame = Time.frameCount;
            var ys = anchors.Select(a => a.position.y).ToArray();
            float poseTime = Time.time;
            Vector3 chestAt = body.position + (anchors[1].position - body.transform.position);
            float chest = chestAt.y;
            if (rider.JumpActive)
            {
                DolphinJumpStage stage = rider.JumpStage.Value;
                if (!started)
                {
                    started = true;
                    highest = chest;
                    startY = rider.Path.Present.position.y;
                    launchSpeed = body.GetPointVelocity(chestAt).magnitude;
                    apex = rider.JumpApexHeight;
                    lastChest = chestAt;
                    launchHeading = Vector3.ProjectOnPlane(rider.Path.Present.Ahead, Vector3.up).normalized;
                    previousSpinePosition = anchors[2].position;
                    previousTailPosition = anchors[3].position;
                    if (batchedTicks) Time.captureFramerate = Mathf.RoundToInt(0.5f / Time.fixedDeltaTime);
                    if (diveOnRelease) playback.controls.InputOverride = diveInput = new DiveAfterJump();
                    if (wetReleaseTiming != GoReleaseTiming.None)
                        playback.controls.InputOverride = wetReleaseInput = new ReleaseGoAfterEntry();
                    if (testReversals || returnTurning)
                        playback.controls.InputOverride = reversalInput = new JumpSteeringInput(
                            playback.controls, body.GetComponent<OtterLocomotionBrain>().BodyLength, returnTurning);
                }
                else
                {
                    float elapsed = Time.fixedTime - lastFixedTime;
                    observedBatch |= elapsed > 1.5f * Time.fixedDeltaTime;
                    if (testAirtime && elapsed > 0f)
                    {
                        float speed = Vector3.Distance(chestAt, lastChest) / elapsed;
                        if (float.IsNaN(actualExitAt))
                        {
                            if (chest <= surface) wetSpeed = Mathf.Max(wetSpeed, speed);
                            else
                            {
                                actualExitAt = Time.fixedTime;
                                firstDrySpeed = peakDrySpeed = speed;
                            }
                        }
                        else if (float.IsNaN(actualEntryAt))
                        {
                            if (chest <= surface + 0.0001f) actualEntryAt = Time.fixedTime;
                            else peakDrySpeed = Mathf.Max(peakDrySpeed, speed);
                        }
                    }
                }
                largestStep = Mathf.Max(largestStep, Vector3.Distance(chestAt, lastChest));
                lastChest = chestAt;
                if (stages.Count == 0 || stages[stages.Count - 1] != stage) stages.Add(stage);
                if (stage == DolphinJumpStage.Airborne && float.IsNaN(leftWaterAt)) leftWaterAt = Time.fixedTime;
                if (stage == DolphinJumpStage.Airborne && rider.JumpApexVisited && float.IsNaN(reachedApexAt)) reachedApexAt = Time.fixedTime;
                if (stage == DolphinJumpStage.Reentry && float.IsNaN(enteredWaterAt)) enteredWaterAt = Time.fixedTime;
                highest = Mathf.Max(highest, chest);
                // A shortened contact route can enter safely without ever visiting its original apex.
                // Use one rendered pose clock for all four anchors, including
                // crossings that happen within the same sample interval.
                descending |= rider.JumpApexVisited || (testContact && stage >= DolphinJumpStage.Airborne);
                if (descending && previousY != null)
                    for (int i = 0; i < ys.Length; i++)
                        if (entry[i] == 0 && previousY[i] > surface && ys[i] <= surface)
                        {
                            entry[i] = lastFrame;
                            entryAt[i] = Mathf.Lerp(previousPoseTime, poseTime, Mathf.InverseLerp(previousY[i], ys[i], surface));
                        }
                if (testReversals)
                {
                    var planner = Planner();
                    float flight = Mathf.Abs(Vector3.SignedAngle(launchHeading,
                        Vector3.ProjectOnPlane(planner.SteeringHeading, Vector3.up).normalized, Vector3.up));
                    widestFlightHeading = Mathf.Max(widestFlightHeading, flight);
                    if (stage <= DolphinJumpStage.Reentry)
                        deepestBeforeRecovery = Mathf.Max(deepestBeforeRecovery, surface - chest);
                    if (stage >= DolphinJumpStage.Airborne && previousY != null)
                    {
                        reversalSpineTurn = Mathf.Max(reversalSpineTurn,
                            Vector3.Angle(lastSpineDirection, anchors[1].position - anchors[2].position));
                        reversalTailTurn = Mathf.Max(reversalTailTurn,
                            Vector3.Angle(lastTailDirection, anchors[2].position - anchors[3].position));
                        reversalSpineStep = Mathf.Max(reversalSpineStep,
                            Vector3.Distance(previousSpinePosition, anchors[2].position));
                        reversalTailStep = Mathf.Max(reversalTailStep,
                            Vector3.Distance(previousTailPosition, anchors[3].position));
                    }
                    float raw = reversalInput.HeadingDeg;
                    bool positive = raw > 150f, negative = raw < -150f;
                    if (stage == DolphinJumpStage.Airborne && rider.JumpApexVisited)
                    {
                        airbornePositive |= positive;
                        airborneNegative |= negative;
                    }
                    if (stage == DolphinJumpStage.Reentry)
                    {
                        reentryPositive |= positive;
                        reentryNegative |= negative;
                    }
                    if (stage == DolphinJumpStage.Recovery)
                        finalRecoveryHeading = Vector3.ProjectOnPlane(planner.RecoveryTarget.Ahead, Vector3.up).normalized;
                }
                if (testContact) StepContact(stage);
                if (testForces) StepForces(stage);
                if (stage >= DolphinJumpStage.Reentry)
                    strongestWetPush = Mathf.Max(strongestWetPush, Mathf.Abs(webs.Push(LimbId.HL)), Mathf.Abs(webs.Push(LimbId.HR)));
                queuedJumpImpulse |= ((Vector3)queuedImpulse.GetValue(webs)).sqrMagnitude > 1e-10f;
            }
            else if (started)
            {
                if (!completed)
                {
                    releaseY = body.position.y;
                    handoffHeading = Vector3.ProjectOnPlane(rider.Path.Present.Ahead, Vector3.up).normalized;
                }
                completed = true;
                largestReleasedHeave = Mathf.Max(largestReleasedHeave, Mathf.Abs(body.position.y - releaseY));
                if (diveOnRelease && diveInput.Sent && !measuredFirstDiveStep && Time.fixedTime > diveInput.PressedAt)
                {
                    measuredFirstDiveStep = true;
                    firstDiveBaselineStep = Mathf.Abs(rider.Height(anchors[1].position)
                        - playback.controls.DivePath.Height(0f) - diveInput.ReleaseTarget);
                    firstDiveAcceleration = Mathf.Abs(body.velocity.y - diveInput.ReleaseSpeed) / (Time.fixedTime - diveInput.PressedAt);
                }
                if (enableBuoyancyLate && !diveOnRelease && ordinaryHoldTicks < 8 && Time.fixedTime > lastFixedTime)
                {
                    bool following = (bool)blendingHeave.GetValue(rider);
                    sawRecoveryWave |= following;
                    if (!following && sawRecoveryWave)
                    {
                        ordinaryHoldTicks++;
                        heldOrdinaryWave &= rider.Weight > 0.95f;
                        returnError = Mathf.Abs(chest - (surface + rider.middle));
                    }
                    returnAccel = Mathf.Max(returnAccel, Mathf.Abs(body.velocity.y - priorVerticalSpeed) / (Time.fixedTime - lastFixedTime));
                    returnStep = Mathf.Max(returnStep, Mathf.Abs(chest - priorChestY));
                    returnTargetStep = Mathf.Max(returnTargetStep, Mathf.Abs(rider.Height(chestAt) - priorTargetHeight));
                }
                if (seamSamples < 6)
                {
                    largestSeamShift = Mathf.Max(largestSeamShift, Vector3.Distance(chestAt, lastChest));
                    largestSpineTurn = Mathf.Max(largestSpineTurn, Vector3.Angle(lastSpineDirection, anchors[1].position - anchors[2].position));
                    largestTailTurn = Mathf.Max(largestTailTurn, Vector3.Angle(lastTailDirection, anchors[2].position - anchors[3].position));
                    largestPhaseStep = Mathf.Max(largestPhaseStep, Mathf.Abs(Mathf.DeltaAngle(lastPhase * 360f, limbs.FlukePhase * 360f)));
                    seamSamples++;
                }
            }
            if (testReturn)
                SampleReturn(anchors[0].position - anchors[1].position);
            if (wetReleaseInput != null)
                SampleWetRelease();
            lastChest = chestAt;
            lastSpineDirection = anchors[1].position - anchors[2].position;
            lastTailDirection = anchors[2].position - anchors[3].position;
            previousSpinePosition = anchors[2].position;
            previousTailPosition = anchors[3].position;
            lastPhase = limbs.FlukePhase;
            priorVerticalSpeed = body.velocity.y;
            priorChestY = chest;
            priorTargetHeight = rider.Height(chestAt);
            lastFixedTime = Time.fixedTime;
            previousY = ys;
            previousPoseTime = poseTime;
            if (!playback.Finished && EditorApplication.timeSinceStartup < deadline) return;

            bool strictOrder = stages.SequenceEqual(new[] { DolphinJumpStage.Launch, DolphinJumpStage.Airborne,
                DolphinJumpStage.Reentry, DolphinJumpStage.Recovery });
            bool headFirst = entry[0] > 0 && entry[1] > 0 && entryAt[0] < entryAt[1];
            bool bodyOrder = headFirst && entry[2] > 0 && entry[3] > 0 && entryAt[1] < entryAt[2] && entryAt[2] <= entryAt[3];
            bool heldContactProgress = telemetry != null && telemetry.JumpContactHeldRoute;
            bool route = testContact ? observedContact && rejoined && headFirst && heldContactProgress
                : bodyOrder && Mathf.Abs(highest - apex) <= 0.001f;
            float length = body.GetComponent<OtterLocomotionBrain>().BodyLength;
            bool seam = seamSamples == 6 && largestSeamShift < 0.25f * length
                && largestSpineTurn < 18f && largestTailTurn < 24f && largestPhaseStep < 35f;
            var buoyancy = body.GetComponent<Buoyancy>();
            bool frozenY = (body.constraints & RigidbodyConstraints.FreezePositionY) != 0;
            bool flotation = leaveBuoyancyOff
                ? !buoyancy.enabled && !body.useGravity && frozenY && largestReleasedHeave < 0.001f
                : buoyancy.enabled && restoredBuoyancy && body.useGravity && !frozenY;
            bool baseline = !enableBuoyancyLate || diveOnRelease || ordinaryHoldTicks == 8 && heldOrdinaryWave && returnAccel < 8f
                && returnStep < 0.008f && returnTargetStep < 0.008f && returnError < 0.008f;
            bool dive = !diveOnRelease || measuredFirstDiveStep && firstDiveBaselineStep < 0.01f && firstDiveAcceleration < 8f
                && playback.controls.DivePath.OverCrest && playback.controls.DivePath.Depth > 0.25f * length;
            Vector3 expectedRecovery = Quaternion.AngleAxis(-160f, Vector3.up) * launchHeading;
            float targetError = Vector3.Angle(finalRecoveryHeading, expectedRecovery);
            float handoffError = Vector3.Angle(handoffHeading, expectedRecovery);
            float configuredDepth = playback.controls.dolphinJump.reentryDepthBL * length;
            DolphinJumpPlanner activePlanner = testReversals && rider.JumpActive ? Planner() : null;
            bool reversal = !testReversals || airbornePositive && airborneNegative && reentryPositive && reentryNegative
                && widestFlightHeading <= playback.controls.dolphinJump.steerAngleDeg + 0.02f
                && deepestBeforeRecovery >= configuredDepth - 0.005f * length
                && reversalSpineTurn < 18f && reversalTailTurn < 24f
                && reversalSpineStep < 0.25f * length && reversalTailStep < 0.25f * length
                && targetError < 2f && handoffError < 8f;
            float airtime = enteredWaterAt - leftWaterAt;
            float actualAirtime = actualEntryAt - actualExitAt;
            bool airPace = !testAirtime || actualAirtime >= 0.9f && actualAirtime <= 1.45f
                && startY < surface - 0.025f * length && wetSpeed > 1.25f * launchSpeed
                && firstDrySpeed >= 0.95f * wetSpeed && peakDrySpeed < 1.12f * firstDrySpeed;
            bool returnOk = !testReturn || returnBlendEnded > returnReleaseAt && returnBlendEnded - returnReleaseAt < 2.5f
                && returnHandoffSamples >= 6 && (!returnTurning || returnYaw > 30f)
                && returnTopHead < 14f && returnTopSpine < 14f && returnTopTail < 18f
                && returnServoHead < 6f && returnServoSpine < 6f && returnServoTail < 8f && returnServoAccel < 12f;
            bool wetReleaseOk = wetReleaseTiming == GoReleaseTiming.None || wetReleaseInput != null && wetReleaseInput.ReleasedAt >= 0f
                && (wetReleaseTiming == GoReleaseTiming.WaterEntry ? wetReleaseInput.StageAtRelease == DolphinJumpStage.Reentry
                    : wetReleaseInput.ReleasedDuringBlend)
                && wetProneSamples >= 10 && wetProneAt > wetReleaseInput.ReleasedAt && wetProneAt < returnBlendEnded
                && wetRotationSteps[0] < 7f && wetRotationSteps[1] < 7f && wetRotationSteps[2] < 7f && wetRotationSteps[3] < 9f
                && wetAccel < 6f && wetRiseSpeed < 0.42f * length;
            bool pass = requests == 1 && completed && strictOrder && route
                && largestStep < 0.25f * length && strongestWetPush > 0.001f && !queuedJumpImpulse && seam
                && (!batchedTicks || observedBatch) && wetReleaseOk
                && (!testForces || changedForces && jumpBuoyancyPush < 1e-5f && flotation) && baseline && dive && reversal && airPace && returnOk;
            string message = $"[DolphinJumpPlayModeSelfTest] {(pass ? "GREEN" : "RED")}: {requests} Jump, "
                + $"{string.Join(" -> ", stages)}, finished={completed}, launch/apex measured/expected "
                + $"{startY:F4}/{highest:F4}/{apex:F4} m, wet frame head/chest/hips/tail {string.Join("/", entry)}"
                + (headFirst ? $" (head leads by {(entryAt[1] - entryAt[0]) * 1000f:F1} ms)" : "")
                + $", airtime={airtime:F3} s (up/down {reachedApexAt - leftWaterAt:F3}/{enteredWaterAt - reachedApexAt:F3} s)"
                + (testAirtime ? $", physical airtime={actualAirtime:F3} s, launch/wet peak/first dry/dry peak "
                    + $"{launchSpeed:F3}/{wetSpeed:F3}/{firstDrySpeed:F3}/{peakDrySpeed:F3} m/s" : "")
                + $", largest chest step={largestStep:F4} m, wet push={strongestWetPush:F4} N, queued={queuedJumpImpulse}, "
                + $"post-release Δchest/spine/tail/phase={largestSeamShift:F4} m/{largestSpineTurn:F1}°/{largestTailTurn:F1}°/{largestPhaseStep:F1}°"
                + (testContact ? $", contact arc={contactArc:F4} m, factual contact={observedContact}, rejoined={rejoined}"
                    + $", telemetry held contact progress={heldContactProgress}, route progress {obstructionProgress:F4}->{rider.JumpProgress:F4} m" : "")
                + (testForces ? $", changed flotation={changedForces}, active buoyancy push={jumpBuoyancyPush:F4} N, "
                    + $"release flotation mode correct={flotation}, released heave={largestReleasedHeave:F4} m" : "")
                + (enableBuoyancyLate && !diveOnRelease ? $", ordinary hold ticks={ordinaryHoldTicks}, wave kept={heldOrdinaryWave}, heave accel={returnAccel:F2} m/s², "
                    + $"chest/target step={returnStep:F4}/{returnTargetStep:F4} m, final wave error={returnError:F4} m" : "")
                + (diveOnRelease ? $", first dive tick={measuredFirstDiveStep}, baseline step={firstDiveBaselineStep:F4} m, "
                    + $"accel={firstDiveAcceleration:F2} m/s², dive depth={playback.controls.DivePath.Depth:F3} m" : "")
                + (testReturn ? $", release/end={returnReleaseAt:F2}/{returnBlendEnded:F2}s, "
                    + $"return aY/head/spine/tail={returnTopAccel:F2}/{returnTopHead:F1}/{returnTopSpine:F1}/{returnTopTail:F1}, "
                    + $"last handoff={returnServoAccel:F2}/{returnServoHead:F1}/{returnServoSpine:F1}/{returnServoTail:F1} ({returnHandoffSamples} frames)"
                    + (returnTurning ? $", return yaw={returnYaw:F1}°" : "") : "")
                + (wetReleaseInput != null ? $", W up={wetReleaseInput.ReleasedAt:F2}s, prone={wetProneAt:F2}s ({wetProneSamples} frames), "
                    + $"prone max rotation={string.Join("/", wetRotationSteps.Select(a => a.ToString("F1")))}°, "
                    + $"max aY={wetAccel:F2} m/s², secondary rise={wetRiseSpeed / length:F3} BL/s" : "")
                + (testReversals ? $", raw ±160 late-air={airbornePositive && airborneNegative}, reentry={reentryPositive && reentryNegative}, "
                    + $"flight max={widestFlightHeading:F2}°, plunge={deepestBeforeRecovery:F4}/{configuredDepth:F4} m, "
                    + $"active Δspine/tail={reversalSpineTurn:F1}°/{reversalTailTurn:F1}°, "
                    + $"active step spine/tail={reversalSpineStep:F4}/{reversalTailStep:F4} m, "
                    + $"target/handoff error={targetError:F2}°/{handoffError:F2}°"
                    + (activePlanner != null ? $", progress/future/end={activePlanner.RouteProgress:F3}/{rider.Path.FutureLength:F3}/{activePlanner.RecoveryEnd:F3} m" : "") : "");
            if (pass) Debug.Log(message);
            else
            {
                Debug.LogError(message);
                if (testContact && rider.JumpActive) ReportStall();
            }
            if (changedForces) Physics.gravity = originalGravity;
            SessionState.EraseInt(State);
            EditorApplication.isPlaying = false;
            if (Application.isBatchMode) EditorApplication.Exit(pass ? 0 : 1);
        }

        static void SampleReturn(Vector3 headDirection)
        {
            bool blend = (bool)blendingHeave.GetValue(rider);
            float now = Time.fixedTime, elapsed = now - lastFixedTime;
            if (completed && returnReleaseAt < 0f) returnReleaseAt = now;
            sawReturnBlend |= blend;
            if (sawReturnBlend && !blend && returnBlendEnded < 0f) returnBlendEnded = now;
            if ((rider.JumpStage == DolphinJumpStage.Recovery || completed)
                && (returnBlendEnded < 0f || now - returnBlendEnded <= 0.18f) && elapsed > 0f)
            {
                float accel = Mathf.Abs(body.velocity.y - priorVerticalSpeed) / elapsed;
                float headTurn = Vector3.Angle(returnPriorHead, headDirection);
                float spineTurn = Vector3.Angle(lastSpineDirection, anchors[1].position - anchors[2].position);
                float tailTurn = Vector3.Angle(lastTailDirection, anchors[2].position - anchors[3].position);
                returnTopAccel = Mathf.Max(returnTopAccel, accel);
                returnTopHead = Mathf.Max(returnTopHead, headTurn);
                returnTopSpine = Mathf.Max(returnTopSpine, spineTurn);
                returnTopTail = Mathf.Max(returnTopTail, tailTurn);
                if (completed && returnTurning)
                    returnYaw = Mathf.Max(returnYaw, Vector3.SignedAngle(handoffHeading,
                        Vector3.ProjectOnPlane(rider.Path.Present.Ahead, Vector3.up), Vector3.up));
                if (returnBlendEnded >= 0f)
                {
                    returnHandoffSamples++;
                    returnServoAccel = Mathf.Max(returnServoAccel, accel);
                    returnServoHead = Mathf.Max(returnServoHead, headTurn);
                    returnServoSpine = Mathf.Max(returnServoSpine, spineTurn);
                    returnServoTail = Mathf.Max(returnServoTail, tailTurn);
                }
            }
            returnPriorHead = headDirection;
        }

        static void SampleWetRelease()
        {
            float now = Time.fixedTime;
            if (wetReleaseInput.ReleasedAt >= 0f && completed && wetProneAt < 0f && playback.controls.Gears.Gait == Gait.ProneTogether)
                wetProneAt = now;
            if (priorWetRotations == null)
                priorWetRotations = new Quaternion[anchors.Length];
            else if (wetProneAt >= 0f && now > lastFixedTime
                && (returnBlendEnded < 0f || now - returnBlendEnded <= 0.18f))
            {
                wetProneSamples++;
                wetAccel = Mathf.Max(wetAccel, Mathf.Abs(body.velocity.y - priorVerticalSpeed) / (now - lastFixedTime));
                wetRiseSpeed = Mathf.Max(wetRiseSpeed, body.velocity.y);
                for (int i = 0; i < anchors.Length; i++)
                    wetRotationSteps[i] = Mathf.Max(wetRotationSteps[i], Quaternion.Angle(priorWetRotations[i], anchors[i].rotation));
            }
            for (int i = 0; i < anchors.Length; i++) priorWetRotations[i] = anchors[i].rotation;
        }

        static void StepContact(DolphinJumpStage stage)
        {
            float length = body.GetComponent<OtterLocomotionBrain>().BodyLength;
            Vector3 chest = anchors[1].position + body.position - body.transform.position;
            if (obstruction == null && (lateContact
                ? stage == DolphinJumpStage.Recovery && rider.Path.FutureLength < 0.3f * length
                : stage == DolphinJumpStage.Airborne))
            {
                // A tiny side obstruction appears inside the already-committed route after launch.
                obstruction = new GameObject("Unexpected dolphin jump obstruction").AddComponent<BoxCollider>();
                obstruction.size = length * new Vector3(0.11f, 0.35f, 0.20f);
                obstruction.transform.SetPositionAndRotation(chest + body.rotation * Vector3.right * (0.18f * length), body.rotation);
                Physics.SyncTransforms();
                obstructionProgress = rider.JumpProgress;
                obstructionTravel = rider.Path.Travelled;
                obstructionFrame = lastFrame;
                preContact = chest;
                return;
            }
            if (obstruction == null) return;
            if (!observedContact && rider.Path.Future.Count == 0)
            {
                contactArc = rider.Path.Travelled - obstructionTravel;
                observedContact = rider.JumpProgress == obstructionProgress && contactArc > 1e-5f
                    && Vector3.Distance(rider.Path.Present.position, preContact) < 0.2f * length;
            }
            if (observedContact && rider.JumpProgress > obstructionProgress)
                rejoined = true;
            // A persistent obstruction can make any allowed connector infeasible. Exercise that wait, then
            // remove it, so the replay also checks that a stopped follower can resume from its factual pose.
            if (observedContact && !rejoined && lastFrame - obstructionFrame > 20)
                obstruction.enabled = false;
        }

        static void StepForces(DolphinJumpStage stage)
        {
            var buoyancy = body.GetComponent<Buoyancy>();
            if (stage >= DolphinJumpStage.Reentry && buoyancy.enabled)
                jumpBuoyancyPush = Mathf.Max(jumpBuoyancyPush, Mathf.Abs(buoyancy.Push));
            if (enableBuoyancyLate)
            {
                if (!changedForces && stage == DolphinJumpStage.Recovery
                    && rider.Path.FutureLength < 0.18f * body.GetComponent<OtterLocomotionBrain>().BodyLength)
                {
                    Vector3 position = body.position, velocity = body.velocity;
                    // Move the current ordinary baseline away from the frozen launch height,
                    // and isolate its transition from any heave of the usual periodic wave.
                    rider.middle = startY - surface - 0.22f * body.GetComponent<OtterLocomotionBrain>().BodyLength;
                    rider.rise = 0f;
                    bool uninitialized = buoyancy.Volume == 0f;
                    buoyancy.enabled = true;
                    changedForces = true;
                    restoredBuoyancy = uninitialized && buoyancy.Volume > 0f && !body.useGravity
                        && body.position.Equals(position) && body.velocity.Equals(velocity);
                    Debug.Log($"[DolphinJumpPlayModeSelfTest] Late enable volume={buoyancy.Volume:F5} m³, ready={restoredBuoyancy}");
                }
                return;
            }
            if (!changedForces && stage == DolphinJumpStage.Airborne)
            {
                Physics.gravity = new Vector3(0f, -25f, 0f);
                buoyancy.enabled = false;
                changedForces = true;
            }
            if (changedForces && !leaveBuoyancyOff && !restoredBuoyancy && stage == DolphinJumpStage.Reentry)
            {
                buoyancy.enabled = true;
                restoredBuoyancy = true;
            }
        }

        static void ReportStall()
        {
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            object runtime = typeof(PathRider).GetField("jump", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rider);
            var planner = Planner();
            float blend = (float)runtime.GetType().GetField("remainingFrameBlend", fields).GetValue(runtime);
            var frame = (Quaternion)runtime.GetType().GetField("contactFrame", fields).GetValue(runtime);
            PathPoint at = rider.Path.Present;
            string feasible = string.Join(",", Enumerable.Range(1, 16)
                .Select(i => Mathf.Lerp(planner.RouteProgress, planner.RecoveryEnd, i / 17f))
                .Where(s => planner.TryCreateRejoinCandidate(rider.Path, s, blend, frame, out _))
                .Select(s => s.ToString("F3")));
            Debug.Log($"[DolphinJumpPlayModeSelfTest] stall: future={rider.Path.FutureLength:F4} m, "
                + $"actual={at.position:F4}, tangent={at.Ahead:F4}, curvature={at.Curvature:F4}, "
                + $"apex station={planner.ApexS:F4}, blend={blend:F4}/{(frame * Vector3.forward):F4}, feasible direct stations={feasible}");
        }

        static DolphinJumpPlanner Planner()
        {
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            object runtime = typeof(PathRider).GetField("jump", fields).GetValue(rider);
            return (DolphinJumpPlanner)runtime.GetType().GetField("planner", fields).GetValue(runtime);
        }
    }
}
