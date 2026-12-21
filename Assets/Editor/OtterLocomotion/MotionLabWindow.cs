using System;
using System.IO;
using System.Linq;
using OtterLocomotion.Testing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OtterLocomotion.EditorTools
{
    public sealed class MotionLabWindow : EditorWindow
    {
        const string Pending = "Otter.MotionLab.Pending";
        const string Last = "Otter.MotionLab.Last";
        const string Folder = MotionTake.DirectoryName;
        static readonly float[] Rates = { .1f, .25f, .5f, 1, 2 };
        static readonly string[] Speeds = { "0.1×", "0.25×", "0.5×", "1×", "2×" };
        static readonly string[] Looks = { "原版", "剪纸", "全身像素", "躯干像素" };

        static CoatStyle NextStyle(CoatStyle style) => (CoatStyle)(((int)style + 1) % (Looks.Length - 1));

        static void PixelPanel(CoatStyle style, ref float size, ref float spacing, int layers, bool side = false)
        {
            if (style == CoatStyle.Paper) return;
            if (side) EditorGUILayout.HelpBox("水平切片适合俯视。侧面跟随时显示剪纸。", MessageType.Info);
            else
            {
                size = EditorGUILayout.Slider("像素大小 · 720p", size, 2f, 4f);
                if (style == CoatStyle.PixelStack)
                    spacing = EditorGUILayout.Slider("拆层观察 · 间距倍数", spacing, 1f, 3f);
                EditorGUILayout.LabelField(layers > 0 ? $"水平采样    {layers} 层" : "等待斜俯视游戏镜头", EditorStyles.miniLabel);
            }
        }
        string[] files = Array.Empty<string>();
        string[] titles = Array.Empty<string>();
        string playingTitle;
        int sprint, dolphin;
        int selected, speed = 3;
        Vector2 scroll;
        string error, notice;
        bool running, loop = true;
        float clock;
        [NonSerialized] MotionLabTick driver;
        [NonSerialized] OtterControls controls;
        [NonSerialized] MotionCapture capture;
        [NonSerialized] MotionReview review;
        readonly MotionReview.Look look = new MotionReview.Look();

        [MenuItem("Tools/Otter/Motion Lab")]
        public static void Open() => GetWindow<MotionLabWindow>("Motion Lab");

        void OnEnable()
        {
            minSize = new Vector2(350, 330);
            EditorApplication.playModeStateChanged += Change;
            Reload();
        }

        void Reload()
        {
            files = Directory.Exists(Folder)
                ? Directory.GetFiles(Folder, "*.ottertake").OrderByDescending(p => p).ToArray()
                : Array.Empty<string>();
            selected = Mathf.Max(0, Array.IndexOf(files, SessionState.GetString(Last, "")));
            titles = files.Select(p => Path.GetFileNameWithoutExtension(p)).ToArray();
        }

        void Change(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode) Shutdown();
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.EraseString(Pending);
                Reload();
            }
        }

        void OnDisable()
        {
            EditorApplication.playModeStateChanged -= Change;
            Shutdown();
        }

        void Shutdown()
        {
            if (driver)
            {
                driver.tick = null;
                DestroyImmediate(driver.gameObject);
            }
            if (capture != null) Guard(StopRecording);
            StopReview();
            controls = null;
        }

        void OnInspectorUpdate()
        {
            if (Application.isPlaying && Time.frameCount > 1 && !EditorApplication.isCompiling && !driver &&
                SceneManager.GetActiveScene().path == OtterTestSceneSetup.ScenePath)
            {
                controls = FindFirstObjectByType<OtterControls>();
                if (controls && controls.Gears != null && controls.PointerCamera)
                {
                    var go = new GameObject("Motion Lab") { hideFlags = HideFlags.HideAndDontSave };
                    driver = go.AddComponent<MotionLabTick>();
                    driver.tick = Tick;
                }
            }
            Repaint();
        }

        void Guard(Action action)
        {
            try { error = null; action(); }
            catch (Exception e)
            {
                running = false;
                error = e.Message;
                Debug.LogException(e);
            }
        }

        void Tick()
        {
            string pending = SessionState.GetString(Pending, "");
            if (pending != "")
            {
                SessionState.EraseString(Pending);
                Guard(() => Play(pending));
            }
            if (review != null)
            {
                if (Input.GetKeyDown(KeyCode.F7) || Input.GetKeyDown(KeyCode.F6))
                {
                    if (Input.GetKeyDown(KeyCode.F6))
                    {
                        look.style = look.paper ? NextStyle(look.style) : CoatStyle.Paper;
                        look.paper = true;
                    }
                    else look.paper = !look.paper;
                    look.material = null;
                    review.Show(review.index, look);
                }
                if (Input.GetKeyDown(KeyCode.F8)) Toggle();
                if (running)
                {
                    clock += Time.unscaledDeltaTime * Rates[speed];
                    float duration = review.take.Duration;
                    if (clock > duration)
                    {
                        if (loop && duration > 0) clock %= duration;
                        else { clock = duration; running = false; }
                    }
                    review.Show(review.take.At(clock), look);
                }
                return;
            }
            if (controls.TryGetComponent(out CoatMotion coat))
            {
                if (Input.GetKeyDown(KeyCode.F6))
                {
                    coat.style = coat.enabled ? NextStyle(coat.style) : CoatStyle.Paper;
                    coat.enabled = true;
                }
                else if (Input.GetKeyDown(KeyCode.F7)) coat.enabled = !coat.enabled;
            }
            if (Input.GetKeyDown(KeyCode.F8)) Guard(RecordButton);
            if (capture == null) return;
            try
            {
                capture.Sample();
                driver.recording = true;
                driver.seconds = capture.take.Duration;
                if (capture.take.frames.Count >= MotionTake.Limit) StopRecording();
            }
            catch (Exception e)
            {
                driver.recording = false;
                error = e.Message;
                Debug.LogException(e);
                if (capture != null && capture.take.frames.Count > 0) SavePartial();
                capture = null;
            }
        }

        void SavePartial()
        {
            try { Debug.Log("Motion Lab · " + capture.take.Save(Folder)); }
            catch (Exception e) { Debug.LogException(e); }
        }

        void RecordButton()
        {
            if (capture != null) StopRecording();
            else
            {
                capture = new MotionCapture(controls);
                notice = null;
            }
        }

        void StopRecording()
        {
            if (driver) driver.recording = false;
            var take = capture.take;
            capture = null;
            if (take.frames.Count == 0) return;
            string path = take.Save(Folder);
            SessionState.SetString(Last, path);
            notice = $"已保存   {take.frames.Count} 帧  ·  {take.Duration:F2} 秒";
            Debug.Log("[Motion Lab] " + notice + "   " + Path.GetFullPath(path));
            Reload();
        }

        void Play(string path)
        {
            SessionState.SetString(Last, path);
            if (!Application.isPlaying)
            {
                SessionState.SetString(Pending, path);
                EditorApplication.EnterPlaymode();
                return;
            }
            var take = MotionTake.Load(path);
            StopReview();
            review = new MotionReview(controls, take);
            playingTitle = Path.GetFileNameWithoutExtension(path);
            sprint = take.frames.FindIndex(f => f.gear == Gear.Sprint);
            dolphin = take.frames.FindIndex(f => f.gait == Gait.Dolphin);
            Seek(0);
            running = true;
        }

        void StopReview()
        {
            running = false;
            review?.Dispose();
            review = null;
        }

        void Seek(int frame)
        {
            running = false;
            review.Show(frame, look);
            clock = review.Current.time;
        }

        void Toggle()
        {
            if (!running && review.index == review.take.frames.Count - 1) Seek(0);
            running = !running;
        }

        void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            GUILayout.Space(6);
            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Error);
            if (SceneManager.GetActiveScene().path != OtterTestSceneSetup.ScenePath)
            {
                EditorGUILayout.HelpBox("请打开 OtterDemo 场景。", MessageType.Info);
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                    if (GUILayout.Button("打开 OtterDemo", GUILayout.Height(28)) &&
                        EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                        EditorSceneManager.OpenScene(OtterTestSceneSetup.ScenePath);
            }
            else
            {
                if (review == null) LivePanel();
                if (capture == null) FilesPanel();
                if (review != null) ReviewPanel();
            }
            EditorGUILayout.EndScrollView();
        }

        void LivePanel()
        {
            EditorGUILayout.LabelField("实机录制", EditorStyles.boldLabel);
            if (!Application.isPlaying)
            {
                if (GUILayout.Button("进入 Play Mode", GUILayout.Height(27))) EditorApplication.EnterPlaymode();
            }
            else if (driver && controls)
            {
                if (capture != null)
                    EditorGUILayout.LabelField($"● REC    {capture.take.Duration:F2} 秒    {capture.take.frames.Count} 帧");
                EditorGUILayout.LabelField($"{controls.Gears.Gear}   /   {controls.Gears.Gait}");
                if (controls.TryGetComponent(out CoatMotion coat))
                {
                    EditorGUILayout.LabelField("实机外观    F6 换风格    F7 对照原版", EditorStyles.boldLabel);
                    int choice = GUILayout.Toolbar(coat.enabled ? 1 + (int)coat.style : 0, Looks);
                    if (choice > 0) coat.style = (CoatStyle)(choice - 1);
                    coat.enabled = choice > 0;
                    if (coat.enabled)
                    {
                        PixelPanel(coat.style, ref coat.pixelSize, ref coat.layerSpacing, coat.LayerCount);
                        coat.furCards = EditorGUILayout.Toggle("毛发插片", coat.furCards);
                        coat.relief = EditorGUILayout.Slider("绒毛体积", coat.relief, 0, 1);
                        coat.faceFur = EditorGUILayout.Slider("脸部笔触", coat.faceFur, 0, 1.5f);
                        coat.bellyFur = EditorGUILayout.Slider("胸腹笔触", coat.bellyFur, 0, 1.5f);
                        coat.sheen = EditorGUILayout.Slider("光泽", coat.sheen, 0, 2);
                    }
                }
                if (GUILayout.Button(capture == null ? "开始录制    F8" : "停止并保存    F8", GUILayout.Height(28)))
                    Guard(RecordButton);
            }
            EditorGUILayout.HelpBox("保持本窗口打开，在 Game 视图按 F6 切换剪纸和像素，F7 对照原版，F8 开始或结束录制。退出 Play Mode 也会保存。", MessageType.None);
            if (notice != null) EditorGUILayout.LabelField(notice, EditorStyles.miniLabel);
        }

        void FilesPanel()
        {
            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("本地动作", EditorStyles.boldLabel);
            if (GUILayout.Button("刷新", GUILayout.Width(46))) Reload();
            if (GUILayout.Button("文件夹", GUILayout.Width(62)))
            {
                Directory.CreateDirectory(Folder);
                EditorUtility.RevealInFinder(Path.GetFullPath(Folder));
            }
            GUILayout.EndHorizontal();
            if (files.Length == 0) { GUILayout.Label("还没有录制。"); return; }
            int next = EditorGUILayout.Popup(selected, titles);
            if (selected != next)
            {
                selected = next;
                SessionState.SetString(Last, files[selected]);
            }
            using (new EditorGUI.DisabledScope(Application.isPlaying && !driver))
                if (GUILayout.Button(review == null ? "回放所选动作" : "重新加载所选动作", GUILayout.Height(24)))
                    Guard(() => Play(files[selected]));
        }

        void ReviewPanel()
        {
            var f = review.Current;
            var take = review.take;
            EditorGUILayout.LabelField("正在回放   " + playingTitle, EditorStyles.miniLabel);
            EditorGUILayout.LabelField($"{f.time:F3} / {take.Duration:F2} s     {review.index + 1} / {take.frames.Count} 帧" +
                (take.rig.scripted ? "   测试输入" : "   实机录制"), EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"{f.gear}  /  {f.gait}    海豚泳 {f.fluke:P0}" +
                (f.airborne ? "    腾空" : "") + (f.held ? "    持球" : ""));
            int frame = EditorGUILayout.IntSlider(review.index + 1, 1, take.frames.Count);
            if (frame != review.index + 1) Seek(frame - 1);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("|◀")) Seek(0);
            if (GUILayout.Button("−1 帧")) Seek(review.index - 1);
            if (GUILayout.Button(running ? "暂停" : "播放")) Toggle();
            if (GUILayout.Button("+1 帧")) Seek(review.index + 1);
            loop = GUILayout.Toggle(loop, "循环", GUILayout.Width(54));
            GUILayout.EndHorizontal();
            speed = GUILayout.Toolbar(speed, Speeds);
            if (sprint >= 0 || dolphin >= 0)
            {
                GUILayout.BeginHorizontal();
                if (sprint >= 0 && GUILayout.Button($"冲刺档   {take.frames[sprint].time:F2}s")) Seek(sprint);
                if (dolphin >= 0 && GUILayout.Button($"海豚泳   {take.frames[dolphin].time:F2}s")) Seek(dolphin);
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(8);
            EditorGUILayout.LabelField("同帧外观    F6 换风格    F7 对照原版", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            int current = look.paper ? 1 + (int)look.style : 0;
            int choice = GUILayout.Toolbar(current, Looks);
            if (choice != current)
            {
                look.paper = choice > 0;
                if (look.paper) look.style = (CoatStyle)(choice - 1);
                look.material = null;
            }
            look.side = GUILayout.Toolbar(look.side ? 1 : 0, new[] { "录制镜头", "侧面跟随" }) == 1;
            look.zoom = EditorGUILayout.Slider("放大", look.zoom, .5f, 4);
            look.folds = EditorGUILayout.Slider("胸部与后腿修形", look.folds, 0, 1);
            if (look.paper)
            {
                PixelPanel(look.style, ref look.pixelSize, ref look.layerSpacing, review.LayerCount, look.side);
                look.cards = EditorGUILayout.Toggle("毛发插片", look.cards);
                look.loft = EditorGUILayout.Slider("绒毛体积", look.loft, 0, 1);
                look.face = EditorGUILayout.Slider("脸部笔触", look.face, 0, 1.5f);
                look.belly = EditorGUILayout.Slider("胸腹笔触", look.belly, 0, 1.5f);
                look.sheen = EditorGUILayout.Slider("光泽", look.sheen, 0, 2);
            }
            if (!look.paper || look.style == CoatStyle.Paper)
                look.material = (Material)EditorGUILayout.ObjectField("替换身体材质", look.material, typeof(Material), false);
            if (EditorGUI.EndChangeCheck()) review.Show(review.index, look);
            GUILayout.Space(6);
            if (GUILayout.Button("结束回放，返回操作", GUILayout.Height(25))) StopReview();
        }
    }
}
