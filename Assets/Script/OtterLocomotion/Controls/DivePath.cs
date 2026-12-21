using System;
using System.Collections.Generic;
using UnityEngine;

namespace OtterLocomotion
{
    [Serializable]
    public class DiveSettings
    {
        [Tooltip("How deep a dive levels off (m below where the body floats), unless the dive key is held on.")]
        public float depth = 0.8f;
        [Tooltip("The duck dive: the way lunges up over a crest this high (m) at crestDeg, then plunges at plungeDeg (deg below level), so the hips and hind feet come up over the crest out of the water as they follow the chest under.")]
        public float crest = 0.06f;
        public float crestDeg = 35f;
        public float plungeDeg = 70f;
        [Tooltip("How steeply it swims down while the dive key is held (deg below level), and up to the surface (deg above).")]
        public float descendDeg = 40f;
        public float riseDeg = 50f;
        [Tooltip("The tightest the way bends (m radius): the chest arcs through it and the body after it.")]
        public float bendRadius = 0.15f;
        [Tooltip("How far above the sea floor it levels off (m).")]
        public float floorClearance = 0.3f;
        [Tooltip("How hard both hind feet kick as the hips go over the crest (0..1), the chest this far (m, seen from above) past its top.")]
        [Range(0f, 1f)] public float plungeKick = 1f;
        public float kickPast = 0.1f;
        [Tooltip("Time (s) for the body to go over onto the way, and off it to float again back at the surface.")]
        public float blendTime = 0.15f;
    }

    /// <summary>
    /// The way the otter swims through the depth, as the dive key steers it: how far above or below where it floats the
    /// way runs (m) at each place it has swum, seen from above, and on ahead along its slope. Sent under, once the body
    /// is over on its belly, the way lunges up over a low crest and plunges steeply (a duck dive), the hips and hind feet
    /// coming up over the crest out of the water as they follow the chest under, both feet kicking as they do; it levels
    /// off at depth. Held deeper it slopes on down, levelling off where let go or above the floor; sent back up it
    /// slopes up and levels off at the surface, where the body goes back to floating. It bends no tighter than
    /// bendRadius. Each part of the body passes along the same way in turn (PathRider). Sent under while the body is
    /// on some other way (a maneuver's), it waits, and then goes on from wherever that has taken the chest (Join).
    /// </summary>
    public sealed class DivePath
    {
        private enum Leg { Afloat, Crest, Plunge, Join, Level, Descend, Rise }

        /// <summary>How far the body has gone over to swimming along the way (0..1).</summary>
        public float Weight { get; private set; }
        internal float WeightRate { get; private set; }
        /// <summary>On the way through the depth: going under, under, or coming back up.</summary>
        public bool Under => leg != Leg.Afloat;
        // Level starts at the braking point. Keep the route moving until its tangent is flat.
        internal bool ChangingDepth => Under && (leg != Leg.Level || Mathf.Abs(slope) > 1e-5f);
        /// <summary>Going under, from rolling onto the belly to the bottom of the plunge, or coming back up.</summary>
        public bool DivingOrSurfacing => leg == Leg.Crest || leg == Leg.Plunge || leg == Leg.Join || leg == Leg.Rise || rolling;
        /// <summary>Under, and the chest has come over the crest's top since going under.</summary>
        public bool OverCrest => leg != Leg.Afloat && travelled >= crestTop;
        /// <summary>How deep the way runs where the chest is now (m below where the body floats).</summary>
        public float Depth => -height;
        /// <summary>How deep a dive levels off now (m below where the body floats): its depth, or above the floor.</summary>
        public float LevelsAt { get; private set; }
        /// <summary>How fast the way takes the chest up (m/s; down is negative), last step.</summary>
        public float ClimbRate { get; private set; }

        // where the chest has swum to, seen from above (m), the way's height there and its slope (rise/run);
        // and the way behind it, a knot every KnotSpacing (oldest first)
        private Leg leg;
        private float travelled, height, slope;
        private readonly List<Vector2> knots = new List<Vector2>();
        private const float KnotSpacing = 0.01f;
        private const int Knots = 300;
        private const float SubStep = 0.005f;
        // how near the depth a joined way levels off once it bends level (m)
        private const float JoinWithin = 0.01f;
        private float crestTop;
        private bool rolling, kicked;
        private DiveSettings guide;
        private float lowest, levelAt, bend;
        private float rigBend;
        private bool captureBend;
        public float BendRadius => bend;
        private bool goingDeeper;

