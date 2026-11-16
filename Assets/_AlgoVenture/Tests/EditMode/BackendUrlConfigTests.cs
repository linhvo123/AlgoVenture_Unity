using System;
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
