using UnityEngine;
using OtterBrook.Crest;

namespace OtterLocomotion.Playground
{
    // One surface for contacts, a pre-wake layer for hull lift and a controlled test current.
    [DefaultExecutionOrder(1200), RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class CrestRiver : MonoBehaviour, IWaterCurrent, IWaterSurface, IWaterForecast, IWaveLayers
    {
        public Water water;
        public Transform swimmer;
        [Range(0, 6)] public float windSpeed = 2.4f;
        [Range(-180, 180)] public float windDirection = 23;
        [Header("River flow")]
        [Tooltip("Centre channel speed in m/s. Set to zero for still water.")]
        [Range(0, .35f)] public float current = .12f;
        [Tooltip("0 runs down -Z, 90 across +X, 180 along +Z.")]
        [Range(-180, 180)] public float currentAngle;
        [Tooltip("Bank and bed attenuation and the cross-channel meander. Zero gives a uniform test flow.")]
        [Range(0, 1)] public float shear = .85f;

        [Tooltip("C pauses the current, V reverses it, X rotates it by a quarter turn.")]
        public bool pauseCurrent;
        Vector3 direction;
        Vector2 streamOffset;
        Transform hip, head;

        void OnEnable()
        {
            water.Current = this;
            water.Surface = this;
        }
        void OnDisable()
        {
            if (water && ReferenceEquals(water.Current, this)) water.Current = null;
            if (water && ReferenceEquals(water.Surface, this)) water.Surface = null;
        }

        Vector3 TargetVelocity()
        {
            float a = currentAngle * Mathf.Deg2Rad;
            return pauseCurrent ? Vector3.zero : current * new Vector3(Mathf.Sin(a), 0, -Mathf.Cos(a));
        }

        public Vector3 VelocityAt(Vector3 point)
        {
            if (shear <= 0 || direction == Vector3.zero) return direction;
            float bank = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.72f, RiverBanks.HalfWidth, Mathf.Abs(point.x)));
            float bed = Mathf.Clamp01((water.SurfaceY - point.y) / (water.SurfaceY - water.FloorY));
            float run = Mathf.Sin(point.z * 2.65f + point.x * .84f);
            float speed = (1 - .79f * bank) * (1 - .74f * bed * bed);
            Vector3 cross = new Vector3(-direction.z, 0, direction.x);
            return Vector3.Lerp(direction, speed * (direction + .32f * run * cross), shear);
        }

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
            head = OtterRig.FindActiveBone(swimmer, OtterRig.Head);
            hip = OtterRig.FindActiveBone(swimmer, OtterRig.Hip);
            SetWind();
        }

        OtterBasin.IBasin basin;
        void Start()
        {
            direction = TargetVelocity();
            basin = OtterBasin.BasinAssets.Create?.Invoke(gameObject);
            if (basin == null)
            {
                Debug.LogWarning("BASIN analytical preview only. Install Crest 5 for GPU waves.");
                return;
            }
            var c = swimmer.GetComponent<OtterWaterContacts>();
            basin.Install(swimmer, surface, new[] { c.chest, c.muzzle, c.tail, c.leftPaw, c.rightPaw, c.leftWeb, c.rightWeb }, water.SurfaceY);
            SetWind();
        }

        bool IWaveLayers.Background(Vector3 p, out float height)
        {
            height = water.SurfaceY;
            if (basin == null || !basin.Sample(p, true, out float rise)) return false;
            height += rise;
            return true;
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1)) { pauseCurrent = true; windSpeed = 0; }
            if (Input.GetKeyDown(KeyCode.F2)) { pauseCurrent = false; windSpeed = 2.4f; current = .12f; currentAngle = 0; }
            if (Input.GetKeyDown(KeyCode.F3)) { pauseCurrent = false; windSpeed = 4; current = .27f; currentAngle = 90; }
            if (Input.GetKeyDown(KeyCode.C)) pauseCurrent = !pauseCurrent;
            if (Input.GetKeyDown(KeyCode.V)) currentAngle = Mathf.DeltaAngle(0, currentAngle + 180);
            if (Input.GetKeyDown(KeyCode.X)) currentAngle = Mathf.DeltaAngle(0, currentAngle + 90);
        }

        // Change flow on physics ticks so a reversal never kicks a flipper in a single frame.
        void FixedUpdate() => direction = Vector3.MoveTowards(direction, TargetVelocity(), Time.fixedDeltaTime * .6f);

        void SetWind()
        {
            basin?.Wind(windSpeed, windDirection);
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

        // The GPU readback follows the swimmer and cannot predict the wave at
        // arrival. Use the river datum for ballistics, then float on live water.
        float IWaterForecast.ForecastHeight(Vector3 point, float secondsAhead) =>
            basin == null ? Height(point, secondsAhead) : water.SurfaceY;

        // Vertical part of ComputeGerstner in the deep channel (all four depth weights = 1).
        public float Height(Vector3 point, float secondsAhead = 0f)
        {
            float h = water.SurfaceY;
            if (basin != null) return basin.Sample(point, false, out float rise) ? h + rise : h;
            float time = Time.time + secondsAhead;
            for (int i = 0; i < 4; i++)
                h += amplitude[i] * Mathf.Cos(k[i] * (x[i] * point.x + z[i] * point.z) - omega[i] * time + Phase[i]);
            return h;
        }

        // Store events in world space. A turn must leave the old waves behind.
        public void Disturb(Vector3 point, Vector3 direction, float strength, float radius, float foam)
        {
            if (strength <= 0) return;
            impulses[next] = new Vector4(point.x, point.z, Time.time, strength);
            flow[next] = new Vector4(direction.x, direction.z, radius, foam);
            emittedFrame[next] = Time.frameCount;
            next = (next + 1) % Capacity;
        }

        readonly int[] emittedFrame = new int[Capacity];

        void LateUpdate()
        {
            if (lastWind != new Vector2(windSpeed, windDirection)) SetWind();
            // Snap to a whole cell to keep the detailed wave grid stable around the swimmer.
            transform.position = new Vector3(0, water.SurfaceY, Mathf.Round(swimmer.position.z * 40) / 40);
            surface.SetFloat("_Clock", Time.time);
            if (head && hip)
            {
                Vector3 mid = (head.position + hip.position) * .5f;
                surface.SetVector("_Swimmer", new Vector4(mid.x, mid.y, mid.z,
                    Mathf.InverseLerp(.12f, .53f, water.SurfaceY - mid.y)));
            }
            // Integrate the field. Changing direction must not teleport older crests.
            for (int i = 0; i < Capacity; i++)
            {
                ref Vector4 p = ref impulses[i];
                if (p.w <= 0 || Time.time - p.z > 1.16f || emittedFrame[i] == Time.frameCount) continue;
                Vector3 delta = VelocityAt(new Vector3(p.x, water.SurfaceY, p.y)) * Time.deltaTime;
                p.x += delta.x;
                p.y += delta.z;
            }
            streamOffset += new Vector2(direction.x, direction.z) * Time.deltaTime;
            surface.SetVector("_StreamOffset", streamOffset);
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
            {
                // Keep 2.5 cm cells within 2.55 m of the swimmer. Spread the outer rows
                // to ±5.7 m for the widest lookout without increasing the vertex count.
                int row = j - length / 2;
                int outer = row - Mathf.Clamp(row, -102, 102);
                for (int i = 0; i <= width; i++)
                {
                    int a = i + (width + 1) * j, b = a + width + 1;
                    points[a] = new Vector3(i - width / 2, 0, row + 2 * outer) * .025f;
                    if (i == width || j == length) continue;
                    indices[t++] = a; indices[t++] = b; indices[t++] = b + 1;
                    indices[t++] = a; indices[t++] = b + 1; indices[t++] = a + 1;
                }
            }
            return new Mesh { name = "Crest channel", vertices = points, triangles = indices,
                bounds = new Bounds(Vector3.zero, new Vector3(5.6f, .4f, 2 * points[points.Length - 1].z)) };
        }

        void OnDestroy()
        {
            Destroy(spectrum);
            Destroy(patch);
            Destroy(surface);
        }
    }
}
