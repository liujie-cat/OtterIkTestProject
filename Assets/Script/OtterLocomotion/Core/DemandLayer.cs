using System;
using UnityEngine;

namespace OtterLocomotion
{
    [Serializable]
    public class DemandSettings
    {
        [Header("Heading -> yaw rate target")]
        [Tooltip("r* = gain * heading error (1/s), then limited.")]
        public float headingGain = 5f;
        [Tooltip("Yaw rate limit when turning in place (deg/s).")]
        public float pivotYawRateMax = 150f;
        [Tooltip("Yaw rate limit at yawRateRefSpeedBL (body lengths/s) and above (deg/s).")]
        public float cruiseYawRateMax = 180f;
        public float yawRateRefSpeedBL = 0.5f;

        [Header("Yaw rate -> yaw moment")]
        [Tooltip("M = I * gain * (r* - r) + angular drag feedforward (1/s).")]
        public float yawRateGain = 8f;

        [Header("Speed -> surge force")]
        [Tooltip("Speed (body lengths/s) the hind kicks hold at full stroke strength on the back, on the belly, and beating as the dolphin wave's fluke (WebThrust). The stroke strength asked for is the speed target's share of it: kicks grow with the speed wanted, not with the push missing, since a web's push grows with the square of its speed through the water and a slow body gets far more from the same kick.")]
        public float supineKickSpeedBL = 1.6f;
        public float proneKickSpeedBL = 2.1f;
        public float dolphinKickSpeedBL = 2.7f;
        [Tooltip("Time constant (s) for the physical kick model to change between gaits, matching the visible leg/fluke blend instead of changing thrust in one physics step.")]
        public float kickTransitionTime = 0.3f;
        [Tooltip("Kicks for u* + gain * (u* - u): how much harder or lighter the speed error makes them.")]
        public float speedGain = 1.5f;
        [Tooltip("How fast a lasting speed error trims the kicks while holding a steady speed on a straight course (1/s). A kick's push grows faster than its strength, beat and size together, so the kicks alone settle off the target at part strength.")]
        public float speedTrimRate = 2f;
        [Tooltip("Largest trim, as a share of the full-stroke speed, and the yaw rate target (deg/s) beyond which the trim holds still: turning costs speed of its own.")]
        public float speedTrimMax = 0.3f;
        public float speedTrimYawRate = 30f;
        [Tooltip("How fast the speed target may rise (body lengths/s^2).")]
        public float speedRiseRateBL = 2f;
        [Tooltip("How fast it falls (body lengths/s^2), shifting down. Slower than the water slows the body, so easing down glides rather than brakes.")]
        public float speedFallRateBL = 0.4f;

        [Header("Sideslip")]
        [Tooltip("Lateral force = m * (u r* - gain * sway): centripetal for the commanded turn plus sideslip damping (1/s).")]
        public float swayGain = 3f;

        [Header("Bank")]
        [Tooltip("Bank (deg) the fastest, tightest turns lean toward: the side on the inside of the turn sinks, the shoulder on the belly, the other one on the back.")]
        public float fullBankDeg = 35f;
        [Tooltip("Turning acceleration u r* (body lengths/s^2) that banks the body three quarters of the way there. It grows with the speed and with how tight the turn is; the water carries the body's weight, so unlike a plane's bank it is not measured against gravity.")]
        public float bankAccelBL = 2f;
        [Tooltip("Extra bank per deg/s of commanded yaw rate when turning in place, fading out by yawRateRefSpeedBL.")]
        public float pivotBankPerYawRate = 0.05f;
    }

    /// <summary>
    /// Intent + measured state -> what the body needs: yaw rate, speed, and the surge/sway force and yaw moment that
    /// would produce them. Pure function of its inputs plus three bits of memory (slewed speed target, kick trim and
    /// the kicks it was learned for, last turn direction).
    /// </summary>
    public sealed class DemandLayer
    {
        private LocomotionDemand demand;
        private float speedTarget;
        /// <summary>Kick trim as a share of the full-stroke speed, and the full-stroke speed it was learned for.</summary>
        private float trim, trimKickSpeed;
        private float effectiveKickSpeed;
        private bool hasKickSpeed;
        private int turnSign;

