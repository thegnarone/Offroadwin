using UnityEditor;
using UnityEngine;

namespace Offroad.EditorTools
{
    /// <summary>Builds a stand-alone Windows game of the sandbox, for checking frame rate outside the editor.</summary>
    public static class PlayerBuild
    {
        public const string Folder = "../Builds/Sandbox";

        [MenuItem("Offroad/Build Sandbox Game (Windows)")]
        public static void Build()
        {
            var options = new BuildPlayerOptions
            {
                // The valley map opens first (solo, scratch and co-op all start there); the old sandbox comes along.
                scenes = new[] { SandboxBuilder.ValleyPath, SandboxBuilder.ScenePath },
                locationPathName = (System.Environment.GetEnvironmentVariable("OFFROAD_BUILD_DIR") ?? Folder) + "/Sandbox.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };
            bool strict = System.Environment.GetEnvironmentVariable("OFFROAD_STRICT_SHADERS") == "1";
            bool wasStrict = PlayerSettings.strictShaderVariantMatching;
            PlayerSettings.strictShaderVariantMatching = strict;
            var report = BuildPipeline.BuildPlayer(options);
            PlayerSettings.strictShaderVariantMatching = wasStrict;
            Debug.Log($"[PlayerBuild] {report.summary.result}, {report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalTime.TotalSeconds:0} s");
            if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
        }
    }
}
