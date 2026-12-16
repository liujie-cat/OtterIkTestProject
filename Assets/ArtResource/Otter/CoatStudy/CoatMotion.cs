using UnityEngine;

namespace OtterLocomotion
{
    // Optional visual study. The locomotion solver never reads this component.
    [DefaultExecutionOrder(1500)]
    public sealed class CoatMotion : MonoBehaviour
    {
        static readonly int Flow = Shader.PropertyToID("_Flow");
        static readonly int Drift = Shader.PropertyToID("_Drift");
        static readonly int IvoryLocks = Shader.PropertyToID("_IvoryLocks");
        readonly Transform[] spine = new Transform[3];
        readonly Vector3[] previous = new Vector3[3];
        readonly Quaternion[] orientation = new Quaternion[3];
        readonly float[] pressure = new float[3], shear = new float[3];
        MaterialPropertyBlock props;
        Renderer tufts;
        Mesh transientCards;
        [Tooltip("Show the two optional cheek cards.")]
        public bool cheekTufts = true;
        [Range(0,1.5f), Tooltip("Contrast of the short locks on the brow, crown and cheeks.")]
        public float faceFur = 1f;
        [Range(0,1.5f), Tooltip("Contrast of the pale locks from the chest down the belly.")]
        public float bellyFur = 1f;

        public void AttachTufts(MeshRenderer cards, Mesh mesh)
        {
            tufts = cards;
            transientCards = mesh;
        }

        void OnDestroy()
        {
            if (tufts) Destroy(tufts.gameObject);
            if (transientCards) Destroy(transientCards);
        }
        Water water;
        SkinnedMeshRenderer skin;
        LimbStrokeAnimator limbs;
        PathRider rider;
        OtterLocomotionBrain brain;
        // A single pulse on acceleration, not a continuously scrolling texture.
        const float SweepSeconds = .34f;
        float sweep = 1f, loft;
        public const string Bib = "CoatBib", Mantle = "CoatMantle";
        [Range(0,1), Tooltip("Set to zero to keep the painted coat without changing the silhouette.")]
        public float relief = 1f;
        int bib = -1, mantle = -1;
        bool armed;
        bool ready;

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
            if (tufts) tufts.enabled=false;
            if (!skin) return;
            if (bib >= 0) skin.SetBlendShapeWeight(bib,0);
            if (mantle >= 0) skin.SetBlendShapeWeight(mantle,0);
        }

        public void Bind(SkinnedMeshRenderer target, OtterLocomotionBrain owner)
        {
            skin = target;
            bib = skin.sharedMesh.GetBlendShapeIndex(Bib);
            mantle = skin.sharedMesh.GetBlendShapeIndex(Mantle);
            brain = owner;
            limbs = owner.GetComponent<LimbStrokeAnimator>();
            rider = owner.GetComponent<PathRider>();
            water = FindFirstObjectByType<Water>();
            props = new MaterialPropertyBlock();
            spine[0] = OtterRig.FindActiveBone(owner.transform, OtterRig.Chest);
            spine[1] = OtterRig.FindActiveBone(owner.transform, "spine_02.x");
            spine[2] = OtterRig.FindActiveBone(owner.transform, OtterRig.Hip);
            if (!spine[0] || !spine[1] || !spine[2])
                Debug.LogError("Paper Coat needs the chest, ribs and hip of the sea otter rig.", this);
            ready = false;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (!brain || !skin || !spine[0] || !spine[1] || !spine[2] || dt < 1e-5f) return;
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
            ready = true;
            loft = Mathf.Lerp(loft,1f-2f*pressure[1],1f-Mathf.Exp(-dt/.35f));
            skin.GetPropertyBlock(props);
            var flow = new Vector4(pressure[0],pressure[1],pressure[2],loft);
            Vector2 lift = Lift(flow) * (100f * Mathf.Clamp01(relief));
            if (bib >= 0) skin.SetBlendShapeWeight(bib,lift.x);
            if (mantle >= 0) skin.SetBlendShapeWeight(mantle,lift.y);
            props.SetVector(Flow,flow);
            props.SetVector(IvoryLocks,new Vector4(faceFur,bellyFur,0,0));
            props.SetVector(Drift,new Vector4(shear[0],shear[1],shear[2],sweep));
            skin.SetPropertyBlock(props);
            if (tufts)
            {
                tufts.enabled=cheekTufts;
                if (cheekTufts) tufts.SetPropertyBlock(props);
            }
        }
    }
}
