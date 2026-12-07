using OtterLocomotion.Testing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    /// <summary>
    /// Enters Play, drives the active otter with a scripted input (OtterInputPlayback) while LocomotionTelemetry
    /// records, writes Logs/Locomotion_&lt;label&gt;_summary.txt + CSV and, interactively, pictures at set moments
    /// (LocomotionSnapshots), then leaves Play. Jump runs use the shipped locomotion components; the legacy
    /// playbacks use fresh components with code defaults so runs compare.
    /// It plays at the frame rate picked under Playback Frame Rate (60 fps unless picked otherwise in this editor
    /// session): in a browser it draws as fast as the display does.
    /// The scene is never modified.
    /// </summary>
    [InitializeOnLoad]
    static class LocomotionPlaybackRunner
    {
        const string StateKey = "OtterLocomotion.Playback.State";   // 1 = entering Play, 2 = running
        const string LabelKey = "OtterLocomotion.Playback.Label";
        const string ScriptKey = "OtterLocomotion.Playback.Script";
        const string JumpHeightKey = "OtterLocomotion.Playback.JumpHeightBL";
        const string FrameRateKey = "OtterLocomotion.Playback.FrameRate";
        const string FrameRateMenu = "Tools/Otter Locomotion/Playback Frame Rate/";
        const double TimeoutSeconds = 180.0;

        static OtterInputPlayback playback;
        static LocomotionTelemetry telemetry;
        static double deadline;
        static LocomotionSnapshots.Shot[] shots = new LocomotionSnapshots.Shot[0];
        static int nextShot, nextFrame;

        static LocomotionPlaybackRunner() => EditorApplication.update += Tick;

        [MenuItem("Tools/Otter Locomotion/Run Baseline Playback")]
        static void RunBaseline() => Run("baseline", "baseline");

        [MenuItem("Tools/Otter Locomotion/Run Turn Playback")]
        static void RunTurns() => Run("turns", "turns");

        [MenuItem("Tools/Otter Locomotion/Run Speed Playback")]
        static void RunSpeeds() => Run("speeds", "speeds");

        [MenuItem("Tools/Otter Locomotion/Run Circle Playback")]
        static void RunCircles() => Run("circles", "circles");

        [MenuItem("Tools/Otter Locomotion/Run Dolphin Playback")]
        static void RunDolphin() => Run("dolphin", "dolphin");

        [MenuItem("Tools/Otter Locomotion/Run Dolphin Jump Playback")]
        public static void RunJump() => Run("jump", "jump");

        public static void RunJumpMin() => Run("jump_min", "jump", 0.45f);
        public static void RunJumpMax() => Run("jump_max", "jump", 3f);

        [MenuItem("Tools/Otter Locomotion/Run Dive Playback")]
        static void RunDive() => Run("dive", "dive");

        [MenuItem("Tools/Otter Locomotion/Run Turning Dive Playback")]
        static void RunDiveTurn() => Run("diveturn", "diveturn");

        [MenuItem("Tools/Otter Locomotion/Run Periscope Playback")]
        static void RunPeriscope() => Run("periscope", "periscope");

        [MenuItem("Tools/Otter Locomotion/Run Flip Playback")]
        static void RunFlips() => Run("flips", "flips");

        [MenuItem("Tools/Otter Locomotion/Run Flip Spam Playback")]
        static void RunFlipSpam() => Run("flipspam", "flipspam");

        [MenuItem("Tools/Otter Locomotion/Run Baseline Playback", true)]
        [MenuItem("Tools/Otter Locomotion/Run Turn Playback", true)]
        [MenuItem("Tools/Otter Locomotion/Run Speed Playback", true)]
        [MenuItem("Tools/Otter Locomotion/Run Circle Playback", true)]
        [MenuItem("Tools/Otter Locomotion/Run Dolphin Playback", true)]
        [MenuItem("Tools/Otter Locomotion/Run Dolphin Jump Playback", true)]
        [MenuItem("Tools/Otter Locomotion/Run Dive Playback", true)]
        [MenuItem("Tools/Otter Locomotion/Run Turning Dive Playback", true)]
        [MenuItem("Tools/Otter Locomotion/Run Periscope Playback", true)]
        [MenuItem("Tools/Otter Locomotion/Run Flip Playback", true)]
        [MenuItem("Tools/Otter Locomotion/Run Flip Spam Playback", true)]
        static bool CanRun() => !EditorApplication.isPlayingOrWillChangePlaymode;

        static int FrameRate => SessionState.GetInt(FrameRateKey, 60);

        [MenuItem(FrameRateMenu + "30 fps")]
        static void At30() => SessionState.SetInt(FrameRateKey, 30);

        [MenuItem(FrameRateMenu + "60 fps")]
        static void At60() => SessionState.SetInt(FrameRateKey, 60);

        [MenuItem(FrameRateMenu + "144 fps")]
        static void At144() => SessionState.SetInt(FrameRateKey, 144);

        [MenuItem(FrameRateMenu + "30 fps", true)]
        static bool Show30() => Show(30);

        [MenuItem(FrameRateMenu + "60 fps", true)]
        static bool Show60() => Show(60);

        [MenuItem(FrameRateMenu + "144 fps", true)]
        static bool Show144() => Show(144);

        static bool Show(int fps)
        {
            Menu.SetChecked($"{FrameRateMenu}{fps} fps", FrameRate == fps);
            return CanRun();
        }

        public static void Run(string label, string script) => Run(label, script, 0f);

        static void Run(string label, string script, float jumpHeight)
        {
            if (Application.isBatchMode)
                EditorSceneManager.OpenScene(OtterTestSceneSetup.ScenePath);
            SessionState.SetString(LabelKey, label);
            SessionState.SetString(ScriptKey, script);
            SessionState.SetFloat(JumpHeightKey, jumpHeight);
            SessionState.SetInt(StateKey, 1);
            EditorApplication.isPaused = false;
            EditorApplication.isPlaying = true;
        }

        // before the scene's first frame: its own components would pose the rig in it, and the fresh ones capture the
        // limbs and the chest as they find them
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void BeforeFirstFrame()
        {
            if (SessionState.GetInt(StateKey, 0) == 1) Begin();
        }

        static void Begin()
        {
            // a paused editor would hold the run at its first frame until the timeout, and so would the editor
            // losing focus while the project does not run in the background (for this Play only)
            EditorApplication.isPaused = false;
            Application.runInBackground = true;
            string script = SessionState.GetString(ScriptKey, "baseline");
            bool jump = script == "jump";
            var body = OtterTestSceneSetup.FindBody();
            if (body == null)
            {
                Debug.LogWarning("[LocomotionPlaybackRunner] No otter body (a Rigidbody carrying the otter's skeleton) in the scene.");
                Stop(success: false);
                return;
            }
            // The jump checks exercise the shipped rig and serialized settings. Legacy
            // playbacks still replace their components with code defaults for comparison.
            if (!jump)
            {
                var managed = OtterTestSceneSetup.Managed;
                for (int i = managed.Length - 1; i >= 0; i--)
                {
                    var saved = body.GetComponent(managed[i].type);
                    if (saved != null) Object.DestroyImmediate(saved);
                }
                foreach (var (type, _) in managed) body.gameObject.AddComponent(type);
            }
            var controls = body.GetComponent<OtterControls>();
            if (controls == null)
            {
                Debug.LogError("[LocomotionPlaybackRunner] The production otter has no OtterControls.");
                Stop(success: false);
                return;
            }
            float jumpHeight = SessionState.GetFloat(JumpHeightKey, 0f);
            if (jumpHeight > 0f)
                (controls.dolphinJump ??= new DolphinJumpSettings()).apexHeightBL = jumpHeight;
            var host = new GameObject("LocomotionPlayback (runtime)");
            playback = host.AddComponent<OtterInputPlayback>();
            playback.controls = controls;
            playback.captureFramerate = FrameRate;
            playback.segments = OtterInputPlayback.Script(script);
            telemetry = host.AddComponent<LocomotionTelemetry>();
            telemetry.playback = playback;
            telemetry.controls = controls;
            telemetry.label = SessionState.GetString(LabelKey, "baseline");
            telemetry.RequireJump = jump;
            telemetry.ExpectedJumpHeightBL = jumpHeight > 0f ? jumpHeight : Application.isBatchMode && jump ? 1.25f : (float?)null;
            // Camera.Render is not supported reliably by Unity's batch-mode graphics context and can crash the
            // native render pipeline. Batch playback is for telemetry; interactive editor runs still take pictures.
            shots = Application.isBatchMode
                ? new LocomotionSnapshots.Shot[0]
                : LocomotionSnapshots.For(script);
            nextShot = nextFrame = 0;
            LocomotionSnapshots.Release();
            deadline = EditorApplication.timeSinceStartup + TimeoutSeconds;
            SessionState.SetInt(StateKey, 2);
        }

        static void Tick()
        {
            int state = SessionState.GetInt(StateKey, 0);
            if (state == 0 || !EditorApplication.isPlaying) return;

            if (state == 1)
            {
                Begin();
                return;
            }

            if (playback == null || telemetry == null)
            {
                Debug.LogWarning("[LocomotionPlaybackRunner] Playback components were lost; aborting.");
                Stop(success: false);
                return;
            }
            while (nextShot < shots.Length && playback.SegmentIndex > shots[nextShot].segment)
            {
                nextShot++;
                nextFrame = 0;
                LocomotionSnapshots.Release();
            }
            if (nextShot < shots.Length && playback.SegmentIndex == shots[nextShot].segment)
            {
                var shot = shots[nextShot];
                if (Time.time - playback.SegmentStartTime >= shot.time + nextFrame * shot.interval)
                {
                    LocomotionSnapshots.Take(telemetry.controls.transform, telemetry.label, shot, nextFrame);
                    if (++nextFrame >= shot.frames)
                    {
                        nextShot++;
                        nextFrame = 0;
                    }
                }
            }

            bool timedOut = EditorApplication.timeSinceStartup > deadline;
            if (!playback.Finished && !timedOut) return;
            if (timedOut) Debug.LogWarning("[LocomotionPlaybackRunner] Timed out; writing what was recorded.");
            telemetry.WriteFiles();
            Stop(!timedOut && (!telemetry.RequireJump || telemetry.JumpChecksPassed));
        }

        static void Stop(bool success)
        {
            SessionState.EraseInt(StateKey);
            playback = null;
            telemetry = null;
            EditorApplication.isPlaying = false;
            if (Application.isBatchMode) EditorApplication.Exit(success ? 0 : 1);
        }
    }
}