        public LocomotionDemand Current => demand;

        public void Reset(in BodyState body)
        {
            demand = default;
            speedTarget = Mathf.Max(0f, body.surge);
            trim = 0f;
            trimKickSpeed = 0f;
            effectiveKickSpeed = 0f;
            hasKickSpeed = false;
            turnSign = 0;
        }

        internal float SteeringError(float headingDeg, Vector3 aim)
        {
            float error = Mathf.DeltaAngle(headingDeg, Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg);
            return Mathf.Abs(error) > 170f && turnSign != 0 && Mathf.Sign(error) != turnSign ? error + 360f * turnSign : error;
        }

        /// <param name="speedRiseRate">Posture's limit on how fast the speed target rises (m/s^2), on top of the settings'.
        /// The settings' speeds are in body lengths per second (p.bodyLength).</param>
        /// <param name="kickSpeed">Gait's speed at full stroke strength (m/s).</param>
        /// <param name="fullStroke">Surge force (N) that asks the kicking limbs for full stroke strength.</param>
        public LocomotionDemand Step(DemandSettings s, in LocomotionIntent intent, in BodyState body, in BodyParameters p,
            float speedRiseRate, float kickSpeed, float fullStroke, float dt, float? curveYawRate = null, float? curveBank = null,
            ForepawTurn? swimSteering = null, RigCurvature rig = default)
        {
            // heading -> yaw rate target; near-reversals keep the direction already chosen instead of dithering
            float headingTarget = Mathf.Atan2(intent.heading.x, intent.heading.z) * Mathf.Rad2Deg;
            float error = SteeringError(body.headingDeg, intent.heading);
            if (Mathf.Abs(error) > 1f) turnSign = error > 0f ? 1 : -1;
            float u = Mathf.Max(0f, body.surge);
            float speed01 = Mathf.Clamp01(u / Mathf.Max(1e-3f, s.yawRateRefSpeedBL * p.bodyLength));
            float rLimit = Mathf.Lerp(s.pivotYawRateMax, s.cruiseYawRateMax, speed01);
            float rTarget = curveYawRate ?? Mathf.Clamp(s.headingGain * error, -rLimit, rLimit);
            if (curveYawRate.HasValue) rLimit = Mathf.Max(rLimit, Mathf.Abs(rTarget));
            if (swimSteering.HasValue && !curveYawRate.HasValue)
            {
                var steer = swimSteering.Value;
                float pace = u / Mathf.Max(1e-3f, p.bodyLength);
                float travel = Mathf.SmoothStep(0f, 1f, pace / 0.4f);
                // Keep the existing pivot when barely moving; once swimming, limit heading change per body length.
                float maxYaw = steer.Limit(error) * pace * Mathf.Rad2Deg;
                float ribbonYaw = steer.Response * error * pace;
                rTarget = Mathf.Lerp(rTarget, Mathf.Clamp(ribbonYaw, -maxYaw, maxYaw), travel);
                rLimit = Mathf.Lerp(rLimit, maxYaw, travel);
                float fraction = maxYaw > 1e-3f ? Mathf.Clamp(rTarget / maxYaw, -1f, 1f) : 0f;
                curveBank = Mathf.Lerp(Mathf.Clamp(s.pivotBankPerYawRate * rTarget, -s.fullBankDeg, s.fullBankDeg),
                    steer.BankLimit * fraction, travel);
            }

            else if (rig.Valid && !curveYawRate.HasValue)
            {
                // Alternate backstroke uses a yaw demand, not the distance-driven ribbon.
                // Preserve the pivot at rest, then convert rad/m to deg/s at measured surge.
                float pace = u / Mathf.Max(1e-3f, p.bodyLength);
                float pivot = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 1.35f, pace));
                float cap = rig.ForTurn(error) * u * Mathf.Rad2Deg;
                // CarryHeadingTurn rotates the history with the root for the pivot share.
                // That rotation does not bend the spine, even with almost no forward travel.
                rLimit = Mathf.Min(rLimit, cap + pivot * s.pivotYawRateMax);
                rTarget = Mathf.Clamp(rTarget, -rLimit, rLimit);
            }

