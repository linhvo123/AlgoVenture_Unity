using System;
using System.IO;
using System.Linq;
using AlgoVenture.App;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AlgoVenture.Editor
{
    public static class DevelopmentBuild
    {
        [MenuItem("AlgoVenture/Build/Windows Development")]
        public static void Windows()
        {
            ProjectValidation.ValidateAndWriteReport();
            Directory.CreateDirectory("_Builds/Windows");
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = "_Builds/Windows/AlgoVenture.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            });
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Windows build failed: " + report.summary.result);
            Debug.Log("Windows development build: " + Path.GetFullPath("_Builds/Windows/AlgoVenture.exe"));
        }
    }

    internal sealed class BackendUrlBuildProcessor : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null) return;
            foreach (var root in scene.GetRootGameObjects())
            {
                var bootstrap = root.GetComponentInChildren<AppBootstrap>(true);
                if (bootstrap == null) continue;
                var serialized = new SerializedObject(bootstrap);
                serialized.FindProperty("builtBackendUrl").stringValue = AppConfig.ReadSharedBackendUrl(useLocalPort: false) ?? "";
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}
