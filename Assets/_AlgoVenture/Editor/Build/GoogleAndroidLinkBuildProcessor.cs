#if UNITY_ANDROID
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor.Android;
using UnityEditor.Build;

namespace AlgoVenture.Editor
{
    internal sealed class GoogleAndroidLinkBuildProcessor : IPostGenerateGradleAndroidProject
    {
        private static readonly XNamespace Android = "http://schemas.android.com/apk/res/android";
        public int callbackOrder => 0;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            var manifest = XDocument.Load(manifestPath);
            var application = manifest.Root?.Element("application");
            var launchers = application?.Elements("activity").Where(activity =>
                activity.Elements("intent-filter").Elements("action")
                    .Any(action => (string)action.Attribute(Android + "name") == "android.intent.action.MAIN"))
                .ToArray();
            if (launchers == null || launchers.Length != 1)
                throw new BuildFailedException("Expected a single Android launcher activity for Google sign-in.");

            var launcher = launchers[0];
            if (launcher.Elements("intent-filter").Elements("data").Any(data =>
                (string)data.Attribute(Android + "scheme") == "algoventure")) return;

            launcher.Add(new XElement("intent-filter",
                new XElement("action", new XAttribute(Android + "name", "android.intent.action.VIEW")),
                new XElement("category", new XAttribute(Android + "name", "android.intent.category.DEFAULT")),
                new XElement("category", new XAttribute(Android + "name", "android.intent.category.BROWSABLE")),
                new XElement("data",
                    new XAttribute(Android + "scheme", "algoventure"),
                    new XAttribute(Android + "host", "google"),
                    new XAttribute(Android + "path", "/callback"))));
            manifest.Save(manifestPath);
        }
    }
}
#endif
