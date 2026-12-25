using UnityEngine;

namespace OtterLocomotion
{
    // One shared material. The range lies on the surface, the smaller rings face the camera
    // so their centres agree with the projected sphere centres used by selection.
    internal sealed class PickupMarkers
    {
        readonly Material material;
        readonly Transform circle;
        readonly MeshRenderer[] halos;
        readonly OtterFloatBall[] balls;
        readonly MaterialPropertyBlock data = new MaterialPropertyBlock();

        internal PickupMarkers(Shader shader, OtterFloatBall[] balls)
        {
            this.balls = balls;
            material = new Material(shader) { hideFlags = HideFlags.DontSave };
            circle = Marker("Pickup range", 1).transform;
            halos = new MeshRenderer[balls.Length];
            for (int i = 0; i < halos.Length; i++) halos[i] = Marker("Pickup highlight", 0);
        }

        MeshRenderer Marker(string name, int style)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Quad);
            obj.name = name;
            obj.hideFlags = HideFlags.DontSave;
            obj.GetComponent<Collider>().enabled = false;
            var draw = obj.GetComponent<MeshRenderer>();
            draw.sharedMaterial = material;
            draw.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SetStyle(draw, style);
            obj.SetActive(false);
            return draw;
        }

        void SetStyle(Renderer draw, int style)
        {
            data.SetFloat("_Style", style);
            draw.SetPropertyBlock(data);
        }

        internal void Show(Vector3 centre, float range, Camera view, bool[] available, int hover)
        {
            circle.gameObject.SetActive(true);
            circle.SetPositionAndRotation(centre + Vector3.up * .014f, Quaternion.Euler(90,0,0));
            circle.localScale = Vector3.one * (range / .46f);
            for (int i = 0; i < halos.Length; ++i)
            {
                var halo = halos[i];
                halo.gameObject.SetActive(available[i]);
                if (!available[i]) continue;
                var ball = balls[i];
                halo.transform.SetPositionAndRotation(ball.Position, view.transform.rotation);
                halo.transform.localScale = Vector3.one * (ball.Radius * (i == hover ? 4.6f : 4.1f));
                SetStyle(halo, i == hover ? 2 : 0);
            }
        }

        internal void Hide()
        {
            if (!circle.gameObject.activeSelf) return;
            circle.gameObject.SetActive(false);
            foreach (var halo in halos) halo.gameObject.SetActive(false);
        }

        internal void Dispose()
        {
            foreach (var halo in halos) if (halo) Object.Destroy(halo.gameObject);
            if (circle) Object.Destroy(circle.gameObject);
            Object.Destroy(material);
        }
    }
}
