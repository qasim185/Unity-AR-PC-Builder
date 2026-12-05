using UnityEngine;
using UnityEditor;
using UnityEditor.Build.Reporting;
using System.IO;

public class BuildWindows
{
    [MenuItem("Tools/Build Windows Player")]
    public static void Build()
    {
        string outputPath = Path.GetFullPath("buildtest/Unity_PC_Builder.exe");
        string scenes = "Assets/Scenes/ExportsScene1.unity";

        string dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = new string[] { scenes },
            target = BuildTarget.StandaloneWindows64,
            targetGroup = BuildTargetGroup.Standalone,
            locationPathName = outputPath,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        if (summary.result == BuildResult.Succeeded)
        {
            UnityEngine.Debug.Log($"BUILD SUCCESS -> {outputPath}");
        }
        else
        {
            UnityEngine.Debug.LogError($"BUILD FAILED: result={summary.result} | totalErrors={summary.totalErrors}");
            foreach (var step in report.steps)
            {
                foreach (var msg in step.messages)
                {
                    UnityEngine.Debug.LogError($"[Step: {step.name}] {msg.type}: {msg.content}");
                }
            }
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(1);
            }
        }
    }
}
