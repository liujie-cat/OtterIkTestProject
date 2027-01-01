using UnityEngine;

namespace BeaverLook
{
    // The pixel pass is a point-sampled camera target. It never touches the skinned mesh.
    [DefaultExecutionOrder(450)]
    public sealed class BeaverLookView : MonoBehaviour
    {
        public enum Look
        {
            Source,
            Coat,
            PixelCoat
        }

        public Look look = Look.PixelCoat;
        [Range(96, 540)]
        public int verticalPixels = 216;
        public Camera source, display;
        public Renderer panel, backdrop;
        public SkinnedMeshRenderer[] skins;
        public Material[] coats;
        public Material reference;
        public WillowCharacter character;
        public Transform subject, head, left, right;
        [Range(-180, 180)]
        public float yaw = -38;
        [Range(.65f, 2)]
        public float zoom = 1.08f;
        RenderTexture grid;
        MaterialPropertyBlock block, background;
        void Start()
        {
            if (!character)
                return;
            var animator = subject.GetComponent<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            character.body.updateWhenOffscreen = true;
            animator.SetBool("idle2", true);
            animator.Play("idle2", 0, .08f);
        }

        public void SetView(Vector3 center, Vector3 offset)
        {
            source.transform.position = center + offset;
            source.transform.LookAt(center);
            if (!backdrop)
                return;
            background ??= new MaterialPropertyBlock();
            var ground = subject.position;
            ground.y = Mathf.Min(left.position.y, right.position.y) - .025f;
            if (character)
                ground += subject.forward * (-.23f);
            background.SetVector("_Anchor", ground);
            background.SetVector("_Left", left.position);
            background.SetVector("_Right", right.position);
            background.SetVector("_Forward", subject.forward);
            backdrop.SetPropertyBlock(background);
        }

        public void Apply(int width, int height)
        {
            if (character)
                character.ShowOriginal(look == Look.Source);
            for (int i = 0; i < skins.Length; i++)
            {
                var selected = look == Look.Source ? reference : coats[i];
                if (skins[i].sharedMaterial != selected)
                    skins[i].sharedMaterial = selected;
            }

            bool pixel = look == Look.PixelCoat;
            display.enabled = pixel;
            if (!pixel)
            {
                source.targetTexture = null;
                return;
            }

            float aspect = Mathf.Max(1, width) / (float)Mathf.Max(1, height);
            display.aspect = aspect;
            int cols = Mathf.Max(1, Mathf.RoundToInt(verticalPixels * aspect));
            if (!grid || grid.width != cols || grid.height != verticalPixels)
            {
                Release();
                grid = new RenderTexture(cols, verticalPixels, 24)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    antiAliasing = source.allowMSAA ? 4 : 1
                };
                grid.Create();
                block ??= new MaterialPropertyBlock();
                block.SetTexture("_BaseMap", grid);
                panel.SetPropertyBlock(block);
            }

            source.targetTexture = grid;
            panel.transform.localScale = new Vector3(2 * aspect, 2, 1);
        }

        public void Follow()
        {
            var lift = Mathf.InverseLerp(.27f, .58f, subject.InverseTransformPoint(head.position).y);
            var center = subject.TransformPoint(new Vector3(0, .23f + lift * .105f, -.145f + .06f * lift));
            if (character && !character.original)
                center += subject.forward * (-.167f * lift);
            var view = Quaternion.Euler(0, yaw, 0) * new Vector3(0, .235f, 1).normalized;
            float distance = Mathf.Lerp(1.83f, 2.04f, lift) * Mathf.Max(1, 1.55f / source.aspect);
            if (character && !character.original)
            {
                float back = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(60, 155, Mathf.Abs(yaw)));
                center += subject.TransformVector(new Vector3(0, -.066f, -.145f) * back);
                distance *= 1 + .246f * back;
            }

            SetView(center, subject.rotation * view * distance / zoom);
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.P))
                look = look == Look.PixelCoat ? Look.Coat : Look.PixelCoat;
            if (Input.GetKeyDown(KeyCode.C))
                look = look == Look.Source ? Look.Coat : Look.Source;
            if (character && character.original != (look == Look.Source))
                character.ShowOriginal(look == Look.Source);
            if (Input.GetMouseButton(1))
                yaw = Mathf.DeltaAngle(0, yaw + Input.GetAxisRaw("Mouse X") * 4);
            zoom = Mathf.Clamp(zoom + Input.mouseScrollDelta.y * .07f, .65f, 2);
        }

        void LateUpdate()
        {
            Follow();
            Apply(Screen.width, Screen.height);
        }

        void Release()
        {
            if (source)
                source.targetTexture = null;
            if (!grid)
                return;
            grid.Release();
            if (Application.isPlaying)
                Destroy(grid);
            else
                DestroyImmediate(grid);
            grid = null;
        }

        void OnDisable()
        {
            Release();
            if (display)
                display.enabled = false;
        }
    }
}
