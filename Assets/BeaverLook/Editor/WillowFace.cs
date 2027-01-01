using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

// One continuous cranium, cheeks, muzzle and chin. All in head-local radii,
// +Z forward. UV0 selects the surface finish, UV1 supplies local coordinates.
internal sealed class WillowFace
{
    readonly List<Vector3> p = new();
    readonly List<Vector2> part = new(), uv = new();
    readonly List<int> indices = new();
    const int Fur = 0, Ear = 1, Eye = 2, Lid = 3, Nose = 4, Ink = 5, Mouth = 6, Tooth = 7, Whisker = 8, Brow = 9, Dot = 10, Lock = 11;
    static float Sq(float x) => x * x;
    static float Bell(float x, float y) => Exp(-x * x - y * y);
    static float Ramp(float a, float b, float x) => SmoothStep(0, 1, InverseLerp(a, b, x));
    static float Power(float v, float e) => Sign(v) * Pow(Abs(v), e);
    static float Ring(float y) => Sqrt(Max(0, 1 - Pow(Abs(y / .836f), 2.26f)));
    static float Width(float y) => Ring(y) * (.982f - .155f * y - .066f * y * y);
    static float Bulge(float x, float y)
    {
        x = Abs(x);
        float face = .09f * Bell(x / .67f, (y + .04f) / .54f);
        float cheek = .074f * Bell((x - .57f) / .27f, (y + .147f) / .243f);
        float muzzle = .252f * Exp(-Pow(Abs(x / .427f), 2.72f) - Sq((y + .11f) / .306f));
        float pad = .099f * Bell((x - .183f) / .213f, (y + .168f) / .168f);
        float cleft = .029f * Bell(x / .037f, (y + .192f) / .119f);
        float jaw = .207f * Bell(x / .42f, (y + .513f) / .19f);
        float socket = .038f * Bell((x - .416f) / .145f, (y - .251f) / .129f);
        return face + cheek + muzzle + pad - cleft + jaw - socket;
    }

    static float Front(float x, float y)
    {
        float r = Ring(y) * Sqrt(Max(0, 1 - Sq(x / Max(.0001f, Width(y)))));
        return -.052f + .908f * r + Bulge(x, y) * Ramp(0, .42f, r);
    }

    static Vector3 On(float x, float y, float lift = 0) => new(x, y, Front(x, y) + lift);
    // Parameterized grids. Consecutive rings share their seam vertices.
    void Grid(int around, int rows, int id, Func<float, float, Vector3> point, bool wrap = true, bool reverse = false, float side = 0)
    {
        int start = p.Count, stride = wrap ? around : around + 1;
        for (int j = 0; j <= rows; j++)
            for (int i = 0; i < stride; i++)
            {
                float u = i / (float)around, v = j / (float)rows;
                p.Add(point(u, v));
                part.Add(new Vector2(id, side));
                uv.Add(new Vector2(u, v));
                if (i == around || j == rows)
                    continue;
                int a = start + j * stride + i, b = start + j * stride + (i + 1) % stride;
                int c = a + stride, d = b + stride;
                if (reverse)
                {
                    (a, b) = (b, a);
                    (c, d) = (d, c);
                }

                indices.Add(a);
                indices.Add(b);
                indices.Add(c);
                indices.Add(b);
                indices.Add(d);
                indices.Add(c);
            }
    }

    void Round(int id, Vector3 center, Vector3 size, Quaternion rotation, float exponent = 1, float side = 0, int count = 28)
    {
        Grid(count, count / 2, id, (u, v) =>
        {
            float a = 2 * PI * u, h = PI * (v - .5f) * .9998f;
            var q = new Vector3(Power(Sin(a) * Cos(h), exponent), Power(Sin(h), exponent), Power(Cos(a) * Cos(h), exponent));
            return center + rotation * Vector3.Scale(q, size);
        }, side: side);
    }

