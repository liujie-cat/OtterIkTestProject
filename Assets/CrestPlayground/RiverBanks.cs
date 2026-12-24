using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace OtterLocomotion.Playground
{
    // A small deterministic set for testing water contact. One mesh, no plant prefabs
    // or per-rock colliders, and no changes to the game's random sequence.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class RiverBanks : MonoBehaviour
    {
        public const float HalfLength = 18, HalfWidth = 2.18f;
        Mesh mesh;

        void Awake()
        {
            var random = new System.Random(4208);
            float R(float a, float b) => Lerp(a,b,(float)random.NextDouble());
            var points = new List<Vector3>();
            var colors = new List<Color32>();
            var faces = new List<int>();
            var up = Vector3.up;
            Color RGB(int hex) => new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);
            Vector3 Radial(float a) => new Vector3(Cos(a),0,Sin(a));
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
            void Stone(Vector3 center, float size)
            {
                float h = R(.31f,.67f)*size;
                float angle = R(0, 6);
                Color slate = Color.Lerp(RGB(0x344857),RGB(0x938775),R(0,1));
                Vector3 Point(int j) => center + Vector3.Scale(Radial(angle+j*PI/3),new Vector3(size*.77f,0,size));
                Vector3 Cap(Vector3 p) => Vector3.Lerp(center,p,.47f) + up*(h+.23f*(p.x-center.x));
                for (int j = 0; j < 6; j++)
                {
                    var a = Point(j);
                    var b = Point(j+1);
                    Quad(a-up*.06f,b-up*.06f,Cap(b),Cap(a),slate*R(.61f,.94f));
                    Tri(Cap(a),Cap(b),center+up*h,slate*1.22f);
                }
            }
            void Rushes(Vector3 p, float size)
            {
                for (int j = 0; j < 18; j++)
                {
                    var d = Radial(2.4f*j);
                    var start = p + d*(.012f*j);
                    var side = Vector3.Cross(up,d)*.023f;
                    var end = start + d*(.12f+.016f*j) + up*(size*(1-j*.032f));
                    var mid = Vector3.Lerp(start,end,.58f) + up*.036f;
                    var green = Color.Lerp(RGB(0x237561),RGB(0xc3db50),.5f+.5f*Sin(j*4));
                    Quad(start-side,start+side,mid+side,mid-side,green*.74f);
                    Tri(mid-side,mid+side,end,green);
                }
            }
            void Pad(Vector3 p, float radius, bool flower)
            {
                float a = R(0,6);
                Color leaf = Color.Lerp(RGB(0x277866),RGB(0x9fcb64),R(0,1));
                for (int j = 0; j < 10; j++)
                {
                    Tri(p,p+radius*Radial(a+j*.57f),p+radius*Radial(a+(j+1)*.57f),leaf*R(.91f,1.08f));
                    if (!flower) continue;
                    var tip = p+up*R(.032f,.065f)+Radial(a+j*.63f)*.036f;
                    Tri(p+Radial(a+j*.63f+1.57f)*.021f,p-Radial(a+j*.63f+1.57f)*.021f,tip,
                        j%2==0 ? RGB(0xffa3ab) : RGB(0xfff1ce));
                }
            }
            void Reeds(Vector3 p, float height)
            {
                for (int j = 0; j < 13; j++)
                {
                    var d = Radial(j*2.4f);
                    var blade = p + d*R(.012f,.11f);
                    var bend = blade + d*R(.02f,.11f) + up*R(.22f,.76f)*height;
                    var edge = Vector3.Cross(up,d)*R(.009f,.026f);
                    Color grass = Color.Lerp(RGB(0x226259),RGB(0xa3bb46),R(0,1));
                    Quad(blade-edge,blade+edge,bend+edge,bend-edge,grass*.79f);
                    Tri(bend-edge,bend+edge,bend+d*.067f+up*R(.03f,.17f),grass*1.22f);
                    if (j%5 != 0) continue;
                    var top = blade + up*R(.9f,1.46f)*height + .035f*d;
                    var thick = .011f*Vector3.forward;
                    Quad(blade-thick*.44f,blade+thick*.44f,top+thick*.44f,top-thick*.44f,RGB(0x949749));
                    Quad(top-thick,top+thick,top+thick+up*.075f,top-thick+up*.075f,RGB(0xc47b3b));
                }
            }

            float end = HalfLength, w = HalfWidth;
            Vector3 At(float x, float y, float z) => new Vector3(x,y,z);
            Quad(At(-4,-1.26f,-20),At(4,-1.26f,-20),At(4,-1.26f,20),At(-4,-1.26f,20), RGB(0x175168));
            foreach (int sign in new[] { -1, 1 })
            {
                Quad(At(-10,.09f,end*sign),At(10,.09f,end*sign),At(10,.09f,26*sign),At(-10,.09f,26*sign),RGB(0x648f45));
                Quad(At(-4,.09f,end*sign),At(4,.09f,end*sign),At(4,-1.3f,end*sign),At(-4,-1.3f,end*sign),RGB(0x335e59));
                // Leave a shallow margin outside the swim bounds for the overhanging reeds.
                float bank = w + (sign > 0 ? .28f : .09f);
                Vector3 Edge(float z) => At(sign*(bank+.13f*Sin(z*2.3f)+.09f*Cos(4*z+sign)),.078f,z);
                for (float z = -end; z < end; z += .25f)
                {
                    var a = Edge(z);
                    var b = Edge(z+.25f);
                    var inland = Vector3.right*sign;
                    Quad(a,b,b+inland*9,a+inland*9,RGB(0x60934b)*R(.9f,1.03f));
                    Quad(a,b,b-up*1.4f,a-up*1.4f,RGB(0x365e53));
                    Stone(a-up*.103f,R(.11f,.26f));
                    var perch = a+inland*R(.24f,.9f);
                    float size = R(.19f,.47f);
                    if (Cos(z*4+sign) > -.14f) Stone(perch,size);
                    else Rushes(perch,size);
                    Rushes(a + inland*.45f, .28f+.1f*Cos(z*10));
                    if (R(0,1) < .64f) Reeds(a+inland*R(-.13f,.23f)-up*.08f,R(.18f,.42f));
                    if (R(0,1) < .24f)
                    {
                        var basePoint = a-up*.066f-inland*R(.18f,.36f);
                        for (int j = 0; j < 7; j++)
                        {
                            var pad = basePoint+Radial(j*2.4f)*(.046f*j)+up*(.001f*j);
                            pad.x = sign*Max(2.04f + .034f*Sin(12*pad.z), Abs(pad.x));
                            Pad(pad,R(.043f,.11f),j==1);
                        }
                    }
                }
            }
            mesh = new Mesh { name = "Pool and reed beds", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            mesh.SetTriangles(faces,0);
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        void OnDestroy() => Destroy(mesh);
    }
}
