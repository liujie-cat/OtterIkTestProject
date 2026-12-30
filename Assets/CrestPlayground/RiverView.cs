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
        [Tooltip("Visible width relative to swimming once the otter is upright.")]
        [Range(1f, 1.6f)] public float lookoutZoom = OtterControls.DefaultLookoutZoom;
        Camera view;
        OtterCamera follow;
        float depth, lean, throwExtra, throwRate;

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

            // Periscope already eases both directions, including an interrupted rise.
            // Zoom about the same water-plane anchor the steering projection uses.
            float zoom = actor.LookoutViewScale(lookoutZoom);
            // Limit the swimming view first so ultrawide displays still gain the full lookout range.
            view.orthographicSize = Mathf.Min(view.orthographicSize * framing, 3.36f / view.aspect) * zoom;
            var rotation = transform.rotation * Quaternion.Euler(lean, 0, 0);
            // Fit the whole throw circle around the existing pointer anchor.
            // Keep framing stable as the pointer sweeps around and the ball flies.
            var pickup = actor.Pickup;
            // Only the display changes. The targets continue to float and drift.
            if (pickup && pickup.isActiveAndEnabled)
                for (int i = 0; i < pickup.Count; i++)
                {
                    var item = pickup.Item(i);
                    // The camera can hide floating props, never revive stored or eaten ones.
                    bool visible = item.Suspended ? i == pickup.ChestItem || i == pickup.SlidingItem : item.Held || depth < .12f;
                    if (visible != item.View.gameObject.activeSelf) item.SetVisible(visible);
                }
            if (!pickup || !pickup.InFlight)
            {
                float extra = 0f;
                if (pickup && pickup.AimRange > 0f)
                {
                    float reach = pickup.AimRange + actor.BodyLength;
                    float pitch = Mathf.Abs((rotation * Vector3.forward).y);
                    float size = reach * Mathf.Max(1f / view.aspect, pitch) / .86f;
                    extra = Mathf.Max(0f, size - view.orthographicSize);
                }
                throwExtra = Mathf.SmoothDamp(throwExtra, extra, ref throwRate, extra > throwExtra ? .075f : .24f);
            }
            else throwRate = 0f;
            view.orthographicSize += throwExtra;
            var offset = (2 * OtterCamera.RibbonAnchor - Vector2.one) * view.orthographicSize;
            var target = actor.transform.position;
            target.y = river.water.SurfaceY - .47f * depth;
            transform.SetPositionAndRotation(target - rotation * new Vector3(offset.x * view.aspect, offset.y, 12), rotation);
        }
    }
}
