#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.UI;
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
        [TestCase("bubble", "Sắp xếp nổi bọt")]
        [TestCase("matrix", "Duyệt theo hàng")]
        [TestCase("stack-pop", "Ngăn xếp · Lấy khỏi đỉnh")]
        [TestCase("queue", "Hàng đợi (chuỗi lệnh)")]
        public void SandboxQuestionsTranslateAlgorithmNames(string id, string vietnameseTitle)
        {
            var algorithm = SandboxModel.Info(id);
            var question = SandboxChallenge.ComplexityBank(algorithm).Single(item => item.Id == "worst");
            bool wasEnglish = GameLanguage.IsEnglish;
            try
            {
                GameLanguage.Select(false);
                Assert.That(GameLanguage.Text(question.Prompt), Does.Contain(vietnameseTitle));
                GameLanguage.Select(true);
                Assert.That(GameLanguage.Text(question.Prompt), Does.Contain(algorithm.Name));
            }
            finally { GameLanguage.Select(wasEnglish); }
        }

        [UnityTest]
        public IEnumerator MaintenanceNoticeShowsLocalizedDetails([Values(false, true)] bool portrait)
        {
            var owner = new GameObject("Maintenance notice QA");
            var theme = UnityEditor.AssetDatabase.LoadAssetAtPath<UiTheme>(
                "Assets/_AlgoVenture/Shared/UI/Themes/Theme_Default.asset");
            bool wasEnglish = GameLanguage.IsEnglish;
            int exits = 0;
            var screen = MaintenanceScreen.Create(owner.transform, theme, () => exits++);
            var canvas = screen.GetComponent<Canvas>();
            var camera = CameraForCapture(canvas, portrait ? 390 : 1280, portrait ? 844 : 720);
            try
            {
                var reason = screen.GetComponentsInChildren<TMP_Text>().Single(item => item.name == "Maintenance reason");
                var reasonLabel = screen.GetComponentsInChildren<TMP_Text>().Single(item => item.name == "Maintenance reason label");
                var title = screen.GetComponentsInChildren<TMP_Text>().Single(item => item.name == "Maintenance title");
                var timeline = screen.GetComponentsInChildren<TMP_Text>().Single(item => item.name == "Maintenance timeline");
                var fox = screen.GetComponentsInChildren<Image>().Single(item => item.name == "Maintenance engineer fox");
                var exit = screen.GetComponentInChildren<Button>();
                var exitLabel = exit.GetComponentInChildren<TMP_Text>();
                Assert.That(fox.sprite, Is.Not.Null);
                var state = new MaintenanceState
                {
                    Enabled = true,
                    Reason = "Cập nhật máy chủ và tối ưu tốc độ tải bài học.",
                    StartedAt = new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero),
                    EstimatedEndAt = new DateTimeOffset(2026, 12, 4, 10, 30, 0, TimeSpan.Zero)
                };
                GameLanguage.Select(false);
                screen.Show(state);
                yield return null;
                Canvas.ForceUpdateCanvases();
                Assert.That(title.textPreprocessor.PreprocessText(title.text), Is.EqualTo("Hệ thống đang bảo trì"));
                Assert.That(reasonLabel.textPreprocessor.PreprocessText(reasonLabel.text), Is.EqualTo("Lý do"));
                Assert.That(exitLabel.textPreprocessor.PreprocessText(exitLabel.text), Is.EqualTo("Thoát game"));
                Assert.That(reason.text, Is.EqualTo(state.Reason));
                Assert.That(timeline.text, Is.EqualTo("Bắt đầu: 04/12/2026 16:00 (UTC+7)\nKết thúc dự kiến: 04/12/2026 17:30 (UTC+7)"));
                if (portrait) WriteCapture(camera, "maintenance-vi-portrait");

                GameLanguage.Select(true);
                yield return null;
                Canvas.ForceUpdateCanvases();
                Assert.That(title.textPreprocessor.PreprocessText(title.text), Is.EqualTo("System under maintenance"));
                Assert.That(reasonLabel.textPreprocessor.PreprocessText(reasonLabel.text), Is.EqualTo("Reason"));
                Assert.That(exitLabel.textPreprocessor.PreprocessText(exitLabel.text), Is.EqualTo("Exit game"));
                Assert.That(reason.text, Is.EqualTo(state.Reason));
                Assert.That(timeline.text, Is.EqualTo("Started: 04/12/2026 16:00 (UTC+7)\nEstimated end: 04/12/2026 17:30 (UTC+7)"));
                Assert.That(ScreenBounds(fox.rectTransform, camera).Overlaps(ScreenBounds(title.rectTransform, camera)), Is.False);
                var panel = screen.GetComponentsInChildren<RectTransform>().Single(item => item.name == "Maintenance panel");
                var center = ScreenBounds(panel, camera).center;
                Assert.That(center.x, Is.EqualTo(camera.targetTexture.width / 2f).Within(2));
                Assert.That(center.y, Is.EqualTo(camera.targetTexture.height / 2f).Within(2));
                if (!portrait) WriteCapture(camera, "maintenance-en-landscape");

                screen.Show(new MaintenanceState { Enabled = true, Reason = "<b>" + new string('a', 490) + "</b>" });
                yield return null;
                Assert.That(reason.richText, Is.False);
                Assert.That(reason.rectTransform.rect.height, Is.GreaterThan(((RectTransform)reason.transform.parent).rect.height));
                Assert.That(timeline.text, Is.EqualTo("Estimated end: To be confirmed"));
                Assert.That(exit.interactable, Is.True);
                exit.onClick.Invoke();
                Assert.That(exits, Is.EqualTo(1));
            }
            finally
            {
                GameLanguage.Select(wasEnglish);
                canvas.worldCamera = null;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                DisposeCapture(camera);
                Object.Destroy(owner);
            }
        }

        [UnityTest]
        public IEnumerator ReviewCaptureMobileCurvesAndLeaderboardHeader([Values(false, true)] bool mobile)
        {
            using var phone = mobile ? new ReviewPhone(390, 844, 160) : null;
            yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
            var map = Object.FindAnyObjectByType<WorldMapFlow>();
            var services = Services(new ReviewLeaderboardAccount());
            services.Progress.ApplyServerMapProgress(new[] { "bubble" }, new[] { "bubble", "selection" }, Array.Empty<string>());
            services.Progress.ApplyServerMapDifficulties(new Dictionary<string, string[]> { ["bubble"] = new[] { "easy", "medium", "hard" } });
            map.Initialize(services);
            var camera = CameraForCapture(map.GetComponentInParent<Canvas>().rootCanvas,
                mobile ? 390 : 1366, mobile ? 844 : 768);
            yield return null;

            var layout = (MapJourneyLayout)LessonMember.Get(map, "journeyLayout");
            if (mobile)
            {
                map.enabled = false;
                typeof(WorldMapFlow).GetMethod("LayoutMobileMap", Hidden).Invoke(map,
                    new object[] { (RectTransform)layout.stage.parent, new Rect(0, 64, 390, 752), 1f, camera });
            }
            layout.SetExpanded(0);
            yield return null;
            Assert.That(layout.Portrait, Is.EqualTo(mobile));
            Assert.That(layout.stage.Find("Header/Title").gameObject.activeInHierarchy, Is.EqualTo(!mobile));
            Assert.That(((Button)LessonMember.Get(map, "settingsButton")).gameObject.activeInHierarchy, Is.EqualTo(!mobile));
            var sort = layout.groups.Single(group => group.lessons.Any(lesson => lesson.lessonId == "bubble"));
            var fork = sort.lessons.First(lesson => lesson.lessonId == "bubble").fork;
            if (mobile)
            {
                var topic = layout.topics[0];
                Assert.That(topic.Find("Label").GetComponent<TMP_Text>().color, Is.EqualTo(Color.black));
                var activeGroups = layout.groups.Where(group => group.transform.parent == layout.branches[0].transform).ToArray();
                var matrix = activeGroups.Single(group => group.sideBranch);
                Assert.That(matrix.lessons.Length, Is.EqualTo(sort.lessons.Length));
                var matrixPosition = ((RectTransform)matrix.transform).anchoredPosition;
                var sortPosition = ((RectTransform)sort.transform).anchoredPosition;
                float topicCenter = topic.anchoredPosition.x + topic.rect.width / 2;
                for (int i = 0; i < sort.lessons.Length; i++)
                {
                    var left = matrix.lessons[i].fork.end;
                    var right = sort.lessons[i].fork.end;
                    Assert.That(left.y - matrixPosition.y, Is.EqualTo(right.y - sortPosition.y).Within(.05f));
                    Assert.That(left.x + matrixPosition.x + right.x + sortPosition.x, Is.EqualTo(2 * topicCenter).Within(.05f));
                }
                foreach (var group in activeGroups)
                {
                    Assert.That(group.trunk.gameObject.activeSelf, Is.False);
                    var position = ((RectTransform)group.transform).anchoredPosition;
                    float edge = topic.anchoredPosition.x + (position.x < topic.anchoredPosition.x ? 4 : topic.rect.width - 4);
                    foreach (var lesson in group.lessons)
                    {
                        Assert.That(lesson.fork.start.x + position.x, Is.EqualTo(edge).Within(.05f), lesson.lessonId);
                        Assert.That(lesson.fork.start.y - position.y + topic.anchoredPosition.y,
                            Is.InRange(10f, topic.rect.height - 10f), lesson.lessonId);
                        Assert.That(lesson.fork.drawJoint, Is.False);
                        Assert.That(lesson.fork.end, Is.Not.EqualTo(lesson.fork.start));
                        Assert.That(lesson.label.color, Is.EqualTo(Color.black));
                        Assert.That((bool)LessonMember.Get(lesson.fork, "SmoothMobileEdges"), Is.True);
                    }
                }
                AssertSeparatedPortraitRoutes(activeGroups, topicCenter);
            }
            else
            {
                Assert.That(sort.trunk.gameObject.activeSelf, Is.True);
                Assert.That(Mathf.Abs(sort.trunk.control2.x - sort.trunk.start.x), Is.GreaterThan(10));
                Assert.That(Mathf.Abs(fork.end.y - fork.start.y), Is.GreaterThan(5));
            }
            string prefix = mobile ? "mobile" : "desktop";
            bool wasEnglish = GameLanguage.IsEnglish;
            try
            {
                GameLanguage.Select(false);
                AssertMapHeaderActions(map, mobile);
                GameLanguage.Select(true);
                AssertMapHeaderActions(map, mobile);
                WriteCapture(camera, prefix + "-map");
            }
            finally { GameLanguage.Select(wasEnglish); }
            if (mobile)
            {
                const int graph = 5;
                layout.SetExpanded(graph);
                yield return null;
                var graphTopic = layout.topics[graph];
                var graphGroups = layout.groups.Where(group => group.transform.parent == layout.branches[graph].transform);
                AssertSeparatedPortraitRoutes(graphGroups, graphTopic.anchoredPosition.x + graphTopic.rect.width / 2);
                WriteCapture(camera, "mobile-graph");
            }

            typeof(WorldMapFlow).GetMethod("OpenLeaderboard", Hidden).Invoke(map, null);
            yield return null;
            var leaderboard = (MonoBehaviour)LessonMember.Get(map, "_leaderboard");
            Assert.That(leaderboard, Is.Not.Null);
            Assert.That((bool)LessonMember.Get(leaderboard, "_compact"), Is.EqualTo(mobile));
            Assert.That(leaderboard.GetComponentInChildren<GameSettingsDialog>(true), Is.Null);
            Assert.That(leaderboard.GetComponentsInChildren<Button>(true).Any(button => button.name == "Settings"), Is.False);
            WriteCapture(camera, prefix + "-leaderboard");
            ((Button)LessonMember.Get(leaderboard, "_backButton")).onClick.Invoke();
            Assert.That(layout.stage.gameObject.activeInHierarchy, Is.True);
            DisposeCapture(camera);
        }

        private static void AssertMapHeaderActions(WorldMapFlow map, bool mobile)
        {
            if (mobile)
            {
                var bell = (Button)LessonMember.Get(map, "_mobileBell");
                var icon = (RectTransform)LessonMember.Get(map, "_mobileBellIcon");
                Assert.That(bell.isActiveAndEnabled && icon.gameObject.activeInHierarchy, Is.True);
                Assert.That(((RectTransform)bell.transform).rect.size, Is.EqualTo(new Vector2(48, 48)));
                return;
            }
            var fields = new[] { "_notificationAction", "_aiAction", "_sandboxAction", "_leaderboardAction", "_classroomAction" };
            var buttons = fields.Select(field => (Button)LessonMember.Get(map, field)).ToArray();
            var first = (RectTransform)buttons[0].transform;
            Canvas.ForceUpdateCanvases();
            for (int i = 0; i < buttons.Length; i++)
            {
                var button = buttons[i];
                var rect = (RectTransform)button.transform;
                Assert.That(button.gameObject.activeInHierarchy, Is.True, fields[i]);
                Assert.That(rect.rect.size, Is.EqualTo(first.rect.size), fields[i]);
                Assert.That(button.image.sprite, Is.SameAs(buttons[0].image.sprite), fields[i]);
                Assert.That(rect.anchoredPosition.y, Is.EqualTo(first.anchoredPosition.y), fields[i]);
                Assert.That(rect.anchoredPosition.x,
                    Is.EqualTo(first.anchoredPosition.x + i * (first.rect.width + 12)).Within(.1f), fields[i]);
                var label = button.GetComponentInChildren<TMP_Text>();
                label.ForceMeshUpdate();
                Assert.That(label.isTextOverflowing, Is.False, VisibleLabel(button));
                Assert.That(label.GetParsedText().TrimEnd('\0', '\u0003'), Is.EqualTo(VisibleLabel(button)), fields[i]);
            }
            Assert.That(VisibleLabel(buttons[1]), Is.EqualTo(GameLanguage.IsEnglish ? "AI Suggestions" : "Gợi ý AI"));
            Assert.That(VisibleLabel(buttons[4]), Is.EqualTo(GameLanguage.IsEnglish ? "Classroom" : "Lớp học"));
        }

        [UnityTest]
        public IEnumerator MobileMapNavigationIconsOpenTheirPanels([Values(false, true)] bool landscape)
        {
            var (width, height) = landscape ? (844, 390) : (390, 844);
            using var phone = new ReviewPhone(width, height, 160);
            yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
            var map = Object.FindAnyObjectByType<WorldMapFlow>();
            map.Initialize(Services(new ReviewLeaderboardAccount()));
            map.enabled = false;
            Canvas.ForceUpdateCanvases();
            var layout = (MapJourneyLayout)LessonMember.Get(map, "journeyLayout");
            // Batch mode does not size the overlay canvas to the simulated phone.
            typeof(WorldMapFlow).GetMethod("LayoutMobileMap", Hidden).Invoke(map,
                new object[] { (RectTransform)layout.stage.parent, new Rect(0, 64, width, height - 92), 1f, null });
            if (!(RectTransform)LessonMember.Get(map, "_bottomNav"))
                typeof(WorldMapFlow).GetMethod("BuildBottomNavigation", Hidden).Invoke(map, null);
            AssertMapHeaderActions(map, mobile: true);

            var bell = (Button)LessonMember.Get(map, "_mobileBell");
            var ai = (RectTransform)LessonMember.Get(map, "_mobileAiButton");
            Assert.That(ai && ai.gameObject.activeInHierarchy, Is.True);
            LessonMember.Set(map, "_notificationCount", 3);
            typeof(WorldMapFlow).GetMethod("RefreshNotificationLabel", Hidden).Invoke(map, null);
            var badge = (TMP_Text)LessonMember.Get(map, "_mobileBellCount");
            Assert.That(badge.isActiveAndEnabled && badge.text == "3", Is.True);

            bell.onClick.Invoke();
            Assert.That(LessonMember.Get(map, "_nextActions"), Is.Not.Null);
            typeof(WorldMapFlow).GetMethod("CloseNotifications", Hidden).Invoke(map, null);
            yield return null;
            ai.GetComponent<Button>().onClick.Invoke();
            Assert.That(((RectTransform)LessonMember.Get(map, "_aiPanel")).gameObject.activeInHierarchy, Is.True);

            var updateNavigation = typeof(WorldMapFlow).GetMethod("UpdateBottomNavigation", Hidden);
            var bottomNav = (RectTransform)LessonMember.Get(map, "_bottomNav");
            bottomNav.Find("Sandbox").GetComponent<Button>().onClick.Invoke();
            updateNavigation.Invoke(map, null);
            Assert.That(LessonMember.Get(map, "_sandbox"), Is.Not.Null);
            Assert.That(ai.gameObject.activeSelf, Is.False);

            bottomNav.Find("Bản đồ").GetComponent<Button>().onClick.Invoke();
            updateNavigation.Invoke(map, null);
            Assert.That(ai.gameObject.activeInHierarchy, Is.True);
        }

        private static void AssertSeparatedPortraitRoutes(IEnumerable<MapBranchView> groups, float midpoint)
        {
            var pointAt = typeof(MapRouteGraphic).GetMethod("PointAt", Hidden);
            var lanes = groups.GroupBy(group => ((RectTransform)group.transform).anchoredPosition.x < midpoint);
            foreach (var lane in lanes)
            {
                var ordered = lane.SelectMany(group =>
                {
                    float groupY = -((RectTransform)group.transform).anchoredPosition.y;
                    return group.lessons.Select(lesson => (lesson.fork, groupY));
                }).OrderBy(route => route.groupY + route.fork.end.y).ToArray();
                foreach (float progress in new[] { 0f, .1f, .5f, .9f, 1f })
                {
                    float previous = float.NegativeInfinity;
                    foreach (var route in ordered)
                    {
                        float position = route.groupY + ((Vector2)pointAt.Invoke(route.fork, new object[] { progress })).y;
                        Assert.That(position - previous, Is.GreaterThan(6f));
                        previous = position;
                    }
                }
            }
        }

        private sealed class ReviewLeaderboardAccount : GameplaySceneTelemetryTests.TestAccount, IAccountGame
        {
            Task<LeaderboardResult> IAccountGame.LoadLeaderboardAsync(LeaderboardPeriod period, CancellationToken cancellation)
            {
                var rows = new[]
                {
                    new LeaderboardEntry { Id = "1", Name = "An", Rank = 1, Score = 2180 },
                    new LeaderboardEntry { Id = "2", Name = "Minh", Rank = 2, Score = 1800, IsPlayer = true },
                    new LeaderboardEntry { Id = "3", Name = "Linh", Rank = 3, Score = 1550 },
                    new LeaderboardEntry { Id = "4", Name = "Bình", Rank = 4, Score = 1120 }
                };
                return Task.FromResult(new LeaderboardResult { Entries = rows, Player = rows[1] });
            }
        }

        [UnityTest]
        public IEnumerator ReviewCaptureMapRepositionsSmoothly([Values(false, true)] bool portrait)
        {
            yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
            var map = Object.FindAnyObjectByType<WorldMapFlow>();
            map.Initialize(Services(new TopicAccount()));
            var camera = CameraForCapture(map.GetComponentInParent<Canvas>().rootCanvas,
                portrait ? 390 : 1366, portrait ? 844 : 768);
            var layout = (MapJourneyLayout)LessonMember.Get(map, "journeyLayout");
            if (portrait)
            {
                layout.stage.GetComponent<ReferenceStage>().enabled = false;
                layout.stage.sizeDelta = new Vector2(390, 844);
                layout.stage.localScale = Vector3.one / layout.stage.GetComponentInParent<Canvas>().scaleFactor;
            }
            yield return null;

            int target = 5;
            if (!portrait)
            {
                float movement = 0;
                foreach (float height in new[] { layout.stage.rect.height, 680f, 560f })
                {
                    var reference = layout.stage.GetComponent<ReferenceStage>();
                    if (height != layout.stage.rect.height)
                    {
                        reference.enabled = false;
                        layout.stage.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
                    }
                    layout.SetExpanded(-1);
                    float collapsedY = layout.topics[0].anchoredPosition.y;
                    for (int i = 0; i < layout.topics.Length; i++)
                    {
                        layout.SetExpanded(i);
                        float distance = Mathf.Abs(layout.topics[0].anchoredPosition.y - collapsedY);
                        if (distance <= movement) continue;
                        movement = distance;
                        target = i;
                    }
                    if (movement > 5) break;
                }
            }
            var topic = layout.topics[target];
            var group = layout.groups.First(item => item.transform.parent == layout.branches[target].transform);
            float ScreenY() => topic.anchoredPosition.y + layout.content.anchoredPosition.y;
            layout.SetExpanded(target);
            float destination = ScreenY();
            float branchOffset = ((RectTransform)group.transform).anchoredPosition.y - topic.anchoredPosition.y;
            layout.SetExpanded(-1);
            float origin = ScreenY();
            Assert.That(Mathf.Abs(destination - origin), Is.GreaterThan(5));

            string prefix = portrait ? "portrait" : "landscape";
            WriteCapture(camera, prefix + "-01-before");
            layout.SetExpanded(target, animate: true);
            Assert.That(ScreenY(), Is.EqualTo(origin).Within(.1f));
            Assert.That(group.title.GetComponent<CanvasGroup>().alpha, Is.Zero);
            yield return new WaitForSecondsRealtime(.12f);
            Assert.That(Mathf.InverseLerp(origin, destination, ScreenY()), Is.InRange(.02f, .98f));
            Assert.That(((RectTransform)group.transform).anchoredPosition.y - topic.anchoredPosition.y,
                Is.EqualTo(branchOffset).Within(.1f));
            WriteCapture(camera, prefix + "-02-moving");
            yield return new WaitForSecondsRealtime(.47f);
            Assert.That(ScreenY(), Is.EqualTo(destination).Within(.1f));
            Assert.That(group.title.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
            WriteCapture(camera, prefix + "-03-open");

            layout.SetExpanded((target + 1) % layout.topics.Length, animate: true);
            yield return new WaitForSecondsRealtime(.1f);
            float interrupted = ScreenY();
            layout.SetExpanded(target, animate: true);
            Assert.That(ScreenY(), Is.EqualTo(interrupted).Within(.1f));
            yield return new WaitForSecondsRealtime(.54f);
            Assert.That(ScreenY(), Is.EqualTo(destination).Within(.1f));

            layout.SetExpanded(-1, animate: true);
            Assert.That(ScreenY(), Is.EqualTo(destination).Within(.1f));
            yield return new WaitForSecondsRealtime(.38f);
            Assert.That(Mathf.InverseLerp(destination, origin, ScreenY()), Is.InRange(.02f, .98f));
            yield return new WaitForSecondsRealtime(.4f);
            Assert.That(ScreenY(), Is.EqualTo(origin).Within(.1f));
            Assert.That(layout.scroll.enabled, Is.EqualTo(layout.scroll.vertical));
            DisposeCapture(camera);
        }

        [UnityTest]
        public IEnumerator ReviewCaptureCompletedDifficultiesInPicker([Values(false, true)] bool legacyHard)
        {
            yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
            var map = Object.FindAnyObjectByType<WorldMapFlow>();
            var services = Services(new TopicAccount());
            var progress = services.Progress;
            progress.ApplyServerMapProgress(new[] { "bubble" }, new[] { "bubble", "selection" }, Array.Empty<string>());
            progress.ApplyServerCompletions(new[] { "bubble" },
                bubbleDifficulties: legacyHard ? new[] { "easy", "hard" } : new[] { "easy" });
            progress.ApplyServerMapBestStars(new Dictionary<string, Dictionary<int, int>>
            {
                ["bubble"] = legacyHard ? new() { [1] = 2, [3] = 3 } : new() { [1] = 2 }
            });
            map.Initialize(services);
            var camera = CameraForCapture(map.GetComponentInParent<Canvas>().rootCanvas, 1366, 768);
            ((Button[])LessonMember.Get(map, "topicButtons"))[0].onClick.Invoke();
            yield return new WaitForSecondsRealtime(.6f);

            var lesson = MainCurriculum.topics.SelectMany(topic => topic.lessons).Single(row => row.id == "bubble");
            var open = (Task)typeof(WorldMapFlow).GetMethod("OpenLesson", Hidden).Invoke(map,
                new object[] { lesson, LearningMode.Challenge, null, null });
            yield return null;
            var picker = map.GetComponentInChildren<ChallengeDifficultyPicker>();
            Assert.That(picker, Is.Not.Null);
            var rows = (Button[])LessonMember.Get(picker, "_buttons");
            var stars = (LessonStars[])LessonMember.Get(picker, "_stars");
            Color RowColor(int level) => rows[level].transform.Find("Fill").GetComponent<Image>().color;
            bool HasIcon(int level, string icon) => rows[level].transform.Find(icon).gameObject.activeInHierarchy;
            Assert.That(RowColor(0), Is.EqualTo((Color)new Color32(137, 102, 197, 255)));
            Assert.That(rows[0].GetComponentInChildren<TMP_Text>().color, Is.EqualTo(Color.white));
            Assert.That(RowColor(1), Is.EqualTo((Color)ProfileUi.Gold));
            Assert.That(HasIcon(0, "Check") && rows[0].IsInteractable(), Is.True);
            Assert.That(HasIcon(1, "Check"), Is.False);
            Assert.That(HasIcon(2, "Lock") && !rows[2].IsInteractable(), Is.True);
            Assert.That(stars.Select(rating => rating.Earned), Is.EqualTo(new[] { 2, 0, 0 }));
            var icon = rows[2].transform.Find("Lock").GetComponent<RawImage>();
            Assert.That(icon.texture, Is.Not.Null);
            Assert.That(icon.rectTransform.anchoredPosition.x, Is.GreaterThan(((RectTransform)rows[2].transform).rect.width / 2));
            rows[2].onClick.Invoke();
            Assert.That(open.IsCompleted, Is.False);
            yield return new WaitForSecondsRealtime(.22f);
            WriteCapture(camera, "01-easy-completed");

            progress.ApplyServerMapDifficulties(new Dictionary<string, string[]> { ["bubble"] = new[] { "medium" } });
            progress.ApplyServerMapBestStars(new Dictionary<string, Dictionary<int, int>> { ["bubble"] = new() { [2] = 1 } });
            Assert.That(RowColor(1), Is.EqualTo(RowColor(0)));
            Assert.That(RowColor(2), Is.EqualTo(legacyHard ? RowColor(0) : (Color)ProfileUi.Gold));
            Assert.That(HasIcon(1, "Check") && rows[1].IsInteractable(), Is.True);
            Assert.That(HasIcon(2, "Lock"), Is.False);
            Assert.That(HasIcon(2, "Check"), Is.EqualTo(legacyHard));
            Assert.That(stars.Select(rating => rating.Earned), Is.EqualTo(new[] { 2, 1, legacyHard ? 3 : 0 }));
            WriteCapture(camera, "02-easy-and-medium-completed");

            rows[0].onClick.Invoke();
            yield return new WaitUntil(() => open.IsCompleted);
            Assert.That(open.IsCompletedSuccessfully, Is.True);
            Assert.That(services.PendingLesson?.DifficultyLevel, Is.EqualTo(0));
            DisposeCapture(camera);
        }

        [UnityTest]
        public IEnumerator ReviewCaptureMapDiamondAfterAllThreeDifficulties()
        {
            yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
            var map = Object.FindAnyObjectByType<WorldMapFlow>();
            var services = Services(new TopicAccount());
            var progress = services.Progress;
            progress.ApplyServerMapProgress(new[] { "bubble" }, new[] { "bubble", "selection" }, Array.Empty<string>());
            progress.ApplyServerCompletions(new[] { "bubble" }, bubbleDifficulties: new[] { "easy" });
            map.Initialize(services);
            var camera = CameraForCapture(map.GetComponentInParent<Canvas>().rootCanvas, 1366, 768);
            var topics = (Button[])LessonMember.Get(map, "topicButtons");
            topics[0].onClick.Invoke();
            yield return new WaitForSecondsRealtime(.4f);

            var diamonds = map.GetComponentsInChildren<MapLessonView>(true);
            var bubble = diamonds.Single(view => view.lessonId == "bubble");
            var selection = diamonds.Single(view => view.lessonId == "selection");
            var locked = diamonds.Single(view => view.lessonId == "insertion");
            Assert.That(bubble.diamond.sprite, Is.SameAs(bubble.openDiamond));
            Assert.That(bubble.stateIcon.enabled, Is.False);
            Assert.That(selection.diamond.sprite, Is.SameAs(selection.openDiamond));
            Assert.That(locked.diamond.sprite, Is.SameAs(locked.lockedDiamond));
            WriteCapture(camera, "01-after-easy");

            progress.ApplyServerMapDifficulties(new Dictionary<string, string[]> { ["bubble"] = new[] { "medium" } });
            Assert.That(bubble.diamond.sprite, Is.SameAs(bubble.openDiamond));
            Assert.That(bubble.stateIcon.enabled, Is.False);

            progress.ApplyServerMapDifficulties(new Dictionary<string, string[]> { ["bubble"] = new[] { "hard" } });
            Assert.That(bubble.diamond.sprite, Is.SameAs(bubble.completeDiamond));
            Assert.That(bubble.stateIcon.enabled, Is.True);
            Assert.That(bubble.stateIcon.sprite, Is.SameAs(bubble.checkIcon));
            WriteCapture(camera, "02-after-all-three");
            DisposeCapture(camera);
        }

        [UnityTest]
        public IEnumerator ReviewCaptureMapSettingsAndProfile()
        {
            yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
            var map = Object.FindAnyObjectByType<WorldMapFlow>();
            var account = new ReviewSignOutAccount();
            var navigation = new ReviewNavigation();
            var progress = new ProgressService(new Memory());
            map.Initialize(new ApplicationServices(progress, navigation, account, new Audio()));
            var canvas = map.GetComponentInParent<Canvas>().rootCanvas;
            var camera = CameraForCapture(canvas, 1366, 768);
            yield return null;
            var settings = (Button)LessonMember.Get(map, "settingsButton");
            settings.onClick.Invoke();
            var dialog = map.GetComponentInChildren<GameSettingsDialog>();
            Assert.That(dialog.IsOpen, Is.True);
            var buttons = dialog.GetComponentsInChildren<Button>();
            var quit = buttons.Single(button => button.name == "Quit game");
            var logOut = buttons.Single(button => button.name == "Log out");
            Assert.That(VisibleLabel(logOut), Is.EqualTo(GameLanguage.Text("Đăng xuất")));
            yield return null;
            WriteCapture(camera, "01-map-settings");

            quit.onClick.Invoke();
            var confirmation = (GameObject)LessonMember.Get(dialog, "_quitConfirmation");
            Assert.That(confirmation.activeInHierarchy, Is.True);
            Assert.That(((CanvasGroup)LessonMember.Get(dialog, "_settingsContent")).interactable, Is.False);
            Assert.That(account.IsSignedIn, Is.True);
            yield return null;
            WriteCapture(camera, "03-quit-confirmation");
            ((Button)LessonMember.Get(dialog, "_cancelQuitButton")).onClick.Invoke();
            Assert.That(confirmation.activeInHierarchy, Is.False);
            Assert.That(logOut.IsInteractable(), Is.True);

            dialog.Hide();
            typeof(WorldMapFlow).GetMethod("OpenProfile", Hidden).Invoke(map, null);
            yield return null;
            var profile = (MonoBehaviour)LessonMember.Get(map, "_profileScreen");
            Assert.That(profile.GetComponentInChildren<GameSettingsDialog>(true), Is.Null);
            var connectAccount = (Button)LessonMember.Get(profile, "_account");
            Assert.That(connectAccount.gameObject.activeInHierarchy, Is.False);
            WriteCapture(camera, "02-profile");

            ((Button)LessonMember.Get(profile, "_back")).onClick.Invoke();
            settings.onClick.Invoke();
            logOut.onClick.Invoke();
            yield return null;
            Assert.That(account.IsSignedIn, Is.False);
            Assert.That(account.SignOuts, Is.EqualTo(1));
            Assert.That(navigation.LastScene, Is.EqualTo(AppScene.Entry));
            Assert.That(logOut.gameObject.activeSelf, Is.False);
            Assert.That(quit.gameObject.activeSelf, Is.True);

            dialog.Hide();
            typeof(WorldMapFlow).GetMethod("OpenProfile", Hidden).Invoke(map, null);
            Assert.That(connectAccount.gameObject.activeInHierarchy && connectAccount.IsInteractable(), Is.True);
            Assert.That(VisibleLabel(connectAccount), Is.EqualTo(GameLanguage.Text("Kết nối tài khoản")));
            var name = (TMP_Text)LessonMember.Get(profile, "_name");
            bool wasEnglish = GameLanguage.IsEnglish;
            try
            {
                GameLanguage.Select(true);
                Assert.That(name.text, Is.EqualTo("Explorer"));
                GameLanguage.Select(false);
                Assert.That(name.text, Is.EqualTo("Nhà thám hiểm"));
                progress.SetGuestName("Bubble Sort");
                Assert.That(name.text, Is.EqualTo("Bubble Sort"));
            }
            finally { GameLanguage.Select(wasEnglish); }
            DisposeCapture(camera);
        }

        private sealed class ReviewSignOutAccount : GameplaySceneTelemetryTests.TestAccount, IAccountGame
        {
            public int SignOuts { get; private set; }

            Task IAccountGame.CloseAsync()
            {
                SignOuts++;
                IsSignedIn = false;
                return Task.CompletedTask;
            }
        }

        private sealed class ReviewNavigation : ISceneNavigator
        {
            public bool IsLoading => false;
            public AppScene? LastScene { get; private set; }

            public Task NavigateAsync(AppScene scene)
            {
                LastScene = scene;
                return Task.CompletedTask;
            }
        }

        [UnityTest]
        public IEnumerator ReviewCaptureCollectionOperations()
        {
            foreach (string id in new[] { "stack-mixed", "queue-mixed", "queue-enqueue" })
            {
                yield return SceneManager.LoadSceneAsync(LearningScene);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                var camera = CameraForCapture(entry.GetComponentInParent<Canvas>().rootCanvas,
                    id == "queue-enqueue" ? 390 : 1366, id == "queue-enqueue" ? 844 : 768);
                var services = Services(new TopicAccount { MixedInput = new[] { 6, 1, 5, 2 }, MixedOrder = SortDirection.Ascending });
                services.Progress.ApplyServerMapProgress(Array.Empty<string>(), new[] { id }, Array.Empty<string>());
                services.SelectLesson(id, id == "stack-mixed" ? "Stack" : id == "queue-enqueue" ? "Queue · Enqueue" : "Queue",
                    LearningMode.Challenge, bubbleLevel: 0);
                entry.Initialize(services);
                yield return null;
                yield return null;
                var lesson = entry.GetComponentsInChildren<MonoBehaviour>().Single(item => item is CollectionMixedLesson or CollectionLesson);
                lesson.GetType().GetMethod("OnApplicationFocus", Hidden)?.Invoke(lesson, new object[] { true });
                var feedback = (TMP_Text)LessonMember.Get(lesson is CollectionMixedLesson ? lesson : LessonMember.Get(lesson, "_view"), "_callout");
                if (id != "queue-enqueue")
                {
                    var actions = (Button[])LessonMember.Get(lesson, "_actions");
                    actions[1].onClick.Invoke();
                    yield return new WaitForSecondsRealtime(.29f);
                    Assert.That(feedback.isActiveAndEnabled && feedback.alpha > .5f, Is.True, id);
                    WriteCapture(camera, id == "stack-mixed" ? "03-stack-pop" : "04-queue-dequeue");
                    if (id == "queue-mixed")
                    {
                        var tube = ((Graphic)LessonMember.Get(lesson, "_queueTube")).rectTransform;
                        foreach (var field in new[] { "_queueFront", "_queueRear" })
                        {
                            var label = ((TMP_Text)LessonMember.Get(lesson, field)).rectTransform;
                            var labelBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(tube, label);
                            Assert.That(labelBounds.min.y, Is.GreaterThan(tube.rect.yMax), field);
                        }
                        yield return new WaitForSecondsRealtime(.2f);
                        ((Image[])LessonMember.Get(lesson, "_trayCards"))[0].GetComponent<Button>().onClick.Invoke();
                        actions[0].onClick.Invoke();
                        yield return new WaitForSecondsRealtime(.22f);
                        Assert.That(feedback.isActiveAndEnabled && feedback.alpha > .5f, Is.True);
                        Assert.That(feedback.text, Is.EqualTo("enqueue()"));
                        WriteCapture(camera, "05-queue-enqueue");
                    }
                }
                else WriteCapture(camera, "06-queue-portrait");
                Assert.That(entry.GetComponentsInChildren<TMP_Text>().Select(label => label.text),
                    Has.None.Contains("Khay thẻ"));
                DisposeCapture(camera);
            }
        }

        [UnityTest]
        public IEnumerator ReviewCaptureResultStars()
        {
            var services = Services(new TopicAccount());
            services.SelectLesson("insertion", "Insertion Sort", LearningMode.Challenge, bubbleLevel: 0);
            yield return SceneManager.LoadSceneAsync(LearningScene);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            var camera = CameraForCapture(entry.GetComponentInParent<Canvas>().rootCanvas, 1366, 768);
            entry.Initialize(services);
            yield return null;
            var lesson = entry.GetComponentsInChildren<InsertionLesson>().Single();
            var result = (LessonResultView)LessonMember.Get(lesson, "_result");
            var stars = (LessonStars)LessonMember.Get(result, "_stars");
            for (int count = 1; count <= 3; count++)
            {
                result.SetChallenge(1);
                result.ShowOfficial("Đã hoàn thành!", 35, new OfficialAttemptScore { TimeScore = 300 * count, Stars = count },
                    AttemptSyncState.Confirmed, null, 0);
                Assert.That(stars.Rect.gameObject.activeInHierarchy, Is.True);
                Assert.That(stars.Rect.GetComponentsInChildren<Image>().Count(icon => icon.sprite.name == "icon-star"), Is.EqualTo(count));
                if (count == 2) WriteCapture(camera, "07-two-star-result");
            }

            result.ShowOfficial("Chưa xác nhận lượt", 35, null, AttemptSyncState.Rejected, null, 0);
            Assert.That(stars.Rect.gameObject.activeSelf, Is.False);
            result.Hide();
            result.Show("Hết giờ!", 300, 0, false, 2);
            Assert.That(stars.Rect.gameObject.activeSelf, Is.False);
            DisposeCapture(camera);
        }

        [UnityTest]
        public IEnumerator ReviewCaptureResultAndAiToast()
        {
            var account = new TopicAccount { Pending = new System.Threading.Tasks.TaskCompletionSource<LevelRecommendation>() };
            var audio = new ReviewAudio();
            var services = new ApplicationServices(new ProgressService(new Memory()), new Navigation(), account, audio);
            services.Progress.ApplyServerMapProgress(new[] { "bubble" }, new[] { "bubble", "selection", "merge" }, Array.Empty<string>());
            services.FindNextJourneyDemo = _ => new LessonLaunch("merge", "Merge Sort", LearningMode.Demo, bubbleLevel: 0);
            services.SelectLesson("selection", "Selection Sort", LearningMode.Challenge, bubbleLevel: 0);
            yield return SceneManager.LoadSceneAsync(LearningScene);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            var camera = CameraForCapture(entry.GetComponentInParent<Canvas>().rootCanvas, 1366, 768);
            entry.Initialize(services);
            yield return null;
            var lesson = entry.GetComponentsInChildren<MonoBehaviour>().Single(item => item is SelectionLesson);
            var result = (LessonResultView)LessonMember.Get(lesson, "_result");
            FinishFirstMapLesson(lesson, "selection");
            account.Pending.SetResult(null);
            yield return null;
            Assert.That(ResultLabels(result), Does.Contain(GameLanguage.Text("Xem demo Merge Sort")));
            WriteCapture(camera, "07-result");
            result.ApplyLevelRecommendation(account.Issued, account.Advice);
            result.ApplyLevelRecommendation(account.Issued, account.Advice);
            yield return new WaitForSecondsRealtime(.32f);
            Assert.That(entry.GetComponentInChildren<AiRecommendationToast>(), Is.Not.Null);
            Assert.That(audio.Notifications, Is.EqualTo(1));
            WriteCapture(camera, "08-ai-recommendation");
            yield return new WaitForSecondsRealtime(3.2f);
            Assert.That(entry.GetComponentInChildren<AiRecommendationToast>(), Is.Null);
            audio.Enabled = false;
            result.AnnounceAiRecommendation();
            Assert.That(entry.GetComponentInChildren<AiRecommendationToast>(), Is.Not.Null);
            Assert.That(audio.Notifications, Is.EqualTo(1));
            DisposeCapture(camera);
        }

        private static Camera CameraForCapture(Canvas canvas, int width, int height)
        {
            var camera = new GameObject("Review camera", typeof(Camera)).GetComponent<Camera>();
            if (!Object.FindAnyObjectByType<AudioListener>()) camera.gameObject.AddComponent<AudioListener>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(31, 25, 42, 255);
            camera.targetTexture = new RenderTexture(width, height, 24);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 10;
            return camera;
        }

        private static void WriteCapture(Camera camera, string name)
        {
            string path = Environment.GetEnvironmentVariable("ALGOVENTURE_REVIEW_CAPTURES");
            if (string.IsNullOrEmpty(path)) return;
            Canvas.ForceUpdateCanvases();
            camera.Render();
            var previous = RenderTexture.active;
            var target = camera.targetTexture;
            RenderTexture.active = target;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            RenderTexture.active = previous;
            Directory.CreateDirectory(path);
            File.WriteAllBytes(Path.Combine(path, name + ".png"), pixels.EncodeToPNG());
            Object.Destroy(pixels);
        }

        private static void DisposeCapture(Camera camera)
        {
            Object.Destroy(camera.targetTexture);
            Object.Destroy(camera.gameObject);
        }

        private sealed class ReviewAudio : IAudioService
        {
            public int Notifications { get; private set; }
            public bool Enabled { get; set; } = true;
            public float Volume { get; set; } = 1;
            public void PlayTap() { }
            public int AiNotifications { get; private set; }
            public void Play(AudioCue cue)
            {
                if (cue == AudioCue.Notification) Notifications++;
                if (cue == AudioCue.AiRecommendation) AiNotifications++;
            }
        }
    }
}
#endif
