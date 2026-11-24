using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace AlgoVenture.Editor
{
    public static class WebBuild
    {
        [MenuItem("AlgoVenture/Build/Web")]
        public static void Build()
        {
            ProjectValidation.ValidateAndWriteReport();
            string outputPath = Environment.GetEnvironmentVariable("ALGOVENTURE_WEB_OUTPUT") ?? "_Builds/Web";
            Directory.CreateDirectory(outputPath);

            var compression = PlayerSettings.WebGL.compressionFormat;
            bool fallback = PlayerSettings.WebGL.decompressionFallback;
            try
            {
                PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
                PlayerSettings.WebGL.decompressionFallback = true;
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
                    locationPathName = outputPath,
                    target = BuildTarget.WebGL,
                    options = BuildOptions.None
                });
                if (report.summary.result != BuildResult.Succeeded)
                    throw new InvalidOperationException("Web build failed: " + report.summary.result);

                File.Copy("Tools/WebGL/vercel.json", Path.Combine(outputPath, "vercel.json"), overwrite: true);
                File.Copy("Tools/WebGL/google-callback.html", Path.Combine(outputPath, "google-callback.html"), overwrite: true);
                File.AppendAllText(Path.Combine(outputPath, "TemplateData", "style.css"),
                    Environment.NewLine + File.ReadAllText("Tools/WebGL/responsive.css"));
                Debug.Log("AlgoVenture web build: " + Path.GetFullPath(outputPath));
            }
            finally
            {
                PlayerSettings.WebGL.compressionFormat = compression;
                PlayerSettings.WebGL.decompressionFallback = fallback;
            }
        }
    }
}
