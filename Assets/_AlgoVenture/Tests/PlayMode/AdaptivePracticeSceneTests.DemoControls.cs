#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    public sealed partial class AdaptivePracticeSceneTests
    {
        [UnityTest]
        public IEnumerator DemoButtonsAdvanceOnceAndReplayAfterTheSummary()
        {
            yield return SceneManager.LoadSceneAsync(LearningScene);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            var open = typeof(LearningSceneEntry).GetMethod("OpenLesson", Hidden);
            foreach (var row in MainCurriculum.topics.SelectMany(t => t.lessons)
                         .Where(l => TreeLessonRound.TryGetLesson(l.id, out _) || GraphLessonData.TryGetLesson(l.id, out _)))
            {
                var launch = new LessonLaunch(row.id, row.title, LearningMode.Demo);
                var content = (RectTransform)open.Invoke(entry, new object[] { Services(new TopicAccount()), launch });
                yield return null;
                var controller = content.GetComponentsInChildren<MonoBehaviour>().Single(c => c is TreeLesson or GraphLesson);
                controller.GetType().GetMethod("OnApplicationFocus", Hidden)?.Invoke(controller, new object[] { true });
                var footer = content.GetComponentsInChildren<RectTransform>().Single(r => r.name == "Demo controls");
                Button Control(string name) => footer.Find(name).GetComponent<Button>();
                var play = Control("Play demo");
                var previous = Control("Previous step");
                var next = Control("Next step");
                var speed = Control("Demo speed");
                var position = footer.Find("Demo position").GetComponent<TMP_Text>();
                var fill = footer.Find("Progress fill").GetComponent<RectTransform>();
                var track = footer.Find("Progress track").GetComponent<RectTransform>();
                string total = position.text.Split('/').Last().Trim();
                Assert.That(previous.interactable, Is.False, row.id);
                Assert.That(fill.gameObject.activeSelf, Is.False, row.id);
                foreach (string value in new[] { "1.5x", "2x", "1x" })
                {
                    speed.onClick.Invoke();
                    Assert.That(speed.GetComponentInChildren<TMP_Text>().text, Is.EqualTo(value), row.id);
                }
                next.onClick.Invoke();
                Assert.That(position.text, Is.EqualTo("2 / " + total), row.id);
                Assert.That(previous.interactable, Is.True, row.id);
                previous.onClick.Invoke();
                Assert.That(position.text, Is.EqualTo("1 / " + total), row.id);
                play.onClick.Invoke();
                var icon = play.transform.Find("Icon").GetComponent<Image>();
                var pausedIcon = icon.sprite;
                play.onClick.Invoke();
                Assert.That(icon.sprite, Is.Not.SameAs(pausedIcon), row.id);
                DemoComplexitySceneTests.SeekPenultimate(controller)();
                Assert.That(position.text, Is.EqualTo(total + " / " + total), row.id);
                Assert.That(fill.rect.width, Is.EqualTo(track.rect.width).Within(.1f), row.id);
                next.onClick.Invoke();
                Assert.That(position.text, Is.EqualTo("1 / " + total), row.id);
                content.gameObject.SetActive(false);
                Object.Destroy(content.gameObject);
            }
        }

        // Dùng cùng camera và dữ liệu giữa hai lần chụp. Chỉ xuất ảnh khi yêu cầu kiểm tra trực quan.
        [UnityTest]
        public IEnumerator DemoSnapshotsAcrossViewports()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ALGOVENTURE_REVIEW_CAPTURES")))
                Assert.Ignore("Set ALGOVENTURE_REVIEW_CAPTURES to capture demo screens.");
            var lessons = MainCurriculum.topics.SelectMany(t => t.lessons).Where(l => l.hasPlayableContent).ToArray();
            var open = typeof(LearningSceneEntry).GetMethod("OpenLesson", Hidden);
            foreach (var (width, height, dpi) in new[] { (1920, 1080, 0), (1440, 810, 0), (1366, 768, 0),
                         (960, 540, 0), (390, 844, 160), (844, 390, 160), (320, 640, 160) })
            {
                using var phone = dpi > 0 ? new ReviewPhone(width, height, dpi) : null;
                yield return SceneManager.LoadSceneAsync(LearningScene);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                var camera = CameraForCapture(entry.GetComponentInParent<Canvas>().rootCanvas, width, height);
                try
                {
                    yield return null;
                    foreach (var row in lessons)
                    {
                        string name = $"demo-{width}x{height}-{row.id}";
                        var launch = new LessonLaunch(row.id, row.title, LearningMode.Demo);
                        var content = (RectTransform)open.Invoke(entry, new object[] { Services(new TopicAccount()), launch });
                        yield return null;
                        var demo = content.GetComponentsInChildren<MonoBehaviour>().Single(c =>
                            c.GetType().Name == DemoComplexitySceneTests.LessonType(row.id));
                        demo.GetType().GetMethod("OnApplicationFocus", Hidden)?.Invoke(demo, new object[] { true });
                        WriteCapture(camera, name + "-start");
                        DemoComplexitySceneTests.SeekDemoFrame(demo, halfway: true);
                        WriteCapture(camera, name + "-middle");
                        DemoComplexitySceneTests.SeekPenultimate(demo)();
                        WriteCapture(camera, name + "-end");
                        content.gameObject.SetActive(false);
                        Object.Destroy(content.gameObject);
                    }
                }
                finally { DisposeCapture(camera); }
            }
        }
    }
}
#endif
