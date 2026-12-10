using UnityEngine;

namespace OtterLocomotion
{
    // The demo ball has three states: float on the surface, follow the grip,
    // and fly under gravity until the exact descending water crossing.
    internal sealed class OtterFloatBall
    {
        const float Gravity = 9.81f;
        readonly Transform view;
        readonly float radius;
        Vector3 position, velocity, launch;
        bool flying;

        internal bool Held { get; private set; }
        internal Vector3 Position => position;
        internal string Status { get; private set; } = "Q: grab nearby ball";
        internal float ThrowSpeed { get; private set; }
        internal float ThrowDistance { get; private set; }

        internal OtterFloatBall(Vector3 spawn, float surface, float length)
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
            var defaultMaterial = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline?.defaultMaterial;
            if (defaultMaterial != null) renderer.sharedMaterial = defaultMaterial;
            renderer.SetPropertyBlock(color);
            view = ball.transform;
            view.localScale = Vector3.one * (2f * radius);
            Draw(position);
        }

        internal bool TryGrab(Vector3 grip, float reach)
        {
            if (Held) return false;
            if ((grip - position).sqrMagnitude > reach * reach)
            {
                Status = "Move closer to grab the ball";
                return false;
            }
            Held = true;
            flying = false;
            position = grip;
            return true;
        }

        internal bool TryThrow(Vector3 grip, Vector3 aim, Vector3 carry, float surface, float speed)
        {
            if (!Held || grip.y <= surface || aim.sqrMagnitude < 1e-8f) return false;
            Held = false;
            flying = true;
            launch = position = grip;
            velocity = carry + speed * (Mathf.Cos(Mathf.PI / 6f) * aim.normalized + 0.5f * Vector3.up);
            ThrowSpeed = velocity.magnitude;
            ThrowDistance = 0f;
            Status = "Ball in flight";
            return true;
        }

        internal void Step(float dt, float surface)
        {
            if (!flying)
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
            position.y = surface + radius;
            flying = false;
            ThrowDistance = Vector3.ProjectOnPlane(position - launch, Vector3.up).magnitude;
            Status = "Q: grab nearby ball";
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
