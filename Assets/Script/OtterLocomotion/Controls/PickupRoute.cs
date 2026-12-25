using UnityEngine;

namespace OtterLocomotion
{
    // Cubics in the moving water frame. Endpoint velocities use metres/second,
    // so the gather begins on the same tangent as the last approach stroke.
    internal readonly struct PickupRoute
    {
        internal readonly struct Arc
        {
            readonly Vector3 a, b, c, d;
            readonly bool contact;
            internal readonly float seconds;

            internal Arc(Vector3 from, Vector3 to, Vector3 entry, Vector3 exit, float duration, bool contact = false)
            {
                this.contact = contact;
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
                // Ease the last inward sweep to rest while the two palms close.
                // A late contact can then wait at the endpoint without a hard stop.
                if (contact)
                {
                    float u = Mathf.InverseLerp(.84f, 1f, t);
                    t += u * u * (1f - t);
                }
                float s = 1f - t;
                return s*s*s*a + 3f*s*t*(s*b + t*c) + t*t*t*d;
            }
        }

        internal readonly Arc approach;
        internal readonly Vector3 forward, arrival, resume, entry;
        internal readonly float lean;

        internal PickupRoute(Vector3 start, Vector3 ball, Vector3 heading, Vector3 velocity,
            float bodyLength, bool bellyDown, bool moving, RigCurvature bend)
        {
            float length = bodyLength;
            entry = heading;
            Vector3 gap = ball - start;
            float distance = gap.magnitude / length;
            float delta = Vector3.SignedAngle(heading, gap, Vector3.up);
            float side = Mathf.Sign(delta);
            // A prone swimmer rolls onto its flank to expose both pads above water.
            // A supine swimmer needs a shorter lean and can catch nearly head-on.
            float lateral = bellyDown ? 1f : Mathf.SmoothStep(.86f, 1f, Mathf.Abs(delta) / 30f);
            float angle = delta - Mathf.Clamp(delta * Mathf.Lerp(.14f, .39f, lateral), -40f, 40f);
            forward = Quaternion.AngleAxis(angle, Vector3.up) * heading;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            lean = (bellyDown ? 132f : -34f) * side * lateral;
            // With the chin tucked in backstroke, meet the ball lower along
            // the chest, keeping the far paw within reach.
            float along = bellyDown ? .205f : .14f;
            Vector3 end = ball - length * (along * forward + .272f * side * right);
            float radius = Mathf.Max(.55f * length, 1f / Mathf.Max(.1f, bend.ForTurn(delta)));
            float turnTime = Mathf.Abs(angle) * Mathf.Deg2Rad * radius / (1.6f * length);
            float duration = Mathf.Max(bellyDown ? .98f : .56f, Mathf.Max(.49f + .47f * distance, turnTime));
            // Allow a braking arc for a ball beside or behind a fast swimmer.
            Vector3 incoming = Vector3.ClampMagnitude(velocity, 1.9f * length);
            // Give the muzzle clearance before the last inward sweep.
            arrival = (.16f * forward + 1.22f * side * right) * (length * Mathf.Min(1f, distance * .55f));
            approach = new Arc(start, end, incoming, arrival, duration, contact: true);
            resume = moving ? heading * incoming.magnitude : Vector3.zero;
        }

        internal Arc Recover(Vector3 start, Vector3 velocity)
        {
            const float span = .78f;
            return new Arc(start, start + .49f * resume + .12f * arrival, velocity, resume, span);
        }
    }
}
