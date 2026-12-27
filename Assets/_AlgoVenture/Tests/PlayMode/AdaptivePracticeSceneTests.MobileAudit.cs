#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    public sealed partial class AdaptivePracticeSceneTests
    {
        [UnityTest]
        public IEnumerator AuditMobileChallengeAssets() => CaptureMobileChallenges(1170, 2532, 460, narrow: false);

        [UnityTest]
        public IEnumerator AuditMobileChallengeAssetsOnSmallPhone() => CaptureMobileChallenges(320, 640, 160, narrow: true);

        private static IEnumerator CaptureMobileChallenges(int width, int height, int dpi, bool narrow)
        {
            using var phone = new ReviewPhone(width, height, dpi);
            Assert.That(UnityEngine.Device.Application.isMobilePlatform, Is.True);
            Assert.That(UnityEngine.Device.Screen.dpi, Is.EqualTo(dpi));
            yield return SceneManager.LoadSceneAsync(LearningScene);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            var camera = CameraForCapture(entry.GetComponentInParent<Canvas>().rootCanvas, width, height);
            yield return null;
            var open = typeof(LearningSceneEntry).GetMethod("OpenLesson", Hidden);
            var report = new List<string>();
            var rows = MainCurriculum.topics.SelectMany(topic => topic.lessons).Where(lesson => lesson.hasPlayableContent).ToArray();
            Assert.That(rows.Length, Is.EqualTo(36));
            foreach (var row in rows)
            {
                bool matrix = MatrixExercise.TryGetAlgorithm(row.id, out var algorithm);
                bool mixed = CollectionMixedExercise.Supports(row.id);
                bool collection = CollectionExercise.OperationFor(row.id).HasValue;
                bool tree = TreeLessonRound.TryGetLesson(row.id, out _);
                if (narrow && !matrix && !mixed && !collection && !tree && row.id is not ("merge" or "dijkstra")) continue;
                bool multiple = matrix || tree ||
                    ChallengeProgression.ForLesson(row.id) == ChallengeProgression.Kind.SelectableDifficulties;
                for (int level = 0; level < (multiple ? 3 : 1); level++)
                {
                    var account = new TopicAccount { SortInput = level switch
                    {
                        1 => new[] { 7, 2, 6, 1, 3, 5, 4 },
                        2 => new[] { 8, 2, 6, 1, 3, 5, 4, 7 },
                        _ => new[] { 4, 1, 3, 2, 5 }
                    } };
                    var launch = new LessonLaunch(row.id, row.title, LearningMode.Challenge, bubbleLevel: level);
                    var content = (RectTransform)open.Invoke(entry, new object[] { Services(account), launch });
                    yield return null;
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    string name = (narrow ? "small-" : "") + row.id + (level == 0 ? "" : "-" + (level + 1));
                    report.Add(name + "\t" + VisibleAssetSizes(content, camera));
                    WriteCapture(camera, name);
                    if (mixed && narrow && level == 0) CheckMixedActionLabels(content, camera, name);
                    if (matrix && algorithm == MatrixAlgorithm.Transpose)
                        VerifyTranspose(content, camera, level, narrow);
                    if (matrix && algorithm == MatrixAlgorithm.DepthFirst)
                    {
                        var backtrack = content.GetComponentsInChildren<Button>().Single(button => button.name == "DFS backtrack");
                        var bounds = ScreenBounds((RectTransform)backtrack.transform, camera);
                        Assert.That(bounds.height * (160f / dpi), Is.GreaterThanOrEqualTo(49));
                        Assert.That(bounds.yMin, Is.GreaterThan(10));
                        var view = LessonMember.Get(content.GetComponentInChildren<MatrixLesson>(), "_view");
                        var visited = (TMP_Text)LessonMember.Get(view, "_visitedName");
                        var viewport = (RectTransform)LessonMember.Get(view, "_boardViewport");
                        Assert.That(ScreenBounds(visited.rectTransform, camera).yMin, Is.GreaterThan(ScreenBounds(viewport, camera).yMin));
                    }
                    if (row.id == "queue-mixed" && level == 0)
                        yield return VerifyQueueMotion(content, camera, name);
                    content.gameObject.SetActive(false);
                    Object.Destroy(content.gameObject);
                }
                if (mixed && narrow)
                {
                    var demo = new LessonLaunch(row.id, row.title, LearningMode.Demo);
                    var content = (RectTransform)open.Invoke(entry, new object[] { Services(new TopicAccount()), demo });
                    CheckMixedActionLabels(content, camera, $"small-{row.id}-demo");
                    content.gameObject.SetActive(false);
                    Object.Destroy(content.gameObject);
                }
            }
            string path = Environment.GetEnvironmentVariable("ALGOVENTURE_REVIEW_CAPTURES");
            if (!string.IsNullOrEmpty(path))
                File.WriteAllLines(Path.Combine(path, narrow ? "small-asset-sizes.txt" : "asset-sizes.txt"), report);
            DisposeCapture(camera);
        }

        private static void CheckMixedActionLabels(RectTransform content, Camera camera, string name)
        {
            var lesson = content.GetComponentInChildren<CollectionMixedLesson>();
            var actions = (Button[])LessonMember.Get(lesson, "_actions");
            Assert.That(actions, Has.Length.EqualTo(3));
            bool bilingual = GameLanguage.BilingualEnabled;
            GameLanguage.SetBilingualEnabled(true);
            bool previous = GameLanguage.IsEnglish;
            try
            {
                foreach (bool english in new[] { false, true })
                {
                    GameLanguage.Select(english);
                    Canvas.ForceUpdateCanvases();
                    WriteCapture(camera, name + (english ? "-en" : "-vi"));
                    foreach (var action in actions)
                    {
                        var label = action.GetComponentInChildren<TMP_Text>();
                        label.ForceMeshUpdate();
                        string context = name + " / " + GameLanguage.Text(label.text);
                        Assert.That(label.isTextTruncated, Is.False, context);
                        Assert.That(label.textInfo.lineCount, Is.InRange(1, 2), context);
                        Assert.That(label.textBounds.size.x, Is.LessThanOrEqualTo(label.rectTransform.rect.width + 1), context);
                        Assert.That(label.textBounds.size.y, Is.LessThanOrEqualTo(label.rectTransform.rect.height + 1), context);
                    }
                }
            }
            finally
            {
                GameLanguage.Select(previous);
                GameLanguage.SetBilingualEnabled(bilingual);
            }
        }

        private static void VerifyTranspose(RectTransform content, Camera camera, int level, bool narrow)
        {
            var lesson = content.GetComponentInChildren<MatrixLesson>();
            typeof(MatrixLesson).GetMethod("OnApplicationFocus", Hidden)?.Invoke(lesson, new object[] { true });
            var model = (MatrixExercise)LessonMember.Get(lesson, "_round");
            Assert.That(model.Stage, Is.EqualTo(level));
            var view = LessonMember.Get(lesson, "_view");
            var cards = (Button[])LessonMember.Get(view, "_cards");
            var cells = (Button[])LessonMember.Get(view, "_cells");
            var scroll = (ScrollRect)LessonMember.Get(view, "_boardScroll");
            Rect visible = ScreenBounds((RectTransform)scroll.transform, camera);
            foreach (var tile in cards.Take(model.CardCount).Concat(cells.Take(model.CellCount)))
            {
                Rect bounds = ScreenBounds((RectTransform)tile.transform, camera);
                float size = bounds.width * (160f / UnityEngine.Device.Screen.dpi);
                Assert.That(size, Is.GreaterThanOrEqualTo(narrow ? 51 : 63));
                Assert.That(bounds.xMin, Is.GreaterThan(visible.xMin));
                Assert.That(bounds.xMax, Is.LessThan(visible.xMax));
                if (bounds.yMin < visible.yMin)
                    Assert.That(scroll.vertical, Is.True);
            }
            Vector2 start = ScreenBounds((RectTransform)cards[0].transform, camera).center;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = start,
                pressPosition = start,
                pointerPressRaycast = new RaycastResult { module = content.GetComponentInParent<GraphicRaycaster>() }
            };
            var gesture = cards[0].GetComponent<MatrixTileInput>();
            gesture.OnBeginDrag(pointer);
            pointer.position = ScreenBounds((RectTransform)cells[model.CardCell(0)].transform, camera).center;
            gesture.OnDrag(pointer);
            gesture.OnEndDrag(pointer);
            Assert.That(model.IsCardPlaced(0), Is.True);
        }

        private static IEnumerator VerifyQueueMotion(RectTransform content, Camera camera, string name)
        {
            var lesson = content.GetComponentInChildren<CollectionMixedLesson>();
            typeof(CollectionMixedLesson).GetMethod("OnApplicationFocus", Hidden)?.Invoke(lesson, new object[] { true });
            var buttons = (Button[])LessonMember.Get(lesson, "_actions");
            Assert.That(ScreenBounds((RectTransform)buttons[0].transform, camera).height * (160f / UnityEngine.Device.Screen.dpi),
                Is.GreaterThanOrEqualTo(51));
            buttons[1].onClick.Invoke();
            yield return new WaitForSecondsRealtime(.27f);
            var feedback = (TMP_Text)LessonMember.Get(lesson, "_callout");
            var front = (TMP_Text)LessonMember.Get(lesson, "_queueFront");
            Assert.That(feedback.isActiveAndEnabled && feedback.alpha > .5f, Is.True);
            Assert.That(ScreenBounds(feedback.rectTransform, camera).yMin,
                Is.GreaterThan(ScreenBounds(front.rectTransform, camera).yMax));
            WriteCapture(camera, name + "-dequeue");
        }

        private static string VisibleAssetSizes(RectTransform content, Camera camera)
        {
            var targets = content.GetComponentsInChildren<Button>().Select(button => (RectTransform)button.transform)
                .Concat(content.GetComponentsInChildren<Image>()
                    .Where(image => image.name.StartsWith("Card ", StringComparison.Ordinal) ||
                        image.name.StartsWith("Queue card ", StringComparison.Ordinal) ||
                        image.name.StartsWith("Stack card ", StringComparison.Ordinal))
                    .Where(image => !image.GetComponent<Button>())
                    .Select(image => image.rectTransform));
            return string.Join(" | ", targets
                .GroupBy(rect => rect.name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', ' '))
                .Select(group =>
                {
                    Vector2 size = ScreenBounds(group.First(), camera).size * (160f / UnityEngine.Device.Screen.dpi);
                    return string.Format(CultureInfo.InvariantCulture, "{0} {1:0.0}x{2:0.0} ({3})", group.Key,
                        size.x, size.y, group.Count());
                }));
        }

        private static Rect ScreenBounds(RectTransform rect, Camera camera)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Vector2 min = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
            Vector2 max = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
            return new Rect(min, max - min);
        }

        // Dùng cùng lớp tương thích Editor như Device Simulator để bố cục dành riêng cho di động chạy được trong PlayMode.
        private sealed class ReviewPhone : IDisposable
        {
            private static readonly List<ReviewPhone> Active = new();
            private readonly IDisposable _application, _screen;

            internal ReviewPhone(int width, int height, int dpi)
            {
                var assembly = Assembly.Load("UnityEditor.DeviceSimulatorModule");
                Type SimulationType(string name) => assembly.GetType("UnityEditor.DeviceSimulation." + name, true);
                string description = $@"{{""friendlyName"":""Layout review"",""version"":1,
                    ""screens"":[{{""width"":{width},""height"":{height},""dpi"":{dpi},""orientations"":[
                    {{""orientation"":1,""cutouts"":[]}}]}}],
                    ""systemInfo"":{{""operatingSystem"":""iOS 15.1"",""graphicsDependentData"":[]}}}}";
                var deviceType = SimulationType("DeviceInfo");
                var device = JsonUtility.FromJson(description, deviceType);
                var screens = (Array)deviceType.GetField("screens").GetValue(device);
                var orientations = (Array)SimulationType("ScreenData").GetField("orientations").GetValue(screens.GetValue(0));
                SimulationType("OrientationData").GetField("safeArea").SetValue(orientations.GetValue(0), new Rect(0, 0, width, height));
                var state = Activator.CreateInstance(SimulationType("SimulatorState"), true);
                var settings = JsonUtility.FromJson("{\"allowedPortrait\":true}", SimulationType("SimulationPlayerSettings"));
                var appType = SimulationType("ApplicationSimulation");
                var screenType = SimulationType("ScreenSimulation");
                const BindingFlags members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                _application = (IDisposable)Activator.CreateInstance(appType, members, null, new[] { state }, null);
                Active.Add(this);
                _screen = (IDisposable)Activator.CreateInstance(screenType, members, null, new[] { device, settings, (object)0 }, null);
                appType.GetMethod("OnSimulationStart", members).Invoke(_application, new[] { device });
                appType.GetMethod("Enable", members).Invoke(_application, null);
                screenType.GetMethod("Enable", members).Invoke(_screen, null);
            }

            internal void ApplyDisplayMetrics(int width, int height)
            {
                // Simulator thường áp dụng các thông số màn hình đang chờ trong vòng cập nhật của Editor.
                const BindingFlags members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                UnityEngine.Device.Screen.SetResolution(width, height, FullScreenMode.FullScreenWindow);
                _screen.GetType().GetMethod("ApplyChanges", members).Invoke(_screen, null);
            }

            // Unity có thể dừng coroutine trước khi khối using được giải phóng.
            internal static void RestoreAll()
            {
                while (Active.Count > 0) Active[^1].Dispose();
            }

            public void Dispose()
            {
                if (!Active.Remove(this)) return;
                try { _screen?.Dispose(); }
                finally { _application.Dispose(); }
            }
        }
    }
}
#endif
