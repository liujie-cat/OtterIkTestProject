using System.Linq;
using UnityEngine;

namespace OtterLocomotion
{
    public partial class PathRider
    {
        [Header("Dolphin jump")]
        public DolphinJumpSettings dolphinJump = new DolphinJumpSettings();

        private OtterControls jumpControls;
        private DolphinJumpRuntime jump;
        private bool jumpRequested;
        private SphereCollider jumpCollider;
        private bool followingJumpWave;
        private float jumpReleasedAt, jumpForceBlend;
        private DolphinJumpWave recoveryWave;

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
        internal float JumpStreamline => JumpPose * (1f - JumpWaterWeight);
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

            DolphinJumpSettings settings = (dolphinJump ?? new DolphinJumpSettings()).Sanitized(out bool adjusted);
            if (adjusted) Debug.LogWarning("[PathRider] Invalid dolphin jump settings were clamped for this jump.", this);
            float length = BodyLength;
            if (path.Present.position.y + (settings.apexHeightBL - settings.clearanceBL) * length <= water.SurfaceY)
            {
                Debug.LogWarning("[PathRider] Dolphin jump apex does not clear the water at this launch point.", this);
                return;
            }
            Vector3 chest = shadows[shadows.Length - 1].position;
            Vector3 chestFromBody = Quaternion.Inverse(transform.rotation) * (chest - transform.position);
            Transform head = OtterRig.FindActiveBone(transform, OtterRig.Head);
            var tail = OtterRig.TailBones(transform);
            float headReach = head == null ? 0.23f * length : Vector3.Distance(head.position, chest);
            float tailReach = tail.Count == 0 ? length : Mathf.Max(length, Vector3.Distance(tail[tail.Count - 1].position, chest));
            float reach = Mathf.Max(settings.recoveryLengthBL * length, tailReach + settings.forceBlendBL * length);
            bool frozenHeight = (body.constraints & RigidbodyConstraints.FreezePositionY) != 0;
            var wave = new DolphinJumpWave(path.ExactTravelled, wavePhase, Stride, frozenHeight ? 0f : rise * waveSize * waving,
                frozenHeight ? chest.y : water.SurfaceY + middle, reach, animator.Fluke);
            float pace = Mathf.Clamp(Vector3.Dot(body.velocity, path.Present.Ahead), Cruise,
                Mathf.Max(Cruise, jumpControls.gears.sprintSpeedBL * length));
            var runtime = new DolphinJumpRuntime(body, path, water, settings, length, chestFromBody, headReach, tailReach, pace, wave);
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
                jumpCollider.center = transform.InverseTransformPoint(chest);
                Vector3 scale = transform.lossyScale;
                jumpCollider.radius = 0.16f * length / Mathf.Max(1e-3f, Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                jump.SetContactCollider(jumpCollider);
            }
            SyncJumpBeat();
        }

        private void StepJump(float dt)
        {
            FinishJumpStep();
            if (JumpActive) jump.Drive(dt, jumpControls.Gears.BodyHeading);
        }

        internal void FinishJumpStep()
        {
            if (!JumpActive) return;
            bool finished = jump.Observe();
            wavePhase = jump.WavePhase;
            SyncJumpBeat();
            if (!finished) return;

            PathPoint now = path.Present;
            recoveryWave = jump.Wave;
            jumpReleasedAt = path.Travelled;
            followingJumpWave = true;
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
        }

        private void CancelJump()
        {
            jumpRequested = followingJumpWave = false;
            if (jump == null) return;
            if (jump.Active)
            {
                jump.Stop();
                path.ReplaceFuture(System.Array.Empty<PathPoint>());
            }
            jump = null;
        }

        private void OnCollisionEnter(Collision contact) => jump?.CaptureContact(contact);
        private void OnCollisionStay(Collision contact) => jump?.CaptureContact(contact);

        // Submerged water forces can fade in without ever sharing authority over the route's pace.
        internal void BalanceJumpForce(Vector3 force)
        {
            if (JumpActive) body.AddForce(-force, ForceMode.Force);
        }

        internal void SetJumpBuoyancyState(bool on) => jump.SetBuoyancyState(on);

        private void SyncJumpBeat()
        {
            float phase = jump.WavePhase + hipsCrest + hipsAlong / jump.Wave.Stride;
            brain.Rhythm.FollowDolphinPhase(phase, jump.PhaseRate);
            animator.FollowDolphinPhase(phase);
        }

        internal float JumpFlukePhaseAt(float time) => Mathf.Repeat(jump.WavePhase + hipsCrest + hipsAlong / jump.Wave.Stride
            + (time - Time.fixedTime) * jump.PhaseRate, 1f);

        private float JumpShownAt => JumpActive ? jump.ShownAt(Time.time, Time.fixedDeltaTime)
            : followingJumpWave && body.interpolation == RigidbodyInterpolation.Interpolate
                ? Mathf.Min(0f, Vector3.Dot(transform.position - body.position, path.Present.Ahead)) : 0f;

        // Once the route has handed back force ownership, the old geometry remains history while the ordinary
        // dolphin wave is sampled from the same phase, height and analytic frame at the seam.
        private bool RecordAfterJump(float w, Vector3 shownChest, float actualStep, float dt, bool fresh)
        {
            if (!followingJumpWave) return false;
            if (fresh || path.Travelled - jumpReleasedAt >= path.PastLength || brain.Posture.Current != rolledTo
                || Standing > 1e-3f || dive != null && dive.Under || w <= 1e-3f)
            {
                followingJumpWave = false;
                return false;
            }

            float cycles = actualStep / recoveryWave.Stride;
            wavePhase = Mathf.Repeat(wavePhase + cycles, 1f);
            waving = Mathf.MoveTowards(waving, Beating ? 1f : 0f, cycles / Mathf.Max(1e-3f, waveRamp));
            waveSize = Mathf.MoveTowards(waveSize, animator.Fluke, cycles / Mathf.Max(1e-3f, waveRamp));
            if (actualStep <= 1e-6f) return true;

            PathPoint previous = path.Present;
            float blend = Mathf.SmoothStep(0f, 1f, (path.Travelled - jumpReleasedAt) / jumpForceBlend);
            float amplitude = Mathf.Lerp(recoveryWave.Amplitude, rise * waveSize * waving, blend);
            Vector3 heading = Vector3.RotateTowards(Flat(previous.Ahead).normalized, Heading,
                actualStep / Mathf.Max(0.01f, turnRadiusBL * BodyLength), 1f);
            Vector3 chest = body.position + body.rotation * (Quaternion.Inverse(transform.rotation) * (shownChest - transform.position));
            PathPoint next = recoveryWave.Sample(wavePhase, heading, chest, amplitude, w);
            path.MoveTo(next, preserveTurn: true);
            centre = next.position - Vector3.up * (amplitude * Mathf.Cos(2f * Mathf.PI * wavePhase));
            centreFrame = Quaternion.LookRotation(heading);
            going = next.Ahead;
            rollVelocity = (next.position - previous.position) / dt;
            return true;
        }
    }

}
