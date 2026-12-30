using System.Linq;
using OtterIK.Neo.Experiment;
using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>
    /// Rolls the spine as the brain has it: over onto the back or the belly as the swim path has it where each joint
    /// lies (PathRider.RollAt), so a roll goes down the body as it swims through it, the limb the allocation picks being
    /// the one on that side in the picture; and on top the tilt into the turn (the bank), so the side toward the turn
    /// sinks on the belly and on the back alike, strongest at the chest and carried on down to the hips. The limbs, set
    /// on the chest and hip bones, roll with them. A provider on the SpineComposer in place of the scene's
    /// ExpSpineRollFlipProvider; both for this Play.
    /// </summary>
    [DefaultExecutionOrder(160)]
    [DisallowMultipleComponent]
    public class PostureFlipSync : ExpSpinePoseProviderBase
    {
        const float CurveBankLimit = 28f;

        [Tooltip("Found on this object when empty.")]
        public OtterLocomotionBrain brain;
        [Tooltip("Found in the scene when empty.")]
        public SpineComposer composer;
        [Tooltip("Found on this object when empty.")]
        public PathRider track;
        [Tooltip("How much of the tilt each joint keeps of the one ahead of it, chest to hips.")]
        [Range(0f, 1f)] public float tiltDecay = 0.85f;
        [Tooltip("How soon the tilt follows the bank asked for (s).")]
        public float tiltTime = 0.025f;

        private ExpSpineRollFlipProvider replaced;
        private FloatingIdle idle;
        private bool added;
        // + = left side down
        private float tilt;

        private void Awake()
        {
            idle = GetComponent<FloatingIdle>();
            if (brain == null) brain = GetComponent<OtterLocomotionBrain>();
            if (composer == null)
                composer = FindObjectsByType<SpineComposer>(FindObjectsSortMode.None).FirstOrDefault(c => c.isActiveAndEnabled);
        }

        // the track may go on after this
        private void Start()
        {
            if (track == null) track = GetComponent<PathRider>();
            if (composer == null) return;
            replaced = composer.providers.OfType<ExpSpineRollFlipProvider>().FirstOrDefault(p => p != null && p.enabled);
            if (replaced != null) replaced.enabled = false;
            if (!composer.providers.Contains(this))
            {
                composer.providers.Add(this);
                added = true;
            }
        }

        private void OnDestroy()
        {
            if (added && composer != null) composer.providers.Remove(this);
            if (replaced != null) replaced.enabled = true;
        }

        // before the composer reads the providers in its LateUpdate
        private void Update()
        {
            if (brain == null) return;
            // A jump's transported frames already contain its geometric bank. Keep raw demand
            // suppressed until the route releases the whole ridden body, not merely the chest pose.
            // Keep the outgoing tilt through the gap between physics owners.
            // Evaluate fades it by station with the rest of the old pose.
            bool returningProne = track != null && track.CanJoinProneRibbon && brain.controls?.CanSteerProneSwim == true;
            if (returningProne || track != null && track.RibbonSteering && track.SurfaceBankAt(0) < 0.999f) return;
            bool pathOwnsBank = track != null && (track.HasJumpWave || track.SwimCurveBanked || track.TurnoverOwnsBank);
            float swim = pathOwnsBank ? 0f : track != null ? 1f - track.JumpPose : 1f;
            float wanted = pathOwnsBank ? 0f : track != null
                ? TurnBank(brain.Demand.bankTargetDeg, track.CurveYawCurvature,
                    track.CurveYawCurvatureLimit, track.CurveTurning)
                : -brain.Demand.bankTargetDeg;
            if (!pathOwnsBank && brain.controls != null && !(track && track.CarriesScoop)) wanted += brain.controls.PickupRoll;
            // The bank demand can change abruptly when a curve hands off to a
            // roll. Smooth only the added bank, never the travelled roll itself.
            float response = track != null && (track.OnPostureManeuver || brain.controls?.BackstrokeSteering == true)
                ? Mathf.Max(tiltTime, 0.10f) : tiltTime;
            tilt = Mathf.Lerp(tilt, swim * wanted, 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(1e-3f, response)));
        }

        /// <summary>Large path maneuvers bank from their measured signed curvature; ordinary turns retain demand banking.</summary>
        public static float TurnBank(float rawBankDeg, float signedYawCurvature, float curvatureLimit, bool curveTurn)
        {
            if (!curveTurn || !(curvatureLimit > 1e-5f)) return -rawBankDeg;
            return -CurveBankLimit * Mathf.Clamp(signedYawCurvature / curvatureLimit, -1f, 1f);
        }

        public override bool Evaluate(int index, SpineChainDefinition spine, Transform jointOrShadow, Quaternion bindLocalRot, out Quaternion targetLocalRot, out float weight)
        {
            targetLocalRot = bindLocalRot;
            weight = 0f;
            int n = composer != null && composer.decoupler != null ? composer.decoupler.shadowNodes.Count : 0;
            if (brain == null || index < 0 || index >= n) return false;
            bool followsPath = track != null && track.isActiveAndEnabled;
            weight = followsPath ? 1f - track.SurfaceBankAt(index) : 1f;
            if (weight <= 1e-5f) return false;
            float over = followsPath ? track.RollAt(index) : -brain.Posture.RollDeg;
            float bank = track != null && (track.HasJumpWave || track.TurnoverOwnsBank) ? 0f : tilt;
            float rock = idle != null ? idle.RollAt(index, n) : 0f;
            float tiltAtJoint = bank * Mathf.Pow(tiltDecay, n - 1 - index);
            if (followsPath) tiltAtJoint = track.BackstrokeBank(bank, tiltAtJoint, index, n);
            targetLocalRot = Quaternion.Euler(0f, 0f, over + tiltAtJoint + rock);
            return true;
        }
    }
}
