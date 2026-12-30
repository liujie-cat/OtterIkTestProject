using UnityEngine;
using static UnityEngine.Mathf;

namespace OtterLocomotion
{
    // Optional second surface for the torso. Contacts and the rest of the world
    // always see the full displacement, including the wake.
    internal interface IWaveLayers
    {
        bool Background(Vector3 p, out float height);
    }

    internal struct HullWaves
    {
        bool valid;
        float swell, swellRate, ripple, rippleRate;
        internal float Rise => Clamp(swellRate, -.28f, .28f) * .83f;
        internal float Raw { get; private set; }

        internal float Sample(Water water, Vector3 a, Vector3 b)
        {
            Vector3 mid = (a + b) * .5f;
            Raw = .25f * (water.HeightAt(a) + 2f * water.HeightAt(mid) + water.HeightAt(b));
            if (!(water.Surface is IWaveLayers layers) || !layers.Background(a, out float front)
                || !layers.Background(mid, out float centre) || !layers.Background(b, out float aft))
            {
                valid = false;
                swellRate = rippleRate = 0f;
                return Raw;
            }

            float baseY = .25f * (front + 2f * centre + aft);
            // Filter only the wave residual. A ramp must not lag the body like a wave.
            float datum = water.Profile != null ? .25f * (water.Datum(a) + 2f * water.Datum(mid) + water.Datum(b)) : 0f;
            baseY -= datum;
            float local = Raw - datum;
            // Preserve the sustained lift of disturbed water. Only the smoother,
            // external component drives the vertical speed target.
            if (!valid)
            {
                valid = true;
                swell = baseY;
                ripple = local - baseY;
            }
            float dt = Time.fixedDeltaTime;
            swell = SmoothDamp(swell, baseY, ref swellRate, .065f, .7f, dt);
            ripple = SmoothDamp(ripple, local - baseY, ref rippleRate, .102f, 1f, dt);
            return datum + swell + ripple;
        }
    }

    // Once per physics tick. Mean velocity advects the body and its ribbon.
    // Only the difference across the hull should change its heading.
    internal struct HullFlow
    {
        internal Vector3 Drift { get; private set; }
        internal float TurnRate { get; private set; } // radians per second

        internal void Sample(Water water, Rigidbody body, float length, float dt)
        {
            Vector3 p = body.position;
            Vector3 forward = body.rotation * Vector3.forward;
            forward.y = 0;
            forward.Normalize();
            float arm = Max(.03f, .32f * length);
            Vector3 centre = water.CurrentAt(p);
            Vector3 bow = water.CurrentAt(p + arm * forward);
            Vector3 stern = water.CurrentAt(p - arm * forward);
            Drift = (bow + 2f * centre + stern) * .25f;

            float shear = Vector3.Dot(bow - stern, Vector3.Cross(Vector3.up, forward)) / (2f * arm);
            float submerged = InverseLerp(.24f, .6f, (water.Datum(p) - p.y) / length);
            float target = Clamp(.42f * shear, -.85f, .85f) * (1f - .75f * submerged);
            TurnRate = Lerp(TurnRate, target, 1f - Exp(-dt / .11f));
        }

        internal Vector3 Bend(Vector3 aim, float wallSupport, float paceBL)
        {
            // Shorter time to lookahead at higher speed. The ordinary planner
            // still owns bend limits, roll, paw assistance and wall contact.
            float lead = Clamp(.28f / Max(.25f, paceBL), .12f, .38f);
            float angle = TurnRate * Rad2Deg * lead * (1f - wallSupport);
            return Quaternion.AngleAxis(angle, Vector3.up) * aim;
        }
    }
}
