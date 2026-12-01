using UnityEditor;
using UnityEngine;

// Players of xLuaTest/main.unity, which runs the unit tests and prints their results to the log,
// built with the highest managed stripping level.
public static class UnitBuild
{
    const string Scene = "Assets/xLuaTest/main.unity";

    public static void WinMono()
    {
        Win(ScriptingImplementation.Mono2x, "Build/WinMono/unit.exe");
    }

    public static void WinIl2cpp()
    {
        Win(ScriptingImplementation.IL2CPP, "Build/WinIl2cpp/unit.exe");
    }

    public static void Android()
    {
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.High);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.sanyoni.xluaverify.unit");
        Report(BuildPipeline.BuildPlayer(new[] { Scene }, "Build/Android/unit.apk", BuildTarget.Android, BuildOptions.None));
    }

    static void Win(ScriptingImplementation backend, string path)
    {
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, backend);
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Standalone, ManagedStrippingLevel.High);
        Report(BuildPipeline.BuildPlayer(new[] { Scene }, path, BuildTarget.StandaloneWindows64, BuildOptions.None));
    }

    static void Report(UnityEditor.Build.Reporting.BuildReport report)
    {
        Debug.Log("BUILD_RESULT=" + report.summary.result + " errors=" + report.summary.totalErrors);
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
    }
}
