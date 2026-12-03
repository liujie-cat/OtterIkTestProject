using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace OtterLocomotion.EditorTools
{
    /// <summary>
    /// Builds the demo scene, as saved, for the browser into Builds/WebTest and writes how it went to
    /// Logs/WebTestBuild.txt. Gzip with the decompression fallback, so any static server or itch.io can serve it as it
    /// is. Run with the editor closed:
    /// Unity -batchmode -quit -projectPath . -buildTarget WebGL -executeMethod OtterLocomotion.EditorTools.WebTestBuild.Build
    /// or from the open editor (Tools/Otter Locomotion/Build Web Test), which goes back to its own platform after.
    /// </summary>
    static class WebTestBuild
    {
        const string Scene = "Assets/Scenes/OtterDemo.unity";
        const string Output = "Builds/WebTest";
        const string ResultFile = "Logs/WebTestBuild.txt";

        [MenuItem("Tools/Otter Locomotion/Build Web Test")]
        static void BuildInEditor()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[WebTestBuild] Stop Play before building for the browser.");
                return;
            }
            if (Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                Debug.LogWarning($"[WebTestBuild] Builds {Scene} as saved; the open scene's unsaved changes are left out.");
            var target = EditorUserBuildSettings.activeBuildTarget;
            Build();
            if (EditorUserBuildSettings.activeBuildTarget != target)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(target), target);
        }

        public static void Build()
        {
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            // the line drawings (ControlsOverlay, WaterReference) find it by name, which no scene refers to
            AlwaysInclude("Hidden/Internal-Colored");
            AssetDatabase.SaveAssets();

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { Scene },
                locationPathName = Output,
                target = BuildTarget.WebGL,
                targetGroup = BuildTargetGroup.WebGL,
                options = BuildOptions.None,
            });
            var summary = report.summary;
            var errors = report.steps.SelectMany(s => s.messages).Where(m => m.type == LogType.Error || m.type == LogType.Exception).Select(m => m.content);
            Directory.CreateDirectory(Path.GetDirectoryName(ResultFile));
            File.WriteAllLines(ResultFile, new[]
            {
                $"# web test build {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}: {summary.result}, {summary.totalSize / 1048576.0:F1} MB, {summary.totalTime.TotalSeconds:F0} s",
                $"scene {Scene} -> {Output}",
            }.Concat(errors));
            if (Application.isBatchMode) EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        // shaders among the editor's default resources ship with every player; the built-in extra ones only when
        // something in the build refers to them
        static void AlwaysInclude(string name)
        {
            var shader = Shader.Find(name);
            if (shader == null) throw new BuildFailedException($"No shader '{name}'.");
            if (AssetDatabase.GetAssetPath(shader) == "Library/unity default resources") return;
            var settings = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            var list = settings.FindProperty("m_AlwaysIncludedShaders");
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader) return;
            list.InsertArrayElementAtIndex(list.arraySize);
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