    void Stroke(int id, int count, Func<float, Vector3> curve, Func<float, float> radius, float side = 0, int segments = 7)
    {
        Grid(segments, count, id, (u, v) =>
        {
            var tangent = (curve(Min(1, v + .002f)) - curve(Max(0, v - .002f))).normalized;
            var across = Vector3.Cross(tangent, Vector3.up).normalized;
            if (across.sqrMagnitude < .1f)
                across = Vector3.right;
            var axis = Vector3.Cross(across, tangent);
            return curve(v) + radius(v) * (Sin(2 * PI * u) * across + Cos(2 * PI * u) * axis);
        }, side: side);
    }

    static float Smile(float x)
    {
        float r = Abs(x) / .409f;
        return -.251f - .091f * Sin(PI * Pow(r, .78f)) + .056f * Pow(r, 3);
    }

    void Grin()
    {
        // A shallow curved oral cavity under the two cheek pads.
        Grid(64, 12, Mouth, (u, v) =>
        {
            float x = (u - .5f) * .812f;
            float top = Smile(x);
            float bottom = Lerp(-.584f + 2.95f * x * x, top, Ramp(.17f, .284f, Abs(x)));
            float y = Lerp(bottom, top, v);
            return On(x, y, .009f + .031f * Sin(PI * v) * Ramp(.27f, .10f, Abs(x)));
        }, false);
        Stroke(Ink, 20, t => On(0, -.072f - .18f * t, .009f), t => .009f + .004f * t);
        foreach (int s in new[]
        {
            -1,
            1
        }

        )
        {
            Stroke(Ink, 36, t => On(s * .409f * t, Smile(t * .409f), .012f), t => .014f * Ramp(1, .79f, t) + .001f);
            // Rounded incisor pair with an inset centre gap and a tapered lower edge.
            Grid(32, 26, Tooth, (u, v) =>
            {
                float a = u * PI * 2;
                float h = (v - .5f) * PI * .9999f;
                float y = -.388f + .108f * Power(Sin(h), .44f);
                float f = Power(Cos(h), .39f);
                float w = .063f + .121f * (y + .388f);
                float x = s * (w + .006f) + w * f * Power(Sin(a), .42f);
                float z = Front(x, y) + .026f + .081f * f * Power(Cos(a), .59f) - .149f * Ramp(Smile(x) - .053f, Smile(x) + .014f, y);
                return new Vector3(x, y, z);
            }, side: s);
        }
    }

    void Snout()
    {
        Grid(44, 24, Nose, (u, v) =>
        {
            float a = u * PI * 2, h = (v - .5f) * PI * .9998f;
            float y = Power(Sin(h), .87f), r = Power(Cos(h), .74f);
            return new Vector3(.192f * r * Power(Sin(a), .8f) * (1 + .27f * y), .012f + .133f * y, 1.205f + .116f * r * Power(Cos(a), .79f) - .019f * y);
        });
        foreach (int s in new[]
        {
            -1,
            1
        }

        )
        {
            Round(Ink, new Vector3(.116f * s, -.006f, 1.303f), new Vector3(.029f, .036f, .009f), Quaternion.Euler(7, 28 * s, -20 * s), count: 16);
            for (int k = 0; k < 6; k++)
            {
                float x = .193f + .071f * (k % 3) + .019f * (k / 3), y = -.091f - .068f * (k / 3) + .013f * (k % 3);
                Round(Dot, On(x * s, y, .003f), Vector3.one * (.009f + .002f * (k % 3)), Quaternion.identity, count: 10);
            }

            for (int k = 0; k < 5; k++)
            {
                var a = On((.213f + .032f * (k % 3)) * s, -.066f - k * .034f, .008f);
                var b = new Vector3((.8f + .04f * Sin(k)) * s, .15f - k * .069f, 1.15f);
                var c = new Vector3((1.21f - .063f * k + .067f * Sin(k * 4)) * s, .032f - .137f * k, .86f - .065f * k);
                Stroke(Whisker, 20, t => Vector3.Lerp(Vector3.Lerp(a, b, t), Vector3.Lerp(b, c, t), t), t => .0053f * (1 - .87f * t), segments: 5);
            }
        }
    }

