using UnityEngine;
using OtterBrook.Crest;

namespace OtterLocomotion.Playground
{
    // Keep the navigation plane on Water. Small waves displace the visible surface and
    // determine local contact, but do not feed the otter's own wake back into its IK.
    [DefaultExecutionOrder(1200), RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class CrestRiver : MonoBehaviour
    {
        public Water water;
        public Transform swimmer;
        [Range(0, 6)] public float windSpeed = 2.4f;
        [Range(-180, 180)] public float windDirection = 23;
        [Range(0, 1)] public float current = .075f;

        const int Capacity = 32; // Matches _Impulses in River.shader
        readonly Vector4[] impulses = new Vector4[Capacity];
        readonly Vector4[] flow = new Vector4[Capacity];
        int next;
        OceanWaveSpectrum spectrum;
        Vector4 k, x, z, amplitude, omega;
        static readonly Vector4 Phase = new Vector4(.2f, 1.7f, 4, 5);
        Vector2 lastWind;
        Mesh patch;
        Material surface;

        void Awake()
        {
            surface = GetComponent<MeshRenderer>().material;
            GetComponent<MeshFilter>().sharedMesh = patch = Grid();
            spectrum = ScriptableObject.CreateInstance<OceanWaveSpectrum>();
            spectrum.ApplyPiersonMoskowitzSpectrum();
            SetWind();
        }

        void SetWind()
        {
            lastWind = new Vector2(windSpeed, windDirection);
            var wavelengths = new Vector4(.115f, .213f, .392f, .73f);
            var angles = new Vector4(47, -26, 13, -8);
            for (int i = 0; i < 4; i++)
            {
                float length = wavelengths[i], angle = (windDirection + angles[i]) * Mathf.Deg2Rad;
                k[i] = 2 * Mathf.PI / length;
                x[i] = Mathf.Cos(angle);
                z[i] = Mathf.Sin(angle);
                omega[i] = k[i] * OceanWaveSpectrum.ComputeWaveSpeed(length) * .63f;
                float a = spectrum.GetAmplitude(length, 1, Mathf.Max(.01f, windSpeed), out _);
                amplitude[i] = Mathf.Min(a * .32f, length * .012f) * Mathf.Min(1.5f, windSpeed / 3);
            }
            surface.SetVector("_WaveK", k);
            surface.SetVector("_WaveX", x);
            surface.SetVector("_WaveZ", z);
            surface.SetVector("_Amplitude", amplitude);
            surface.SetVector("_Omega", omega);
        }

        // Vertical part of ComputeGerstner in the deep channel (all four depth weights = 1).
        public float Height(Vector3 point)
        {
            float h = water.SurfaceY;
            for (int i = 0; i < 4; i++)
                h += amplitude[i] * Mathf.Cos(k[i] * (x[i] * point.x + z[i] * point.z) - omega[i] * Time.time + Phase[i]);
            return h;
        }

        // Store events in world space. A turn must leave the old waves behind.
        public void Disturb(Vector3 point, Vector3 direction, float strength, float radius, float foam)
        {
            if (strength <= 0) return;
            impulses[next] = new Vector4(point.x, point.z, Time.time, strength);
            flow[next] = new Vector4(direction.x, direction.z, radius, foam);
            next = (next + 1) % Capacity;
        }

        void LateUpdate()
        {
            if (lastWind != new Vector2(windSpeed, windDirection)) SetWind();
            // Snap to a whole cell so vertices already in view stay still as the camera tracks.
            transform.position = new Vector3(0, water.SurfaceY, Mathf.Round(swimmer.position.z * 40) / 40);
            surface.SetFloat("_Clock", Time.time);
            surface.SetFloat("_Current", current);
            surface.SetVectorArray("_Impulses", impulses);
            surface.SetVectorArray("_Flow", flow);
        }

        static Mesh Grid()
        {
            const int width = 224, length = 288;
            var points = new Vector3[(width + 1) * (length + 1)];
            var indices = new int[width * length * 6];
            int t = 0;
            for (int j = 0; j <= length; j++)
            for (int i = 0; i <= width; i++)
            {
                int a = i + (width + 1) * j, b = a + width + 1;
                points[a] = new Vector3(i - width / 2, 0, j - length / 2) * .025f;
                if (i == width || j == length) continue;
                indices[t++] = a; indices[t++] = b; indices[t++] = b + 1;
                indices[t++] = a; indices[t++] = b + 1; indices[t++] = a + 1;
            }
            return new Mesh { name = "Crest channel", vertices = points, triangles = indices,
                bounds = new Bounds(Vector3.zero, new Vector3(5.6f, .4f, 7.2f)) };
        }

        void OnDestroy()
        {
            Destroy(spectrum);
            Destroy(patch);
            Destroy(surface);
        }
    }
}
