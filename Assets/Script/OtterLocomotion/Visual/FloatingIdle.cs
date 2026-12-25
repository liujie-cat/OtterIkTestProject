using OtterIK.Neo.Experiment;
using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>Visual-only breathing and rocking while the otter rests on its back.</summary>
    [DefaultExecutionOrder(380)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(OtterControls), typeof(Rigidbody))]
    public class FloatingIdle : ExpSpinePoseProviderBase
    {
        [SerializeField] private SpineComposer composer;
        [SerializeField, Min(0.5f)] private float breathSeconds = 3.8f;
        [SerializeField, Min(0f)] private float breathPitch = 5.5f;
        [SerializeField, Min(0f)] private float rockDegrees = 3.4f;
        [SerializeField, Min(0.2f)] private float nearNoticeRadiusBL = 0.85f;
        [SerializeField, Range(0f, 30f)] private float noticeDegrees = 14f;

        private OtterControls controls;
        private OtterLocomotionBrain brain;
        private Rigidbody body;
        private Buoyancy buoyancy;
        private PathRider track;
        private Water water;
        private float quietFor, blend, clock;
        private float notice, noticeYaw;
        private Vector3 noticeDirection;
        private bool added;

        public override bool Additive => true;
        internal bool Resting { get; private set; }
        internal float PoseWeight => Mathf.SmoothStep(0f, 1f, blend);

        private void Awake()
        {
            controls = GetComponent<OtterControls>();
            brain = GetComponent<OtterLocomotionBrain>();
            body = GetComponent<Rigidbody>();
            buoyancy = GetComponent<Buoyancy>();
            track = GetComponent<PathRider>();
            if (composer == null) composer = FindFirstObjectByType<SpineComposer>();
        }

        private void Start()
        {
            water = FindFirstObjectByType<Water>();
            if (composer == null || composer.providers.Contains(this)) return;
            composer.providers.Add(this);
            added = true;
        }

        private void OnDisable()
        {
            Resting = false;
            quietFor = blend = notice = noticeYaw = 0f;
            noticeDirection = Vector3.zero;
        }

        private void OnDestroy()
        {
            if (added && composer != null) composer.providers.Remove(this);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            quietFor = ParkedOnBack() ? quietFor + dt : 0f;
            Resting = quietFor >= 0.40f;
            blend = Mathf.MoveTowards(blend, Resting ? 1f : 0f, dt / (Resting ? 0.50f : 0.18f));
            if (PoseWeight > 0f) clock += dt;
            UpdateNotice(dt);
        }

        private bool ParkedOnBack()
        {
            if (brain == null || water == null || !controls.isActiveAndEnabled) return false;
            GearMachine gears = controls.Gears;
            if (gears.Gear != Gear.Park || gears.Upright || gears.Braking || gears.Diving || gears.Underwater
                || controls.GoHeld || controls.BackHeld || controls.DiveHeld || controls.HoldingBall || controls.SwimmingToBall
                || controls.DivePath.DivingOrSurfacing || brain.Posture.Current != Posture.Supine || brain.Posture.IsFlipping
                || track != null && (track.OnPostureManeuver || track.HasJumpWave))
                return false;
            float length = controls.BodyLength;
            Vector3 pace = body.velocity / length;
            // The rigidbody's pivot can sit well below the waterline on this rig.
            // Use the immersed hull when available instead of assuming a centred pivot.
            bool afloat = buoyancy != null && buoyancy.SupportingHeave
                ? buoyancy.Submerged is > 0.05f and < 0.98f
                : Mathf.Abs(water.Depth(body.position)) < 0.50f * length;
            return afloat
                && pace.x * pace.x + pace.z * pace.z < 0.12f * 0.12f && Mathf.Abs(pace.y) < 0.22f;
        }

        private float Breath(float lag)
        {
            float t = clock - lag;
            float angle = 2f * Mathf.PI * t / breathSeconds + 0.16f * Mathf.Sin(0.95f * t);
            return Mathf.Sin(angle) + 0.15f * Mathf.Sin(2f * angle - 0.6f);
        }

        internal float PawBreath => Breath(.38f);
        internal float HeadBreath => PoseWeight * 1.7f * Breath(0.22f);

        private void UpdateNotice(float dt)
        {
            float want = 0f;
            if (Resting && controls.TryIdlePointer(out Vector3 point))
            {
                Vector3 offset = Vector3.ProjectOnPlane(point - controls.GrabPoint, Vector3.up);
                float distance = offset.magnitude / controls.BodyLength;
                // At the exact centre the bearing is ambiguous, so keep the last
                // clear direction. Outside the near radius, keep a softer gaze.
                if (distance > 0.035f) noticeDirection = offset.normalized;
                if (noticeDirection != Vector3.zero)
                    want = Mathf.SmoothStep(1f, 0.65f, Mathf.InverseLerp(0.52f * nearNoticeRadiusBL, nearNoticeRadiusBL, distance));
            }
            notice = Mathf.MoveTowards(notice, want, dt / (want > notice ? 0.16f : 0.26f));
            if (notice <= 0f)
            {
                noticeDirection = Vector3.zero;
                noticeYaw = 0f;
            }
        }

        internal float NoticeWeight => PoseWeight * notice;
        internal float GlanceYaw(Vector3 lookDirection, float dt)
        {
            Vector3 forward = Vector3.ProjectOnPlane(lookDirection, Vector3.up);
            float bearing = Vector3.SignedAngle(forward, noticeDirection, Vector3.up);
            // Nearly opposite, either side is valid. Keep the current side so tiny
            // cursor or breathing movements across ±180° don't snap the head.
            if (Mathf.Abs(bearing) > 160f && Mathf.Abs(noticeYaw) > 0.5f)
                bearing = Mathf.Sign(noticeYaw) * Mathf.Abs(bearing);
            float target = noticeDegrees * Mathf.Clamp(bearing / 50f, -1f, 1f);
            noticeYaw = Mathf.Lerp(noticeYaw, target, 1f - Mathf.Exp(-12f * dt));
            return NoticeWeight * noticeYaw;
        }

        internal float RollAt(int index, int count)
        {
            if (!isActiveAndEnabled) return 0f;
            float along = (float)index / Mathf.Max(1, count - 1);
            float t = clock - 0.32f * (1f - along);
            return PoseWeight * rockDegrees * (0.68f * Mathf.Sin(0.77f * t) + 0.32f * Mathf.Sin(1.12f * t + 0.7f));
        }

        public override bool Evaluate(int index, SpineChainDefinition spine, Transform jointOrShadow,
            Quaternion bindLocalRot, out Quaternion targetLocalRot, out float weight)
        {
            int count = composer != null ? composer.Count : 0;
            weight = PoseWeight;
            float along = (float)index / Mathf.Max(1, count - 1);
            float pitch = Mathf.Lerp(-0.5f, 1f, along) * breathPitch * Breath(0.58f * (1f - along));
            targetLocalRot = Quaternion.AngleAxis(pitch, Vector3.right) * bindLocalRot;
            return count > 1 && weight > 1e-4f;
        }
    }
}
