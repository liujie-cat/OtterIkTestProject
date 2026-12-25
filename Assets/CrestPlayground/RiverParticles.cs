using UnityEngine;
using System.Collections.Generic;

namespace OtterLocomotion.Playground
{
    // One bounded batch for all contacts. Droplets fall back into the river, foam
    // rides the surface, entrained air rises and pops at the local water height.
    [DefaultExecutionOrder(1250), RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed partial class RiverParticles : MonoBehaviour
    {
        public CrestRiver river;
        enum Kind { Spray, Foam, Bubble }
        struct Drop
        {
            public Kind kind;
            public Vector3 p, v;
            public float radius, life, age;
        }

        const int Capacity = 512;
        readonly Drop[] drops = new Drop[Capacity];
        readonly List<Vector3> vertices = new List<Vector3>(Capacity * 4);
        readonly List<Vector4> corners = new List<Vector4>(Capacity * 4);
        readonly List<int> indices = new List<int>(Capacity * 6);
        readonly System.Random rng = new System.Random(713);
        Mesh mesh;
        int next;
        public int AirCount { get; private set; }
        public int SprayCount { get; private set; }
        public int FoamCount { get; private set; }

        void Awake()
        {
            mesh = new Mesh { name = "River spray" };
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
            view = river.swimmer.GetComponent<OtterControls>().PointerCamera;
        }

        float Range(float low, float high) => Mathf.Lerp(low, high, (float)rng.NextDouble());
        Vector3 Spread(float size) => new Vector3(Range(-size, size), 0, Range(-size, size));

        void Add(Kind kind, Vector3 p, Vector3 v, float radius, float life)
        {
            drops[next] = new Drop { kind = kind, p = p, v = v, radius = radius, life = life };
            next = (next + 1) % Capacity;
        }

        public void Splash(Vector3 p, Vector3 drift, float energy, bool airborne)
        {
            p.y = river.Height(p);
            int count = Mathf.RoundToInt(energy * 6);
            for (int i = 0; i < count; i++)
            {
                Vector3 v = Spread(.26f) + drift * .2f;
                if (airborne)
                    Add(Kind.Spray, p + Spread(.022f), v + Vector3.up * Range(.32f, .85f) * Mathf.Sqrt(energy),
                        Range(.002f, .0065f), .48f);
                Add(Kind.Foam, p + Spread(.032f), v * .34f, Range(.003f, .010f), Range(.23f, .62f));
            }
        }

        public void Bubble(Vector3 p)
        {
            Add(Kind.Bubble, p + Spread(.025f), Spread(.048f) + Vector3.up * Range(.28f, .51f),
                Range(.008f, .021f), 5);
        }

        void LateUpdate()
        {
            vertices.Clear();
            corners.Clear();
            indices.Clear();
            AirCount = FoamCount = SprayCount = 0;
            float dt = Time.deltaTime;
            for (int i = 0; i < Capacity; ++i)
            {
                ref Drop d = ref drops[i];
                if (d.age >= d.life) continue;
                d.age += dt;
                d.p += d.v * dt;
                if (d.kind != Kind.Spray) d.p += river.VelocityAt(d.p) * dt;
                float top = river.Height(d.p);
                float scale = Mathf.Clamp01(1 - d.age / d.life);
                switch (d.kind)
                {
                    case Kind.Spray:
                        d.v.y -= 6.2f * dt;
                        if (d.v.y < 0 && d.p.y <= top)
                        {
                            d.kind = Kind.Foam;
                            d.v *= .25f;
                            d.v.y = 0;
                            d.p.y = top;
                        }
                        SprayCount++;
                        break;
                    case Kind.Foam:
                        d.v *= Mathf.Exp(-4 * dt);
                        d.p.y = top + .004f;
                        FoamCount++;
                        break;
                    case Kind.Bubble:
                        d.p.x += .044f * Mathf.Sin(d.age * 11 + i) * dt;
                        if (d.p.y >= top)
                        {
                            d.life = 0;
                            continue;
                        }
                        scale = Mathf.Clamp01((top - d.p.y) * 24) * Mathf.Clamp01(.4f + d.age * 7);
                        AirCount++;
                        break;
                }

                float r = d.radius * Mathf.Sqrt(scale);
                int a = vertices.Count;
                Corner(d, -r, -r, scale);
                Corner(d, -r, r, scale);
                Corner(d, r, r, scale);
                Corner(d, r, -r, scale);
                indices.Add(a); indices.Add(a + 1); indices.Add(a + 2);
                indices.Add(a); indices.Add(a + 2); indices.Add(a + 3);
            }
            DrawStrokes(dt);
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, corners);
            mesh.SetTriangles(indices, 0);
        }

        void Corner(in Drop d, float x, float y, float alpha)
        {
            vertices.Add(transform.InverseTransformPoint(d.p));
            corners.Add(new Vector4(x, y, (int)d.kind, alpha));
        }

        void OnDestroy() => Destroy(mesh);
    }
}
