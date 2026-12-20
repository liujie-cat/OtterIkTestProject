using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace OtterLocomotion.EditorTools
{
    // A transform-only double in the actual Play scene. No IK, physics, control or
    // procedural animation runs on it. Swapping looks leaves the sample index intact.
    internal sealed class MotionReview : IDisposable
    {
        internal sealed class Look
        {
            internal bool paper, cards = true, side;
            internal float loft = 1f, folds = 1f, face = 1f, belly = 1f, sheen = .95f, zoom = 1;
            internal Material material;
        }

        internal readonly MotionTake take;
        internal readonly Transform[] nodes;
        internal readonly SkinnedMeshRenderer skin;
        sealed class Idle : OtterControls.IInput
        {
            public bool Go => false;
            public bool Dive => false;
            public bool Back => false;
            public Vector2 ScreenPosition { get; set; }
        }
        readonly OtterControls actor;
        readonly OtterControls.IInput input;
        readonly float timeScale;
        readonly Renderer[] hidden;
        readonly ControlsOverlay overlay;
        readonly bool hadOverlay;
        readonly GameObject ball;
        internal GameObject Ball => ball;
        readonly Camera camera;
        readonly OtterCamera follow;
        readonly bool following;
        readonly Vector3 eye;
        readonly Quaternion view;
        readonly float fov, size;
        readonly bool ortho;
        readonly Rect viewport;
        readonly Transform chest, hip;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly Mesh original, paper;
        readonly Transform[] originalBones, paperBones;
        readonly Material[] originals, papers;
        readonly int[] originalShapes, paperShapes;
        readonly int bib, mantle;
        bool active;
        internal int index { get; private set; }
        internal MotionTake.Frame Current => take.frames[index];

        internal MotionReview(OtterControls controls, MotionTake recording)
        {
            take = recording;
            var src = MotionCapture.Skin(controls);
            actor = controls;
            input = actor.InputOverride;
            timeScale = Time.timeScale;
            camera = controls.PointerCamera;
            follow = camera.GetComponent<OtterCamera>();
            following = follow && follow.enabled;
            eye = camera.transform.position;
            view = camera.transform.rotation;
            fov = camera.fieldOfView;
            size = camera.orthographicSize;
            ortho = camera.orthographic;
            viewport = camera.rect;
            var sourceBall = GameObject.Find("Otter Float Ball");
            var reference = actor.GetComponent<WaterReference>();
            overlay = actor.GetComponent<ControlsOverlay>();
            hadOverlay = overlay && overlay.enabled;
            var visible = actor.GetComponentsInChildren<Renderer>().AsEnumerable();
            if (reference) visible = visible.Concat(reference.Renderers);
            if (sourceBall) visible = visible.Append(sourceBall.GetComponent<Renderer>());
            hidden = visible.Where(r => r && !r.forceRenderingOff).Distinct().ToArray();
            var baseSkin = src.GetComponent<CoatMotion>()
                ? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/SeaOtter.prefab")
                    .GetComponentsInChildren<SkinnedMeshRenderer>(true).First(s => s.enabled)
                : src;
            var study = CoatStudyReview.Model;
            original = baseSkin.sharedMesh;
            originals = baseSkin.sharedMaterials;
            paper = study.sharedMesh;
            papers = new[] { AssetDatabase.LoadAssetAtPath<Material>(CoatStudyReview.MaterialFile),
                AssetDatabase.LoadAssetAtPath<Material>(CoatStudyReview.CardFile) };
            bib = paper.GetBlendShapeIndex(CoatMotion.Bib);
            mantle = paper.GetBlendShapeIndex(CoatMotion.Mantle);
            originalShapes = take.rig.shapes.Select(original.GetBlendShapeIndex).ToArray();
            paperShapes = take.rig.shapes.Select(paper.GetBlendShapeIndex).ToArray();
            if (originalShapes.Any(i => i < 0) || paperShapes.Any(i => i < 0) ||
                bib < 0 || mantle < 0 || papers.Any(m => !m))
                throw new InvalidDataException("录制与当前海獭的形变或材质不匹配。");

            var paths = take.rig.paths;
            nodes = new Transform[paths.Length];
            nodes[0] = new GameObject("Motion Lab • Recorded Otter") { hideFlags = HideFlags.DontSave }.transform;
            try
            {
                for (int i = 1; i < paths.Length; i++)
                {
                    int slash = paths[i].LastIndexOf('/');
                    int parent = slash < 0 ? 0 : Array.IndexOf(paths, paths[i].Substring(0, slash));
                    if (parent < 0 || parent >= i || !controls.transform.Find(paths[i]))
                        throw new InvalidDataException("骨骼路径不匹配  " + paths[i]);
                    nodes[i] = new GameObject(paths[i].Substring(slash + 1)).transform;
                    nodes[i].SetParent(nodes[parent], false);
                }
                Transform Copy(Transform t) => nodes[Array.IndexOf(paths, AnimationUtility.CalculateTransformPath(t, controls.transform))];
                var bones = src.bones.ToDictionary(b => b.name, Copy);
                originalBones = baseSkin.bones.Select(b => bones[b.name]).ToArray();
                paperBones = study.bones.Select(b => bones[b.name]).ToArray();
                chest = bones[OtterRig.Chest];
                hip = bones[OtterRig.Hip];
                skin = Copy(src.transform).gameObject.AddComponent<SkinnedMeshRenderer>();
                skin.gameObject.layer = src.gameObject.layer;
                skin.rootBone = src.rootBone ? Copy(src.rootBone) : null;
                skin.updateWhenOffscreen = true;
                skin.quality = src.quality;
                skin.shadowCastingMode = src.shadowCastingMode;
                skin.receiveShadows = src.receiveShadows;
                if (sourceBall)
                {
                    ball = Object.Instantiate(sourceBall);
                    ball.name = "Motion Lab • Recorded Ball";
                    ball.hideFlags = HideFlags.DontSave;
                    var color = new MaterialPropertyBlock();
                    sourceBall.GetComponent<Renderer>().GetPropertyBlock(color);
                    ball.GetComponent<Renderer>().SetPropertyBlock(color);
                }
                // Deactivating the source would tear down SpineDecoupler's runtime joints.
                // Leave the rig intact and advance the reference with unscaled time.
                active = true;
                Time.timeScale = 0f;
                actor.InputOverride = new Idle { ScreenPosition = camera.WorldToScreenPoint(controls.HeadPoint) };
                foreach (var r in hidden) r.forceRenderingOff = true;
                if (overlay) overlay.enabled = false;
                if (follow) follow.enabled = false;
                Show(0, new Look());
            }
            catch { Dispose(); throw; }
        }

        internal void Show(int frame, Look look)
        {
            index = Mathf.Clamp(frame, 0, take.frames.Count - 1);
            var f = Current;
            for (int i = 0; i < nodes.Length; i++) f.joints[i].Apply(nodes[i]);
            bool coat = look.paper;
            var mesh = coat ? paper : original;
            var materials = coat ? papers : originals;
            if (skin.sharedMesh != mesh)
            {
                skin.sharedMesh = mesh;
                skin.bones = coat ? paperBones : originalBones;
                skin.sharedMaterials = materials;
                skin.SetPropertyBlock(null);
            }
            var desired = look.material ? look.material : materials[0];
            if (skin.sharedMaterial != desired) skin.sharedMaterial = desired;
            var ids = coat ? paperShapes : originalShapes;
            for (int i = 0; i < ids.Length; i++) skin.SetBlendShapeWeight(ids[i], f.weights[i] * look.folds);
            if (coat)
            {
                block.SetFloat("_Sheen", look.sheen);
                skin.SetPropertyBlock(block);
                CoatMotion.Apply(skin, block, bib, mantle, f.flow, f.drift, look.loft, look.cards, look.face, look.belly);
            }
            if (ball)
            {
                ball.SetActive(f.hasBall);
                ball.transform.position = f.ball;
            }
            // Screen.width during EditorWindow.OnGUI is the tool width, not the Game view.
            var current = camera.rect;
            float aspect = camera.pixelWidth * current.height /
                Mathf.Max(1f, camera.pixelHeight * current.width);
            camera.orthographic = f.orthographic || look.side;
            float sideSize = Mathf.Max(.64f, .95f / Mathf.Max(.1f, aspect)) * take.rig.length;
            camera.orthographicSize = (look.side ? sideSize : f.size) / look.zoom;
            camera.fieldOfView = 2 * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(.5f * Mathf.Deg2Rad * f.fov) / look.zoom);
            float width = Mathf.Min(1, take.rig.aspect / aspect), height = Mathf.Min(1, aspect / take.rig.aspect);
            camera.rect = look.side || Mathf.Abs(aspect - take.rig.aspect) < .002f
                ? viewport : new Rect(.5f * (1 - width), .5f * (1 - height), width, height);
            if (look.side)
            {
                var target = .5f * (chest.position + hip.position);
                var direction = nodes[0].right;
                camera.transform.SetPositionAndRotation(target - direction * (3 * take.rig.length),
                    Quaternion.LookRotation(direction, Vector3.up));
            }
            else camera.transform.SetPositionAndRotation(f.eye, f.view);
        }

        public void Dispose()
        {
            if (nodes[0]) Object.DestroyImmediate(nodes[0].gameObject);
            if (ball) Object.DestroyImmediate(ball);
            if (!active) return;
            active = false;
            Time.timeScale = timeScale;
            if (camera)
            {
                camera.rect = viewport;
                camera.orthographic = ortho;
                camera.orthographicSize = size;
                camera.fieldOfView = fov;
                camera.transform.SetPositionAndRotation(eye, view);
            }
            if (follow) follow.enabled = following;
            if (actor) actor.InputOverride = input;
            if (overlay) overlay.enabled = hadOverlay;
            foreach (var r in hidden) if (r) r.forceRenderingOff = false;
        }
    }
}
