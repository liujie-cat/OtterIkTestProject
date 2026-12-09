using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>Otter.html's distance-driven Base + Coil, without its depth guide or cruise bob.
    /// Distance and offsets are in body lengths; yaw and curvature use Unity's right-positive axes.</summary>
    public struct DolphinSwimCurve
    {
        public const float RadiusBL = 0.68f;
        public const float MaxBankDeg = 35f;
        const float CoilLengthBL = 2.55f;
        const float MaxStepBL = 0.02f;

        float yaw, coilAt, coilAmplitude;
        int side, coilSide;
        Vector3 offset;

        public float CurvatureBL { get; private set; }
        public float BankDeg { get; private set; }
        public Vector3 OffsetBL => offset;
        public Vector3 Heading => Direction(yaw);
        // Only an actual large-turn Coil asks for an oar. Use the bend being swum, so the
        // outside paw changes with the turn, not with a mouse crossing behind the body.
        internal float OutsidePaddle => coilSide == 0 ? 0f : -Mathf.Sign(CurvatureBL)
            * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.85f, Mathf.Abs(CurvatureBL) * RadiusBL));

        public void Seed(Vector3 heading, float curvatureBL, float bankDeg)
        {
            this = default;
            yaw = Mathf.Atan2(heading.x, heading.z);
            CurvatureBL = Mathf.Clamp(curvatureBL, -1f / RadiusBL, 1f / RadiusBL);
            BankDeg = Mathf.Clamp(bankDeg, -MaxBankDeg, MaxBankDeg);
        }

        /// <returns>The ribbon chord in body lengths, from the last point to the next. Its Y is only Coil.</returns>
        public Vector3 Step(Vector3 target, float distanceBL, float roomBL)
        {
            if (!(distanceBL > 0f)) return Vector3.zero;
            float aim = target.x * target.x + target.z * target.z > 1e-8f ? Mathf.Atan2(target.x, target.z) : yaw;
            int steps = Mathf.Max(1, Mathf.CeilToInt(distanceBL / MaxStepBL));
            float ds = distanceBL / steps;
            float turnAlpha = 1f - Mathf.Exp(-5.4f * ds), bankAlpha = 1f - Mathf.Exp(-5f * ds);
            Vector3 chord = -offset;
            for (int i = 0; i < steps; i++)
            {
                float error = Mathf.DeltaAngle(yaw * Mathf.Rad2Deg, aim * Mathf.Rad2Deg);
                float abs = Mathf.Abs(error);
                if (side == 0 && abs > 95f)
                    side = abs > 175f && Mathf.Abs(CurvatureBL) > 1e-4f ? Sign(CurvatureBL) : Sign(error);
                if (side != 0 && abs > 142f && side * error < 0f) error += side * 360f;
                if (abs < 50f) side = 0;

                if (coilSide == 0 && abs > 76f && roomBL > 1e-3f)
                {
                    coilSide = side != 0 ? side : Sign(error);
                    coilAmplitude = Mathf.Min(0.24f, roomBL);
                    coilAt = 0f;
                }
                if (coilSide != 0)
                {
                    coilAt += ds;
                    if (coilAt >= CoilLengthBL) coilSide = 0;
                }

                float wanted = Mathf.Clamp(3f * error * Mathf.Deg2Rad, -1f / RadiusBL, 1f / RadiusBL);
                CurvatureBL = Mathf.Lerp(CurvatureBL, wanted, turnAlpha);
                float dyaw = CurvatureBL * ds;
                chord += Direction(yaw + 0.5f * dyaw) * ds;
                yaw = Mathf.Repeat(yaw + dyaw + Mathf.PI, 2f * Mathf.PI) - Mathf.PI;
                BankDeg = Mathf.Lerp(BankDeg, MaxBankDeg * CurvatureBL * RadiusBL, bankAlpha);
            }

            offset = Vector3.zero;
            if (coilSide != 0)
            {
                float u = coilAt / CoilLengthBL, u2 = u * u;
                float ease = u2 * u2 * (35f + u * (-84f + u * (70f - 20f * u)));
                float sweep = (12f + 66f * ease) * Mathf.Deg2Rad;
                float envelope = Mathf.Sin(Mathf.PI * u);
                float bulge = coilAmplitude * envelope * envelope * envelope * envelope;
                Vector3 right = new Vector3(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw));
                offset = right * (coilSide * bulge * Mathf.Cos(sweep)) - Vector3.up * (bulge * Mathf.Sin(sweep));
            }
            return chord + offset;
        }

        static int Sign(float n) => n < 0f ? -1 : 1;
        static Vector3 Direction(float angle) => new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
    }
}