        public void Reset()
        {
            leg = Leg.Afloat;
            travelled = height = slope = 0f;
            Weight = WeightRate = ClimbRate = 0f;
            rolling = false;
            rigBend = 0f;
            captureBend = false;
            knots.Clear();
        }

        /// <summary>How far above where the body floats the way runs (m) a distance ahead of the chest, seen from above
        /// (m; behind it negative): behind, where the chest went; ahead, a read-only preview of the same depth guide.</summary>
        public float Height(float along)
        {
            if (along >= 0f)
            {
                if (along <= 0f || !Under || guide == null) return height;
                Leg nextLeg = leg;
                float y = height, p = slope;
                int steps = Mathf.CeilToInt(along / SubStep);
                float ds = along / steps;
                for (int k = 0; k < steps && nextLeg != Leg.Afloat; k++)
                {
                    Advance(guide, goingDeeper, ds, bend, ref nextLeg, ref y, ref p);
                    if (nextLeg == Leg.Afloat || (nextLeg == Leg.Level && Mathf.Abs(p) < 1e-6f)) break;
                }
                return y;
            }
            float at = travelled + along;
            Vector2 next = new Vector2(travelled, height);
            for (int j = knots.Count - 1; j >= 0; j--)
            {
                Vector2 k = knots[j];
                if (k.x <= at) return next.x - k.x > 1e-6f ? Mathf.Lerp(k.y, next.y, (at - k.x) / (next.x - k.x)) : k.y;
                next = k;
            }
            return next.y;
        }

        /// <summary>The way's slope (rise over run) a distance ahead of the chest, seen from above (m).</summary>
        public float Slope(float along) => (Height(along + 0.01f) - Height(along - 0.01f)) / 0.02f;

        /// <summary>Which way the body swims on at a place along it (m ahead of the chest, seen from above): its heading
        /// (level, unit) tilted up or down the way's slope there, as far as the body is on the way.</summary>
        public Vector3 Tangent(Vector3 heading, float along) =>
            Weight > 0f ? Vector3.Slerp(heading, (heading + Vector3.up * Slope(along)).normalized, Weight) : heading;

        /// <param name="diving">Sent under (GearMachine.Diving).</param>
        /// <param name="deeper">The dive key held: on down.</param>
        /// <param name="moved">How far the body has swum since the last step, seen from above (m).</param>
        /// <param name="supine">How far the body is over on its back (0..1): the dive waits for it to be on its belly.</param>
        /// <param name="floor">How deep the sea floor is below where the body floats (m).</param>
        /// <param name="held">The body is on some other way, which takes it under itself: the dive waits to Join it.</param>
        /// <param name="minBend">Minimum horizontal run per unit slope change (m), set by the available vertical acceleration.</param>
        /// <returns>The plunge's kick is due: the hips are going over the crest.</returns>
        public bool Step(DiveSettings d, bool diving, bool deeper, float moved, float supine, float floor, float dt,
            bool held = false, float minBend = 0f, RigCurvature rig = default)
        {
            float before = height, beforeWeight = Weight;
            bool kick = false;
            // Capture at a new leg. Recomputing braking distance mid-plunge can
            // move the stop past the floor or change a preview after it was used.
            bool reversing = diving ? leg == Leg.Rise : leg != Leg.Rise;
            if (captureBend || leg == Leg.Afloat || reversing)
            {
                rigBend = rig.Valid && rig.diveLimit > 0f ? 1f / rig.diveLimit : 0f;
                captureBend = false;
            }
            bend = Mathf.Max(Mathf.Max(0.01f, d.bendRadius), Mathf.Max(minBend, rigBend));
            guide = d;
            goingDeeper = deeper;
            lowest = -Mathf.Max(0f, floor - d.floorClearance);
            levelAt = Mathf.Max(lowest, -d.depth);
            LevelsAt = -levelAt;
            rolling = leg == Leg.Afloat && diving;
            if (leg == Leg.Afloat && diving && supine < 0.25f && !held)
            {
                leg = Leg.Crest;
                kicked = false;
                crestTop = float.PositiveInfinity;
                rolling = false;
            }
            else if (leg == Leg.Rise && diving) leg = Leg.Plunge;
            else if (leg != Leg.Afloat && leg != Leg.Rise && !diving) leg = Leg.Rise;

            int steps = Mathf.Max(1, Mathf.CeilToInt(moved / SubStep));
            float ds = moved / steps;
            for (int k = 0; k < steps; k++)
            {
                travelled += ds;
                if (leg == Leg.Afloat)
                {
                    height = slope = 0f;
                    Record();
                    continue;
                }
                float was = slope;
                Advance(d, deeper, ds, bend, ref leg, ref height, ref slope);
                if (leg == Leg.Plunge && was >= 0f && slope <= 0f && float.IsPositiveInfinity(crestTop)) crestTop = travelled;
                if (!kicked && leg != Leg.Rise && travelled >= crestTop + d.kickPast)
                {
                    kicked = true;
                    kick = true;
                }
                Record();
            }
            Weight = Mathf.MoveTowards(Weight, Under ? 1f : 0f, dt / Mathf.Max(1e-3f, d.blendTime));
            WeightRate = dt > 0f ? (Weight - beforeWeight) / dt : 0f;
            ClimbRate = dt > 0f ? (height - before) / dt : 0f;
            return kick;
        }

