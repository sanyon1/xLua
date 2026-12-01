using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Players of an empty scene, built with the highest managed stripping level: HotfixSmoke,
// MultiAsmSmoke and FeatureSmoke run after it loads and print their results to the log.
public static class HotfixBuild
{
    public static void Mono()
    {
        Win(ScriptingImplementation.Mono2x, "Build/WinMono/hf.exe");
    }

    public static void Il2cpp()
    {
        Win(ScriptingImplementation.IL2CPP, "Build/WinIl2cpp/hf.exe");
    }

    public static void Android()
    {
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.High);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.sanyoni.xluaverify.hotfix");
        Report(BuildPipeline.BuildPlayer(Scene(), "Build/Android/hf.apk", BuildTarget.Android, BuildOptions.None));
    }

    static void Win(ScriptingImplementation backend, string path)
    {
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, backend);
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Standalone, ManagedStrippingLevel.High);
        Report(BuildPipeline.BuildPlayer(Scene(), path, BuildTarget.StandaloneWindows64, BuildOptions.None));
    }

    static string[] Scene()
    {
        const string path = "Assets/HotfixMain.unity";
        if (!File.Exists(path))
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, path);
        }
        return new[] { path };
    }

    static void Report(UnityEditor.Build.Reporting.BuildReport report)
    {
        Debug.Log("BUILD_RESULT=" + report.summary.result + " errors=" + report.summary.totalErrors);
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
    }
}
