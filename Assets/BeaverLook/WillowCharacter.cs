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

        void LateUpdate() => Pose(Time.time);
        public void Pose(float clock)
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
            if (trunk.blendShapeCount > 0)
                body.SetBlendShapeWeight(0, sit * 100);
            expression ??= new MaterialPropertyBlock();
            float t = Mathf.Repeat(clock + 1.216f, 4.7f);
            expression.SetFloat("_Blink", Mathf.Max(Blink(t - 3.19f), Blink(t - .58f)));
            portrait.SetPropertyBlock(expression);
            if (sit <= 0)
                return;
            for (int i = 0; i < 8; i++)
                animated[i] = forelegs[i].localRotation;
            for (int side = 0; side < 2; side++)
            {
                int k = 4 * side;
                float s = side == 0 ? -1 : 1;
                float breath = .045f * Mathf.Sin(3.1f * clock + .37f * s);
                Aim(k, k + 1, new Vector3(s * .22f, -.91f, -.31f), sit);
                Aim(k + 1, k + 2, new Vector3(-s * .48f, -.04f + breath, .92f), sit);
                Aim(k + 2, k + 3, new Vector3(-s * .68f, -.46f + breath, .52f), sit);
                var paw = forelegs[k + 3];
                var dir = paw.TransformDirection(Vector3.right * s);
                var toward = transform.TransformDirection(new Vector3(-s * .39f, -.77f, -.6f));
                paw.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(dir, toward), sit) * paw.rotation;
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
