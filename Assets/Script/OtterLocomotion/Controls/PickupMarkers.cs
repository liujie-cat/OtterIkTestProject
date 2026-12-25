using UnityEngine;

namespace OtterLocomotion
{
    // One shared material. The range lies on the surface, the smaller rings face the camera
    // so their centres agree with the projected sphere centres used by selection.
    internal sealed class PickupMarkers
    {
        readonly Material material;
        readonly Transform circle;
        readonly MeshRenderer landing;
        readonly LineRenderer arc, trail;
        readonly MeshRenderer[] halos;
        readonly OtterFloatBall[] balls;
        readonly MaterialPropertyBlock data = new MaterialPropertyBlock();

        internal PickupMarkers(Shader shader, OtterFloatBall[] balls)
        {
            this.balls = balls;
            material = new Material(shader) { hideFlags = HideFlags.DontSave };
            circle = Marker("Pickup range", 1).transform;
            landing = Marker("Throw landing", 3);
            arc = Line("Throw preview", 4);
            trail = Line("Throw wind", 5);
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

        LineRenderer Line(string name, int style)
        {
            var obj = new GameObject(name) { hideFlags = HideFlags.DontSave };
            var line = obj.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.useWorldSpace = true;
            line.textureMode = LineTextureMode.Stretch;
            line.positionCount = 33;
            SetStyle(line, style);
            line.enabled = false;
            return line;
        }

        static float Pixel(Camera cam, Vector3 point)
        {
            float half = cam.orthographic ? cam.orthographicSize :
                Vector3.Dot(point - cam.transform.position, cam.transform.forward) * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * .5f);
            return 2f * half / Mathf.Max(1, cam.pixelHeight);
        }

        void DrawLine(Camera cam, LineRenderer line, ThrowArc path, float from, float to, float width)
        {
            line.enabled = true;
            line.widthMultiplier = width * Pixel(cam, path.origin);
            for (int i = 0; i < line.positionCount; i++)
                line.SetPosition(i, path.At(Mathf.Lerp(from, to, i / (line.positionCount - 1f))));
        }

        internal void Aim(Camera cam, ThrowArc path, ThrowArc.Hit hit, float radius)
        {
            DrawLine(cam, arc, path, 0, hit.time, 5f);
            landing.gameObject.SetActive(true);
            SetStyle(landing, hit.solid ? 6 : 3);
            var t = landing.transform;
            Vector3 contact = hit.centre - hit.normal * radius;
            // Bias toward the camera along the sight line to keep the ring
            // above the ripples without shifting its centre off the cursor.
            Vector3 towardView = cam.orthographic ? -cam.transform.forward : (cam.transform.position - contact).normalized;
            t.SetPositionAndRotation(contact + towardView * (.5f * radius), Quaternion.FromToRotation(Vector3.back, hit.normal));
            t.localScale = Vector3.one * Mathf.Max(radius * 5.4f, 44f * Pixel(cam, hit.centre));
        }

        internal void Wait(Camera cam, Vector3 grip, float radius)
        {
            arc.enabled = false;
            landing.gameObject.SetActive(true);
            SetStyle(landing, 7);
            landing.transform.SetPositionAndRotation(grip, cam.transform.rotation);
            landing.transform.localScale = Vector3.one * Mathf.Max(radius * 4.5f, 36f * Pixel(cam, grip));
        }

        internal void HideAim()
        {
            arc.enabled = false;
            landing.gameObject.SetActive(false);
        }

        internal void Trail(Camera cam, ThrowArc path, float age)
        {
            if (cam) DrawLine(cam, trail, path, Mathf.Max(0f, age - .125f), age, 8f);
        }

        internal void HideTrail() => trail.enabled = false;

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
            if (arc) Object.Destroy(arc.gameObject);
            if (trail) Object.Destroy(trail.gameObject);
            if (landing) Object.Destroy(landing.gameObject);
            foreach (var halo in halos) if (halo) Object.Destroy(halo.gameObject);
            if (circle) Object.Destroy(circle.gameObject);
            Object.Destroy(material);
        }
    }
}
