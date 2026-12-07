using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>The four curve-owned parts of a dolphin jump, in travel order.</summary>
    public enum DolphinJumpStage
    {
        Launch,
        Airborne,
        Reentry,
        Recovery,
    }

    /// <summary>Distances and limits used to plan one dolphin jump. Distances are in body lengths.
    /// Height is the controller's inspector control; the other values are retained for scripted tuning.</summary>
    [System.Serializable]
    public class DolphinJumpSettings
    {
        [Tooltip("Chest apex above the launch point (body lengths).")]
        [Range(0.45f, 3f)] public float apexHeightBL = 1.25f;
        [HideInInspector, Tooltip("Preferred launch-stage length (body lengths). May extend to meet apex and curvature.")]
        public float launchLengthBL = 1.4f;
        [HideInInspector, Tooltip("Preferred airborne length after launch (body lengths). May extend to meet apex and curvature.")]
        public float airborneLengthBL = 4f;
        [HideInInspector, Tooltip("Downward chest tangent at water entry (degrees).")]
        public float reentryAngleDeg = 35f;
        [HideInInspector, Tooltip("Depth traversed before recovery (body lengths).")]
        public float reentryDepthBL = 0.35f;
        [HideInInspector, Tooltip("Length over which the path flattens after reentry (body lengths).")]
        public float recoveryLengthBL = 2.2f;
        [HideInInspector, Tooltip("Tightest planner-generated bend radius (body lengths).")]
        public float minRadiusBL = 0.45f;
        [HideInInspector, Tooltip("Maximum horizontal steering from the launch heading (degrees).")]
        public float steerAngleDeg = 22f;
        [HideInInspector, Tooltip("Maximum accepted steering change per second (degrees).")]
        public float steerRateDeg = 30f;
        [HideInInspector, Tooltip("Future distance left unchanged before steering begins (body lengths).")]
        public float steerLookAheadBL = 0.4f;
        [HideInInspector, Tooltip("Required obstacle clearance (body lengths).")]
        public float clearanceBL = 0.2f;
        [HideInInspector, Tooltip("Obstacle prediction distance (body lengths).")]
        public float collisionLookAheadBL = 2f;
        [HideInInspector, Tooltip("Distance over which a contact frame correction is distributed (body lengths).")]
        public float contactFrameBlendBL = 0.8f;
        [HideInInspector, Tooltip("Minimum collision connector length (body lengths).")]
        public float rejoinLengthBL = 1.8f;
        [HideInInspector, Tooltip("Distance for wet strokes to return during reentry and ordinary wave hold to blend after release (body lengths).")]
        public float forceBlendBL = 0.5f;

        private static readonly DolphinJumpSettings Defaults = new DolphinJumpSettings();

        internal DolphinJumpSettings Sanitized() => Sanitized(out _);

        internal DolphinJumpSettings Sanitized(out bool adjusted)
        {
            bool changed = false;
            var snapshot = new DolphinJumpSettings
            {
                apexHeightBL = Bound(apexHeightBL, Defaults.apexHeightBL, 0.01f),
                launchLengthBL = Bound(launchLengthBL, Defaults.launchLengthBL, 0.01f),
                airborneLengthBL = Bound(airborneLengthBL, Defaults.airborneLengthBL, 0.02f),
                reentryAngleDeg = Bound(reentryAngleDeg, Defaults.reentryAngleDeg, 1f, 80f),
                reentryDepthBL = Bound(reentryDepthBL, Defaults.reentryDepthBL, 0.01f),
                recoveryLengthBL = Bound(recoveryLengthBL, Defaults.recoveryLengthBL, 0.05f),
                minRadiusBL = Bound(minRadiusBL, Defaults.minRadiusBL, 0.01f),
                steerAngleDeg = Bound(steerAngleDeg, Defaults.steerAngleDeg, 0f, 89f),
                steerRateDeg = Bound(steerRateDeg, Defaults.steerRateDeg, 0f),
                steerLookAheadBL = Bound(steerLookAheadBL, Defaults.steerLookAheadBL, 0f),
                clearanceBL = Bound(clearanceBL, Defaults.clearanceBL, 0f),
                collisionLookAheadBL = Bound(collisionLookAheadBL, Defaults.collisionLookAheadBL, 0f),
                contactFrameBlendBL = Bound(contactFrameBlendBL, Defaults.contactFrameBlendBL, 0.01f),
                rejoinLengthBL = Bound(rejoinLengthBL, Defaults.rejoinLengthBL, 0.01f),
                forceBlendBL = Bound(forceBlendBL, Defaults.forceBlendBL, 0.01f),
            };
            adjusted = changed;
            return snapshot;

            float Bound(float value, float fallback, float min, float max = float.PositiveInfinity)
            {
                float safe = float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, min, max);
                changed |= value != safe;
                return safe;
            }
        }
    }
}
