#if UNITY_EDITOR
using System;
using System.IO;
#endif
using UnityEngine;

namespace AlgoVenture.App
{
    [CreateAssetMenu(menuName = "AlgoVenture/App/Configuration", fileName = "AppConfig_Default")]
    public sealed class AppConfig : ScriptableObject
    {
        [Range(30, 120)] public int targetFrameRate = 60;
        public string entryScene = "Assets/_AlgoVenture/Features/Entry/Scenes/01_Entry.unity";
        public string worldMapScene = "Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity";
        public string learningScene = "Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity";
        public string guestSaveFile = "guest-progress.v1.json";
        public string gameApiBaseUrl = "https://algoventure-portal-290441170040.asia-southeast1.run.app";

#if UNITY_EDITOR
        public static string ReadSharedBackendUrl(string assetsPath = null, bool useLocalPort = true)
        {
            var siblingRoot = Directory.GetParent(Path.GetFullPath(assetsPath ?? Application.dataPath))?.Parent;
            string path = FindBackendEnv(siblingRoot) ?? FindBackendEnv(siblingRoot?.Parent);
            string url = null, port = null;
            if (path != null)
            {
                foreach (string line in File.ReadLines(path))
                {
                    int separator = line.IndexOf('=');
                    if (separator < 0) continue;
                    string key = line.Substring(0, separator).Trim();
                    if (key == "BACKEND_URL") url = line.Substring(separator + 1).Trim();
                    if (key == "PORT") port = line.Substring(separator + 1).Trim();
                }
            }
            url = Environment.GetEnvironmentVariable("BACKEND_URL") ?? url;
            port = Environment.GetEnvironmentVariable("PORT") ?? port;
            if (!string.IsNullOrWhiteSpace(url))
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out var address)
                    || (address.Scheme != "http" && address.Scheme != "https")
                    || string.IsNullOrEmpty(address.Host) || !string.IsNullOrEmpty(address.UserInfo)
                    || !string.IsNullOrEmpty(address.Query) || !string.IsNullOrEmpty(address.Fragment))
                    throw new InvalidOperationException("BACKEND_URL must be an HTTP(S) base URL.");
                return url;
            }
            if (!useLocalPort || string.IsNullOrWhiteSpace(port)) return null;
            if (!int.TryParse(port, out int number) || number < 1 || number > 65535)
                throw new InvalidOperationException("PORT must be a valid Backend port.");
            return $"http://127.0.0.1:{number}";
        }

        private static string FindBackendEnv(DirectoryInfo root)
        {
            if (root == null) return null;
            foreach (string directory in new[] { "AlgoVenture_Backend", "Backend" })
            {
                string path = Path.Combine(root.FullName, directory, ".env");
                if (File.Exists(path)) return path;
            }
            return null;
        }
#endif
    }
}
