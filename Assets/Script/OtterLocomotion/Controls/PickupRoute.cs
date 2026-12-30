using UnityEngine;

namespace OtterLocomotion
{
    // Cubics in the moving water frame. Endpoint velocities use metres/second,
    // so the gather begins on the same tangent as the last approach stroke.
    internal readonly struct PickupRoute
    {
        internal enum Style { Flank, Scoop }
        internal readonly struct Arc
        {
            readonly Vector3 a, b, c, d, bow;
            readonly bool contact;
            internal readonly float seconds;

            internal Arc(Vector3 from, Vector3 to, Vector3 entry, Vector3 exit, float duration, bool contact = false, Vector3 bow = default)
            {
                this.contact = contact;
                this.bow = bow;
                // End on a physics tick. A fractional last chord divided by a
                // full tick would brake the swimmer just as the next curve begins.
                seconds = Mathf.Ceil(duration / Time.fixedDeltaTime) * Time.fixedDeltaTime;
                a = from;
                b = from + entry * (seconds / 3f);
                c = to - exit * (seconds / 3f);
                d = to;
            }

            internal Vector3 At(float t)
            {
                // Only the lateral reach eases to rest. A scoop exits moving.
                if (contact)
                {
                    float u = Mathf.InverseLerp(.84f, 1f, t);
                    t += u * u * (1f - t);
                }
                float s = 1f - t;
                // The lateral bow and its derivative vanish at both joins.
                return s*s*s*a + 3f*s*t*(s*b + t*c) + t*t*t*d + (16f*s*s*t*t)*bow;
            }
        }

        internal readonly Arc approach;
        internal readonly Vector3 forward, arrival, resume, entry;
        internal readonly float lean, depth, bank;
        readonly bool wideApproach;
        internal readonly Style style;
        static float Ease(float a, float b, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        // Use a short, forward-looking chord in the moving water frame. Turn
        // into the stroke, then free the chest to present both pads at contact.
        internal Vector3 Aim(float t)
        {
            float turn = Vector3.SignedAngle(entry, forward, Vector3.up);
            Vector3 guide = Quaternion.AngleAxis(turn * Ease(0f, .77f, t), Vector3.up) * entry;
            Vector3 chord = approach.At(Mathf.Min(1f, t + .09f)) - approach.At(Mathf.Max(0f, t - .03f));
            // Release the inward tangent before it points the nose at the catch.
            float release = wideApproach ? Ease(.48f, .76f, t) : Ease(.68f, .925f, t);
            float follow = Ease(0f, .16f, t) * (1f - release);
            float offset = Mathf.Clamp(Vector3.SignedAngle(guide, chord, Vector3.up), -78f, 78f);
            return Quaternion.AngleAxis(offset * follow, Vector3.up) * guide;
        }

        // Station is distance along the route, not elapsed time. Leave more
        // run for the ascent so the hips can clear the trough before stopping.
        internal float Immerse(float station, float run)
        {
            // One rounded basin, with horizontal tangents at the surface.
            // A short reach also has a shallower draft and a bounded slope.
            float s = station + .26f * station * (1f - station);
            float basin = 4f * s * (1f - s);
            return -Mathf.Min(depth, .15f * run) * basin * basin;
        }

        // Both endpoints can support cargo while the scoop crosses vertical.
        internal bool TipsCargo()
        {
            for (int i = 0; i <= 64; ++i)
                if (Mathf.Abs(Roll(i / 64f)) >= 90f) return true;
            return false;
        }

        internal float Roll(float t)
        {
            if (style == Style.Scoop)
            {
                float down = Screw.Ease(Mathf.InverseLerp(0f, .43f, t));
                float up = Screw.Ease(Mathf.InverseLerp(.43f, .95f, t));
                return Mathf.Lerp(bank * down, lean, up);
            }
            float dive = Ease(.06f, .46f, t) * (1f - Ease(.46f, .84f, t));
            return lean * Ease(.12f, .89f, t) + bank * dive;
        }

        internal PickupRoute(Vector3 start, Vector3 ball, Vector3 heading, Vector3 velocity,
            float bodyLength, bool bellyDown, bool moving, RigCurvature bend, Style variant = Style.Flank, float hand = 1f, bool striking = false)
        {
            float length = bodyLength;
            entry = heading;
            Vector3 gap = ball - start;
            float distance = gap.magnitude / length;
            float delta = Vector3.SignedAngle(heading, gap, Vector3.up);
            style = variant;
            bool scoop = style == Style.Scoop;
            float side = striking || Mathf.Abs(delta) < 15f ? hand : Mathf.Sign(delta);
            // A prone swimmer rolls onto its flank to expose both pads above water.
            // A supine swimmer needs a shorter lean and can catch nearly head-on.
            float lateral = bellyDown ? 1f : Mathf.SmoothStep(.86f, 1f, Mathf.Abs(delta) / 30f);
            float angle = delta - Mathf.Clamp(delta * (scoop ? .12f : .21f), -23f, 23f);
            if (striking) angle = delta - side * 12f;
            forward = Quaternion.AngleAxis(angle, Vector3.up) * heading;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            // Approach the flank catch with the same chest orientation from
            // either posture. The rising scoop needs less bank at the grip.
            const float flankFromBelly = 132f;
            float fromBack = scoop ? -34f : flankFromBelly - 180f;
            lean = (bellyDown ? flankFromBelly : fromBack) * side * lateral;
            // With the chin tucked in backstroke, meet the ball lower along
            // the chest, keeping the far paw within reach.
            float along = bellyDown ? .205f : .14f;
            depth = scoop ? length * .245f : 0f;
            // The supine swimmer tips down onto a flank and rolls back up.
            // Prone entry already rotates over a quarter turn at the catch.
            bank = scoop ? (bellyDown ? -17f : -101f) * side : -9f * side;
            // A tucked muzzle can cross a rising object before the
            // palms meet. Reserve a wider lane and close it with the last
            // cross-body stroke. Scale the bow, but keep the palm clearance
            // even if the item starts right beside the shoulder.
            wideApproach = !striking;
            // Only the backstroke scoop clears the object chin-up. On
            // the belly, keep the flank clearance through the ascent.
            float reach = scoop && !bellyDown ? .29f : .32f;
            Vector3 end = ball - length * (along * forward + reach * side * right);
            if (striking)
            {
                end = ball - length * (.28f * forward + .08f * side * right);
                lean = bank = 0f;
            }
            float radius = Mathf.Max(.55f * length, 1f / Mathf.Max(.1f, bend.ForTurn(delta)));
            float turnTime = Mathf.Abs(angle) * Mathf.Deg2Rad * radius / (1.6f * length);
            float duration = Mathf.Max(bellyDown ? .98f : .56f, Mathf.Max(.49f + .47f * distance, turnTime));
            // Allow a braking arc for a ball beside or behind a fast swimmer.
            Vector3 incoming = Vector3.ClampMagnitude(velocity, 1.9f * length);
            // Give the muzzle clearance before the last inward sweep.
            float turn = Ease(36f, 148f, Mathf.Abs(delta));
            Vector3 across = Vector3.Cross(Vector3.up, gap.normalized);
            float width = striking ? .22f : scoop ? .24f : .26f;
            float bulge = Mathf.Lerp(width, .54f, turn) * Mathf.Min(1f, distance);
            Vector3 bow = -side * across * (length * bulge * (striking ? .68f : 1f));
            // A longitudinal bow spends all the travel before the ascent.
            // Keep this offset normal to the approach and let the chest swim
            // through the catch with a nonzero exit tangent.
            duration = Mathf.Max(scoop ? 1.32f : .86f, duration + turn * .24f);
            // The final short cross-body reach stays lateral, but there is
            // still a forward component to the last propulsive stroke.
            arrival = (.48f * forward + .74f * side * right) * (length * Mathf.Min(1f, distance * .55f));
            if (scoop)
            {
                float pace = Mathf.Min(1.12f * length, (end - start).magnitude / duration);
                arrival = pace * (.88f * forward + .77f * side * right);
            }
            if (striking) arrival = Vector3.zero;
            approach = new Arc(start, end, incoming, arrival, duration, contact: !scoop && !striking, bow: bow);
            resume = moving ? heading * incoming.magnitude : Vector3.zero;
        }

        internal Arc Recover(Vector3 start, Vector3 velocity, float bodyLength)
        {
            float span = .78f + .42f * Ease(55f, 170f, Vector3.Angle(forward, resume));
            Vector3 exit = .49f * resume + .12f * arrival;
            if (style == Style.Scoop)
            {
                // Continue under the pelvis while the paws draw in. Preserve
                // this first part of the outgoing chord even from a standstill.
                float glide = Mathf.Max(.57f * arrival.magnitude, .56f * bodyLength);
                exit = glide * forward;
            }
            if (resume.sqrMagnitude > .0001f)
            {
                Vector3 mid = Quaternion.AngleAxis(Vector3.SignedAngle(forward, entry, Vector3.up) * .5f, Vector3.up) * forward;
                Vector3 turn = span * resume.magnitude * (.20f * forward + .32f * mid + .33f * entry);
                exit = style == Style.Scoop ? exit + .58f * turn : turn;
            }
            return new Arc(start, start + exit, velocity, resume, span);
        }
    }
}
