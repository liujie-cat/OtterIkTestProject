using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace OtterLocomotion
{
    [System.Flags]
    internal enum JumpRejectCondition
    {
        None = 0,
        AlreadyActive = 1 << 0,
        Controls = 1 << 1,
        BrainOrWater = 1 << 2,
        RecordingOrPath = 1 << 3,
        PostureManeuver = 1 << 4,
        Standing = 1 << 5,
        Gait = 1 << 6,
        Dive = 1 << 7,
        Braking = 1 << 8,
        Clearance = 1 << 9,
        PlannerCandidate = 1 << 10,
        Timeout = 1 << 11,
    }

    public partial class PathRider
    {
        [Tooltip("With this otter selected and Gizmos on: gold dashes show the base route; cyan shows the jump path with Coil applied.")]
        public bool showJumpRibbonRoutes;

        private const float RecoveryBaselineAccel = 1.5f; // Desired maximum heave feed-forward from the baseline blend (m/s²).
        private const float JumpRequestTimeout = 2f;
        private const float WetStrokeWait = 0.55f;
        private const float WetStrokeDepthBL = 0.05f;
        private OtterControls jumpControls;
        private DolphinJumpRuntime jump;
        private bool jumpRequested, waitingForWetStroke;
        private float jumpRequestedAt;
        private float waveRetryUntil, lastWaveAttempt;
        private Coroutine jumpSteps;
        private SphereCollider jumpCollider;
        private bool blendingJumpHeave, followingJumpWave;
        private double jumpReleasedAt, recoverySwum, recoveryBlendDistance, recoverySeamFrom;
        private float jumpForceBlend, recoveryRate, recoverySeamLength, recoveryBaselineLength;
        private DolphinJumpWave recoveryWave;
        private Vector3 lastRecoveryChest, recoverySeam;
        private float recoveryDraftAt, recoveryDraftDuration;
        private Vector2 recoveryDraftOffset;
        private int recoveryDraftEntry;
        internal JumpRejectCondition LastJumpReject { get; private set; }

        /// <summary>PathRider owns rigidbody translation through all four stages, including recovery.</summary>
        public bool JumpActive => jump != null && jump.Active;
        public bool JumpAirborne => JumpActive && jump.Airborne;
        public DolphinJumpStage? JumpStage => JumpActive ? jump.Stage : (DolphinJumpStage?)null;
        public float JumpProgress => jump?.Progress ?? 0f;
        public float JumpApexHeight => jump?.ApexHeight ?? 0f;
        public bool JumpApexVisited => jump != null && jump.ApexVisited;
        internal float JumpWavePhase => JumpActive ? jump.WavePhase : wavePhase;
        internal float JumpPose => JumpActive ? jump.PoseWeight : 0f;
        internal float JumpWaterWeight => JumpActive ? jump.WaterWeight : 1f;
        internal float JumpTuckAt(Vector3 position) => JumpActive ? jump.TuckAt(position) : 0f;
        internal bool HasJumpWave => JumpActive || followingJumpWave;
        internal bool OnPostureManeuver => maneuvering || rolling || trailing;
        internal float PeriscopeHeaveBlock => blendingJumpHeave ? RecoveryHeaveWeight(Mathf.Max(Weight, rollLying)) : Weight;

        // Observe the actual solver pose and analytic knots even if several physics ticks
        // run between renders. A render-only consumer can otherwise miss the exact apex.
        internal struct JumpObservation
        {
            public bool launch, active, apexVisited, blending;
            public DolphinJumpStage stage;
            public float time, dt, progress, heightBL, apexY, phase, stride, pose, water, steerLimit, steerRateLimit;
            public double travelled;
            public int contacts, reroutes;
            public Vector3 chest, velocity, route, tangent, heading;
        }

        internal event System.Action<JumpObservation> JumpObserved;

        private void ObserveJump(bool launch = false)
        {
            if (JumpObserved == null) return;
            Vector3 chest = jump.Chest;
            PathPoint at = path.Present;
            JumpObserved(new JumpObservation
            {
                launch = launch, active = JumpActive, apexVisited = jump.ApexVisited, blending = blendingJumpHeave,
                stage = jump.Stage, time = Time.fixedTime, dt = Time.fixedDeltaTime, progress = jump.Progress,
                heightBL = jump.ConfiguredApexBL, apexY = jump.ApexHeight, phase = JumpWavePhase, stride = jump.Wave.Stride,
                pose = JumpPose, water = JumpWaterWeight, travelled = path.ExactTravelled,
                contacts = jump.ContactCount, reroutes = jump.RerouteCount,
                steerLimit = jump.SteeringLimit, steerRateLimit = jump.SteeringRateLimit, heading = jump.SteeringHeading,
                chest = chest, velocity = body.GetPointVelocity(chest), route = at.position, tangent = at.Ahead,
            });
        }

        private void OnControl(ControlEvent e)
        {
            if (e.kind == ControlEventKind.Jump && !JumpActive && !jumpRequested)
            {
                jumpRequested = true;
                waitingForWetStroke = false;
                jumpRequestedAt = e.time;
                waveRetryUntil = lastWaveAttempt = float.NegativeInfinity;
            }
        }

        private void StartRequestedJump()
        {
            if (!jumpRequested) return;
            bool waitingForWave = !float.IsNegativeInfinity(waveRetryUntil);
            float requestAge = Time.time - jumpRequestedAt;
            LastJumpReject = JumpRejectCondition.None;
            if (requestAge >= JumpRequestTimeout || (waitingForWave && Time.time >= waveRetryUntil))
                LastJumpReject |= JumpRejectCondition.Timeout;
            if (JumpActive) LastJumpReject |= JumpRejectCondition.AlreadyActive;
            if (jumpControls == null || !jumpControls.isActiveAndEnabled) LastJumpReject |= JumpRejectCondition.Controls;
            if (brain == null || water == null) LastJumpReject |= JumpRejectCondition.BrainOrWater;
            if (!recording || path == null) LastJumpReject |= JumpRejectCondition.RecordingOrPath;
            if (OnPostureManeuver) LastJumpReject |= JumpRejectCondition.PostureManeuver;
            if (Standing > 1e-3f) LastJumpReject |= JumpRejectCondition.Standing;
            if (jumpControls != null)
            {
                if (jumpControls.Gears.Gait != Gait.Dolphin || (waitingForWave && !waitingForWetStroke
                    && (!jumpControls.GoHeld || !jumpControls.Gears.JumpEligible)))
                    LastJumpReject |= JumpRejectCondition.Gait;
                if (jumpControls.Gears.Underwater
                    || (dive != null && (dive.Under || dive.DivingOrSurfacing || dive.Weight > 1e-3f)))
                    LastJumpReject |= JumpRejectCondition.Dive;
                if (jumpControls.Gears.Braking) LastJumpReject |= JumpRejectCondition.Braking;
            }
            if (LastJumpReject == JumpRejectCondition.PostureManeuver) return;
            if (LastJumpReject != JumpRejectCondition.None)
            {
                RejectRequestedJump();
                return;
            }
            if (waitingForWave && Time.fixedTime == lastWaveAttempt)
            {
                LastJumpReject = JumpRejectCondition.PlannerCandidate;
                return;
            }

            DolphinJumpSettings settings = (jumpControls.dolphinJump ?? new DolphinJumpSettings()).Sanitized(out bool adjusted);
            if (adjusted) Debug.LogWarning("[PathRider] Invalid dolphin jump settings were clamped for this jump.", this);
            float length = BodyLength;
            Vector3 shownChest = shadows[shadows.Length - 1].position;
            Vector3 chestFromBody = Quaternion.Inverse(transform.rotation) * (shownChest - transform.position);
            Vector3 chest = body.position + body.rotation * chestFromBody;
            // Queue E for a water-supported stroke, as in the reference. The wait is
            // bounded: frozen or very shallow gaits can still take their normal jump.
            bool frozenHeight = (body.constraints & RigidbodyConstraints.FreezePositionY) != 0;
            if (buoyancy != null && buoyancy.SupportingHeave
                && !frozenHeight && requestAge >= 0f && requestAge < WetStrokeWait && water.Depth(chest) < WetStrokeDepthBL * length)
            {
                waitingForWetStroke = true;
                return;
            }
            if (chest.y + (settings.apexHeightBL - settings.clearanceBL) * length <= water.SurfaceY)
            {
                LastJumpReject |= JumpRejectCondition.Clearance;
                RejectRequestedJump();
                return;
            }
            Transform head = OtterRig.FindActiveBone(transform, OtterRig.Head);
            var tail = OtterRig.TailBones(transform);
            var pose = new List<(float station, Vector3 position)>();
            float headReach = head == null ? 0.23f * length : Vector3.Distance(head.position, shownChest);
            if (head != null && headReach > 1e-5f) pose.Add((headReach, Physical(head.position)));
            float tailReach = 0f;
            Vector3 last = shownChest;
            for (int i = shadows.Length - 2; i >= 0; i--) AddBehind(shadows[i]);
            foreach (Transform segment in tail) AddBehind(segment);
            tailReach = Mathf.Max(tailReach, length);
            float reach = Mathf.Max(settings.recoveryLengthBL * length, tailReach + settings.forceBlendBL * length);
            var wave = new DolphinJumpWave(path.ExactTravelled, wavePhase, Stride, frozenHeight ? 0f : rise * waveSize * waving,
                frozenHeight ? chest.y : water.SurfaceY + middle, reach, animator.Fluke);
            float pace = Mathf.Clamp(Vector3.Dot(body.velocity, path.Present.Ahead), Cruise,
                Mathf.Max(Cruise, jumpControls.gears.sprintSpeedBL * length));
            // Faster takeoff stretches the derived approach, not the apex control.
            float reachScale = 1f + 0.18f * Mathf.Clamp01(pace / Cruise - 1f);
            var runtime = new DolphinJumpRuntime(body, path, water, settings, jumpControls.dive, length, chestFromBody,
                headReach, tailReach, pace, reachScale, jumpControls.Gears.Heading, wave, pose);
            if (!runtime.TryBegin(out bool waitForWave))
            {
                LastJumpReject |= JumpRejectCondition.PlannerCandidate;
                if (waitForWave && (waitingForWetStroke || jumpControls.GoHeld && jumpControls.Gears.JumpEligible))
                {
                    // Some stroke phases cannot carry their incoming tangent and curvature to the
                    // exact apex. Keep this edge for one stride, retrying only after physics advances.
                    if (!waitingForWave) waveRetryUntil = Time.time + Mathf.Clamp(Stride / pace, 0.55f, 1f);
                    lastWaveAttempt = Time.fixedTime;
                }
                else RejectRequestedJump();
                return;
            }

            jumpRequested = false;
            if (jumpControls.logEvents && waitingForWave)
                Debug.Log($"[PathRider] Dolphin launched after {Time.time - jumpRequestedAt:F2}s at a compatible stroke phase.", this);
            jump = runtime;
            jumpForceBlend = settings.forceBlendBL * length;
            blendingJumpHeave = followingJumpWave = false;
            recoveryDraftDuration = 0f;
            handingOver = false;
            rollLying = 0f;
            GetComponent<WebThrust>()?.DiscardMotion();
            bool hasHull = GetComponentsInChildren<Collider>().Any(c =>
                c != jumpCollider && c.enabled && !c.isTrigger && c.attachedRigidbody == body);
            if (!hasHull && Application.isPlaying)
            {
                if (jumpCollider == null)
                {
                    jumpCollider = gameObject.AddComponent<SphereCollider>();
                    jumpCollider.hideFlags = HideFlags.HideInInspector | HideFlags.DontSave;
                }
                jumpCollider.center = transform.InverseTransformPoint(shownChest);
                Vector3 scale = transform.lossyScale;
                jumpCollider.radius = 0.16f * length / Mathf.Max(1e-3f, Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                jump.SetContactCollider(jumpCollider);
            }
            SyncJumpBeat();
            ObserveJump(launch: true);
            if (Application.isPlaying && jumpSteps == null) jumpSteps = StartCoroutine(ObserveFixedSteps());

            Vector3 Physical(Vector3 shown) =>
                body.position + body.rotation * (Quaternion.Inverse(transform.rotation) * (shown - transform.position));

            void AddBehind(Transform segment)
            {
                float span = Vector3.Distance(last, segment.position);
                if (span < 1e-5f) return;
                tailReach += span;
                last = segment.position;
                pose.Add((-tailReach, Physical(last)));
            }
        }

        private void RejectRequestedJump()
        {
            jumpRequested = false;
            if (jumpControls != null && jumpControls.logEvents)
                Debug.Log($"[PathRider] Dolphin jump rejected: {LastJumpReject}.", this);
        }

        private void StepJump(float dt)
        {
            if (!JumpActive) return;
            if (UpdateJumpDiveBranch()) return;
            var left = brain.Rhythm.limbs[(int)LimbId.HL];
            var right = brain.Rhythm.limbs[(int)LimbId.HR];
            float drive = Mathf.Max(left.active && !left.parking ? left.drive : 0f, right.active && !right.parking ? right.drive : 0f);
            jump.Drive(dt, jumpControls != null ? jumpControls.Gears.Heading : Heading, drive);
        }

        private IEnumerator ObserveFixedSteps()
        {
            // WaitForFixedUpdate resumes after PhysX and collision callbacks, even if Unity runs
            // several fixed steps before rendering. No force producer can see a half-released tick.
            var afterPhysics = new WaitForFixedUpdate();
            while (JumpActive || blendingJumpHeave)
            {
                yield return afterPhysics;
                FinishJumpStep();
            }
            jumpSteps = null;
        }

        internal void FinishJumpStep()
        {
            if (!JumpActive)
            {
                if (blendingJumpHeave)
                {
                    AdvanceAfterJumpStep();
                    ObserveJump();
                }
                return;
            }
            if (!jump.WaterAvailable)
            {
                CancelJump();
                return;
            }
            bool finished = jump.Observe();
            wavePhase = jump.WavePhase;
            if (!finished)
            {
                UpdateJumpDiveBranch();
                SyncJumpBeat();
                ObserveJump();
                return;
            }

            PathPoint now = path.Present;
            if (jump.DiveRecovery) JoinJumpDive(now);
            recoveryWave = jump.Wave;
            jumpReleasedAt = path.ExactTravelled;
            recoverySwum = recoveryBlendDistance = recoverySeamFrom = 0.0;
            float releasePace = Mathf.Max(0f, Vector3.Dot(body.velocity, now.Ahead));
            recoveryRate = releasePace / recoveryWave.Stride;
            // The maximum second derivative of quintic ease is < 6. Size the transition at the
            // release pace so a changed draft (including late buoyancy enable) does not jerk the heave servo.
            recoveryBaselineLength = Mathf.Max(jumpForceBlend, Mathf.Max(Cruise, releasePace)
                * Mathf.Sqrt(6f * Mathf.Abs(RecoveryBaselineOffset) / RecoveryBaselineAccel));
            lastRecoveryChest = jump.Chest;
            recoverySeamLength = 0f;
            recoverySeam = Vector3.zero;
            blendingJumpHeave = followingJumpWave = true;
            if (jump.NeedsRecoverySeam) CarryRecoverySeam(now);
            SyncJumpBeat();
            centre = now.position - Vector3.up * (recoveryWave.Amplitude * Mathf.Cos(2f * Mathf.PI * wavePhase));
            centreFrame = now.Level;
            going = now.Ahead;
            offTrack = 0f;
            waveSize = animator.Fluke;
            waving = Mathf.Abs(rise * waveSize) > 1e-5f ? Mathf.Clamp01(recoveryWave.Amplitude / (rise * waveSize)) : 0f;
            lastPosition = body.position;
            lastShown = transform.position;
            jumpControls.ObserveJumpRelease();
            handingOver = true;
            yawWas = body.angularVelocity.y;
            GetComponent<WebThrust>()?.DiscardMotion();
            ObserveJump();
        }

        private bool UpdateJumpDiveBranch()
        {
            if (!JumpActive || jump.Stage < DolphinJumpStage.Reentry || jump.DiveRecovery || jumpControls == null)
                return false;
            var gears = jumpControls.Gears;
            bool held = jumpControls.DiveHeld || gears.JumpDiveHeld;
            bool tapped = gears.JumpDiveTapped;
            if (!held && !tapped) return false;
            if (!jump.TryBeginDiveRecovery()) return false;
            gears.BeginJumpRecoveryDive(descending: held);
            return true;
        }

        private void JoinJumpDive(PathPoint point)
        {
            if (dive == null || water == null) return;
            dive.Join(point.position.y - water.SurfaceY - middle,
                Mathf.Asin(Mathf.Clamp(point.Ahead.y, -1f, 1f)));
        }

        private void CancelJump()
        {
            jumpRequested = blendingJumpHeave = followingJumpWave = false;
            recoveryDraftDuration = 0f;
            if (jump == null) return;
            if (jump.Active)
            {
                jump.Stop(interrupted: true);
                path.ReplaceFuture(System.Array.Empty<PathPoint>());
            }
            GetComponent<WebThrust>()?.DiscardMotion();
            jump = null;
        }

        private void OnCollisionEnter(Collision contact) => jump?.CaptureContact(contact);
        private void OnCollisionStay(Collision contact) => jump?.CaptureContact(contact);

        private void SyncJumpBeat()
        {
            float phase = JumpFlukePhaseAt(Time.fixedTime);
            brain.Rhythm.FollowDolphinPhase(phase, JumpActive ? jump.PhaseRate : recoveryRate);
            animator.FollowDolphinPhase(phase);
        }

        internal float JumpFlukePhaseAt(float time) => Mathf.Repeat(JumpWavePhase + hipsCrest + hipsAlong / jump.Wave.Stride
            + (time - Time.fixedTime) * (JumpActive ? jump.PhaseRate : recoveryRate), 1f);

        private float JumpShownAt
        {
            get
            {
                if (JumpActive) return jump.ShownAt(Time.time, Time.fixedDeltaTime);
                if (!blendingJumpHeave || body.interpolation != RigidbodyInterpolation.Interpolate) return 0f;
                // Recovery records after physics; free swimming records the rendered chest.
                // Match their render stations before switching writers, or the rig
                // moves forward a tick through the remaining bend on the handoff frame.
                float lag = Mathf.Min(0f, Vector3.Dot(transform.position - body.position, path.Present.Ahead));
                return JoiningSurfaceAfterJump ? lag * (1f - RecoverySurfaceBlend) : lag;
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (!showJumpRibbonRoutes || path == null || (!JumpActive && !blendingJumpHeave)) return;
            float from = -path.PastLength, to = path.FutureLength;
            PathPoint before = path.Sample(from);
            Color saved = Gizmos.color;
            for (int i = 1; i <= 160; i++)
            {
                PathPoint next = path.Sample(Mathf.Lerp(from, to, i / 160f));
                Gizmos.color = new Color(0.43f, 0.92f, 0.90f, 0.85f);
                Gizmos.DrawLine(before.position, next.position);
                if ((i & 1) == 0)
                {
                    Gizmos.color = new Color(1f, 0.73f, 0.24f);
                    Gizmos.DrawLine(DolphinJumpPlanner.BasePosition(before), DolphinJumpPlanner.BasePosition(next));
                }
                before = next;
            }
            Gizmos.color = saved;
        }

        private void PrepareRecoveryHandoff()
        {
            // A dive/posture change can take back the limbs immediately (including a queued duck-dive kick).
            // The height transition is independent and keeps running through the next intent.
            var gears = jumpControls.Gears;
            if (followingJumpWave && gears.Gait == Gait.ProneTogether && JoiningSurfaceAfterJump
                && buoyancy != null && buoyancy.isActiveAndEnabled)
                BeginRecoveryDraft(Time.fixedDeltaTime);
            followingJumpWave &= gears.Gait == Gait.Dolphin && !gears.Diving && !(dive != null && dive.Under)
                && brain.Posture.Current == rolledTo && Standing <= 1e-3f;
            bool inPlace = PostureInPlace(gears);
            if (maneuvering && inPlace) Resume();
            if (brain.Posture.Current == rolledTo) return;
            if (inPlace) BeginRoll(Mathf.Max(0f, Vector3.Dot(body.velocity, Heading)));
            else BeginManeuver(jump.Chest, preserveHistory: true);
        }

        private float RecoveryHeaveEnd => Mathf.Max(jumpForceBlend, recoveryBaselineLength, (float)recoverySeamFrom + recoverySeamLength);
        private bool JoiningSurfaceAfterJump => SurfaceCurveSteering && !maneuvering && !rolling;

        // Steering can already earn travel while recovery still owns the pose and
        // lift. Release both on the same curve, not on the last recovery frame.
        private float RecoverySurfaceBlend => JumpActive ? 0f : blendingJumpHeave
            ? BlendAt((float)recoveryBlendDistance, RecoveryHeaveEnd).x : 1f;

        private float RecoveryHeaveWeight(float ordinary) =>
            Mathf.Lerp(1f, ordinary, BlendAt((float)recoveryBlendDistance, RecoveryHeaveEnd).x);

        private Vector2 ProneDraft(float dt, float bobShare, float bobShareRate)
        {
            float bob = ProneBob(dt, out float bobRate);
            return new Vector2(water.SurfaceY + SwimDip - proneDraftBL * BodyLength + bobShare * bob,
                (SwimControls?.SwimCurveDipRate ?? 0f) + bobShare * bobRate + bobShareRate * bob);
        }

        private void BeginRecoveryDraft(float dt)
        {
            // The chest can still be in the wave trough when W coasts out.
            // Connect its actual height and vertical speed to the prone draft,
            // instead of pulling the body up on the faster gait-drive fade.
            Vector2 draft = ProneDraft(dt, 0f, 0f);
            recoveryDraftOffset = new Vector2(SurfaceChestY - draft.x, body.velocity.y - draft.y);
            recoveryDraftAt = Time.fixedTime;
            recoveryDraftEntry = SwimControls.SurfaceEntryId;
            // The quintic's steepest slope is 1.875. A deeper trough gets a
            // longer approach instead of spending the same height in less time.
            recoveryDraftDuration = Mathf.Max(0.65f, 1.875f * Mathf.Abs(recoveryDraftOffset.x) / (0.26f * BodyLength));
        }

        private float RecoveryDraftHold(float k, float dt)
        {
            float elapsed = Time.fixedTime - recoveryDraftAt;
            float u = Mathf.Clamp01(elapsed / recoveryDraftDuration), v = 1f - u;
            Vector3 mix = BlendAt(elapsed, recoveryDraftDuration);
            // Carry incoming speed as a quintic tangent: zero offset at entry,
            // with both the tangent and its derivatives gone at the far end.
            float tangent = elapsed * v * v * v * (1f + 3f * u);
            float tangentRate = v * v * (1f + 2f * u - 15f * u * u);
            float tangentAccel = -12f * u * v * (3f - 5f * u) / recoveryDraftDuration;
            // The new kick clock may start at a different phase. Bring its
            // small bob in only as the old draft offset fades out.
            Vector2 target = ProneDraft(dt, mix.x, mix.y) + recoveryDraftOffset.x * new Vector2(1f - mix.x, -mix.y)
                + recoveryDraftOffset.y * new Vector2(tangent, tangentRate);
            float accel = -recoveryDraftOffset.x * mix.z + recoveryDraftOffset.y * tangentAccel;
            return LimitSurfaceHeave(accel + k * k * (target.x - SurfaceChestY)
                + 2f * holdDamping * k * (target.y - body.velocity.y));
        }

        // Advance the common height target at the physical seam even when the limbs have moved
        // on from Dolphin. A posture maneuver can own the path while the blend runs.
        private void AdvanceAfterJumpStep()
        {
            float w = Weight;
            Vector3 chest = jump.Chest;
            float actualStep = Vector3.Distance(chest, lastRecoveryChest);
            lastRecoveryChest = chest;
            bool surface = JoiningSurfaceAfterJump;
            // The tail still reads its stations from Past, even after the chest
            // starts recording ordinary surface samples. It needn't finish
            // travelling the old path before the chest can finish its blend.
            float settle = surface ? RecoveryHeaveEnd
                : Mathf.Max(RecoveryHeaveEnd, (float)recoverySeamFrom + recoverySeamLength + path.PastLength);
            if (water == null || actualStep > 0.5f || recoveryBlendDistance >= settle)
            {
                blendingJumpHeave = followingJumpWave = false;
                offTrack = 0f;
                return;
            }

            float dt = Mathf.Max(1e-4f, Time.fixedDeltaTime);
            // The height/force blend can finish at rest. Only actual travel can advance
            // the dolphin beat or be written to the spine's path.
            recoveryBlendDistance += Mathf.Max(actualStep, Cruise * dt);
            float cycles = actualStep / recoveryWave.Stride;
            recoverySwum += actualStep;
            wavePhase = recoveryWave.Phase(jumpReleasedAt + recoverySwum);
            recoveryRate = cycles / dt;
            if (followingJumpWave) SyncJumpBeat();
            waving = Mathf.MoveTowards(waving, Beating ? 1f : 0f, cycles / Mathf.Max(1e-3f, waveRamp));
            waveSize = Mathf.MoveTowards(waveSize, animator.Fluke, cycles / Mathf.Max(1e-3f, waveRamp));
            lastPosition = body.position;
            lastShown = transform.position;
            if (maneuvering) return;
            rollLying = 0f;
            float roll = rolling ? RollOn(actualStep, w, dt) : rolledOver;
            if (actualStep <= 1e-6f) return;

            PathPoint previous = path.Present;
            Vector3 heading = Vector3.RotateTowards(Flat(previous.Ahead).normalized, Heading,
                actualStep / Mathf.Max(0.01f, turnRadiusBL * BodyLength), 1f);
            PathPoint next = RecoveryPoint(0f, heading, chest, Mathf.Max(w, rollLying));
            if (surface)
            {
                float join = RecoverySurfaceBlend;
                Vector3 measured = body.position + shadows[shadows.Length - 1].position - transform.position;
                next.position = Vector3.Lerp(next.position, measured, join);
                Vector3 chord = next.position - previous.position;
                Quaternion frame = SurfaceFrame(SurfaceTravelTangent(next.position, chord), heading);
                next.frame = Quaternion.Slerp(next.frame, frame, join);
                next.weight = Mathf.Lerp(next.weight, 1f, join);
                next.surfacePose = join * SwimControls.SurfaceEntryShown;
                roll -= join * SwimControls.SwimCurveBankDeg;
            }
            next.frame *= Quaternion.AngleAxis(roll, Vector3.forward);
            next.roll = roll;
            path.MoveTo(next, preserveTurn: !surface || next.surfacePose < 1e-3f);
            centre = new Vector3(next.position.x, Middle(0f), next.position.z);
            centreFrame = Quaternion.LookRotation(heading);
            going = next.Ahead;
            rollVelocity = (next.position - previous.position) / dt;
        }

        private PathPoint RecoveryPoint(float ahead, Vector3 heading, Vector3 anchor, float weight,
            bool includeDive = true, bool includeSeam = true)
        {
            float distance = (float)recoveryBlendDistance + ahead;
            Vector3 baseline = RecoveryBaselineOffset * BlendAt(distance, recoveryBaselineLength);
            float cyclesAhead = ahead / recoveryWave.Stride;
            float phase = wavePhase + cyclesAhead;
            // Releasing W can give the feet back to the prone kick before the
            // recovery path is done. Its wave still runs on travelled distance;
            // substituting the new kick clock (and its full surface share) here
            // changes both pitch and heave at the same station in one tick.
            bool carryWave = followingJumpWave || JoiningSurfaceAfterJump;
            float livePhase = carryWave ? phase : Phase(Time.time) + cyclesAhead;
            float amplitude = rise * (carryWave ? waveSize * waving : WaveShare);
            Vector3 ordinary = WaveHeave(livePhase, amplitude) - WaveHeave(phase, recoveryWave.Amplitude);
            Vector3 height = baseline + BlendHeave(ordinary, BlendAt(distance, jumpForceBlend));
            if (includeDive && dive != null && dive.Under)
            {
                // DivePath starts from its level seam on the first ordinary tick. Let its own
                // curvature determine its onset; only the frozen jump baseline/wave need a blend.
                float slope = PathSlope(ahead);
                const float h = 0.02f;
                float bend = (PathSlope(ahead + h) - PathSlope(ahead - h)) / (2f * h) * Mathf.Sqrt(1f - slope * slope);
                height += new Vector3(dive.Height(ahead), slope, bend);
            }
            if (includeSeam) height += RecoverySeamAt((float)(recoveryBlendDistance - recoverySeamFrom) + ahead);
            return recoveryWave.Sample(phase, heading, anchor, weight, height);

            float PathSlope(float at)
            {
                float grade = dive.Slope(at);
                return grade / Mathf.Sqrt(1f + grade * grade); // dive samples use horizontal metres
            }
        }

        private Vector3 WaveHeave(float phase, float amplitude)
        {
            float angle = 2f * Mathf.PI * phase, k = 2f * Mathf.PI / recoveryWave.Stride;
            float height = amplitude * Mathf.Cos(angle);
            return new Vector3(height, -amplitude * k * Mathf.Sin(angle), -k * k * height);
        }

        private static Vector3 BlendHeave(Vector3 height, Vector3 blend) => new Vector3(blend.x * height.x,
            blend.x * height.y + blend.y * height.x, blend.x * height.z + 2f * blend.y * height.y + blend.z * height.x);

        // Carry the value, slope and bend to the live target, whether arriving from a terminal exit or a maneuver.
        private void CarryRecoverySeam(PathPoint at)
        {
            PathPoint goal = RecoveryPoint(0f, Flat(at.Ahead).normalized, at.position, at.weight, includeSeam: false);
            float height = at.position.y - goal.position.y;
            float slope = at.Ahead.y - goal.Ahead.y;
            float bend = Vector3.Cross(at.turn, at.Ahead).y - Vector3.Cross(goal.turn, goal.Ahead).y;
            recoverySeamFrom = recoveryBlendDistance;
            recoverySeamLength = Mathf.Max(recoveryBaselineLength, Mathf.Max(recoveryWave.Reach, 2f * Mathf.Abs(height)));
            // (a + b*s + c*s²/2) * (1 - s/L)^3 matches the seam and vanishes with its first two derivatives.
            float inv = 1f / recoverySeamLength, b = slope + 3f * height * inv;
            recoverySeam = new Vector3(height, b, bend + 6f * inv * (b - height * inv));
        }

        private float RecoveryBaselineOffset => water.SurfaceY + middle - recoveryWave.Baseline;

        // Quintic value and its first two derivatives in route metres.
        private static Vector3 BlendAt(float distance, float span)
        {
            float u = Mathf.Clamp01(distance / span), v = 1f - u;
            return new Vector3(u * u * u * (10f + u * (-15f + 6f * u)),
                30f * u * u * v * v / span, 60f * u * v * (1f - 2f * u) / (span * span));
        }

        private Vector3 RecoverySeamAt(float distance)
        {
            if (recoverySeam == Vector3.zero || distance >= recoverySeamLength) return Vector3.zero;
            float s = Mathf.Max(0f, distance), inv = 1f / recoverySeamLength, v = 1f - s * inv;
            float q = recoverySeam.x + s * (recoverySeam.y + 0.5f * s * recoverySeam.z);
            float slope = recoverySeam.y + s * recoverySeam.z;
            return new Vector3(q * v * v * v, v * v * (slope * v - 3f * q * inv),
                v * (recoverySeam.z * v * v - 6f * slope * v * inv + 6f * q * inv * inv));
        }

        private float RecoveryHold(float frequency)
        {
            PathPoint goal = RecoveryPoint(0f, Flat(path.Present.Ahead).normalized, jump.Chest, Weight, includeDive: false);
            bool diving = dive != null && dive.Under;
            // Spatial feed-forward follows the actual arc, including the ordinary dive's
            // descent. At rest the smoothly moving target is tracked by the damped hold.
            float speed = diving ? body.velocity.magnitude : Mathf.Max(0f, Vector3.Dot(body.velocity, goal.Ahead));
            float y = goal.position.y, yRate = goal.Ahead.y * speed;
            float yAccel = Vector3.Cross(goal.turn, goal.Ahead).y * speed * speed;
            if (diving)
            {
                y += dive.Height(0f);
                yRate += dive.ClimbRate; // Measured on the ordinary dive's horizontal clock.
            }
            return yAccel + frequency * frequency * (y - jump.Chest.y)
                + 2f * holdDamping * frequency * (yRate - body.velocity.y);
        }
    }

}
