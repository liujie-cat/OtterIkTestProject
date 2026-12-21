using System;
using System.IO;
using System.Linq;
using OtterLocomotion.Testing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace OtterLocomotion.EditorTools
{
    // Exercise the actual OtterDemo prefab and the same post-IK callback as the window.
    public static class MotionLabPlayModeSelfTest
    {
        const string State = "Otter.MotionLab.SelfTest";
        sealed class Keys : OtterControls.IInput, OtterControls.IBallInput
        {
            public readonly bool carry = Environment.GetCommandLineArgs().Contains("-motionCarry");
            public int frame;
            public bool Go => frame is >= 100 and < 104 or >= 280 and < 284 or >= 520 and < 800;
            public bool Dive => false;
            public bool Back => false;
            public bool GrabDown => frame == 5;
            // In the carry test keep both paws busy through the backstroke.
            public bool ThrowDown => frame == (carry ? 273 : 84);
            public Vector2 ScreenPosition { get; set; }
        }

        static Keys keys;
        static OtterControls controls;
        static MotionCapture capture;
        static MotionLabTick driver;
        static Vector3[] toes;
        static int sample;
        static string path;
        static MotionReview review;
        static bool unexpectedError;
        static OtterLocomotionBrain brain;
        static AdvancedTwoBoneIK[] chains;
        static Kick[] kicks;
        static Water water;
        static CoatMotion live;
        static SkinnedMeshRenderer hull;
        static Mesh original;

        // Measure both knees on the first solved sample after the power
        // boundary. A peak during recovery can conceal a late push.
        sealed class Kick
        {
            public int pushes;
            public float total, folded = 180f;
            public float shallowest = float.PositiveInfinity, deepest;
            public float tailward, peakToeStep;
            Vector3 catchOffset, lastToeAxis;
            Transform web;
            bool onPush;

            public void Observe(LimbId id)
            {
                var limb = brain.Rhythm.limbs[(int)id];
                var chain = chains[(int)id];
                if (web == null) web = OtterRig.Flipper(chain.end.bone);
                Vector3 toeAxis = web.GetChild(0).position - web.position;
                if (lastToeAxis != Vector3.zero)
                    peakToeStep = Mathf.Max(peakToeStep, Vector3.Angle(lastToeAxis, toeAxis));
                lastToeAxis = toeAxis;
                var knee = chain.mid.bone.position;
                float opening = Vector3.Angle(chain.root.bone.position - knee, chain.end.bone.position - knee);
                bool power = limb.phase < limb.powerFraction;
                Vector3 offset = controls.transform.InverseTransformDirection(chain.end.bone.position - chain.root.bone.position)
                    / controls.BodyLength;
                if (power && !onPush) catchOffset = offset;
                if (power)
                {
                    float depth = (water.SurfaceY - chain.end.bone.position.y) / controls.BodyLength;
                    shallowest = Mathf.Min(shallowest, depth);
                    deepest = Mathf.Max(deepest, depth);
                }
                if (onPush && !power)
                {
                    total += opening;
                    tailward += catchOffset.z - offset.z;
                    pushes++;
                }
                if (!power) folded = Mathf.Min(folded, opening);
                onPush = power;
            }
        }

        public static void Run()
        {
            EditorSceneManager.OpenScene(OtterTestSceneSetup.ScenePath);
            SessionState.SetBool(State, true);
            EditorApplication.EnterPlaymode();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Start()
        {
            if (!SessionState.GetBool(State, false)) return;
            SessionState.EraseBool(State);
            Time.captureFramerate = 50;
            controls = Object.FindFirstObjectByType<OtterControls>();
            controls.InputOverride = keys = new Keys();
            driver = new GameObject("Motion Lab test").AddComponent<MotionLabTick>();
            driver.tick = Step;
            sample = 0;
            toes = new Vector3[870];
            capture = null;
            brain = controls.GetComponent<OtterLocomotionBrain>();
            live = controls.GetComponent<CoatMotion>();
            hull = SkinVolume.FindSkin(controls.transform);
            original = hull.sharedMesh;
            water = Object.FindFirstObjectByType<Water>();
            chains = OtterRig.FindLimbChains(controls.transform);
            kicks = new[] { new Kick(), new Kick(), new Kick(), new Kick() };
            review = null;
            unexpectedError = false;
            Application.logMessageReceived += OnLog;
        }

        static void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
                unexpectedError = true;
        }

        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidDataException(message);
        }

        static void Step()
        {
            try
            {
                if (sample < toes.Length)
                {
                    if (Time.frameCount < 4) return;
                    if (capture == null)
                    {
                        Check(live && !live.enabled && !hull.forceRenderingOff, "Unexpected initial coat.");
                        capture = new MotionCapture(controls);
                    }
                    if (sample is 2 or 96)
                        Check(EditorApplication.ExecuteMenuItem(CoatStudyReview.PreviewMenu), "Missing coat preview menu.");
                    if (sample == 140) live.enabled = true;
                    if (sample is 35 or 102 or 205 or 482 or 700) CheckLive();
                    if (pictures)
                    {
                        if (sample == 190) live.style = CoatStyle.PixelStack;
                        if (sample == 474) live.style = CoatStyle.PixelMantle;
                        if (sample is 205 or 482)
                        {
                            Picture("live-" + live.style);
                            Check(live.LayerCount > 0, $"No live {live.style} slices.");
                            live.style = CoatStyle.Paper;
                        }
                    }
                    keys.frame = sample;
                    keys.ScreenPosition = controls.PointerCamera.WorldToScreenPoint(controls.HeadPoint +
                        2 * controls.BodyLength * controls.transform.forward);
                    capture.Sample();
                    // Wait for the entry roll before measuring each steady swim.
                    bool back = sample is >= 160 and < 280;
                    if (sample is 175 or 205 or 262) CheckBackstrokeHead();
                    if (keys.carry && sample is 145 or 175 or 205 or 262) CheckGripClearance();
                    if (back || sample is >= 415 and < 520)
                    {
                        Check(controls.Gears.Gait == (back ? Gait.SupineAlternate : Gait.ProneTogether), "Unexpected swim gait.");
                        kicks[back ? 0 : 2].Observe(LimbId.HL);
                        kicks[back ? 1 : 3].Observe(LimbId.HR);
                    }
                    toes[sample++] = OtterRig.FindActiveBone(controls.transform, "toes_01.l").position;
                    if (sample < toes.Length) return;
                    path = capture.take.Save("Library/MotionLabTest");
                    var saved = MotionTake.Load(path);
                    Check(saved.frames.Count == toes.Length && saved.rig.scripted, "Missing frames or source tag.");
                    Check(saved.frames.Any(f => f.held) && !saved.frames.Last().held, "Grab and throw not captured.");
                    Check(saved.frames.Any(f => f.gear == Gear.Sprint && f.gait == Gait.Dolphin), "Missing sprint.");
                    Check(saved.frames.Any(f => f.flow.x > .3f), "Missing wet coat signal.");
                    for (int i = 0; i < kicks.Length; i++)
                    {
                        var kick = kicks[i];
                        float mean = kick.total / Mathf.Max(1, kick.pushes);
                        string report = $"{(i < 2 ? "Supine" : "Prone")} {(i % 2 == 0 ? "L" : "R")}: {kick.pushes} pushes, knee at finish {mean:F1}°, fold {kick.folded:F1}°";
                        Debug.Log("[MotionLab] " + report);
                        Check(kick.pushes >= 2 && mean > 145f && kick.folded < 120f, report);
                        if (i < 2)
                        {
                            float sweep = kick.tailward / kick.pushes;
                            string pathReport = $"Ankle depth {kick.shallowest:F3}..{kick.deepest:F3} BL, tailward travel {sweep:F3} BL.";
                            Debug.Log("[MotionLab] " + pathReport);
                            Check(kick.shallowest > 0f && kick.deepest > 0.15f && sweep > 0.04f, pathReport);
                        }
                        else
                        {
                            // At 50 Hz the original prone catch snapped through
                            // more than 45 degrees in a single solved frame.
                            string toeReport = $"Prone toe rotation {kick.peakToeStep:F1}° peak per 20 ms.";
                            Debug.Log("[MotionLab] " + toeReport);
                            Check(kick.peakToeStep < 35f, toeReport);
                        }
                    }
                    review = new MotionReview(controls, saved);
                    Check(live.Display.forceRenderingOff && hull.forceRenderingOff, "Live skin visible during review.");
                    Compare();
                    return;
                }
                if (sample++ == toes.Length)
                {
                    Check(Time.timeScale == 0 && Time.unscaledDeltaTime > 0, "Preview clock unavailable.");
                    // Exercise both vertex layouts in a single render frame.
                    review.Show(700, new MotionReview.Look { side = true });
                    var plain = review.skin;
                    Picture("original");
                    review.Show(700, new MotionReview.Look { paper = true, side = true });
                    Check(!plain.enabled && review.skin != plain && review.skin.enabled, "Conflicting review skins.");
                    Picture("side");
                    return;
                }
                if (sample == toes.Length + 2)
                {
                    if (pictures) CheckSlices();
                    review.Show(35, new MotionReview.Look { paper = true, zoom = 2.4f });
                    Picture("ball");
                    return;
                }
                if (sample == toes.Length + 3)
                {
                    review.Dispose();
                    review = null;
                    CheckLive();
                    live.enabled = false;
                    CheckLive();
                    controls.InputOverride = null;
                    return;
                }
                if (sample < toes.Length + 10) return;
                Check(!unexpectedError, "Unexpected console error during playback or return to live.");
                Check(controls.isActiveAndEnabled && controls.PointerCamera.GetComponent<OtterCamera>().enabled &&
                    Time.timeScale == 1f && !MotionCapture.Skin(controls).forceRenderingOff,
                    "Live rig or camera not restored.");
                Debug.Log($"[MotionLab] GREEN: samples={toes.Length}, {capture.take.Duration:F3}s, clip={path}");
                Finish(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                Finish(1);
            }
        }

        static void CheckBackstrokeHead()
        {
            // Recover the face axis from the bind pose, independent of the head bone's local axes.
            var bones = hull.bones;
            var bind = original.bindposes;
            int chest = Array.FindIndex(bones, b => b.name == OtterRig.Chest);
            int head = Array.FindIndex(bones, b => b.name == OtterRig.Head);
            var rest = (bind[chest] * bind[head].inverse).rotation;
            Vector3 face = bones[head].rotation * Quaternion.Inverse(rest) * Vector3.up;
            float pitch = Mathf.Rad2Deg * Mathf.Atan2(Vector3.Dot(face, -controls.transform.forward), face.y);
            Check(pitch is > 34f and < 52f, $"Backstroke face pitch toward paws {pitch:F1}° at {sample}.");
            Check(controls.HoldingBall == keys.carry, "Unexpected grip during backstroke.");
            int fold = original.GetBlendShapeIndex("ThroatFold");
            Check(fold >= 0 && hull.GetBlendShapeWeight(fold) > 90f, "Missing compressed throat during backstroke.");
        }

        static void CheckGripClearance()
        {
            // The paper coat can flatten into the ball. Test the underlying rig.
            var skin = hull;
            var mesh = new Mesh();
            try
            {
                skin.BakeMesh(mesh);
                var bones = skin.bones;
                var weights = skin.sharedMesh.boneWeights;
                var vertices = mesh.vertices;
                var ball = GameObject.Find("Otter Float Ball").transform;
                float chin = float.PositiveInfinity, bib = float.PositiveInfinity;
                for (int i = 0; i < weights.Length; i++)
                {
                    string bone = bones[weights[i].boneIndex0].name;
                    float gap = Vector3.Distance(skin.transform.TransformPoint(vertices[i]), ball.position)
                        - .5f * ball.lossyScale.x;
                    if (bone == OtterRig.Head && weights[i].weight0 > .5f) chin = Mathf.Min(chin, gap);
                    if (bone == OtterRig.Chest || bone == "spine_02.x" || bone == "neck.x" || bone == "c_subneck_1.x")
                        bib = Mathf.Min(bib, gap);
                }
                Check(chin > 0f && chin < float.PositiveInfinity, $"Chin intersects ball at {sample}, gap {chin:F4} m.");
                Check(bib > -.05f * ball.lossyScale.x && bib < float.PositiveInfinity,
                    $"Excessive chest compression at {sample}, gap {bib:F4} m.");
                if (sample >= 160) Check(chin < .05f * controls.BodyLength, $"Chin too far from ball, gap {chin:F4} m.");
                Debug.Log($"[MotionLab] Carry {sample} chin clearance {chin:F4} m, chest gap {bib:F4} m.");
            }
            finally { Object.Destroy(mesh); }
        }

        static void CheckLive()
        {
            Check(SkinVolume.FindSkin(controls.transform) == hull && hull.sharedMesh == original &&
                MotionCapture.Skin(controls) == hull, "Appearance changed the simulation or capture mesh.");
            var display = live.Display;
            if (sample < toes.Length) Check(live.enabled == (sample != 102), "Live toggle did not take effect.");
            Check(hull.forceRenderingOff == live.enabled && (bool)display == live.enabled, "Live visibility mismatch.");
            if (!live.enabled) return;
            Check(display.enabled && !display.forceRenderingOff && display.sharedMaterials.Length == 2 &&
                display.sharedMesh == CoatStudyReview.Model.sharedMesh, "Missing live coat.");
            var bones = hull.bones.ToDictionary(b => b.name);
            Check(display.bones.All(b => b && b == bones[b.name]), "Coat detached from the solver.");
            var properties = new MaterialPropertyBlock();
            display.GetPropertyBlock(properties);
            Check(properties.GetVector("_Flow") == live.Signals.Flow && properties.GetVector("_Drift") == live.Signals.Drift &&
                Mathf.Approximately(properties.GetFloat("_Sheen"), live.sheen), "Live coat signal mismatch.");
            for (int i = 0; i < original.blendShapeCount; ++i)
            {
                int slot = display.sharedMesh.GetBlendShapeIndex(original.GetBlendShapeName(i));
                Check(slot >= 0, $"Missing live {original.GetBlendShapeName(i)}.");
                Check(Mathf.Abs(display.GetBlendShapeWeight(slot) - hull.GetBlendShapeWeight(i)) < .001f,
                    $"Live {original.GetBlendShapeName(i)} mismatch at sample {sample}, " +
                    $"coat {display.GetBlendShapeWeight(slot)}, body {hull.GetBlendShapeWeight(i)}.");
            }
        }

        static void Compare()
        {
            var take = review.take;
            var original = new MotionReview.Look();
            var coat = new MotionReview.Look { paper = true, loft = .5f, cards = false };
            var toe = review.nodes.Single(t => t.name == "toes_01.l");
            var camera = Camera.main;
            var ball = review.Ball;
            string[] correctives = { "ThroatFold", "HindReachL", "HindReachR", "HindFoldL", "HindFoldR" };
            var recorded = correctives.Select(name => Array.IndexOf(take.rig.shapes, name)).ToArray();
            for (int k = 0; k < recorded.Length; k++)
            {
                int slot = recorded[k];
                Check(slot >= 0 && take.frames.Any(f => f.weights[slot] > 85f) && take.frames.Any(f => f.weights[slot] < 5f),
                    $"Missing compression or release for {correctives[k]}.");
            }
            float worst = 0;
            for (int i = take.frames.Count - 1; i >= 0; i--)
            {
                var f = take.frames[i];
                Check(take.At(f.time) == i, "Seek missed recorded time.");
                review.Show(i, i % 2 == 0 ? coat : original);
                for (int k = 0; k < recorded.Length; k++)
                {
                    int shape = review.skin.sharedMesh.GetBlendShapeIndex(correctives[k]);
                    Check(shape >= 0 && Mathf.Abs(review.skin.GetBlendShapeWeight(shape) - f.weights[recorded[k]]) < .001f,
                        $"{correctives[k]} changed when switching skins.");
                }
                worst = Mathf.Max(worst, Vector3.Distance(toe.position, toes[i]));
                Check(Vector3.Distance(camera.transform.position, f.eye) < .00001f, "Camera mismatch.");
                Check(ball && Vector3.Distance(ball.transform.position, f.ball) < .00001f, "Ball mismatch.");
                if (i % 2 != 0) continue;
                var block = new MaterialPropertyBlock();
                review.skin.GetPropertyBlock(block);
                Check(block.GetVector("_Flow") == f.flow && block.GetVector("_Drift") == f.drift &&
                    block.GetFloat("_Tufts") == 0, "History-dependent coat after seeking.");
                Vector4 contact = block.GetVector("_FurContact");
                Check((Vector3)contact == f.ball && Mathf.Approximately(contact.w, f.hasBall ? .5f * ball.transform.lossyScale.x : 0f),
                    "Fur contact did not follow the recorded ball.");
                int bib = review.skin.sharedMesh.GetBlendShapeIndex(CoatMotion.Bib);
                Check(bib >= 0 && Mathf.Abs(review.skin.GetBlendShapeWeight(bib) - 50f * CoatMotion.Lift(f.flow).x)
                    < .0001f, "Coat shape mismatch.");
                review.Show(i, original);
                worst = Mathf.Max(worst, Vector3.Distance(toe.position, toes[i]));
            }
            Check(worst < .00001f, "Toe position changed during playback.");
            Debug.Log($"[MotionLab] max replay toe error {worst:G6} m");
        }

        static readonly bool pictures = Environment.GetCommandLineArgs().Contains("-motionPictures");

        static void CheckSlices()
        {
            var look = new MotionReview.Look { paper = true };
            review.Show(700, look);
            var baseline = Picture("paper");
            var shadows = review.skin.shadowCastingMode;
            foreach (var style in new[] { CoatStyle.PixelStack, CoatStyle.PixelMantle })
            {
                look.style = style;
                review.Show(700, look);
                var image = Picture(style.ToString());
                Check(review.LayerCount > 0 && review.skin.shadowCastingMode == shadows,
                    $"Missing {style} layers or renderer state leak.");
                int changed = 0;
                for (int i = 0; i < image.Length; i++)
                    if (Math.Abs(image[i].r - baseline[i].r) > 5) changed++;
                Check(changed > 100, $"No visible {style} change.");
            }
            look.side = true;
            review.Show(700, look);
            Check(review.LayerCount == 0, "Side view must fall back to paper.");
        }

        static Color32[] Picture(string label)
        {
            if (!pictures) return null;
            var cam = Camera.main;
            var prior = RenderTexture.active;
            var target = cam.targetTexture;
            var rt = RenderTexture.GetTemporary(960, 540, 24);
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                tex.Apply();
                File.WriteAllBytes("Library/MotionLabTest/" + label + ".png", tex.EncodeToPNG());
                return tex.GetPixels32();
            }
            finally
            {
                cam.targetTexture = target;
                RenderTexture.active = prior;
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(tex);
            }
        }

        static void Finish(int code)
        {
            driver.tick = null;
            Application.logMessageReceived -= OnLog;
            review?.Dispose();
            Time.captureFramerate = 0;
            if (Application.isBatchMode) EditorApplication.Exit(code);
            else EditorApplication.ExitPlaymode();
        }
    }
}
