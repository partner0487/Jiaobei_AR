using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// 建置腳本。選單：Jiaobei > Build Android APK
/// APK 用 Unity 的 debug keystore 簽章，適合測試與 GitHub Release；
/// 上架 Google Play 要改用 AAB 與自己的上傳金鑰（upload key）。
/// </summary>
public static class JiaobeiBuild
{
    public const string Version = "0.1.1";
    public const int VersionCode = 2;

    [MenuItem("Jiaobei/Build Android APK")]
    static void Menu() => Debug.Log(BuildAndroidApk());

    /// <param name="clean">清掉建置快取完整重建（改了 XR / ARCore 設定後要用，否則 AndroidManifest 可能沿用舊的）</param>
    public static string BuildAndroidApk(string version = Version, int versionCode = VersionCode, bool clean = false)
    {
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            return "這個 Unity 沒有安裝 Android Build Support 模組";

        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android &&
            !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
            return "切換到 Android 平台失敗";

        PlayerSettings.bundleVersion = version;
        PlayerSettings.Android.bundleVersionCode = versionCode;
        EditorUserBuildSettings.buildAppBundle = false;
        EditorUserBuildSettings.development = false;

        string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        string output = $"Builds/Android/Jiaobei_AR-v{version}.apk";
        Directory.CreateDirectory(Path.GetDirectoryName(output));

        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = output,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = clean ? BuildOptions.CleanBuildCache : BuildOptions.None
        });

        var s = report.summary;
        string msg = $"{s.result}：{output}，{s.totalSize / (1024f * 1024f):F1} MB，" +
                     $"耗時 {s.totalTime.TotalMinutes:F1} 分，錯誤 {s.totalErrors}、警告 {s.totalWarnings}";
        if (s.result != BuildResult.Succeeded)
        {
            var errors = report.steps.SelectMany(st => st.messages)
                                     .Where(m => m.type == LogType.Error || m.type == LogType.Exception)
                                     .Select(m => m.content).Take(10);
            msg += "\n" + string.Join("\n", errors);
        }
        return msg;
    }
}
