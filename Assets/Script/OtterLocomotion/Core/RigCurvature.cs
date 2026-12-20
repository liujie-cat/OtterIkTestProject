using UnityEngine;

namespace OtterLocomotion
{
    public enum RigTurnMode { Off, Observe, Apply }

    [System.Serializable]
    public sealed class RigTurnSettings
    {
        public RigTurnMode mode = RigTurnMode.Apply;
        [Tooltip("One entry per interior joint, hips to chest. X = anatomical left, Y = right (degrees). A different chain needs its own profile.")]
        public Vector2[] bendDegrees = { new Vector2(26f, 26f), new Vector2(30f, 30f) };
        [Tooltip("Keep room for head lead, aim and the chest following a tangent ahead of its chord.")]
        [Range(0f, 0.6f)] public float poseReserve = 0.38f;
        [Tooltip("Share of the lateral bend kept free at full leg extension.")]
        [Range(0f, 0.5f)] public float reachReserve = 0.13f;
        [Tooltip("Additional share kept free from slow swim to sprint (0.6 to 2 body lengths/s).")]
        [Range(0f, 0.5f)] public float speedReserve = 0.12f;
        [Tooltip("Additional share kept free on the belly for the body wave.")]
        [Range(0f, 0.5f)] public float proneReserve = 0.07f;
    }

    /// <summary>Positive magnitudes in rad/m for world left and right. Missing data is distinct from zero bend.</summary>
    public readonly struct RigCurvature
    {
        public readonly Vector2 limit;
        public readonly int leftJoint, rightJoint;
        public bool Valid => leftJoint > 0 && rightJoint > 0;
        public float ForTurn(float yaw) => !Valid ? float.PositiveInfinity : yaw < 0f ? limit.x : limit.y;

        private RigCurvature(Vector2 limit, int left, int right)
        {
            this.limit = limit;
            leftJoint = left;
            rightJoint = right;
        }

        // The adjacent chords and their diagonal form a triangle. Its circumradius
        // is diagonal / (2 sin θ), with θ the deflection from straight, not the knee angle.
        public static float ChordLimit(float a, float b, float degrees)
        {
            if (!(a > 0f && b > 0f && degrees > 0f)) return 0f;
            float angle = Mathf.Min(90f, degrees) * Mathf.Deg2Rad;
            return 2f * Mathf.Sin(angle) / Mathf.Sqrt(a * a + b * b + 2f * a * b * Mathf.Cos(angle));
        }

        /// <summary>Lengths are in metres. Reach is filtered left/right hind extension (0 tucked, 1 extended).
        /// Pitch is the additive provider bend only, never the previous path's turn.</summary>
        public static RigCurvature Solve(RigTurnSettings settings, float[] lengths, float[] pitchDegrees,
            Vector2 reach, float speedBL, float supine)
        {
            var angles = settings?.bendDegrees;
            if (angles == null || lengths == null || angles.Length != lengths.Length - 1 ||
                pitchDegrees != null && pitchDegrees.Length != angles.Length) return default;

            float reserve = settings.poseReserve + settings.speedReserve * Mathf.InverseLerp(0.6f, 2f, speedBL)
                + settings.proneReserve * (1f - Mathf.Clamp01(supine));
            Vector2 budget = Vector2.one * (1f - reserve) - settings.reachReserve * reach;
            Vector2 best = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            int left = 0, right = 0;
            for (int i = 0; i < angles.Length; i++)
            {
                float a = lengths[i], b = lengths[i + 1];
                if (!(a > 1e-5f && b > 1e-5f)) continue;
                float pitch = pitchDegrees == null ? 0f : pitchDegrees[i];
                for (int side = 0; side < 2; side++)
                {
                    float angle = angles[i][side];
                    if (!(angle >= 0f && angle <= 90f)) return default;
                    // Pitch and lateral swing share the joint's cone. Twist about the chord consumes neither.
                    float available = Mathf.Sqrt(Mathf.Max(0f, angle * angle - pitch * pitch)) * Mathf.Clamp01(budget[side]);
                    float k = ChordLimit(a, b, available);
                    if (k >= best[side]) continue;
                    best[side] = k;
                    if (side == 0) left = i + 1;
                    else right = i + 1;
                }
            }
            // Anatomical left becomes world right when swimming on the back.
            return supine > 0.5f ? new RigCurvature(new Vector2(best.y, best.x), right, left)
                : new RigCurvature(best, left, right);
        }
    }
}
