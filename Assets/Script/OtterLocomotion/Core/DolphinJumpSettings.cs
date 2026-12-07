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

    /// <summary>Distances and limits used to plan one dolphin jump. Distances are in body lengths.</summary>
    [System.Serializable]
    public class DolphinJumpSettings
    {
        [Tooltip("Chest apex above the launch point (body lengths).")]
        public float apexHeightBL = 1.25f;
        [Tooltip("Expected launch-stage length (body lengths).")]
        public float launchLengthBL = 1.4f;
        [Tooltip("Expected airborne length after launch (body lengths).")]
        public float airborneLengthBL = 4f;
        [Tooltip("Downward chest tangent at water entry (degrees).")]
        public float reentryAngleDeg = 35f;
        [Tooltip("Depth traversed before recovery (body lengths).")]
        public float reentryDepthBL = 0.35f;
        [Tooltip("Length over which the path flattens after reentry (body lengths).")]
        public float recoveryLengthBL = 2.2f;
        [Tooltip("Tightest planner-generated bend radius (body lengths).")]
        public float minRadiusBL = 0.45f;
        [Tooltip("Maximum horizontal steering from the launch heading (degrees).")]
        public float steerAngleDeg = 22f;
        [Tooltip("Maximum accepted steering change per second (degrees).")]
        public float steerRateDeg = 30f;
        [Tooltip("Future distance left unchanged before steering begins (body lengths).")]
        public float steerLookAheadBL = 0.4f;
        [Tooltip("Required obstacle clearance (body lengths).")]
        public float clearanceBL = 0.2f;
        [Tooltip("Obstacle prediction distance (body lengths).")]
        public float collisionLookAheadBL = 2f;
        [Tooltip("Distance over which a contact frame correction is distributed (body lengths).")]
        public float contactFrameBlendBL = 0.8f;
        [Tooltip("Minimum collision connector length (body lengths).")]
        public float rejoinLengthBL = 1.8f;
        [Tooltip("Distance over which ordinary forces regain ownership (body lengths).")]
        public float forceBlendBL = 0.5f;

        internal DolphinJumpSettings Sanitized()
        {
            return new DolphinJumpSettings
            {
                apexHeightBL = Mathf.Max(0.01f, apexHeightBL),
                launchLengthBL = Mathf.Max(0.01f, launchLengthBL),
                airborneLengthBL = Mathf.Max(0.02f, airborneLengthBL),
                reentryAngleDeg = Mathf.Clamp(reentryAngleDeg, 1f, 80f),
                reentryDepthBL = Mathf.Max(0.01f, reentryDepthBL),
                recoveryLengthBL = Mathf.Max(0.05f, recoveryLengthBL),
                minRadiusBL = Mathf.Max(0.01f, minRadiusBL),
                steerAngleDeg = Mathf.Clamp(steerAngleDeg, 0f, 89f),
                steerRateDeg = Mathf.Max(0f, steerRateDeg),
                steerLookAheadBL = Mathf.Max(0f, steerLookAheadBL),
                clearanceBL = Mathf.Max(0f, clearanceBL),
                collisionLookAheadBL = Mathf.Max(0f, collisionLookAheadBL),
                contactFrameBlendBL = Mathf.Max(0.01f, contactFrameBlendBL),
                rejoinLengthBL = Mathf.Max(0.01f, rejoinLengthBL),
                forceBlendBL = Mathf.Max(0.01f, forceBlendBL),
            };
        }
    }
}
