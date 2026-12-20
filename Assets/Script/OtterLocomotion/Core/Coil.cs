using System.Collections.Generic;
using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>
    /// How far something has gone that goes on along a way to where it ends (rad): from where it is now, so far short
    /// of its total (left), going on so fast (rate), that changing so fast (change) and that so fast (jerk), to its
    /// total, still there and flat to the third derivative, as a polynomial of the seventh degree. Taken on from
    /// partway along it, it is the same. What is left is kept rather than where it is, so it is told as finely as
    /// ever however little is left of it.
    /// </summary>
    public struct Phase
    {
        /// <summary>Where it ends (rad) and how far short of that it is now; how fast it goes on along the way now
        /// (rad/m), how fast that changes (rad/m²) and how fast that does (rad/m³).</summary>
        public float total, left, rate, change, jerk;

        /// <summary>Where it is now (rad).</summary>
        public float Now => total - left;

        /// <summary>Where it is a distance on along the way (m), ending as far on as end (m); or its derivative of an
        /// order (1 to 3) along the way there.</summary>
        public float At(float b, float end, int order = 0) => order == 0 ? total - Left(b, end) : Derivative(b, end, order);

        /// <summary>The phase as it is a distance on along the way (m), ending as far on as end (m).</summary>
        public Phase Advanced(float b, float end) => new Phase
        {
            total = total, left = Left(b, end), rate = Derivative(b, end, 1), change = Derivative(b, end, 2), jerk = Derivative(b, end, 3),
        };

        // x(u) = v u + a u²/2 + j u³/6 + c4 u⁴ + c5 u⁵ + c6 u⁶ + c7 u⁷ gone on from now over u = b / end, to what is left
        private float Left(float b, float end)
        {
            if (end <= 1e-4f || b >= end) return 0f;
            Coefficients(end, out float v, out float a, out float j, out float c4, out float c5, out float c6, out float c7);
            float u = Mathf.Max(0f, b) / end;
            return left - u * (v + u * (0.5f * a + u * (j / 6f + u * (c4 + u * (c5 + u * (c6 + u * c7))))));
        }

        private float Derivative(float b, float end, int order)
        {
            if (end <= 1e-4f || b >= end) return 0f;
            Coefficients(end, out float v, out float a, out float j, out float c4, out float c5, out float c6, out float c7);
            float u = Mathf.Max(0f, b) / end;
            switch (order)
            {
                case 1: return (v + u * (a + u * (0.5f * j + u * (4f * c4 + u * (5f * c5 + u * (6f * c6 + u * 7f * c7)))))) / end;
                case 2: return (a + u * (j + u * (12f * c4 + u * (20f * c5 + u * (30f * c6 + u * 42f * c7))))) / (end * end);
                default: return (j + u * (24f * c4 + u * (60f * c5 + u * (120f * c6 + u * 210f * c7)))) / (end * end * end);
            }
        }

        private void Coefficients(float end, out float v, out float a, out float j, out float c4, out float c5, out float c6, out float c7)
        {
            v = rate * end;
            a = change * end * end;
            j = jerk * end * end * end;
            float d = left - v - 0.5f * a - j / 6f, e = -(v + a + 0.5f * j), f = -(a + j), g = -j;
            c7 = (g - 12f * f + 60f * e - 120f * d) / 6f;
            c6 = 0.5f * (f - 8f * e + 20f * d) - 3f * c7;
            c5 = e - 4f * d - 2f * c6 - 3f * c7;
            c4 = d - c5 - c6 - c7;
        }
    }

    /// <summary>
    /// A coil the path swings round its base way in, a spring stretched along it, and the roll the body makes about
    /// the way as it goes round: off the base way out to one side first (side), round under it and up the other, and
    /// back onto it where the coil ends, whole laps on, rolled over by then as far as the roll goes. Down is the
    /// world's down across the base way and the side square to that and the way, wherever the base way goes, so the
    /// coil goes along with it and ends where it does. How far round it is and how far rolled are each a Phase over
    /// the coil's length, flat at both ends to the third derivative, so the bend's own change has no jump where the
    /// coil starts or ends: laid afresh from partway along it is the same coil, and given more laps or more roll it
    /// carries on without a break. A bulge (Bulge) swings out instead some way about the base way it faces, out as far
    /// as it is wide and back along a half sine, swinging round sweep as it goes, so round half a turn it is the same
    /// circle faced any way; furthest out partway through drawn for it, skewed along its length rather than its shape,
    /// and drawn out as far as it needs to bend no sharper than it is told. Given more length instead of a lap, the
    /// rest of it is drawn out over it.
    /// </summary>
    public struct Coil
    {
        /// <summary>How far off the base way it swings out to the side (m), half as far as it goes down; a bulge, half
        /// as far as it goes out.</summary>
        public float radius;
        /// <summary>The way it swings out first: +1 to the base way's right, -1 to its left.</summary>
        public float side;
        /// <summary>Swung out some way about the base way rather than round under it.</summary>
        public bool bulge;
        /// <summary>A bulge: the way about the base way it is furthest out (rad from straight down toward the base way's
        /// right), how far round that it swings as it goes (rad, the same way positive), and how far through it it is
        /// furthest out (0..1).</summary>
        public float facing, sweep, peakAt;
        /// <summary>How far on along the base way it ends (m).</summary>
        public float end;
        /// <summary>How far round it goes (rad, whole laps), and how far the frame rolls over about the way from the
        /// base way's (rad, the positive way about it).</summary>
        public Phase round, roll;

        private float turnoverDepth, waveAmplitude, waveLength, waveTravel, waveAngle, waveWavenumber, waveJoin;
        private float turnoverLength, fromHeight, toHeight;
        private Phase waveSeam;
        internal float TurnoverWaveAmplitude => waveAmplitude * (1f - Screw.Ease(
            Mathf.Clamp01(waveTravel / Mathf.Max(1e-4f, waveLength))));

        internal void ShapeDolphinTurnover(float depth, float amplitude, float phase, float stride,
            float joinLength, float incomingGrade, float heightChange)
        {
            turnoverDepth = depth;
            turnoverLength = end;
            waveAmplitude = amplitude;
            waveAngle = 2f * Mathf.PI * phase;
            waveWavenumber = 2f * Mathf.PI / Mathf.Max(1e-4f, stride);
            waveLength = 0.78f * end;
            waveJoin = Mathf.Min(joinLength, waveLength);
            fromHeight = -amplitude * Mathf.Cos(waveAngle);
            toHeight = heightChange;
            waveSeam = new Phase
            {
                rate = incomingGrade + amplitude * waveWavenumber * Mathf.Sin(waveAngle),
            };
        }

        public bool On => radius > 0f && end > 1e-4f;

        /// <summary>A lap from still, ending a length on along the base way (m), rolling over as far as roll (rad).</summary>
        public static Coil Lap(float radius, float side, float length, float roll = 0f)
        {
            length = Mathf.Max(1e-3f, length);
            return new Coil
            {
                radius = radius, side = side, end = length,
                round = new Phase { total = 2f * Mathf.PI, left = 2f * Mathf.PI }, roll = new Phase { total = roll, left = roll },
            };
        }

        /// <summary>A bulge from still, ending a length on along the base way (m), or as much further on as it needs to
        /// bend no sharper than sharpest (1/m) laid over a straight way: out as far as width (m) the way it faces and
        /// back, swinging round sweep as it goes, furthest out peakAt of the way through it (0.3..0.7), rolling over
        /// as far as roll (rad).</summary>
        public static Coil Bulge(float width, float facing, float sweep, float peakAt, float length, float sharpest, float roll = 0f)
        {
            Coil c = Lap(0.5f * width, 0f, length, roll);
            c.bulge = true;
            c.facing = facing;
            c.sweep = sweep;
            c.peakAt = Mathf.Clamp(peakAt, 0.3f, 0.7f);
            while (c.end < 3f * length && Sharpest(c) > sharpest) c.end *= 1.05f;
            return c;
        }

        // Fit the centreline before committing a roll. Sampling positions excludes the
        // axial twist. Stretch the travel, keeping the chosen width and handedness.
        internal Coil FitBend(float limit)
        {
            if (!On || !(limit > 0f) || Sharpest(this) <= limit) return this;
            Coil test = this;
            float lo = end, hi = 2f * end;
            for (int i = 0; i < 8; i++)
            {
                test.end = (lo + hi) * 0.5f;
                if (Sharpest(test) > limit) lo = test.end;
                else hi = test.end;
            }
            test.end = hi;
            return test;
        }

        // how sharply a coil laid over a straight way bends at most (1/m)
        private static float Sharpest(Coil c)
        {
            const int Samples = 96;
            float most = 0f, h = c.end / Samples;
            Vector3 a = Point(0), b = Point(1);
            for (int k = 2; k <= Samples; k++)
            {
                Vector3 p = Point(k), ab = b - a, bc = p - b;
                most = Mathf.Max(most, 2f * Vector3.Cross(ab, bc).magnitude / (ab.magnitude * bc.magnitude * (p - a).magnitude));
                a = b;
                b = p;
            }
            return most;

            Vector3 Point(int k) => k * h * Vector3.forward + c.Off(Vector3.forward, Vector3.zero, k * h);
        }

        /// <summary>The same coil going a lap further round, ending as much further on along the base way (m); a bulge,
        /// what is left of it drawn out as much further.</summary>
        public Coil Lengthened(float length)
        {
            Coil c = this;
            if (!bulge)
            {
                c.round.total += 2f * Mathf.PI;
                c.round.left += 2f * Mathf.PI;
            }
            c.end += length;
            return c;
        }

        /// <summary>The same coil rolling over further by an angle (rad) by its end.</summary>
        public Coil RolledOn(float angle)
        {
            Coil c = this;
            c.roll.total += angle;
            c.roll.left += angle;
            return c;
        }

        /// <summary>The coil as it is a distance on along the base way (m); off once through.</summary>
        public Coil Advanced(float b)
        {
            if (!On || b >= end) return default;
            if (b <= 0f) return this;
            Coil c = this;
            c.round = round.Advanced(b, end);
            c.roll = roll.Advanced(b, end);
            c.end = end - b;
            c.waveTravel += b;
            return c;
        }

        /// <summary>How far off the base way the coil has swung a distance on along it (m), where the base way goes
        /// ahead (unit) and turns so (rad/m, PathPoint.turn); and how fast that moves on along the base way (m/m).</summary>
        public Vector3 Off(Vector3 ahead, Vector3 turn, float b, out Vector3 moving)
        {
            moving = Vector3.zero;
            if (!On) return Vector3.zero;
            if (b >= end) return Vector3.up * toHeight;
            float a = round.At(b, end), da = round.At(b, end, 1), cos = Mathf.Cos(a), sin = side * Mathf.Sin(a);
            float dcos = -Mathf.Sin(a) * da, dsin = side * Mathf.Cos(a) * da;
            // the world's up across the way and the side square to both, and how they turn as the way does
            Vector3 dAhead = Vector3.Cross(turn, ahead);
            Vector3 lift = Vector3.up - ahead.y * ahead, dLift = -dAhead.y * ahead - ahead.y * dAhead;
            float n = Mathf.Max(1e-3f, lift.magnitude);
            Vector3 up = lift / n, dUp = (dLift - up * Vector3.Dot(up, dLift)) / n;
            Vector3 right = Vector3.Cross(up, ahead), dRight = Vector3.Cross(dUp, ahead) + Vector3.Cross(up, dAhead);
            if (bulge) return BulgeOff(a / round.total, da / round.total, up, right, dUp, dRight, out moving);
            if (turnoverDepth <= 0f)
            {
                moving = radius * (dcos * up + dsin * right + (cos - 1f) * dUp + sin * dRight);
                return radius * ((cos - 1f) * up + sin * right);
            }
            // A fast surface turnover uses its extra room sideways instead of diving deeper.
            float drop = turnoverDepth;
            moving = drop * (dcos * up + (cos - 1f) * dUp) + radius * (dsin * right + sin * dRight);
            Vector3 offset = drop * (cos - 1f) * up + radius * sin * right;
            float at = waveTravel + b;
            // The base is horizontal. Carry the incoming wave's height and tangent
            // at the seam, then bring the whole arc back to the backstroke waterline.
            float blend = Mathf.Clamp01(at / turnoverLength);
            offset.y += Mathf.Lerp(fromHeight, toHeight, Screw.Ease(blend)) + waveSeam.At(at, waveJoin);
            moving.y += (toHeight - fromHeight) * EaseSlope(blend) / turnoverLength + waveSeam.At(at, waveJoin, 1);
            if (waveAmplitude == 0f || at >= waveLength) return offset;
            float u = at / waveLength, angle = waveAngle + waveWavenumber * at;
            float gain = 1f - Screw.Ease(u);
            float wave = waveAmplitude * Mathf.Cos(angle);
            moving.y -= wave * EaseSlope(u) / waveLength + gain * waveAmplitude * waveWavenumber * Mathf.Sin(angle);
            offset.y += gain * wave;
            return offset;
        }

        private static float EaseSlope(float u) => 30f * u * u * (1f - u) * (1f - u);

        // a bulge's swing a share u of the way through it, going on through it at du (1/m): out along a half sine of a
        // share skewed so it peaks at peakAt, the way it swings out turning round with it, about the way it faces
        private Vector3 BulgeOff(float u, float du, Vector3 up, Vector3 right, Vector3 dUp, Vector3 dRight, out Vector3 moving)
        {
            float skew = (0.5f - peakAt) / (peakAt * (1f - peakAt));
            float w = u + skew * u * (1f - u), dw = (1f + skew * (1f - 2f * u)) * du;
            float r = 2f * radius * Mathf.Sin(Mathf.PI * w), dr = 2f * radius * Mathf.PI * Mathf.Cos(Mathf.PI * w) * dw;
            float angle = facing + sweep * (w - 0.5f), cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
            Vector3 way = sin * right - cos * up;
            Vector3 dWay = sweep * dw * (sin * up + cos * right) + sin * dRight - cos * dUp;
            moving = dr * way + r * dWay;
            return r * way;
        }

        /// <summary>How far up a bulge comes off the base way at most, and how far down (m, both up positive), out as
        /// far as width (m) the way it faces about a way going ahead (unit), swinging round sweep (rad) as it goes;
        /// the world's up across the way as the coil reckons it.</summary>
        public static Vector2 BulgeReach(Vector3 ahead, float width, float facing, float sweep)
        {
            Vector3 lift = Vector3.up - ahead.y * ahead;
            Vector3 up = lift / Mathf.Max(1e-3f, lift.magnitude), right = Vector3.Cross(up, ahead);
            const int Samples = 32;
            var reach = Vector2.zero;
            for (int k = 1; k < Samples; k++)
            {
                float w = (float)k / Samples, angle = facing + sweep * (w - 0.5f);
                float height = width * Mathf.Sin(Mathf.PI * w) * (Mathf.Sin(angle) * right.y - Mathf.Cos(angle) * up.y);
                reach = new Vector2(Mathf.Max(reach.x, height), Mathf.Min(reach.y, height));
            }
            return reach;
        }

        public Vector3 Off(Vector3 ahead, Vector3 turn, float b) => Off(ahead, turn, b, out _);

        /// <summary>The frame of the way swung round the coil a distance on along the base way (m), where the base way's
        /// frame is so and turns so (rad/m): the base frame turned the least that faces the swung way and rolled over
        /// about it as far as the roll has come; and how much further the swung way goes there than the base way
        /// (stretch, m per m). Past the coil's end, the base frame rolled over as far as the roll went.</summary>
        public Quaternion Swing(Quaternion frame, Vector3 turn, float b, out float stretch)
        {
            stretch = 1f;
            if (!On) return frame;
            if (b >= end) return Quaternion.Normalize(frame * Quaternion.AngleAxis(roll.total * Mathf.Rad2Deg, Vector3.forward));
            Vector3 ahead = frame * Vector3.forward;
            Off(ahead, turn, b, out Vector3 moving);
            Vector3 way = ahead + moving;
            stretch = way.magnitude;
            return Quaternion.Normalize(Toward(ahead, way / stretch) * frame * Quaternion.AngleAxis(roll.At(b, end) * Mathf.Rad2Deg, Vector3.forward));
        }

        // the least rotation from one unit way to another, exact however near they are, as Quaternion.FromToRotation is
        // not: the swung way's frame is told apart a millimetre on, where the coil has barely swung
        private static Quaternion Toward(Vector3 from, Vector3 to)
        {
            Vector3 axis = Vector3.Cross(from, to);
            return Quaternion.Normalize(new Quaternion(axis.x, axis.y, axis.z, 1f + Vector3.Dot(from, to)));
        }

        /// <summary>
        /// Adds the way swung round the coil laid over a screw (its base way) from first (m along the screw) every
        /// spacing as far as until: each point where the swung way is, its distance along the swung way from where
        /// the screw starts (s), and how far along the screw it is (along, if given). Each turns as its frame does
        /// between the points either side of it, the screw's own once the coil is through.
        /// </summary>
        public void Fill(Screw screw, List<PathPoint> into, List<float> along, float first, float spacing, float until)
        {
            int from = into.Count;
            screw.Fill(into, first, spacing, until);
            if (!On)
            {
                if (along != null) for (int i = from; i < into.Count; i++) along.Add(into[i].s);
                return;
            }
            Quaternion startFrame = screw.FrameAt(0f);
            Vector3 startTurn = screw.TurnAt(0f), last = screw.Start + Off(startFrame * Vector3.forward, startTurn, 0f);
            float s = 0f;
            int through = into.Count;
            for (int i = from; i < into.Count; i++)
            {
                PathPoint p = into[i];
                along?.Add(p.s);
                if (p.s >= end + spacing && through == into.Count) through = i;
                Vector3 at = p.position + Off(p.Ahead, p.turn, p.s);
                s += Vector3.Distance(at, last);
                p.frame = Swing(p.frame, p.turn, p.s, out _);
                p.position = at;
                p.s = s;
                into[i] = p;
                last = at;
            }
            Quaternion before = Swing(startFrame, startTurn, 0f, out _);
            float beforeS = 0f;
            for (int i = from; i < through; i++)
            {
                PathPoint p = into[i], next = i + 1 < into.Count ? into[i + 1] : p;
                p.turn = Rotated(next.frame * Quaternion.Inverse(before)) / Mathf.Max(1e-6f, next.s - beforeS);
                before = p.frame;
                beforeS = p.s;
                into[i] = p;
            }
            for (int i = from; i < through; i++)
            {
                PathPoint p = into[i], a = i > from ? into[i - 1] : p, c = i + 1 < into.Count ? into[i + 1] : p;
                p.turnChange = (c.turn - a.turn) / Mathf.Max(1e-6f, c.s - a.s);
                into[i] = p;
            }
        }

        /// <summary>The way swung round the coil laid over a screw a distance along the screw (m): its frame there, how
        /// fast that turns along the swung way (rad/m, in the world) and how fast that changes (rad/m²), each measured
        /// from a couple of steps on from there (to the second order), so a coil laid afresh partway along measures
        /// the same; the screw's own once the coil is through.</summary>
        public void Way(Screw screw, float b, out Quaternion frame, out Vector3 turn, out Vector3 change)
        {
            frame = FrameAt(screw, b, out float stretch);
            if (!On || b >= end)
            {
                const float H = 1e-4f;
                turn = screw.TurnAt(b);
                change = (screw.TurnAt(b + H) - turn) / H;
                return;
            }
            const float K = 4e-3f;
            turn = TurnOn(screw, b, frame, stretch);
            Vector3 one = TurnOn(screw, b + K, FrameAt(screw, b + K, out float stretchOne), stretchOne);
            Vector3 two = TurnOn(screw, b + 2f * K, FrameAt(screw, b + 2f * K, out float stretchTwo), stretchTwo);
            change = (4f * one - 3f * turn - two) / (2f * K * stretch);
        }

        private Quaternion FrameAt(Screw screw, float b, out float stretch) => Swing(screw.FrameAt(b), screw.TurnAt(b), b, out stretch);

        // how fast the swung way's frame turns a distance along the screw, from the frames a step and two steps on
        private Vector3 TurnOn(Screw screw, float b, Quaternion frame, float stretch)
        {
            const float H = 1e-3f;
            Quaternion back = Quaternion.Inverse(frame);
            Vector3 one = Rotated(FrameAt(screw, b + H, out _) * back), two = Rotated(FrameAt(screw, b + 2f * H, out _) * back);
            return (4f * one - two) / (2f * H * stretch);
        }

        // the rotation vector a rotation turns by, the shorter way (rad about its axis)
        private static Vector3 Rotated(Quaternion q)
        {
            if (q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            var v = new Vector3(q.x, q.y, q.z);
            float sin = v.magnitude;
            return sin > 1e-9f ? v * (2f * Mathf.Atan2(sin, q.w) / sin) : 2f * v;
        }
    }
}
