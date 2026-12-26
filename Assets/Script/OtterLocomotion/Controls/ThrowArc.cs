using UnityEngine;
using UnityEngine.SceneManagement;

namespace OtterLocomotion
{
    // Analytic in world space. Both the dotted line and the moving sphere sweep
    // chords of this parabola, with wave phase evaluated at the time of arrival.
    internal readonly struct ThrowArc
    {
        internal readonly Vector3 origin, velocity;
        readonly float started, radius;
        internal ThrowArc(Vector3 origin, Vector3 velocity, float radius)
        {
            this.origin = origin;
            this.velocity = velocity;
            this.radius = radius;
            started = Time.time;
        }

        internal float Age => Mathf.Max(0f, Time.time - started);
        internal Vector3 At(float t) => origin + t * velocity - (.5f * OtterFloatBall.Gravity * t * t) * Vector3.up;
        internal Vector3 Speed(float t) => velocity - (OtterFloatBall.Gravity * t) * Vector3.up;
        float Gap(Water water, float t)
        {
            Vector3 p = At(t);
            return p.y - radius - water.ForecastHeightAt(p, t - Age);
        }

        internal struct Hit
        {
            public float time;
            public Vector3 centre, normal;
            public bool solid;
        }

        // At 60 Hz the maximum chord error under gravity is below 0.35 mm.
        // Re-sweep during flight so a newly introduced obstacle still counts.
        internal bool Trace(Water water, Rigidbody swimmer, int layers, RaycastHit[] buffer,
            float from, float until, out Hit hit)
        {
            PhysicsScene scene = swimmer.gameObject.scene.GetPhysicsScene();
            hit = default;
            Vector3 a = At(from);
            while (from < until)
            {
                float to = Mathf.Min(until, from + 1f / 60f);
                Vector3 b = At(to);
                Vector3 step = b - a;
                float distance = step.magnitude;
                int count = scene.SphereCast(a, radius, step.normalized, buffer, distance, layers,
                    QueryTriggerInteraction.Ignore);
                float first = float.PositiveInfinity;
                Vector3 normal = default;
                for (int i = 0; i < count; i++)
                {
                    RaycastHit contact = buffer[i];
                    if (contact.distance >= first || contact.rigidbody == swimmer
                        || contact.transform.IsChildOf(swimmer.transform)
                        || Physics.GetIgnoreLayerCollision(swimmer.gameObject.layer, contact.collider.gameObject.layer)) continue;
                    first = contact.distance;
                    normal = contact.normal;
                }
                bool solid = first <= distance;
                float end = solid ? Mathf.Lerp(from, to, first / Mathf.Max(distance, 1e-6f)) : to;
                if (Gap(water, end) <= 0f)
                {
                    float low = from, high = end;
                    for (int i = 0; i < 9; ++i)
                    {
                        float mid = .5f * (low + high);
                        if (Gap(water, mid) > 0f) low = mid;
                        else high = mid;
                    }
                    hit = new Hit { time = high, centre = At(high), normal = Vector3.up };
                    return true;
                }
                if (solid)
                {
                    hit = new Hit { time = end, centre = At(end), normal = normal, solid = true };
                    return true;
                }
                from = to;
                a = b;
            }
            return false;
        }
    }
}
