using UnityEngine;

namespace OtterLocomotion
{
    // Reaching reserves the paws, but the ball still floats until both paws arrive.
    internal sealed class OtterFloatBall
    {
        enum Phase { Floating, Reaching, Held, Flying }
        internal const float Gravity = 9.81f;
        const float GatherTime = 0.24f;
        float reachTime;
        readonly Transform view;
        readonly float radius;
        Vector3 position, velocity, launch;
        Phase phase;
        float started, lean;
        Vector3 pickupOffset;

        internal bool Suspended;
        internal bool Held => phase == Phase.Held;
        internal bool Flying => phase == Phase.Flying;
        internal bool Reaching => phase == Phase.Reaching;
        internal bool Gathered => Held && Time.time - started >= GatherTime;
        internal float Cradle => Held ? TrajectoryBridge.Fade(Time.time - started, GatherTime).x : 0f;
        internal float SupportSide { get; private set; }
        internal float Roll => lean * (Reaching ? Mathf.SmoothStep(0f, 1f, (Time.time - started) / 0.13f)
            : Held ? 1f - Mathf.SmoothStep(0f, 1f, (Time.time - started) / GatherTime) : 0f);
        internal Vector3 Position => position;
        internal float Radius => radius;
        internal Transform View => view;
        internal string Status { get; private set; } = "Q: grab nearby ball";
        internal float ThrowSpeed { get; private set; }
        internal float ThrowDistance { get; private set; }

        internal OtterFloatBall(Vector3 spawn, float surface, float length, Material material)
        {
            radius = 0.082f * length;
            position = new Vector3(spawn.x, surface + radius, spawn.z);
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "Otter Float Ball";
            ball.hideFlags = HideFlags.DontSave;
            ball.GetComponent<Collider>().enabled = false;
            var color = new MaterialPropertyBlock();
            var orange = new Color(1f, 0.53f, 0.12f);
            color.SetColor("_BaseColor", orange);
            color.SetColor("_Color", orange);
            var renderer = ball.GetComponent<Renderer>();
            if (material == null) material = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline?.defaultMaterial;
            if (material != null) renderer.sharedMaterial = material;
            renderer.SetPropertyBlock(color);
            view = ball.transform;
            view.localScale = Vector3.one * (2f * radius);
            Draw(position);
        }

        internal bool BeginReach(Vector3 grip, Vector3 right, Vector3 bodyRight, bool parked, float reach, float duration = .16f)
        {
            if (phase != Phase.Floating) return false;
            if ((grip - position).sqrMagnitude > reach * reach)
            {
                Status = "Move closer to grab the ball";
                return false;
            }
            // A lateral catch leads with the near paw. A centred catch is symmetric.
            reachTime = duration;
            SupportSide = Mathf.Clamp(Vector3.Dot(position - grip, right) / radius, -1f, 1f);
            lean = parked ? -34f * Mathf.Clamp(Vector3.Dot(position - grip, bodyRight) / (2f * radius), -1f, 1f) : 0f;
            started = Time.time;
            phase = Phase.Reaching;
            Status = "Reaching for ball";
            return true;
        }

        internal float ReachWeight(LimbId paw)
        {
            if (!Reaching) return Held ? 1f : 0f;
            float delay = .24f * Mathf.Max(0f, -OtterRig.Side(paw) * SupportSide);
            return Mathf.SmoothStep(0f, 1f, ((Time.time - started) / reachTime - delay) / (1f - delay));
        }

        internal void CancelReach()
        {
            if (!Reaching) return;
            phase = Phase.Floating;
            Status = "Move closer to grab the ball";
        }

        // After both IK solves, check the distal pads, not their requested targets.
        internal void CheckContact(Vector3 left, Vector3 right, Vector3 grip, Quaternion chestRotation)
        {
            if (!Reaching || Time.time - started < reachTime) return;
            float tolerance = .10f * radius;
            if (Mathf.Abs(Vector3.Distance(position, left) - radius) > tolerance
                || Mathf.Abs(Vector3.Distance(position, right) - radius) > tolerance)
                return;
            pickupOffset = Quaternion.Inverse(chestRotation) * (position - grip);
            started = Time.time;
            phase = Phase.Held;
        }

        // Keep the catch point in the rolling chest frame while drawing the ball in.
        internal Vector3 CarriedPosition(Vector3 grip, Quaternion chestRotation)
        {
            if (Gathered) return grip;
            float t = Cradle;
            // Clear the near elbow on the way in. Local +Z points out of the chest.
            float arc = .10f * Mathf.Min(radius, Mathf.Abs(pickupOffset.x)) * (4f * t * (1f - t));
            return grip + chestRotation * (pickupOffset * (1f - t) + Vector3.forward * arc);
        }

        internal bool TryThrow(Vector3 grip, Vector3 aim, Vector3 carry, float surface, float speed)
        {
            if (!Gathered || grip.y <= surface || aim.sqrMagnitude < 1e-8f) return false;
            Launch(grip, carry + speed * (Mathf.Cos(Mathf.PI / 6f) * aim.normalized + 0.5f * Vector3.up));
            return true;
        }

        internal void Launch(Vector3 grip, Vector3 speed)
        {
            phase = Phase.Flying;
            launch = position = grip;
            velocity = speed;
            ThrowSpeed = velocity.magnitude;
            ThrowDistance = 0f;
            Status = "Ball in flight";
        }

        internal bool Resting { get; set; }

        internal void PutAway()
        {
            phase = Phase.Floating;
            Suspended = true;
            SetVisible(false);
        }

        internal void Equip(Vector3 source)
        {
            Suspended = false;
            started = Time.time - GatherTime;
            phase = Phase.Held;
            SupportSide = lean = 0;
            FlyTo(source);
            SetVisible(true);
        }

        internal void FlyTo(Vector3 point) => view.position = position = point;

        internal void Step(float dt, float surface)
        {
            if (Reaching && Time.time - started > reachTime + .30f) CancelReach();
            if (phase != Phase.Flying)
            {
                if (!Held) position.y = surface + radius;
                return;
            }
            float contact = (velocity.y + Mathf.Sqrt(velocity.y * velocity.y
                + 2f * Gravity * Mathf.Max(0f, position.y - surface))) / Gravity;
            float t = Mathf.Min(dt, contact);
            position += velocity * t - Vector3.up * (0.5f * Gravity * t * t);
            velocity.y -= Gravity * t;
            if (contact > dt) return;
            Land(new Vector3(position.x, surface + radius, position.z));
        }

        internal void Land(Vector3 point)
        {
            FlyTo(point);
            phase = Phase.Floating;
            ThrowDistance = Vector3.ProjectOnPlane(position - launch, Vector3.up).magnitude;
            Status = "Q: grab nearby ball";
        }

        internal void Drift(Vector3 movement)
        {
            if (Held) return;
            position += movement;
            view.position = position;
        }

        internal void Draw(Vector3 grip) => view.position = Held ? grip : position;
        internal void SetVisible(bool visible)
        {
            if (view != null) view.gameObject.SetActive(visible);
        }

        internal void DestroyView()
        {
            if (view != null) Object.Destroy(view.gameObject);
        }
    }
}
