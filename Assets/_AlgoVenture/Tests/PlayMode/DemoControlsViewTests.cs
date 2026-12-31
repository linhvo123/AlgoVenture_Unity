using AlgoVenture.Features.Learning;
using AlgoVenture.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed class DemoControlsViewTests
    {
        private GameObject _host;
        private BubbleLessonView _ui;

        [SetUp]
        public void SetUp()
        {
            _host = new GameObject("Demo controls test", typeof(RectTransform), typeof(Canvas));
            var font = TMP_Settings.defaultFontAsset;
            _ui = new BubbleLessonView((RectTransform)_host.transform, font, font, null);
            _ui.Stage.sizeDelta = new Vector2(960, 540);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_host);

        [Test]
        public void ChallengeClockRefreshesOnSecondBoundaryAndRestart()
        {
            var label = _ui.Text(_ui.Stage, "Time", "", 14);
            int seconds = -1;
            Assert.That(_ui.TickChallengeClock(label, 60.1f, 90, ref seconds), Is.True);
            Assert.That(label.text, Does.Contain("01:01"));
            Assert.That(_ui.TickChallengeClock(label, 60.01f, 90, ref seconds), Is.False);
            Assert.That(_ui.TickChallengeClock(label, 60, 90, ref seconds), Is.True);
            Assert.That(label.text, Does.Contain("01:00"));
            seconds = -1;
            Assert.That(_ui.TickChallengeClock(label, 60, 60, ref seconds), Is.True);
            Assert.That(_ui.TickChallengeClock(label, 120, 300, ref seconds, 1000), Is.True);
            Assert.That(label.text, Does.Contain("02:00").And.Contain("1000"));
        }

        [Test]
        public void RepeatedLayoutAndVisibilityChangesKeepOneListenerPerButton()
        {
            int back = 0, play = 0, next = 0, speed = 0;
            var controls = new DemoControlsView(_ui, () => back++, () => play++, () => next++, () => speed++);
            foreach (var size in new[] { new Vector2(960, 540), new Vector2(390, 844), new Vector2(844, 390) })
            {
                controls.SetVisible(false);
                Assert.That(_host.GetComponentsInChildren<Button>(), Is.Empty);
                controls.SetVisible(true);
                ((RectTransform)_ui.Stage.parent).sizeDelta = _ui.Stage.sizeDelta = size;
                controls.Layout();
                controls.RenderSteps(1, 2, 1, false, false);
            }
            Assert.That(_host.GetComponentsInChildren<Button>(), Has.Length.EqualTo(4));
            controls.Previous.onClick.Invoke();
            controls.Play.onClick.Invoke();
            controls.Next.onClick.Invoke();
            controls.Speed.onClick.Invoke();
            Assert.That(new[] { back, play, next, speed }, Is.EqualTo(new[] { 1, 1, 1, 1 }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OptionalSummaryFieldsLeaveTheCounterAndProgressUsable(bool showComplexity)
        {
            var controls = new DemoControlsView(_ui, Ignore, Ignore, Ignore, Ignore,
                complexity: showComplexity ? "O(n)" : null, showOperations: false);
            controls.Layout();
            Assert.That(controls.Operations, Is.Null);
            Assert.That(controls.Complexity != null, Is.EqualTo(showComplexity));
            controls.SetProgress("2 / 3", .5f);
            var track = (RectTransform)controls.Root.Find("Progress track");
            var fill = (RectTransform)controls.Root.Find("Progress fill");
            Assert.That(track.rect.width, Is.Positive);
            Assert.That(fill.rect.width, Is.EqualTo(track.rect.width / 2).Within(.01f));
            Assert.That(controls.Position.text, Is.EqualTo("2 / 3"));
        }

        [Test]
        public void PlaybackCaptionsFollowTheSelectedLanguageAndState()
        {
            bool bilingual = GameLanguage.BilingualEnabled;
            GameLanguage.SetBilingualEnabled(true);
            bool english = GameLanguage.IsEnglish;
            try
            {
                var controls = new DemoControlsView(_ui, Ignore, Ignore, Ignore, Ignore);
                controls.Layout();
                var label = BubbleLessonView.Label(controls.Play);
                string Caption() => label.textPreprocessor.PreprocessText(label.text);
                GameLanguage.Select(false);
                controls.RenderSteps(0, 2, 0, false, false);
                Assert.That(Caption(), Is.EqualTo("Bắt đầu"));
                GameLanguage.Select(true);
                Assert.That(Caption(), Is.EqualTo("Start"));
                controls.RenderSteps(1, 2, 1, true, false);
                Assert.That(Caption(), Is.EqualTo("Pause"));
                controls.RenderSteps(1, 2, 1, false, false);
                Assert.That(Caption(), Is.EqualTo("Resume"));
                controls.RenderSteps(2, 2, 2, false, true);
                Assert.That(Caption(), Is.EqualTo("Try this lesson"));
                GameLanguage.Select(false);
                Assert.That(Caption(), Is.EqualTo("Thử sức bài này"));
            }
            finally
            {
                GameLanguage.Select(english);
                GameLanguage.SetBilingualEnabled(bilingual);
            }
        }

        private static void Ignore() { }
    }
}