            // speed target: requested, slewed; never push forward while deliberately slowing
            float requested = intent.requestedSpeed;
            bool slowing = requested < speedTarget - 1e-4f;
            float rate = slowing ? s.speedFallRateBL * p.bodyLength : Mathf.Min(s.speedRiseRateBL * p.bodyLength, speedRiseRate);
            speedTarget = Mathf.MoveTowards(speedTarget, requested, rate * dt);
            // easing down, the target never waits above the body: one already slower kicks for the new target at once
            if (slowing) speedTarget = Mathf.Max(requested, Mathf.Min(speedTarget, Mathf.Max(0f, body.surge)));
            if (!hasKickSpeed || s.kickTransitionTime <= 0f) effectiveKickSpeed = kickSpeed;
            else effectiveKickSpeed = Mathf.Lerp(effectiveKickSpeed, kickSpeed,
                1f - Mathf.Exp(-Mathf.Max(0f, dt) / Mathf.Max(1e-3f, s.kickTransitionTime)));
            hasKickSpeed = true;
            kickSpeed = Mathf.Max(1e-3f, effectiveKickSpeed);
            float lag = speedTarget - body.surge;
            // a trim learned for one posture's kicks means nothing for another's; and kicks already at full strength
            // can't be trimmed harder, the trim would only wind up and overshoot once they can
            bool full = lag > 0f && speedTarget + s.speedGain * lag + trim * kickSpeed >= kickSpeed;
            if (requested <= 0f || Mathf.Abs(kickSpeed - trimKickSpeed) > 1e-4f) trim = 0f;
            else if (!slowing && !full && speedTarget >= requested - 1e-4f && Mathf.Abs(rTarget) < s.speedTrimYawRate)
                trim = Mathf.Clamp(trim + s.speedTrimRate * lag / kickSpeed * dt, -s.speedTrimMax, s.speedTrimMax);
            trimKickSpeed = kickSpeed;
            float kick = speedTarget + s.speedGain * lag + trim * kickSpeed;
            // the kicks only drive: the water slows the body, and the controls' brake when asked
            float surgeForce = slowing || requested <= 0f ? 0f : Mathf.Max(0f, fullStroke * kick / kickSpeed);

            // yaw moment toward the yaw rate target, plus what the water's angular drag will take away
            float rateErrorRad = (rTarget - body.yawRate) * Mathf.Deg2Rad;
            float yawMoment = p.yawInertia * s.yawRateGain * rateErrorRad + p.angularLinearDrag * body.yawRate * Mathf.Deg2Rad;

            // lateral: centripetal force for the commanded turn, and damping of any sideslip
            float lateralAccel = u * rTarget * Mathf.Deg2Rad;
            float swayForce = p.mass * (lateralAccel - s.swayGain * body.sway);

            // bank into the turn, deeper the faster and tighter it is, plus a little when pivoting in place
            float bankAccel = Mathf.Max(1e-3f, s.bankAccelBL * p.bodyLength);
            float bank = s.fullBankDeg * (float)System.Math.Tanh(lateralAccel / bankAccel)
                       + s.pivotBankPerYawRate * rTarget * (1f - speed01);

            demand = new LocomotionDemand
            {
                headingTargetDeg = body.headingDeg + error,
                headingErrorDeg = error,
                yawRateTarget = rTarget,
                yawRateLimit = rLimit,
                speedTarget = speedTarget,
                requestedSpeed = requested,
                surgeForce = surgeForce,
                swayForce = swayForce,
                yawMoment = yawMoment,
                bankTargetDeg = curveBank ?? Mathf.Clamp(bank, -s.fullBankDeg, s.fullBankDeg),
            };
            return demand;
        }
    }
}