    void Features(int s)
    {
        // A curved, recessed auricle with a rolled rim and a continuous back.
        var origin = new Vector3(.793f * s, .474f, -.034f);
        var rot = Quaternion.Euler(-12, 45 * s, -20 * s);
        float[] rim =
        {
            .001f,
            .23f,
            .45f,
            .57f,
            .62f,
            .68f,
            .77f,
            .85f,
            .93f,
            .99f,
            1,
            .95f,
            .81f,
            .54f,
            .001f
        };
        float[] depth =
        {
            -.018f,
            -.012f,
            .015f,
            .052f,
            .082f,
            .093f,
            .10f,
            .094f,
            .076f,
            .043f,
            0,
            -.047f,
            -.073f,
            -.092f,
            -.1f
        };
        Grid(36, rim.Length - 1, Ear, (u, v) =>
        {
            int j = RoundToInt(v * (rim.Length - 1));
            float a = u * PI * 2;
            return origin + rot * new Vector3(.182f * rim[j] * Sin(a), .212f * rim[j] * Cos(a), depth[j]);
        }, side: s);
        var eye = On(.422f * s, .242f, -.013f);
        var turn = Quaternion.Euler(-13, 29 * s, -9 * s);
        Round(Lid, eye - turn * Vector3.forward * .012f, new Vector3(.122f, .144f, .066f), turn, side: s);
        Round(Eye, eye + turn * Vector3.forward * .015f, new Vector3(.096f, .111f, .076f), turn, side: s, count: 36);
        Stroke(Brow, 18, t => On(s * (.296f + .266f * t), .429f + .036f * Sin(t * PI) - .023f * t, .002f), t => .001f + .009f * Sin(t * PI), s);
    }

    void Crown()
    {
        // Short, swept guards grow out of the crown and cheek silhouette.
        for (int k = 0; k < 13; k++)
        {
            float x = (k - 6) * .065f, z = .04f + .18f * Sin(k * 2.7f);
            float y = .817f - .42f * x * x - .48f * z * z;
            var a = new Vector3(x, y - .05f, z);
            var b = new Vector3(x - .028f, y + .025f, z - .057f);
            var c = new Vector3(x - .067f + .026f * Sin(k), y + .052f + .023f * Cos(k * 2.7f), z - .13f);
            Stroke(Lock, 7, t => Vector3.Lerp(Vector3.Lerp(a, b, t), Vector3.Lerp(b, c, t), t), t => .048f * Pow(1 - t, 1.35f) + .0001f);
        }

        foreach (int s in new[]
        {
            -1,
            1
        }

        )
            for (int k = 0; k < 22; k++)
            {
                float h = (k % 6) / 5f;
                float y = .132f - .55f * h + .035f * Sin(k * 31);
                float a = 1.13f + (k / 6) * .269f + .093f * Cos(k);
                var n = new Vector3(s * Sin(a), 0, Cos(a));
                var start = new Vector3(Width(y) * n.x, y, -.052f + .91f * Ring(y) * n.z);
                var flow = new Vector3(.006f * s, -.098f - .036f * h, -.118f - .03f * Sin(k));
                Stroke(Lock, 7, t => start + flow * t + n * (-.064f + .155f * t - .064f * t * t), t => .047f * (1 - t) + .0001f);
            }
    }

    public Mesh Make()
    {
        Grid(120, 84, Fur, (u, v) =>
        {
            float a = u * PI * 2, y = .836f * Sin((v - .5f) * PI * .9999f);
            float x = Width(y) * Sin(a);
            float z = Cos(a) > 0 ? Front(x, y) : -.052f + .94f * Ring(y) * Cos(a);
            return new Vector3(x, y, z);
        });
        Features(-1);
        Features(1);
        Grin();
        Snout();
        Crown();
        var mesh = new Mesh
        {
            name = "Portrait"
        };
        mesh.SetVertices(p);
        mesh.SetUVs(0, part);
        mesh.SetUVs(1, uv);
        mesh.SetTriangles(indices, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
