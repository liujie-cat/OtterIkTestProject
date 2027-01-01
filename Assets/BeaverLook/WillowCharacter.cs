using UnityEngine;

namespace BeaverLook
{
    // The imported body is animated by Beaver.controller. Layer the relaxed
    // foreleg pose after animation only while the animal is standing upright.
    [DefaultExecutionOrder(250)]
    public sealed class WillowCharacter : MonoBehaviour
    {
        public SkinnedMeshRenderer body, teeth, tongue;
        public Mesh fullSkin, trunk;
        public Transform spine, chest;
        Vector3 spineBase, chestBase, spinePose, chestPose;
        public MeshRenderer portrait;
        public Transform head;
        public Transform[] forelegs;
        [HideInInspector] public Quaternion[] relaxedPaws;
        public bool original;
        MaterialPropertyBlock expression;
        readonly Quaternion[] animated = new Quaternion[8];
        readonly Quaternion[] applied = new Quaternion[8];
        bool posed;
        public void ShowOriginal(bool value)
        {
            original = value;
            if (body.sharedMesh != (value ? fullSkin : trunk))
                body.sharedMesh = value ? fullSkin : trunk;
            portrait.enabled = !value;
            teeth.enabled = tongue.enabled = value;
        }

        Animator motion;
        static readonly int Swim = Animator.StringToHash("swim");
        static readonly int SwimLeft = Animator.StringToHash("swimleft");
        static readonly int SwimRight = Animator.StringToHash("swimright");

        static float LandWeight(AnimatorStateInfo state)
        {
            int id = state.shortNameHash;
            return id == Swim || id == SwimLeft || id == SwimRight ? 0f : 1f;
        }

        void LateUpdate()
        {
            if (!motion)
                motion = GetComponent<Animator>();
            float land = LandWeight(motion.GetCurrentAnimatorStateInfo(0));
            if (motion.IsInTransition(0))
                land = Mathf.Lerp(land, LandWeight(motion.GetNextAnimatorStateInfo(0)),
                    motion.GetAnimatorTransitionInfo(0).normalizedTime);
            Pose(Time.time, land);
        }

        public void Pose(float clock, float land = 1f)
        {
            // Restore unkeyed transforms when the Animator is culled or paused.
            if (posed)
            {
                if (spine.localPosition == spinePose)
                    spine.localPosition = spineBase;
                if (chest.localPosition == chestPose)
                    chest.localPosition = chestBase;
                for (int i = 0; i < 8; i++)
                    if (Quaternion.Angle(forelegs[i].localRotation, applied[i]) < .001f)
                        forelegs[i].localRotation = animated[i];
                posed = false;
            }

            if (original)
                return;
            var anchor = transform.InverseTransformPoint(head.position);
            float sit = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.36f, .525f, anchor.y));
            spineBase = spine.localPosition;
            chestBase = chest.localPosition;
            if (sit > 0)
            {
                spine.position += transform.TransformVector(new Vector3(0, -.026f, -.074f) * sit);
                chest.position += transform.TransformVector(new Vector3(0, .006f, -.181f) * sit);
                spinePose = spine.localPosition;
                chestPose = chest.localPosition;
            }

            var skull = head.rotation * Quaternion.Euler(0, -90, 0);
            var facing = skull * Quaternion.Euler(-10, 0, 0);
            var pos = head.position + skull * new Vector3(0, -.006f, .046f) * transform.lossyScale.y;
            pos += transform.TransformVector(new Vector3(0, .006f, -.065f) * sit);
            portrait.transform.SetPositionAndRotation(pos, facing);
            // The seated sculpt already includes the folded feet. Crossfade it
            // with the walking paws, releasing both for the unmodified swim web.
            if (trunk.blendShapeCount > 0)
                body.SetBlendShapeWeight(0, sit * land * 100);
            if (trunk.blendShapeCount > 1)
                body.SetBlendShapeWeight(1, (1 - sit) * land * 100);
            expression ??= new MaterialPropertyBlock();
            float t = Mathf.Repeat(clock + 1.216f, 4.7f);
            expression.SetFloat("_Blink", Mathf.Max(Blink(t - 3.19f), Blink(t - .58f)));
            portrait.SetPropertyBlock(expression);
            if (sit <= 0)
                return;
            for (int i = 0; i < 8; i++)
                animated[i] = forelegs[i].localRotation;
            // The neck skin follows the head as it nods and turns. Swing the
            // elbows forward with that motion to keep both palms clear.
            float pitch = transform.InverseTransformDirection(head.right).y;
            float nod = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.16f, -.16f, pitch));
            for (int side = 0; side < 2; side++)
            {
                int k = 4 * side;
                float s = side == 0 ? -1 : 1;
                float breath = .045f * Mathf.Sin(3.1f * clock + .37f * s);
                Aim(k, k + 1, new Vector3(s * .22f, -.91f, -.31f + .245f * nod), sit);
                Aim(k + 1, k + 2, new Vector3(-s * .535f, .072f + .075f * s + breath, .91f), sit);
                Aim(k + 2, k + 3, new Vector3(-s * .76f, -.29f + breath, .48f), sit);
                var paw = forelegs[k + 3];
                // Match the palm to the wrist before curling the fingers. Keeping
                // their bind rotation removes the twist at the base of the thumb.
                if (relaxedPaws != null && relaxedPaws.Length == 2)
                    paw.localRotation = Quaternion.Slerp(paw.localRotation, relaxedPaws[side], sit);
            }

            for (int i = 0; i < 8; i++)
                applied[i] = forelegs[i].localRotation;
            posed = true;
        }

        static float Blink(float t) => 1 - Mathf.SmoothStep(0, 1, Mathf.Abs(t) / (t < 0 ? .075f : .11f));
        void Aim(int from, int to, Vector3 direction, float w)
        {
            var joint = forelegs[from];
            var turn = Quaternion.FromToRotation(forelegs[to].position - joint.position, transform.TransformDirection(direction));
            joint.rotation = Quaternion.Slerp(Quaternion.identity, turn, w) * joint.rotation;
        }
    }
}
