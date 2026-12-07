using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace OtterLocomotion
{
    public partial class PathRider
    {
        private const float RecoveryBaselineAccel = 1.5f; // Desired maximum heave feed-forward from the baseline blend (m/s²).
        private OtterControls jumpControls;
        private DolphinJumpRuntime jump;
        private bool jumpRequested;
        private Coroutine jumpSteps;
        private SphereCollider jumpCollider;
        private bool followingJumpWave;
        private double jumpReleasedAt, recoverySwum;
        private float jumpForceBlend, recoveryRate, recoverySeamLength, recoveryBaselineLength;
        private DolphinJumpWave recoveryWave;
        private Vector3 lastRecoveryChest, recoverySeam;

        /// <summary>PathRider owns rigidbody translation through all four stages, including recovery.</summary>
        public bool JumpActive => jump != null && jump.Active;
        public bool JumpAirborne => JumpActive && jump.Stage == DolphinJumpStage.Airborne;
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

        private void OnControl(ControlEvent e)
        {
            if (e.kind == ControlEventKind.Jump && !JumpActive) jumpRequested = true;
        }

        private void StartRequestedJump()
        {
            if (!jumpRequested) return;
            jumpRequested = false;
            if (JumpActive || jumpControls == null || !jumpControls.isActiveAndEnabled || brain == null || water == null
                || !recording || path == null || OnPostureManeuver || Standing > 1e-3f
                || jumpControls.Gears.Gait != Gait.Dolphin || jumpControls.Gears.Underwater || jumpControls.Gears.Braking
                || (dive != null && (dive.Under || dive.DivingOrSurfacing || dive.Weight > 1e-3f)))
                return;

            DolphinJumpSettings settings = (jumpControls.dolphinJump ?? new DolphinJumpSettings()).Sanitized(out bool adjusted);
            if (adjusted) Debug.LogWarning("[PathRider] Invalid dolphin jump settings were clamped for this jump.", this);
            float length = BodyLength;
            Vector3 shownChest = shadows[shadows.Length - 1].position;
            Vector3 chestFromBody = Quaternion.Inverse(transform.rotation) * (shownChest - transform.position);
            Vector3 chest = body.position + body.rotation * chestFromBody;
            if (chest.y + (settings.apexHeightBL - settings.clearanceBL) * length <= water.SurfaceY)
            {
                Debug.LogWarning("[PathRider] Dolphin jump apex does not clear the water at this launch point.", this);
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
            bool frozenHeight = (body.constraints & RigidbodyConstraints.FreezePositionY) != 0;
            var wave = new DolphinJumpWave(path.ExactTravelled, wavePhase, Stride, frozenHeight ? 0f : rise * waveSize * waving,
                frozenHeight ? chest.y : water.SurfaceY + middle, reach, animator.Fluke);
            float pace = Mathf.Clamp(Vector3.Dot(body.velocity, path.Present.Ahead), Cruise,
                Mathf.Max(Cruise, jumpControls.gears.sprintSpeedBL * length));
            // Faster takeoff stretches the derived approach, not the apex control.
            float reachScale = 1f + 0.18f * Mathf.Clamp01(pace / Cruise - 1f);
            var runtime = new DolphinJumpRuntime(body, path, water, settings, length, chestFromBody,
                headReach, tailReach, pace, reachScale, wave, pose);
            if (!runtime.TryBegin()) return;

            jump = runtime;
            jumpForceBlend = settings.forceBlendBL * length;
            followingJumpWave = false;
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

        private void StepJump(float dt)
        {
            if (!JumpActive) return;
            var left = brain.Rhythm.limbs[(int)LimbId.HL];
            var right = brain.Rhythm.limbs[(int)LimbId.HR];
            float drive = Mathf.Max(left.active && !left.parking ? left.drive : 0f, right.active && !right.parking ? right.drive : 0f);
            jump.Drive(dt, jumpControls != null ? jumpControls.Gears.BodyHeading : Heading, drive);
        }

        private IEnumerator ObserveFixedSteps()
        {
            // WaitForFixedUpdate resumes after PhysX and collision callbacks, even if Unity runs
            // several fixed steps before rendering. No force producer can see a half-released tick.
            var afterPhysics = new WaitForFixedUpdate();
            while (JumpActive || followingJumpWave)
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
                if (followingJumpWave) AdvanceAfterJumpStep();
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
                SyncJumpBeat();
                return;
            }

            PathPoint now = path.Present;
            recoveryWave = jump.Wave;
            jumpReleasedAt = path.ExactTravelled;
            recoverySwum = 0.0;
            float releasePace = Mathf.Max(0f, Vector3.Dot(body.velocity, now.Ahead));
            recoveryRate = releasePace / recoveryWave.Stride;
            // The maximum second derivative of quintic ease is < 6. Size the transition at the
            // release pace so a changed draft (including late buoyancy enable) does not jerk the heave servo.
            recoveryBaselineLength = Mathf.Max(jumpForceBlend, Mathf.Max(Cruise, releasePace)
                * Mathf.Sqrt(6f * Mathf.Abs(RecoveryBaselineOffset) / RecoveryBaselineAccel));
            lastRecoveryChest = jump.Chest;
            recoverySeamLength = 0f;
            recoverySeam = Vector3.zero;
            if (jump.ReleasedInPlace)
            {
                PathPoint wave = recoveryWave.Sample(wavePhase, Flat(now.Ahead).normalized,
                    lastRecoveryChest, recoveryWave.Amplitude, now.weight);
                float height = lastRecoveryChest.y - wave.position.y;
                float slope = now.Ahead.y - wave.Ahead.y;
                float bend = Vector3.Cross(now.turn, now.Ahead).y - Vector3.Cross(wave.turn, wave.Ahead).y;
                recoverySeamLength = Mathf.Max(recoveryWave.Reach, 2f * Mathf.Abs(height));
                // (a + b*s + c*s²/2) * (1 - s/L)^3 matches height, slope and bend at release
                // and vanishes with its first two derivatives on the ordinary wave.
                float inv = 1f / recoverySeamLength;
                float b = slope + 3f * height * inv;
                recoverySeam = new Vector3(height, b, bend + 6f * inv * (b - height * inv));
            }
            followingJumpWave = true;
            SyncJumpBeat();
            centre = now.position - Vector3.up * (recoveryWave.Amplitude * Mathf.Cos(2f * Mathf.PI * wavePhase));
            centreFrame = now.Level;
            going = now.Ahead;
            offTrack = 0f;
            waveSize = animator.Fluke;
            waving = Mathf.Abs(rise * waveSize) > 1e-5f ? Mathf.Clamp01(recoveryWave.Amplitude / (rise * waveSize)) : 0f;
            lastPosition = body.position;
            lastShown = transform.position;
            handingOver = true;
            yawWas = body.angularVelocity.y;
            GetComponent<WebThrust>()?.DiscardMotion();
        }

        private void CancelJump()
        {
            jumpRequested = followingJumpWave = false;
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

        private float JumpShownAt => JumpActive ? jump.ShownAt(Time.time, Time.fixedDeltaTime)
            : followingJumpWave && body.interpolation == RigidbodyInterpolation.Interpolate
                ? Mathf.Min(0f, Vector3.Dot(transform.position - body.position, path.Present.Ahead)) : 0f;

        // The old geometry remains history. Both the ordinary heave servo and the spine use this wave,
        // advanced after each ordinary solver step rather than from a render-timed fluke sample.
        private void AdvanceAfterJumpStep()
        {
            float w = Weight;
            Vector3 chest = jump.Chest;
            float actualStep = Vector3.Distance(chest, lastRecoveryChest);
            lastRecoveryChest = chest;
            // Keep the common wave through the force and baseline blends, and until the tail has passed any off-wave seam.
            float settle = Mathf.Max(recoveryBaselineLength, recoverySeamLength + path.PastLength);
            if (water == null || actualStep > 0.5f || recoverySwum >= settle || brain.Posture.Current != rolledTo
                || Standing > 1e-3f || dive != null && (dive.Under || dive.DivingOrSurfacing) || w <= 1e-3f)
            {
                followingJumpWave = false;
                return;
            }

            float dt = Mathf.Max(1e-4f, Time.fixedDeltaTime);
            float cycles = actualStep / recoveryWave.Stride;
            recoverySwum += actualStep;
            wavePhase = recoveryWave.Phase(jumpReleasedAt + recoverySwum);
            recoveryRate = cycles / dt;
            SyncJumpBeat();
            waving = Mathf.MoveTowards(waving, Beating ? 1f : 0f, cycles / Mathf.Max(1e-3f, waveRamp));
            waveSize = Mathf.MoveTowards(waveSize, animator.Fluke, cycles / Mathf.Max(1e-3f, waveRamp));
            lastPosition = body.position;
            lastShown = transform.position;
            if (actualStep <= 1e-6f) return;

            PathPoint previous = path.Present;
            Vector3 heading = Vector3.RotateTowards(Flat(previous.Ahead).normalized, Heading,
                actualStep / Mathf.Max(0.01f, turnRadiusBL * BodyLength), 1f);
            PathPoint next = RecoveryPoint(0f, heading, chest, w);
            path.MoveTo(next, preserveTurn: true);
            centre = new Vector3(next.position.x, water.SurfaceY + middle, next.position.z);
            centreFrame = Quaternion.LookRotation(heading);
            going = next.Ahead;
            rollVelocity = (next.position - previous.position) / dt;
        }

        private PathPoint RecoveryPoint(float ahead, Vector3 heading, Vector3 anchor, float weight)
        {
            float distance = (float)recoverySwum + ahead;
            Vector3 amplitude = (rise * waveSize * waving - recoveryWave.Amplitude) * BlendAt(distance, jumpForceBlend);
            Vector3 baseline = RecoveryBaselineOffset * BlendAt(distance, recoveryBaselineLength);
            return recoveryWave.Sample(wavePhase + ahead / recoveryWave.Stride, heading, anchor,
                recoveryWave.Amplitude + amplitude.x, weight, amplitude.y, amplitude.z, RecoverySeamAt(distance) + baseline);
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
            PathPoint goal = RecoveryPoint(0f, Flat(path.Present.Ahead).normalized, jump.Chest, Weight);
            float speed = Mathf.Max(0f, Vector3.Dot(body.velocity, goal.Ahead));
            float yRate = goal.Ahead.y * speed;
            float yAccel = Vector3.Cross(goal.turn, goal.Ahead).y * speed * speed;
            return yAccel + frequency * frequency * (goal.position.y - jump.Chest.y)
                + 2f * holdDamping * frequency * (yRate - body.velocity.y);
        }
    }

}
