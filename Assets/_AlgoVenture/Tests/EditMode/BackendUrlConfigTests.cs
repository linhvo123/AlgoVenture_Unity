using System;
using System.IO;
using AlgoVenture.App;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class BackendUrlConfigTests
    {
        [TestCase("https://backend.example.test")]
        [TestCase("http://127.0.0.1:18081")]
        public void SharedBackendUrlAcceptsHttpsAndLocalDevelopment(string url)
        {
            WithBackendUrl(url, () => Assert.That(AppConfig.ReadSharedBackendUrl(), Is.EqualTo(url)));
        }

        [TestCase("ftp://backend.example.test")]
        [TestCase("https://user@backend.example.test")]
        [TestCase("https://backend.example.test?mode=game")]
        [TestCase("https://backend.example.test#game")]
        public void SharedBackendUrlRejectsUnsupportedUrlForms(string url)
        {
            WithBackendUrl(url, () => Assert.Throws<InvalidOperationException>(() => AppConfig.ReadSharedBackendUrl()));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SharedBackendConfigFindsSiblingBackendInBothWorkspaceLayouts(bool nestedUnity)
        {
            string root = Path.Combine(Path.GetTempPath(), "av-backend-env-" + Guid.NewGuid().ToString("N"));
            string local = Path.Combine(root, "Backend");
            string canonical = Path.Combine(root, "AlgoVenture_Backend");
            string project = nestedUnity ? Path.Combine(root, "Unity", "AlgoVenture_Unity") : Path.Combine(root, "AlgoVenture_Unity");
            string assets = Path.Combine(project, "Assets");
            string previousPort = Environment.GetEnvironmentVariable("PORT");
            try
            {
                Directory.CreateDirectory(assets);
                Directory.CreateDirectory(local);
                File.WriteAllText(Path.Combine(local, ".env"), "PORT=18081\n");
                Environment.SetEnvironmentVariable("PORT", null);
                WithBackendUrl(null, () => Assert.That(AppConfig.ReadSharedBackendUrl(assets), Is.EqualTo("http://127.0.0.1:18081")));
                WithBackendUrl(null, () => Assert.That(AppConfig.ReadSharedBackendUrl(assets, useLocalPort: false), Is.Null));

                Directory.CreateDirectory(canonical);
                File.WriteAllText(Path.Combine(canonical, ".env"), "BACKEND_URL=https://backend.example.test\n");
                WithBackendUrl(null, () => Assert.That(AppConfig.ReadSharedBackendUrl(assets), Is.EqualTo("https://backend.example.test")));
                WithBackendUrl(null, () => Assert.That(AppConfig.ReadSharedBackendUrl(assets, useLocalPort: false), Is.EqualTo("https://backend.example.test")));
                WithBackendUrl("http://127.0.0.1:18082",
                    () => Assert.That(AppConfig.ReadSharedBackendUrl(assets), Is.EqualTo("http://127.0.0.1:18082")));
            }
            finally
            {
                Environment.SetEnvironmentVariable("PORT", previousPort);
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        private static void WithBackendUrl(string url, Action verify)
        {
            string previous = Environment.GetEnvironmentVariable("BACKEND_URL");
            try
            {
                Environment.SetEnvironmentVariable("BACKEND_URL", url);
                verify();
            }
            finally
            {
                Environment.SetEnvironmentVariable("BACKEND_URL", previous);
            }
        }
    }
}
