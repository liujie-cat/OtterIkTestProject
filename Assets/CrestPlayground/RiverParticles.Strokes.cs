using UnityEngine;

namespace OtterLocomotion.Playground
{
    public sealed partial class RiverParticles
    {
        [Range(.14f, .55f)] public float lineLifetime = .31f;
        const int PointCount = 48;
        struct Strand
        {
            public Vector3 position, push;
            public float birth, strength;
            public bool joined;
        }

        readonly Strand[,] lines = new Strand[OtterRig.LimbCount, PointCount];
        readonly int[] heads = new int[OtterRig.LimbCount];
        Camera view;
        public int LineSegments { get; private set; }
        public int ActiveLines { get; private set; }

        public void Stroke(int limb, Vector3 at, Vector3 sweep, float strength)
        {
            if (strength < .08f) return;
            int index = heads[limb];
            ref Strand previous = ref lines[limb, index];
            float elapsed = Time.time - previous.birth;
            if (previous.strength > 0 && elapsed < .012f) return;
            bool joined = previous.strength > 0 && elapsed <= Mathf.Max(.05f, 1.5f * Time.deltaTime)
                && (at - previous.position).sqrMagnitude < .12f * .12f;
            index = heads[limb] = (index + 1) % PointCount;
            lines[limb, index] = new Strand
            {
                position = at,
                push = Vector3.ClampMagnitude(.19f * sweep, .27f),
                strength = Mathf.Clamp01(strength),
                birth = Time.time,
                joined = joined
            };
        }

        // Build narrow, tapering strokes in the spray mesh. Each sampled point belongs
        // to the water from then on, including after the animal changes direction.
        void DrawStrokes(float dt)
        {
            ActiveLines = LineSegments = 0;
            if (!view) return;
            Vector3 forward = view.transform.forward;
            float decay = Mathf.Exp(-dt * 6);
            for (int limb = 0; limb < OtterRig.LimbCount; limb++)
            {
                int head = heads[limb];
                Vector3 previous = default, normal = default;
                bool connect = false;
                int count = 0;
                for (; count < PointCount; count++)
                {
                    ref Strand s = ref lines[limb, (head + PointCount - count) % PointCount];
                    float age = Time.time - s.birth;
                    if (s.strength <= 0 || age >= lineLifetime) break;
                    if (age > 0)
                    {
                        s.position += (river.VelocityAt(s.position) + s.push) * dt;
                        s.push *= decay;
                    }
                }
                // Round the reversal at the catch without filtering the actual contact
                // point. Never smooth across the gap between two separate strokes.
                for (int step = 0; step < count; step++)
                {
                    int index = (head + PointCount - step) % PointCount;
                    ref Strand s = ref lines[limb, index];
                    Vector3 p = s.position;
                    if (connect && s.joined && step + 1 < count)
                        p = .5f * p + .25f * (lines[limb, (index+1)%PointCount].position
                            + lines[limb, (index+PointCount-1)%PointCount].position);
                    if (connect)
                    {
                        Vector3 side = Vector3.Cross(p - previous, forward).normalized;
                        if (Vector3.Dot(side, normal) < 0) side = -side;
                        normal = (side + .55f * normal).normalized;
                    }
                    else normal = Vector3.Cross(s.push, forward).normalized;
                    float fade = 1 - (Time.time - s.birth) / lineLifetime;
                    float width = (limb < 2 ? .013f : .018f) * Mathf.Sqrt(fade * s.strength);
                    float opacity = fade * Mathf.Sqrt(s.strength) * Mathf.Lerp(.40f, .91f, fade);
                    int start = vertices.Count;
                    vertices.Add(transform.InverseTransformPoint(p - normal * width));
                    vertices.Add(transform.InverseTransformPoint(p + normal * width));
                    corners.Add(new Vector4(-1, 0, 3, opacity));
                    corners.Add(new Vector4(1, 0, 3, opacity));
                    if (connect)
                    {
                        indices.Add(start-2); indices.Add(start-1); indices.Add(start);
                        indices.Add(start-1); indices.Add(start+1); indices.Add(start);
                        ActiveLines |= 1 << limb;
                        LineSegments++;
                    }
                    previous = p;
                    connect = s.joined;
                }
            }
        }
    }
}
