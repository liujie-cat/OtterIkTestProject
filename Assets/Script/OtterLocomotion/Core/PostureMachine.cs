using System;
using UnityEngine;

namespace OtterLocomotion
{
    [Serializable]
    public class PostureSettings
    {
        [Tooltip("How fast the speed target may rise on the back (body lengths/s^2); on the belly the demand layer's own limit holds.")]
        public float supineRiseRateBL = 0.6f;
    }

    /// <summary>
    /// Prone/supine posture: the controls' gear asks for one (on the back parked and swimming slowly, on the belly
    /// cruising and sprinting) and the body rolls over to it, over the side it is turning toward. How far over it is
    /// comes from the body as it rolls (Roll, while Tracked); with nothing rolling it, a roll is over at once.
    /// </summary>
    public sealed class PostureMachine
    {
        /// <summary>The posture being held, or rolled toward while IsFlipping.</summary>
        public Posture Current { get; private set; }
        /// <summary>0..1 how far over toward the current posture the body is; 1 when settled.</summary>
        public float FlipProgress { get; private set; } = 1f;
        /// <summary>Which way the body lies when on its back: +1 = rolled over the right side (roll +180).</summary>
        public int RollSide { get; private set; } = 1;
        public string LastReason { get; private set; } = "initial";
        public bool IsFlipping => FlipProgress < 1f;
        /// <summary>Whether something sets how far over the body is (Roll) as it rolls.</summary>
        public bool Tracked { get; set; }

        /// <summary>0 = fully prone, 1 = fully supine, smooth through a roll.</summary>
        public float SupineFraction => Current == Posture.Supine ? FlipProgress : 1f - FlipProgress;

        /// <summary>Nominal body roll (degrees, + = right side down): 0 prone, ±180 supine.</summary>
        public float RollDeg => RollSide * 180f * SupineFraction;

        /// <summary>(new posture, reason) whenever a roll starts.</summary>
        public event Action<Posture, string> Changed;

        public void Reset(Posture initial)
        {
            Current = initial;
            FlipProgress = 1f;
            RollSide = 1;
            LastReason = "initial";
        }

        /// <param name="reason">Why it is asked for, for the log.</param>
        public void Step(Posture wanted, string reason, float yawRateDemand)
        {
            if (wanted != Current) Begin(wanted, reason, yawRateDemand);
            if (!Tracked) FlipProgress = 1f;
        }

        /// <summary>Where the body is in its roll over (deg, as RollDeg: + = right side down, ±180 on the back).</summary>
        public void Roll(float deg)
        {
            float supine = 0.5f * (1f - Mathf.Cos(deg * Mathf.Deg2Rad));
            FlipProgress = Mathf.Clamp01(Current == Posture.Supine ? supine : 1f - supine);
            RollSide = Mathf.DeltaAngle(0f, deg) < 0f ? -1 : 1;
        }

        private void Begin(Posture target, string reason, float yawRateDemand)
        {
            if (IsFlipping)
            {
                // reverse mid-roll: unwind the way it came, so the roll angle stays continuous
                FlipProgress = 1f - FlipProgress;
            }
            else
            {
                FlipProgress = 0f;
                // roll over the side the body is turning toward, like banking deeper into the turn
                if (target == Posture.Supine) RollSide = yawRateDemand < -1f ? -1 : 1;
            }
            Current = target;
            LastReason = reason;
            Changed?.Invoke(target, reason);
        }
    }
}
