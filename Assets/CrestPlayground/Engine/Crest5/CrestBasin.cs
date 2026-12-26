using UnityEngine;
using WaveHarmonic.Crest;
using static UnityEngine.Mathf;

namespace OtterBasin
{
    [DefaultExecutionOrder(1500)]
    public sealed class CrestBasin : MonoBehaviour, IBasin
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bind() => BasinAssets.Create = go => go.AddComponent<CrestBasin>();

        WaterRenderer ocean;
        ShapeFFT shape;
        Transform swimmer;
        Material surface;
        DynamicWavesLodSettings dynamics;
        FoamLodSettings foam;
        readonly Vector4[] lod = new Vector4[4];
        readonly System.Collections.Generic.List<Vector4> tiles = new System.Collections.Generic.List<Vector4>(16);
        static readonly int TileId = Shader.PropertyToID("g_Crest_SamplingParametersCascadeAnimatedWaves");

#if UNITY_EDITOR
        // A renderer created in Play Mode skips the inspector's Reset. Crest
        // validates these references when the inactive root is first enabled,
        // even though the basin uses its own surface shader.
        static void PrepareEditorRenderer(WaterRenderer renderer, BasinAssets assets)
        {
            using var settings = new UnityEditor.SerializedObject(renderer);
            var resources = settings.FindProperty("_Resources");
            var perCamera = settings.FindProperty("_EditorMultipleViewpoints");
            if (resources == null || perCamera == null)
                throw new System.InvalidOperationException("Check the Crest 5 WaterRenderer resource and viewpoint settings.");
            resources.objectReferenceValue = assets.rendererResources;
            // Physics queries run outside camera rendering. Keep one wave field
            // centred on the swimmer, just as in the standalone player.
            perCamera.boolValue = false;
            settings.ApplyModifiedPropertiesWithoutUndo();
            const string materials = "Packages/com.waveharmonic.crest/Runtime/Materials/";
            renderer.Surface.Material = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(materials + "Water.mat");
            renderer.Meniscus.Material = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(materials + "Meniscus.mat");
        }
#endif

        public void Install(Transform target, Material material, Transform[] contacts, float height)
        {
            swimmer = target;
            surface = material;
            var assets = Resources.Load<BasinAssets>("BasinAssets");
            if (!assets || !assets.rendererResources || !(assets.riverSpectrum is WaveSpectrum spectrum))
                throw new System.InvalidOperationException("Crest 5 installed but the basin spectrum or renderer resources are missing.");
            var root = new GameObject("Crest 5 | test basin");
            root.SetActive(false);
            root.transform.position = Vector3.up * height;
            ocean = root.AddComponent<WaterRenderer>();
#if UNITY_EDITOR
            PrepareEditorRenderer(ocean, assets);
#endif
            ocean.Viewer = Camera.main;
            ocean.Viewpoint = swimmer;
            ocean.PrimaryLight = RenderSettings.sun ? RenderSettings.sun : FindFirstObjectByType<Light>();
            ocean.Surface.Enabled = false;
            ocean.Underwater.Enabled = false;
            ocean.Reflections.Enabled = false;
            ocean.ShadowLod.Enabled = false;
            ocean.LodLevels = lod.Length;
            ocean.LodResolution = 128;
            ocean.ScaleRange = Vector2.one;
            ocean.WindTurbulence = .31f;
            var ripples = ocean.DynamicWavesLod;
            ripples.Enabled = true;
            ripples.SimulationFrequency = 50;
            ripples.Settings = dynamics = ScriptableObject.CreateInstance<DynamicWavesLodSettings>();
            dynamics.Damping = .09f;
            dynamics.HorizontalDisplace = .85f;
            dynamics.DisplaceClamp = .18f;
            var froth = ocean.FoamLod;
            froth.Enabled = true;
            froth.Prewarm = false;
            froth.SimulationFrequency = 25;
            froth.Settings = foam = ScriptableObject.CreateInstance<FoamLodSettings>();
            foam.FoamFadeRate = 1.36f;
            foam.WaveFoamCoverage = .63f;
            foam.WaveFoamStrength = 1.55f;
            var waves = new GameObject("Wind spectrum");
            waves.transform.SetParent(root.transform, false);
            shape = waves.AddComponent<ShapeFFT>(LodInputMode.Global);
            shape.Spectrum = spectrum;
            shape.Resolution = 64;
            root.SetActive(true);
            for (int i = 0; i < contacts.Length; i++)
            {
                var push = contacts[i].gameObject.AddComponent<SphereWaterInteraction>();
                push.Radius = i == 0 ? .115f : (i == 3 || i == 4) ? .047f : .063f;
                push.Weight = .58f;
                push.VelocityOffset = .018f;
                push.CompensateForWaveMotion = .18f;
            }
            Debug.Log($"BASIN Crest 5 FFT {shape.Resolution}, {contacts.Length} interaction points");
        }

