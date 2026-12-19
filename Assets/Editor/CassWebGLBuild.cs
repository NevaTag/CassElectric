using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CassPrototype.EditorTools
{
    public static class CassWebGLBuild
    {
        const string OutDir = @"C:\Users\GotDe\AppData\Local\Temp\opencode\cass_web_build";

        public static void Build()
        {
            if (Directory.Exists(OutDir)) Directory.Delete(OutDir, true);
            Directory.CreateDirectory(OutDir);
            PlayerSettings.WebGL.decompressionFallback = true;
            // The previous live build stripped Photon's interface methods
            // (PhotonNetwork static init threw MethodAccessException) and the
            // engine PhysicsModule (CapsuleCollider missing -> police car
            // primitives failed). Assets/link.xml preserves them for every
            // project build; this also turns stripping off for the temp build.
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Disabled);
            PlayerSettings.stripEngineCode = false;
            Debug.Log("[CASS] WEBBUILD fallback=" + PlayerSettings.WebGL.decompressionFallback +
                      " compression=" + PlayerSettings.WebGL.compressionFormat +
                      " stripEngineCode=" + PlayerSettings.stripEngineCode);
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Loading.unity", "Assets/Scenes/SampleScene.unity" },
                locationPathName = OutDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            Debug.Log("[CASS] WEBBUILD result=" + report.summary.result + " bytes=" + report.summary.totalSize +
                      " time=" + report.summary.totalTime + " errors=" + report.summary.totalErrors);
            if (report.summary.result != BuildResult.Succeeded)
                EditorApplication.Exit(1);
        }
    }
}
