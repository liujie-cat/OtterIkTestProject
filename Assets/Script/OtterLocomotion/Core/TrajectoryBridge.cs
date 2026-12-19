using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>
    /// A quintic boundary match in one caller-chosen domain (seconds or metres).
    /// Values are local offsets; rates and bends are derivatives in that same domain.
    /// This curve does not advance a clock, select a gait or write a Rigidbody.
    /// </summary>
    internal readonly struct TrajectoryBridge
    {
        readonly float span;
        readonly Vector3 a, b, c, d, e, f;

        internal TrajectoryBridge(float span, Vector3 value, Vector3 rate, Vector3 bend,
            Vector3 end, Vector3 endRate, Vector3 endBend)
        {
            this.span = span;
            a = value;
            b = span * rate;
            c = (0.5f * span * span) * bend;
            Vector3 offset = end - a - b - c;
            Vector3 slope = span * endRate - b - 2f * c;
            Vector3 curvature = span * span * endBend - 2f * c;
            d = 10f * offset - 4f * slope + 0.5f * curvature;
            e = -15f * offset + 7f * slope - curvature;
            f = 6f * offset - 3f * slope + 0.5f * curvature;
        }

        internal void Sample(float at, out Vector3 value, out Vector3 rate, out Vector3 bend)
        {
            if (span <= 0f)
            {
                value = rate = bend = Vector3.zero;
                return;
            }
            float inv = 1f / span, u = Mathf.Clamp01(at * inv);
            value = a + u * (b + u * (c + u * (d + u * (e + u * f))));
            rate = inv * (b + u * (2f * c + u * (3f * d + u * (4f * e + u * 5f * f))));
            bend = inv * inv * (2f * c + u * (6f * d + u * (12f * e + u * 20f * f)));
        }

        // Scalar variants return (value, first derivative, second derivative).
        internal static Vector3 Fade(float at, float span)
        {
            float u = Mathf.Clamp01(at / span), v = 1f - u;
            return new Vector3(u * u * u * (10f + u * (-15f + 6f * u)),
                30f * u * u * v * v / span, 60f * u * v * (1f - 2f * u) / (span * span));
        }

        internal static Vector3 Carry(float at, float span, Vector3 start)
        {
            if (at >= span) return Vector3.zero;
            // Same boundary match to zero, factored for precision near the end.
            float inv = 1f / span, s = Mathf.Max(0f, at), v = 1f - s * inv;
            float b = start.y + 3f * start.x * inv;
            float c = start.z + 6f * inv * (b - start.x * inv);
            float value = start.x + s * (b + 0.5f * s * c), rate = b + s * c;
            return new Vector3(value * v * v * v, v * v * (v * rate - 3f * value * inv),
                v * (v * v * c - 6f * v * rate * inv + 6f * value * inv * inv));
        }

        internal static Vector3 Scale(Vector3 sample, Vector3 weight) =>
            new Vector3(weight.x * sample.x, weight.x * sample.y + weight.y * sample.x,
                weight.x * sample.z + 2f * weight.y * sample.y + weight.z * sample.x);
    }
}
