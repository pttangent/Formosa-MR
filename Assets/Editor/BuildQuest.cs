using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Headless entry: scripts/build.sh  (-buildTarget Android -executeMethod BuildQuest.Build)
public static class BuildQuest
{
    public const string Output = "Builds/formosa-vr.apk";

    public static void Build()
    {
        var android = NamedBuildTarget.Android;
        PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
        var id = PlayerSettings.GetApplicationIdentifier(android);
        if (id.StartsWith("com.DefaultCompany") || id.StartsWith("com.UnityTechnologies"))
            PlayerSettings.SetApplicationIdentifier(android, "com.formosa.vr");

        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        Directory.CreateDirectory(Path.GetDirectoryName(Output));

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = Output,
            target = BuildTarget.Android,
            options = BuildOptions.None,
        });

        var s = report.summary;
        Debug.Log($"[BuildQuest] {s.result} {s.totalSize / 1048576f:F1} MB in {s.totalTime} errors={s.totalErrors}");
        if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
    }
}
