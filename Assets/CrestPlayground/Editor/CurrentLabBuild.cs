using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

public static class CurrentLabBuild
{
    [MenuItem("Otter/Build Crest Playground")]
    public static void Build()
    {
        System.IO.Directory.CreateDirectory("Builds/CurrentLab");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { "Assets/Scenes/CrestPlayground.unity" },
            locationPathName = "Builds/CurrentLab/CurrentLab.exe",
            target = BuildTarget.StandaloneWindows64
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new BuildFailedException(report.summary.result.ToString());
    }
}
