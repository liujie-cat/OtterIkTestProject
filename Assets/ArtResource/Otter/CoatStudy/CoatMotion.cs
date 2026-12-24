using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OtterLocomotion
{
    // Optional visual study. The locomotion solver never reads this component.
    [DefaultExecutionOrder(1500), DisallowMultipleComponent]
    public sealed class CoatMotion : MonoBehaviour
    {
        [SerializeField] SkinnedMeshRenderer coatModel;
        [SerializeField] Material paper, tufts;
        [SerializeField] Shader sliceShader;
        public Shader SliceShader => sliceShader;
        public CoatStyle style;
        [Range(2f, 4f)] public float pixelSize = 2f;
        [Range(1f, 3f)] public float layerSpacing = 1f;
        OtterSlices slices;
        public int LayerCount => slices?.Count ?? 0;
        [Range(0f, 2f)] public float sheen = .95f;
        public SkinnedMeshRenderer Display => skin;
        SkinnedMeshRenderer source;
        int[] motionShapes;
        bool wasHidden;
        static readonly int Flow = Shader.PropertyToID("_Flow");
        static readonly int Drift = Shader.PropertyToID("_Drift");
        static readonly int Contact = Shader.PropertyToID("_FurContact");
        OtterControls controls;
        static readonly int IvoryLocks = Shader.PropertyToID("_IvoryLocks");
        static readonly int Sheen = Shader.PropertyToID("_Sheen");
        Sampler sampler;
        public Sampler Signals => sampler ??= new Sampler(GetComponent<OtterLocomotionBrain>());
        MaterialPropertyBlock props;
        static readonly int Tufts = Shader.PropertyToID("_Tufts");
        [Tooltip("Show the skinned collar, flank and belly cards.")]
        public bool furCards = true;
        [Range(0,1.5f), Tooltip("Contrast of the short locks on the brow, crown and cheeks.")]
        public float faceFur = 1f;
        [Range(0,1.5f), Tooltip("Contrast of the pale locks from the chest down the belly.")]
        public float bellyFur = 1f;

        SkinnedMeshRenderer skin;
        public const string Bib = "CoatBib", Mantle = "CoatMantle";
        [Range(0,1), Tooltip("Set to zero to keep the painted coat without changing the silhouette.")]
        public float relief = 1f;
        int bib = -1, mantle = -1;

        // The browser player has no Motion Lab. Apply its default at startup,
        // including when Unity reuses the scene from an incremental build.
        void Awake()
        {
            if (Application.platform != RuntimePlatform.WebGLPlayer) return;
            style = CoatStyle.PixelMantle;
            enabled = true;
        }

        // Both keys partition one displacement field. Fluke pressure flattens
        // the coat promptly; the existing filtered loft delays its return.
        public static Vector2 Lift(Vector4 flow)
        {
            float recovery = Mathf.Lerp(.38f,1f,Mathf.Clamp01(.5f+.5f*flow.w));
            float bibPressure = Mathf.Lerp(flow.x,flow.y,.46f);
            float mantlePressure = .15f*flow.x+.42f*flow.y+.43f*flow.z;
            return recovery * new Vector2(1f-Mathf.SmoothStep(0,1,Mathf.Clamp01(bibPressure)),
                1f-Mathf.SmoothStep(0,1,Mathf.Clamp01(mantlePressure)));
        }

        void OnDisable()
        {
            slices?.Dispose();
            slices = null;
            if (source) source.forceRenderingOff = wasHidden;
            if (skin)
            {
                skin.enabled = false;
                Destroy(skin.gameObject);
            }
            source = skin = null;
        }

        // The simulation keeps its original vertex and triangle streams for
        // buoyancy, contact and IK. Only the solved skeleton is shared.
        void CreateDisplay()
        {
            var owner = GetComponent<OtterLocomotionBrain>();
            controls = GetComponent<OtterControls>();
            var target = SkinVolume.FindSkin(transform);
            var model = coatModel;
            if (!owner || !target || !model || !model.sharedMesh || !paper || !tufts ||
                !paper.shader.isSupported || !tufts.shader.isSupported)
                throw new System.InvalidOperationException("Paper Coat needs the otter rig, coat model and both supported materials.");
            var mesh = model.sharedMesh;
            bib = mesh.GetBlendShapeIndex(Bib);
            mantle = mesh.GetBlendShapeIndex(Mantle);
            var byName = target.bones.ToDictionary(b => b.name);
            var bones = model.bones.Select(b => byName.TryGetValue(b.name, out var t) ? t : null).ToArray();
            motionShapes = Enumerable.Range(0, target.sharedMesh.blendShapeCount)
                .Select(i => mesh.GetBlendShapeIndex(target.sharedMesh.GetBlendShapeName(i))).ToArray();
            if (bib < 0 || mantle < 0 || mesh.subMeshCount != 2 || bones.Any(b => !b) || motionShapes.Any(i => i < 0))
                throw new System.InvalidOperationException("Paper Coat is incompatible with this skeleton or its corrective shapes.");

            // Keep the display outside the measured hierarchy, even when the
            // solver rediscovers its skin after a jump or a rig reset.
            var go = new GameObject(name + " • Paper Coat") { layer = target.gameObject.layer, hideFlags = HideFlags.DontSave };
            SceneManager.MoveGameObjectToScene(go, gameObject.scene);
            skin = go.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = mesh;
            skin.bones = bones;
            skin.rootBone = target.rootBone;
            skin.sharedMaterials = new[] { paper, tufts };
            skin.quality = target.quality;
            skin.updateWhenOffscreen = target.updateWhenOffscreen;
            skin.shadowCastingMode = target.shadowCastingMode;
            skin.receiveShadows = target.receiveShadows;
            skin.renderingLayerMask = target.renderingLayerMask;
            skin.localBounds = target.localBounds;
            props = new MaterialPropertyBlock();
            source = target;
            wasHidden = source.forceRenderingOff;
            source.forceRenderingOff = true;
            skin.forceRenderingOff = wasHidden;
        }

        // Record the same pressure and drift even when the player wears the original skin.
        // Kept separate from rendering so a seek never needs to integrate earlier frames.
        public sealed class Sampler
        {
            readonly Transform[] spine = new Transform[3];
            readonly Vector3[] previous = new Vector3[3];
            readonly Quaternion[] orientation = new Quaternion[3];
            readonly float[] pressure = new float[3], shear = new float[3];
            Water water;
            LimbStrokeAnimator limbs;
            PathRider rider;
            OtterLocomotionBrain brain;
            // A single pulse on acceleration, not a continuously scrolling texture.
            const float SweepSeconds = .34f;
            float sweep = 1f, loft;
            bool armed;
            int lastFrame = -2;

            public Vector4 Flow { get; private set; }
            public Vector4 Drift { get; private set; }

            public Sampler(OtterLocomotionBrain owner)
            {
                brain = owner;
                limbs = owner.GetComponent<LimbStrokeAnimator>();
                rider = owner.GetComponent<PathRider>();
                water = Object.FindFirstObjectByType<Water>();
                spine[0] = OtterRig.FindActiveBone(owner.transform, OtterRig.Chest);
                spine[1] = OtterRig.FindActiveBone(owner.transform, "spine_02.x");
                spine[2] = OtterRig.FindActiveBone(owner.transform, OtterRig.Hip);
                if (!spine[0] || !spine[1] || !spine[2])
                    Debug.LogError("Paper Coat needs the chest, ribs and hip of the sea otter rig.", owner);
            }

            public void Step()
            {
                float dt = Time.deltaTime;
                // The recorder may sample after the live coat in the same frame.
                int frame = Time.frameCount;
                if (frame == lastFrame || !brain || !spine[0] || !spine[1] || !spine[2] || dt < 1e-5f) return;
                bool ready = frame == lastFrame + 1;
                lastFrame = frame;
                if (!ready)
                {
                    System.Array.Clear(pressure, 0, pressure.Length);
                    System.Array.Clear(shear, 0, shear.Length);
                    loft = 0f;
                    sweep = 1f;
                    armed = false;
                }
                float length = Mathf.Max(.1f, brain.BodyLength);
                bool airborne = rider && rider.JumpAirborne;
                float drive = limbs ? limbs.Fluke : 0f;
                // Read the upstream value from the previous step. Motion propagates
                // from chest to pelvis even as the dolphin wave leaves the water.
                for (int i = 2; i >= 0; --i)
                {
                    Transform b = spine[i];
                    Vector3 move = b.position - previous[i];
                    bool valid = ready && move.sqrMagnitude < length * length;
                    // The fur reacts to local pressure, not to drifting with the river.
                    if (valid && !airborne && water) move -= water.CurrentAt(b.position) * dt;
                    Vector3 velocity = valid ? move / (dt * length) : Vector3.zero;
                    Vector3 axis = i == 0 ? b.position - spine[1].position : spine[i-1].position - b.position;
                    axis.Normalize();
                    Quaternion delta = b.rotation * Quaternion.Inverse(orientation[i]);
                    float roll = valid ? Vector3.Dot(axis, new Vector3(delta.x,delta.y,delta.z))
                        * Mathf.Sign(delta.w) * 2f / dt : 0f;
                    previous[i] = b.position;
                    orientation[i] = b.rotation;
                    float wet = airborne ? 0f : water ? Mathf.Clamp01(.65f + water.Depth(b.position)/(.32f*length)) : 1f;
                    float drag = Mathf.Clamp01(.15f * Mathf.Max(0, Vector3.Dot(velocity,axis)) + .81f * drive);
                    float target = wet * (i == 0 ? drag : Mathf.Lerp(drag,pressure[i-1],.74f));
                    float response = airborne ? .48f : target > pressure[i] ? .075f : .24f;
                    pressure[i] = Mathf.Lerp(pressure[i],target,1f-Mathf.Exp(-dt/response));
                    float lateral = Vector3.Dot(velocity, brain.transform.right);
                    float drift = wet * Mathf.Clamp(-.17f * roll - .18f * lateral,-1f,1f);
                    shear[i] = Mathf.Lerp(shear[i],drift,1f-Mathf.Exp(-dt/(airborne ? .36f : .14f)));
                }
                if (drive < .25f) armed = true;
                if (armed && !airborne && drive > .58f)
                {
                    sweep = 0f;
                    armed = false;
                }
                else sweep = Mathf.Min(1f, sweep + dt/SweepSeconds);
                loft = Mathf.Lerp(loft,1f-2f*pressure[1],1f-Mathf.Exp(-dt/.35f));
                Flow = new Vector4(pressure[0],pressure[1],pressure[2],loft);
                Drift = new Vector4(shear[0],shear[1],shear[2],sweep);
            }
        }

        void LateUpdate()
        {
            if (Time.timeScale == 0f) return;
            if (!skin)
            {
                try { CreateDisplay(); }
                catch (System.Exception error)
                {
                    enabled = false;
                    Debug.LogException(error, this);
                    return;
                }
            }
            var t = source.transform;
            skin.transform.SetPositionAndRotation(t.position, t.rotation);
            skin.transform.localScale = t.lossyScale;
            skin.enabled = source.enabled && source.gameObject.activeInHierarchy;
            for (int i = 0; i < motionShapes.Length; i++)
                skin.SetBlendShapeWeight(motionShapes[i], source.GetBlendShapeWeight(i));
            var signals = Signals;
            signals.Step();
            bool hasBall = controls && controls.isActiveAndEnabled && controls.HasFloatBall;
            Apply(skin, props, bib, mantle, signals.Flow, signals.Drift, relief, furCards, faceFur, bellyFur, sheen,
                hasBall ? controls.FloatBallPosition : Vector3.zero, hasBall ? controls.BallRadius : 0f);
            if (style != CoatStyle.Paper && controls && sliceShader && sliceShader.isSupported)
            {
                slices ??= new OtterSlices(controls.PointerCamera, skin, sliceShader);
                slices.Set(style, transform.position, controls.BodyLength, pixelSize, layerSpacing);
            }
            else if (slices != null)
            {
                slices.Dispose();
                slices = null;
            }
        }

        public static void Apply(SkinnedMeshRenderer skin, MaterialPropertyBlock props, int bib, int mantle,
            Vector4 flow, Vector4 drift, float relief, bool furCards, float faceFur, float bellyFur, float sheen,
            Vector3 centre = default, float radius = 0f)
        {
            skin.GetPropertyBlock(props);
            Vector2 lift = Lift(flow) * (100f * Mathf.Clamp01(relief));
            if (bib >= 0) skin.SetBlendShapeWeight(bib,lift.x);
            if (mantle >= 0) skin.SetBlendShapeWeight(mantle,lift.y);
            props.SetVector(Flow,flow);
            props.SetVector(IvoryLocks,new Vector4(faceFur,bellyFur,0,0));
            props.SetVector(Drift,drift);
            props.SetVector(Contact, new Vector4(centre.x, centre.y, centre.z, radius));
            props.SetFloat(Tufts,furCards ? 1 : 0);
            props.SetFloat(Sheen, sheen);
            skin.SetPropertyBlock(props);
        }
    }
}
