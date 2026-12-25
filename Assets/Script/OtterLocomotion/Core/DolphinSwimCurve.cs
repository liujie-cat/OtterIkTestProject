using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>Otter-Ribbon-Final's turn law, in body lengths and degrees.</summary>
    public readonly struct ForepawTurn
    {
        readonly float pace, assist, load, gain;
        readonly RigCurvature rig;
        readonly float metresPerBL;
        readonly bool backstroke;

        public ForepawTurn(float paceBL, float effectivePaddle, float pawLoad, float assistGain,
            RigCurvature rig = default, float metresPerBL = 1f, bool backstroke = false)
        {
            this.rig = rig;
            this.metresPerBL = metresPerBL;
            this.backstroke = backstroke;
            pace = Mathf.Max(0f, paceBL);
            load = Mathf.Clamp01(pawLoad);
            assist = Mathf.Clamp01(effectivePaddle) * (1f - load);
            gain = Mathf.Clamp(assistGain, 0f, 1.8f);
        }

        // On the back, alternating hind kicks steer without waiting for a forepaw catch.
        public float CurvatureLimit => backstroke ? 1f / (0.4f + 0.08f * pace) : 1f / (0.85f + 0.2f * pace) + gain * assist;
        public float Limit(float yaw) => rig.Valid ? Mathf.Min(CurvatureLimit, rig.ForTurn(yaw) * metresPerBL) : CurvatureLimit;
        public float Response => backstroke ? 3.5f : 1.6f + gain * assist;
        public float BankLimit => backstroke ? 16f : 35f + 15f * load - 7f * assist;
    }

    // The ribbon is shared by both gaits and depths. Retarget its drive without
    // restarting the route or its blend velocity, even on a rapid reversal.
    internal struct SwimTrajectoryHandoff
    {
        private const float EntryTime = 0.24f;
        private const float Response = 19f;
        private float age, drive, rate;
        private float paceDrive, paceRate;
        internal float Drive => drive;
        internal float PaceDrive => paceDrive;
        internal float Rate => rate;
        internal float EntryProgress => Mathf.Clamp01(age / EntryTime);
        internal float Entry => Blend(EntryProgress);

        internal void Begin()
        {
            age = rate = paceRate = 0f;
        }

        internal void Step(bool dolphin, float dt, bool changingDepth = false)
        {
            age = Mathf.Min(EntryTime, age + dt);
            // Travel can stay on the curve across a gait change. Only Dolphin
            // adds the travelling wave to the rig.
            Approach(ref drive, ref rate, dolphin, dt);
            Approach(ref paceDrive, ref paceRate, dolphin || changingDepth, dt);
        }

        private static void Approach(ref float drive, ref float rate, bool active, float dt)
        {
            float target = active ? 1f : 0f;
            float error = drive - target, slope = rate + Response * error;
            float decay = Mathf.Exp(-Response * dt);
            drive = Mathf.Clamp01(target + (error + slope * dt) * decay);
            rate = (rate - Response * slope * dt) * decay;
            if (Mathf.Abs(drive - target) < 1e-4f && Mathf.Abs(rate) < 0.002f)
            {
                drive = target;
                rate = 0f;
            }
        }

        private static float Blend(float u) => u * u * u * (10f + u * (-15f + 6f * u));

        // Reconcile an inherited offset and slope; both are zero at the end.
        internal static float Carry(float value, float rate, float u, float duration = EntryTime)
        {
            float left = 1f - u;
            return left * left * (value * (1f + 2f * u) + rate * duration * u);
        }

        internal static float CarryRate(float value, float rate, float u)
            => (1f - u) * ((1f - 3f * u) * rate - 6f * u * value / EntryTime);
    }

    /// <summary>Otter.html's distance-driven Base + Coil, without its depth guide or cruise bob.
    /// Distance and offsets are in body lengths; yaw and curvature use Unity's right-positive axes.</summary>
    public struct DolphinSwimCurve
    {
        const float CoilLengthBL = 2.55f;
        const float MaxStepBL = 0.02f;

        float yaw, coilAt, coilAmplitude;
        int side, coilSide;
        Vector3 offset;

        public float CurvatureBL { get; private set; }
        public float BankDeg { get; private set; }
        public Vector3 OffsetBL => offset;
        public Vector3 Heading => Direction(yaw);

        // Use the solver's locked side near a reversal to select the same outside paw.
        internal float SteeringError(Vector3 target)
        {
            if (target.sqrMagnitude <= 1e-8f) return 0f;
            float e = Mathf.DeltaAngle(yaw * Mathf.Rad2Deg, Mathf.Atan2(target.x, target.z) * Mathf.Rad2Deg);
            return side != 0 && Mathf.Abs(e) > 142f && side * e < 0f ? e + side * 360f : e;
        }

        public void Seed(Vector3 heading, float curvatureBL, float bankDeg)
        {
            this = default;
            yaw = Mathf.Atan2(heading.x, heading.z);
            CurvatureBL = Mathf.Clamp(curvatureBL, -2.98f, 2.98f);
            BankDeg = Mathf.Clamp(bankDeg, -50f, 50f);
        }

        internal void TurnAtContact(Vector3 target, float weight, float dt)
        {
            if (target == Vector3.zero) return;
            float error = SteeringError(target);
            float turn = Mathf.Clamp(error * 5f, -120f, 120f) * weight * dt;
            yaw += turn * Mathf.Deg2Rad;
            // Pivot an unfinished coil with the swimmer. Rotating its offset in
            // Step would otherwise turn the pivot into a sideways impulse.
            offset = Quaternion.AngleAxis(turn, Vector3.up) * offset;
            float ease = 1f - Mathf.Exp(-10f * weight * dt);
            CurvatureBL = Mathf.Lerp(CurvatureBL, 0f, ease);
            BankDeg = Mathf.Lerp(BankDeg, 0f, ease);
        }

        /// <returns>The ribbon chord in body lengths, from the last point to the next. Its Y is only Coil.</returns>
        public Vector3 Step(Vector3 target, float distanceBL, float roomBL, ForepawTurn steering = default)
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

                // Choose the anatomical side after locking the direction of a near reversal.
                float limit = steering.Limit(error);
                float wanted = Mathf.Clamp(steering.Response * error * Mathf.Deg2Rad, -limit, limit);
                // Integrate the exponential response over the substep. Using the end
                // curvature for the whole step makes yaw jump when the substep count changes.
                float dyaw = wanted * ds + (CurvatureBL - wanted) * turnAlpha / 5.4f;
                CurvatureBL = Mathf.Lerp(CurvatureBL, wanted, turnAlpha);
                chord += Direction(yaw + 0.5f * dyaw) * ds;
                yaw = Mathf.Repeat(yaw + dyaw + Mathf.PI, 2f * Mathf.PI) - Mathf.PI;
                float bankLimit = steering.Limit(CurvatureBL);
                BankDeg = Mathf.Lerp(BankDeg, steering.BankLimit * Mathf.Clamp(CurvatureBL / Mathf.Max(1e-5f, bankLimit), -1f, 1f), bankAlpha);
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
