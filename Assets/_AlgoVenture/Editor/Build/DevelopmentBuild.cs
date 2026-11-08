using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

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
}
