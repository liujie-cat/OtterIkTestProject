using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace OtterLocomotion.Playground
{
    // One mesh, one-metre edge marks and a floor grid. Physics lives on the scene colliders.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class RiverBanks : MonoBehaviour
    {
        public const float HalfLength = 18, HalfWidth = 2.18f;
        Mesh mesh;

        void Awake()
        {
            var points = new List<Vector3>();
            var colors = new List<Color32>();
            var faces = new List<int>();
            var up = Vector3.up;
            Color RGB(int hex) => new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);
            void Tri(Vector3 a, Vector3 b, Vector3 c, Color color)
            {
                int n = points.Count;
                points.Add(a); points.Add(b); points.Add(c);
                colors.Add(color); colors.Add(color); colors.Add(color);
                faces.Add(n); faces.Add(n+1); faces.Add(n+2);
            }
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
            {
                Tri(a,b,c,color);
                Tri(a,c,d,color);
            }
            void Strip(float x0, float x1, float z0, float z1, float h, int color)
            {
                Quad(new Vector3(x0,h,z0),new Vector3(x0,h,z1),new Vector3(x1,h,z1),new Vector3(x1,h,z0),RGB(color));
            }
            const float bed = -1.26f, deck = .085f;
            Strip(-8,8,-24,24,bed,0x205975);
            for (int z = -18; z <= 18; z++)
                Strip(-HalfWidth,HalfWidth,z-.007f,z+.007f,bed+.002f,0x398294);
            for (int i = -2; i <= 2; i++)
                Strip(i-.008f,i+.008f,-18,18,bed+.003f,i == 0 ? 0x66a1a8 : 0x398294);
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * HalfWidth;
                Quad(new Vector3(x,bed,-18),new Vector3(x,deck,-18),new Vector3(x,deck,18),new Vector3(x,bed,18),RGB(0x427687));
                Strip(x,side*8,-19,19,deck,0x64878c);
                Strip(x,x+side*.12f,-18,18,deck+.001f,0x213e53);
                for (int i = -18; i < 18; i++)
                {
                    bool major = i % 5 == 0;
                    Strip(x,x+side*(major ? .54f : .26f),i,i+(major ? .16f : .06f),deck+.003f,major ? 0xff9962 : 0xdef7e5);
                }
            }
            mesh = new Mesh { name = "Training channel" };
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            mesh.SetTriangles(faces,0);
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        void OnDestroy() => Destroy(mesh);
    }
}
