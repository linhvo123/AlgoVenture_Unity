using System;
using System.Collections;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    public sealed partial class AdaptivePracticeSceneTests
    {
        private sealed class MapTapCounter : IAudioService
        {
            public int Taps { get; private set; }
            public bool Enabled { get; set; } = true;
            public float Volume { get; set; } = 1;
            public void PlayTap() => Taps++;
            public void Play(AudioCue cue) { }
        }

        [UnityTest]
        public IEnumerator MapEachLessonHasOneButtonAndOneClickIncludingMixedRoutes()
        {
            yield return SceneManager.LoadSceneAsync(WorldMapScene);
            var map = Object.FindAnyObjectByType<WorldMapFlow>();
            var catalog = (CurriculumCatalog)LessonMember.Get(map, "catalog");
            var taps = new MapTapCounter();
            var services = new ApplicationServices(new ProgressService(new Memory()), new Navigation(), new TopicAccount(), taps);
            map.AddCollectionRoutes();
            map.Initialize(services);
            map.Initialize(services);

            var layout = (MapJourneyLayout)LessonMember.Get(map, "journeyLayout");
            var nodes = map.GetComponentsInChildren<MapLessonView>(true);
            var ids = catalog.topics.SelectMany(topic => topic.lessons).Select(lesson => lesson.id).ToArray();
            Assert.That(nodes.Select(node => node.lessonId), Is.EquivalentTo(ids));
            Assert.That((Button[])LessonMember.Get(map, "lessonButtons"), Is.EquivalentTo(nodes.Select(n => n.GetComponent<Button>())));
            for (int i = 0; i < layout.branches.Length; i++)
            {
                layout.SetExpanded(i);
                foreach (var node in layout.branches[i].GetComponentsInChildren<MapLessonView>())
                {
                    int before = taps.Taps;
                    var button = node.GetComponent<Button>();
                    Assert.That(button.IsInteractable(), Is.True, node.lessonId);
                    button.onClick.Invoke();
                    Assert.That(taps.Taps, Is.EqualTo(before + 1), node.lessonId);
                    Assert.That(nodes.Single(n => n.IsSelected), Is.SameAs(node), node.lessonId);
                }
            }
            Assert.That(taps.Taps, Is.EqualTo(ids.Length));
        }

        [UnityTest]
        public IEnumerator MapOpenPopupFollowsUnlockAndRepublishWithoutChangingQueueTitle()
        {
            yield return SceneManager.LoadSceneAsync(WorldMapScene);
            var map = Object.FindAnyObjectByType<WorldMapFlow>();
            var services = Services(new TopicAccount());
            var progress = services.Progress;
            const string id = "queue-mixed";
            progress.ApplyServerMapProgress(Array.Empty<string>(), new[] { "bubble" }, Array.Empty<string>());
            void Publish(bool published, string name) =>
                progress.ApplyLessonRules(new[] { new LessonRule { Id = id, Name = name, Published = published } });
            Publish(true, "Queue · Tổng hợp");
            map.Initialize(services);
            var layout = (MapJourneyLayout)LessonMember.Get(map, "journeyLayout");
            var catalog = (CurriculumCatalog)LessonMember.Get(map, "catalog");
            layout.SetExpanded(Array.FindIndex(catalog.topics, topic => topic.id == "queue"));
            var node = map.GetComponentsInChildren<MapLessonView>().Single(n => n.lessonId == id);
            node.GetComponent<Button>().onClick.Invoke();
            var popup = (MapLessonPopup)LessonMember.Get(map, "lessonPopup");
            Assert.That(popup.IsShowingLesson, Is.True);
            Assert.That(popup.challenge.interactable, Is.False);
            Assert.That(popup.status.text, Is.EqualTo("Hoàn thành bài tiên quyết để mở khóa bài này."));
            Assert.That(node.diamond.sprite, Is.SameAs(node.lockedDiamond));

            progress.ApplyServerMapProgress(Array.Empty<string>(), new[] { id }, Array.Empty<string>());
            Assert.That(popup.challenge.interactable && popup.demo.interactable, Is.True);
            Assert.That(node.diamond.sprite, Is.SameAs(node.openDiamond));
            Publish(false, "Queue · Bài mới");
            Assert.That(popup.challenge.interactable || popup.demo.interactable, Is.False);
            Assert.That(popup.status.text, Does.StartWith("Bài học không còn được phát hành."));
            Assert.That(node.label.text, Is.EqualTo("Bài mới"));
            Assert.That(popup.title.text, Is.EqualTo("Queue · Bài mới"));
            Publish(true, "Queue · Bài mới");
            Assert.That(popup.status.gameObject.activeSelf, Is.False);
            Assert.That(popup.challenge.interactable && popup.demo.interactable, Is.True);
        }

        [UnityTest]
        public IEnumerator MapGuestSeesLoginBeforePublicationOrPrerequisiteDetails()
        {
            yield return SceneManager.LoadSceneAsync(WorldMapScene);
            var services = Services(new TopicAccount { IsSignedIn = false });
            services.Progress.ApplyLessonRules(new[] { new LessonRule { Id = "bubble", Published = true } });
            var map = Object.FindAnyObjectByType<WorldMapFlow>();
            map.Initialize(services);
            ((MapJourneyLayout)LessonMember.Get(map, "journeyLayout")).SetExpanded(0);
            var popup = (MapLessonPopup)LessonMember.Get(map, "lessonPopup");
            var nodes = map.GetComponentsInChildren<MapLessonView>();
            nodes.Single(n => n.lessonId == "selection").GetComponent<Button>().onClick.Invoke();
            Assert.That(popup.infoClose.gameObject.activeSelf, Is.True);
            Assert.That(popup.status.text, Is.EqualTo("Đăng nhập để chơi bài này."));
            nodes.Single(n => n.lessonId == "bubble").GetComponent<Button>().onClick.Invoke();
            Assert.That(popup.IsShowingLesson && popup.challenge.interactable, Is.True);
        }

        [UnityTest]
        public IEnumerator MapArrayRoutesKeepLanesOnResizeAndCompactScreens()
        {
            yield return SceneManager.LoadSceneAsync(WorldMapScene);
            var map = Object.FindAnyObjectByType<WorldMapFlow>();
            map.Initialize(Services(new TopicAccount()));
            var layout = (MapJourneyLayout)LessonMember.Get(map, "journeyLayout");
            layout.stage.GetComponent<ReferenceStage>().enabled = false;
            layout.SetExpanded(0);
            RectTransform Group(string id) => (RectTransform)layout.groups.Single(g => g.lessons.Any(l => l.lessonId == id)).transform;
            var sort = Group("bubble");
            var matrix = Group("matrix");
            var search = Group("linear");
            foreach (var size in new[] { new Vector2(1440, 900), new Vector2(390, 844), new Vector2(1440, 480) })
            {
                layout.stage.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size.x);
                layout.stage.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size.y);
                layout.Refresh();
                Assert.That(layout.content.anchoredPosition.x, Is.Zero);
                Assert.That(layout.scroll.horizontal, Is.False);
                Assert.That(layout.scroll.vertical, Is.EqualTo(layout.content.rect.height > layout.viewport.rect.height + 1));
                if (size.x == 390)
                {
                    Assert.That(matrix.anchoredPosition.x, Is.EqualTo(8));
                    Assert.That(sort.anchoredPosition.x, Is.EqualTo(252));
                    Assert.That(matrix.anchoredPosition.y, Is.EqualTo(sort.anchoredPosition.y));
                    Assert.That(-search.anchoredPosition.y, Is.GreaterThan(-matrix.anchoredPosition.y + matrix.rect.height));
                }
                else
                {
                    Assert.That(matrix.anchoredPosition.x - sort.anchoredPosition.x, Is.EqualTo(312));
                    Assert.That(search.anchoredPosition.y, Is.GreaterThan(layout.topics[0].anchoredPosition.y));
                    Assert.That(sort.anchoredPosition.y, Is.LessThan(layout.topics[0].anchoredPosition.y));
                    Assert.That(layout.scroll.vertical, Is.EqualTo(size.y == 480));
                }
            }
        }

        [UnityTest]
        public IEnumerator MapAccessUpdatesAfterRolePracticeAndMaintenanceChanges()
        {
            yield return SceneManager.LoadSceneAsync(WorldMapScene);
            var account = new TopicAccount { Learner = false, PracticeEnabled = false };
            var map = Object.FindAnyObjectByType<WorldMapFlow>();
            map.Initialize(Services(account));
            bool Visible(string field) => ((Button)LessonMember.Get(map, field)).gameObject.activeSelf;
            Assert.That(Visible("_classroomAction") || Visible("_aiAction"), Is.False);
            Assert.That(Visible("_sandboxAction"), Is.True);
            account.Learner = account.PracticeEnabled = true;
            account.Settings.Maintenance = true;
            account.SetState(AttemptSyncState.Confirmed);
            Assert.That(Visible("_classroomAction") && Visible("_aiAction"), Is.True);
            Assert.That(Visible("_sandboxAction"), Is.False);
            account.IsSignedIn = false;
            account.Settings.Maintenance = false;
            account.SetState(AttemptSyncState.Confirmed);
            foreach (var field in new[] { "_classroomAction", "_leaderboardAction", "_aiAction", "_sandboxAction", "_notificationAction" })
                Assert.That(Visible(field), Is.False, field);
        }
    }
}
