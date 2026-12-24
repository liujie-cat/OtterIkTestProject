using System;
using System.Linq;
using OtterIK.Neo.Experiment;
using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>Kick packets for poses outside path steering. PathRider already drives
    /// the spine from stroke phase, the dive arc and the backstroke pelvic rock.</summary>
    [DefaultExecutionOrder(310)]
    [DisallowMultipleComponent]
    public class SpineKickWave : MonoBehaviour
    {
        [Tooltip("Found on this object when empty.")]
        public LimbStrokeAnimator animator;
        [Tooltip("Found in the scene when empty.")]
        public SpineComposer composer;
        [Header("Kicking: a wave packet with each push")]
        public bool pulseKicks = true;
        [Tooltip("Packet strength (share of the packet provider's full amplitude) at the lightest push and at full drive.")]
        [Range(0f, 1f)] public float lightPulse = 0.6f;
        [Range(0f, 1f)] public float fullPulse = 1f;
        [Tooltip("Packet length as a share of the time until the next push (1 = each packet runs into the next).")]
        public float pulseLength = 0.8f;
        [Tooltip("Packet strength on the back, as a share of that on the belly.")]
        [Range(0f, 1f)] public float supinePulse = 0f;
        [Header("Fluke")]
        [Tooltip("Leaving the dolphin wave or coming up, kicks send packets again once the body is this far off the track (PathRider.Weight).")]
        [Range(0f, 1f)] public float pulsesOff = 0.5f;
        private ExpSpineKickWavePacketProvider packet;
        private OtterLocomotionBrain brain;
        private PathRider track;
        private Periscope periscope;
        private bool started;

        /// <summary>A wave packet has been sent down the spine.</summary>
        public event Action Pulsed;

        private void Awake()
        {
            if (animator == null) animator = GetComponent<LimbStrokeAnimator>();
            if (composer == null)
                composer = FindObjectsByType<SpineComposer>(FindObjectsSortMode.None).FirstOrDefault(c => c.isActiveAndEnabled);
        }

        private void Start()
        {
            if (composer == null) return;
            packet = composer.providers.OfType<ExpSpineKickWavePacketProvider>().FirstOrDefault(p => p != null);
            track = GetComponent<PathRider>();
            periscope = GetComponent<Periscope>();
            started = true;
            Listen(true);
        }

        private void OnEnable()
        {
            if (started) Listen(true);
        }

        private void Listen(bool on)
        {
            var b = animator != null ? animator.brain : null;
            if (brain != null) brain.Rhythm.PowerStarted -= OnPush;
            brain = on ? b : null;
            if (brain != null) brain.Rhythm.PowerStarted += OnPush;
        }

        // A hind push starts: a packet down the spine that lasts until the next push, of either foot when they take turns
        private void OnPush(LimbId limb, LimbStroke st)
        {
            if (!pulseKicks || packet == null || OtterRig.IsFore(limb) || st.parking || st.drive <= 0f) return;
            if (animator == null || !animator.isActiveAndEnabled || brain.Intent.gait == Gait.Dolphin) return;
            if ((track != null && track.isActiveAndEnabled ? track.Weight : animator.Fluke) >= pulsesOff) return;
            if (track?.FollowingCurve == true || brain.controls?.DivePath.Under == true) return;
            float standing = periscope != null && periscope.isActiveAndEnabled ? (periscope.Up ? 1f : periscope.Weight) : 0f;
            float strength = Mathf.Lerp(lightPulse, fullPulse, st.drive) * Mathf.Lerp(1f, supinePulse, brain.Posture.SupineFraction) * (1f - standing);
            if (strength <= 1e-3f) return;
            float interval = (brain.Rhythm.HindTogether ? 1f : 0.5f) / Mathf.Max(0.1f, st.rate);
            packet.TriggerKick(strength, Mathf.Clamp(interval * pulseLength, 0.15f, 1.2f));
            Pulsed?.Invoke();
        }

        private void OnDisable() => Listen(false);
    }
}
