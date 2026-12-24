using UnityEngine;

namespace OtterLocomotion.Playground
{
    // OtterCamera places the ribbon camera afresh each frame. Retain its pointer anchor
    // and yaw, then look down into the channel when the near bank would hide a dive.
    [DefaultExecutionOrder(550), RequireComponent(typeof(OtterCamera))]
    public sealed class RiverView : MonoBehaviour
    {
        public CrestRiver river;
        [Range(.75f, 1)] public float framing = .86f;
        Camera view;
        OtterCamera follow;
        float depth, lean;

        void Awake()
        {
            view = GetComponent<Camera>();
            follow = GetComponent<OtterCamera>();
        }

        void LateUpdate()
        {
            var actor = follow.controls;
            if (!actor || !follow.isActiveAndEnabled || !follow.ribbonView) return;
            float blend = 1 - Mathf.Exp(-Time.deltaTime * 6);
            depth = Mathf.Lerp(depth, actor.DivePath.Depth, blend);
            float near = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.38f, 1.52f, actor.transform.position.x));
            float dive = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.04f, .79f, actor.DivePath.Depth));
            float bankDive = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, .42f, actor.DivePath.Depth));
            lean = Mathf.Lerp(lean, Mathf.Lerp(25*dive, 30 + 28*bankDive, near), blend);

            view.orthographicSize = Mathf.Min(view.orthographicSize * framing, 3.36f / view.aspect);
            var rotation = transform.rotation * Quaternion.Euler(lean, 0, 0);
            var offset = (2 * OtterCamera.RibbonAnchor - Vector2.one) * view.orthographicSize;
            var target = actor.transform.position;
            target.y = river.water.SurfaceY - .47f * depth;
            transform.SetPositionAndRotation(target - rotation * new Vector3(offset.x * view.aspect, offset.y, 12), rotation);
        }
    }
}