        // Both the consumed station and the preview execute the same depth law.
        // Only Step writes history or emits a kick.
        private void Advance(DiveSettings d, bool deeper, float ds, float bend, ref Leg stage, ref float y, ref float p)
        {
            // Work in rise/run, since ds is horizontal. A constant change in pitch
            // per arc length would demand v² / (radius * cos³(pitch)) at pace v.
            float stop = y + .5f * bend * p * Mathf.Abs(p);
            const float epsilon = 1e-5f;
            if (stage == Leg.Crest && stop >= d.crest - epsilon) stage = Leg.Plunge;
            if (stage == Leg.Plunge && stop <= levelAt + epsilon) stage = deeper ? Leg.Descend : Leg.Level;
            if (stage == Leg.Join && Mathf.Abs(stop - levelAt) <= JoinWithin) stage = deeper ? Leg.Descend : Leg.Level;
            if (stage == Leg.Level && deeper && stop > lowest + 0.02f) stage = Leg.Descend;
            if (stage == Leg.Descend && (!deeper || stop <= lowest + epsilon)) stage = Leg.Level;
            // Cancelling on the crest can leave us above the surface. Approach
            // it from either side without throwing away the entering slope.
            float aim = stage switch
            {
                Leg.Crest => d.crestDeg,
                Leg.Plunge => -d.plungeDeg,
                Leg.Join => stop > levelAt ? -d.descendDeg : d.riseDeg,
                Leg.Descend => -d.descendDeg,
                Leg.Rise => Mathf.Abs(stop) <= epsilon ? 0f : stop > 0f ? -d.descendDeg : d.riseDeg,
                _ => 0f,
            };
            float target = Mathf.Tan(Mathf.Clamp(aim * Mathf.Deg2Rad, -1.48f, 1.48f));
            if (target != 0f)
            {
                float end = stage == Leg.Crest ? d.crest : stage == Leg.Rise ? 0f :
                    stage == Leg.Descend || (stage == Leg.Plunge && deeper) ? lowest : levelAt;
                // Reserve braking distance at the END of this step, including its
                // trapezoidal rise: ds * (p + q) / 2 + bend * q² / 2 <= remaining.
                float sign = Mathf.Sign(target);
                float room = sign * (2f * (end - y) - ds * p);
                float cap = (Mathf.Sqrt(ds * ds + 4f * bend * Mathf.Max(0f, room)) - ds) / (2f * bend);
                target = sign * Mathf.Min(Mathf.Abs(target), cap);
            }
            float next = Mathf.MoveTowards(p, target, ds / bend);
            y += .5f * (p + next) * ds;
            p = next;
            if (stage == Leg.Rise && Mathf.Abs(y) <= 0.0001f && Mathf.Abs(p) <= 1e-5f)
            {
                y = p = 0f;
                stage = Leg.Afloat;
            }
        }

        /// <summary>Goes under from where some other way has taken the chest (a maneuver's): so high above where the body
        /// floats (m) and pitched so (rad, up positive). A new entry seeks the dive depth; a maneuver already at depth
        /// levels off from its exit, just as when the depth key is released. No crest or kick. Behind the chest the way runs
        /// level at that height until the chest has swum it: the body behind lies along the other way still
        /// (PathRider), and the webs, trailing along this one, see no jump in it.</summary>
        public void Join(float height, float pitch)
        {
            knots.Clear();
            this.height = height;
            slope = Mathf.Tan(Mathf.Clamp(pitch, -1.48f, 1.48f));
            leg = Under ? Leg.Level : Leg.Join;
            captureBend = true;
            crestTop = travelled;
            kicked = true;
            rolling = false;
            Weight = 1f;
            WeightRate = 0f;
            Record();
        }

        private void Record()
        {
            if (knots.Count > 0 && travelled - knots[knots.Count - 1].x < KnotSpacing) return;
            knots.Add(new Vector2(travelled, height));
            if (knots.Count > Knots) knots.RemoveAt(0);
        }
    }
}
