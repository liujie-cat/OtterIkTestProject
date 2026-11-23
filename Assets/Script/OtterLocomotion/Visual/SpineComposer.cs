using System.Collections.Generic;
using OtterIK.Neo.Experiment;
using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>
    /// Lays the spine's shadows (SpineDecouplerWithShadows), hips (0) to chest, as its providers ask. Each joint turns
    /// (yaw and pitch) by the providers' turns averaged by their weights, the additive ones' (Additive) on top, and
    /// rolls by the largest roll any of them asks for, so a flip is not watered down by the others' level spine. Then
    /// from the chest back each joint eases toward its own turn blended with the joint ahead's (flexibility), and its
    /// roll likewise, so the chest leads and the hips follow it round, the body twisting as it rolls over; each shadow
    /// sits off the one ahead by its segment turned with that one, so the spine keeps its length.
    /// </summary>
    [DisallowMultipleComponent]
    public class SpineComposer : MonoBehaviour
    {
        [Tooltip("The spine's shadows it lays.")]
        public SpineDecouplerWithShadows decoupler;
        [Tooltip("What is asked of each joint; the locomotion's own providers add themselves for the Play.")]
        public List<ExpSpinePoseProviderBase> providers = new List<ExpSpinePoseProviderBase>();

        [Header("Turn (yaw and pitch)")]
        [Tooltip("How far each joint takes the turn of the one ahead of it rather than its own (0 = its own, 1 = the chest's all the way back).")]
        [Range(0f, 1f)] public float flexibility = 0.6f;
        [Tooltip("How long a joint takes to come halfway to its turn (s).")]
        [Range(0.01f, 1f)] public float dampingHalfLife = 0.12f;

        [Header("Roll")]
        [Tooltip("How far each joint takes the roll of the one ahead of it rather than its own: how far the twist lags down the body as it rolls over.")]
        [Range(0f, 1f)] public float rollFlexibility = 0.6f;
        [Tooltip("How long a joint takes to come halfway to its roll (s): the roll's weight.")]
        [Range(0.01f, 1f)] public float rollDampingHalfLife = 0.12f;

        private Quaternion[] turn = new Quaternion[0], turnTarget = new Quaternion[0];
        private float[] roll = new float[0], rollTarget = new float[0];
        // each shadow's offset from the one ahead of it, taken in the world at the start and kept in that one's frame:
        // the body starts square to the world
        private Vector3[] segment = new Vector3[0];

        // after SpineDecouplerWithShadows has made the shadows in Awake
        private void Start()
        {
            if (decoupler == null || decoupler.shadowNodes.Count == 0) return;
            List<Transform> shadows = decoupler.shadowNodes;
            int n = shadows.Count;
            turn = new Quaternion[n];
            turnTarget = new Quaternion[n];
            roll = new float[n];
            rollTarget = new float[n];
            segment = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                turn[i] = Quaternion.identity;
                if (i < n - 1) segment[i] = shadows[i].position - shadows[i + 1].position;
            }
        }

        private void LateUpdate()
        {
            int n = segment.Length;
            if (n == 0 || decoupler == null || decoupler.shadowNodes.Count != n) return;
            List<Transform> shadows = decoupler.shadowNodes;
            for (int i = 0; i < n; i++) Blend(i, shadows[i], out turnTarget[i], out rollTarget[i]);

            float dt = Time.deltaTime;
            float turnAlpha = 1f - Mathf.Exp(-0.693f * dt / dampingHalfLife);
            float rollAlpha = 1f - Mathf.Exp(-0.693f * dt / rollDampingHalfLife);
            for (int i = n - 1; i >= 0; i--)
            {
                Quaternion turnTo = turnTarget[i];
                float rollTo = rollTarget[i];
                if (i < n - 1)
                {
                    turnTo = Quaternion.Slerp(turnTo, turn[i + 1], flexibility);
                    rollTo = Mathf.LerpAngle(rollTo, roll[i + 1], rollFlexibility);
                }
                turn[i] = Quaternion.Slerp(turn[i], turnTo, turnAlpha);
                roll[i] = Mathf.LerpAngle(roll[i], rollTo, rollAlpha);

                shadows[i].localRotation = turn[i] * Quaternion.Euler(0f, 0f, roll[i]);
                if (i < n - 1) shadows[i].position = shadows[i + 1].position + shadows[i + 1].rotation * segment[i];
            }
        }

        // what the providers ask of a joint: its turn and its roll (deg)
        private void Blend(int index, Transform shadow, out Quaternion turnTo, out float rollTo)
        {
            Vector3 sum = Vector3.zero, additive = Vector3.zero;
            float weightSum = 0f;
            rollTo = 0f;
            for (int p = 0; p < providers.Count; p++)
            {
                ExpSpinePoseProviderBase provider = providers[p];
                if (provider == null || !provider.isActiveAndEnabled) continue;
                if (!provider.Evaluate(index, null, shadow, Quaternion.identity, out Quaternion target, out float w)) continue;
                float weight = Mathf.Clamp01(w * provider.globalWeight);
                if (weight <= 1e-5f) continue;

                Vector3 euler = target.eulerAngles;
                float r = Normalize180(euler.z);
                if (Mathf.Abs(r) > Mathf.Abs(rollTo)) rollTo = r;

                // one that only rolls the joint does not water the others' turns down
                Quaternion yawPitch = Quaternion.Euler(euler.x, euler.y, 0f);
                if (Quaternion.Angle(Quaternion.identity, yawPitch) <= 0.1f) continue;
                yawPitch.ToAngleAxis(out float angle, out Vector3 axis);
                if (angle > 180f) angle -= 360f;
                Vector3 v = axis.normalized * (angle * Mathf.Deg2Rad) * weight;
                if (provider.Additive)
                {
                    additive += v;
                    continue;
                }
                sum += v;
                weightSum += weight;
            }

            if (weightSum > 1e-6f)
            {
                Vector3 mean = sum / weightSum * Mathf.Clamp01(weightSum) + additive;
                turnTo = Quaternion.AngleAxis(mean.magnitude * Mathf.Rad2Deg, mean.normalized);
            }
            else if (additive.sqrMagnitude > 1e-12f)
                turnTo = Quaternion.AngleAxis(additive.magnitude * Mathf.Rad2Deg, additive.normalized);
            else
                turnTo = Quaternion.identity;
        }

        private static float Normalize180(float deg)
        {
            deg %= 360f;
            if (deg > 180f) deg -= 360f;
            if (deg < -180f) deg += 360f;
            return deg;
        }
    }
}