        public void Wind(float speed, float direction)
        {
            ocean.WindSpeed = speed * 3.6f;
            ocean.WindDirection = direction;
            shape.Weight = .14f * Clamp01(speed);
        }

        // Keep the interior samples in fixed world slots across delayed GPU reads.
        const int N = 17;
        const float Step = .105f;
        readonly Vector3[] grid = new Vector3[N*N], full = new Vector3[N*N], swell = new Vector3[N*N];
        int x, z, reads;
        float fullAt = -1f, swellAt = -1f;
        static int Slot(int a, int b) => ((b%N+N)%N)*N + (a%N+N)%N;
        public bool Sample(Vector3 p, bool background, out float rise)
        {
            rise = 0;
            float u = p.x/Step, v = p.z/Step;
            if (Time.time - (background ? swellAt : fullAt) > .1f ||
                Max(Abs(u-x), Abs(v-z)) > N/2 - 2) return false;
            var h = background ? swell : full;
            int i = FloorToInt(u), j = FloorToInt(v);
            float a = Lerp(h[Slot(i,j)].y, h[Slot(i+1,j)].y, u-i);
            float b = Lerp(h[Slot(i,j+1)].y, h[Slot(i+1,j+1)].y, u-i);
            rise = Clamp(Lerp(a,b,v-j), -.09f, .09f);
            return true;
        }

        void Update()
        {
            if (!ocean || !swimmer || ocean.CollisionProvider == null || Time.timeScale == 0) return;
            int i = RoundToInt(swimmer.position.x/Step), j = RoundToInt(swimmer.position.z/Step);
            if (reads == 0 || i != x || j != z)
            {
                if (Max(Abs(i-x), Abs(j-z)) > 2) fullAt = swellAt = -1f;
                x = i;
                z = j;
                for (int b = z-N/2; b <= z+N/2; b++)
                    for (int a = x-N/2; a <= x+N/2; a++)
                        grid[Slot(a,b)] = new Vector3(a*Step,0,b*Step);
            }
            var provider = ocean.CollisionProvider;
            if (provider.RetrieveSucceeded(provider.Query(GetInstanceID(), .09f, grid, full, null, null)))
            {
                fullAt = Time.time;
                reads++;
            }
            if (provider.RetrieveSucceeded(provider.Query(~GetInstanceID(), .09f, grid, swell, null, null, CollisionLayer.AfterAnimatedWaves)))
                swellAt = Time.time;
        }

        void LateUpdate()
        {
            if (!ocean || !surface) return;
            var waves = Shader.GetGlobalTexture("g_Crest_CascadeAnimatedWaves");
            var froth = Shader.GetGlobalTexture("g_Crest_CascadeFoam");
            if (!waves || !froth) return;
            Shader.GetGlobalVectorArray(TileId, tiles);
            if (tiles.Count < lod.Length || tiles[0].z <= 0) return;
            for (int i = 0; i < lod.Length; i++)
            {
                var t = tiles[i];
                lod[i] = new Vector4(t.x,t.y,1/(t.z*waves.width),t.z);
            }
            surface.SetTexture("_BrookWaves", waves);
            surface.SetTexture("_BrookFoam", froth);
            surface.SetVectorArray("_BrookLod", lod);
            surface.SetFloat("_CrestOn", 1);
            if (Time.frameCount == 180)
                Debug.Log($"BASIN wave field={waves.width}, reads={reads}, background={swellAt:F2}, t={Time.time:F2}, height={full[Slot(x,z)].y:F5}");
        }

        void OnDestroy()
        {
            if (ocean) Destroy(ocean.gameObject);
            Destroy(dynamics);
            Destroy(foam);
        }
    }
}
