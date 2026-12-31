using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Scenes;
using AlgoVenture.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed class SortingSceneTests : IPrebuildSetup, IPostBuildCleanup
    {
        public void Setup() => new LinkedConstructionServerTests().Setup();
        public void Cleanup() => new LinkedConstructionServerTests().Cleanup();

        private const string LearningScene = "Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity";

        private GameObject _audioListener;

        [OneTimeSetUp]
        public void SetUpSceneAudio()
        {
            _audioListener = new GameObject("Sorting scene audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_audioListener);
        }

        [OneTimeTearDown]
        public void TearDownSceneAudio()
        {
            if (_audioListener) Object.DestroyImmediate(_audioListener);
        }

        [Test]
        public void SortTileRoutesPointerEventsToTheConfiguredTile()
        {
            var tile = new GameObject("Sort tile input");
            try
            {
                var calls = new List<(string Action, int Tile)>();
                SortTileInput.Attach(tile, 4,
                    (id, hovered) => calls.Add((hovered ? "enter" : "exit", id)),
                    (id, _) => calls.Add(("begin", id)),
                    (id, _) => calls.Add(("drag", id)),
                    (id, _) => calls.Add(("drop", id)));
                var pointer = new PointerEventData(EventSystem.current);

                ExecuteEvents.Execute(tile, pointer, ExecuteEvents.pointerEnterHandler);
                ExecuteEvents.Execute(tile, pointer, ExecuteEvents.beginDragHandler);
                ExecuteEvents.Execute(tile, pointer, ExecuteEvents.dragHandler);
                ExecuteEvents.Execute(tile, pointer, ExecuteEvents.endDragHandler);
                ExecuteEvents.Execute(tile, pointer, ExecuteEvents.pointerExitHandler);

                Assert.That(calls, Is.EqualTo(new[] { ("enter", 4), ("begin", 4), ("drag", 4), ("drop", 4), ("exit", 4) }));
            }
            finally { Object.DestroyImmediate(tile); }
        }

        [UnityTest]
        public IEnumerator MergeChallengeCanOpenSettingsAndReplayInTheLearningScene()
        {
            var progress = new ProgressService(new MemoryProgress());
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = LearningScene });
            var account = new GameplaySceneTelemetryTests.TestAccount { SortInput = new[] { 7, 2, 6, 1, 3, 5, 4 } };
            var services = new ApplicationServices(progress, navigation, account, new SilentAudio());
            services.SelectLesson("merge", "Merge Sort", LearningMode.Challenge);
            yield return SceneManager.LoadSceneAsync(LearningScene, LoadSceneMode.Single);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            Assert.That(entry, Is.Not.Null);
            entry.Initialize(services);
            yield return null;

            int initialTiles = VisibleTiles();
            Assert.That(initialTiles, Is.EqualTo(7));
            ButtonNamed("Settings").onClick.Invoke();
            yield return null;
            Assert.That(ButtonNamed("Close").gameObject.activeInHierarchy, Is.True);
            ButtonNamed("Close").onClick.Invoke();
            LessonConfirmationSceneTests.Confirm(ButtonNamed("Restart lesson"));
            yield return null;
            Assert.That(VisibleTiles(), Is.EqualTo(initialTiles));
            Assert.That(progress.IsCompleted("merge"), Is.False);
            Assert.That(progress.IsMergeLevelCompleted(0), Is.False);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator BubbleDemoLiftsOnlyMentionedTilesAndKeepsIndicesInPlace()
        {
            var progress = new ProgressService(new MemoryProgress());
            progress.SetSoundEnabled(false);
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = LearningScene });
            var services = new ApplicationServices(progress, navigation, new UnavailableAuthenticationService(), new SilentAudio());
            services.SelectLesson("bubble", "Bubble Sort", LearningMode.Demo);
            yield return SceneManager.LoadSceneAsync(LearningScene, LoadSceneMode.Single);
            Object.FindAnyObjectByType<LearningSceneEntry>().Initialize(services);
            yield return null;

            var narration = Object.FindObjectsByType<TextMeshProUGUI>().Single(label => label.name == "Narration");
            var next = ButtonNamed("Next step");
            var previous = ButtonNamed("Previous step");
            var restart = ButtonNamed("Restart lesson");
            var images = Object.FindObjectsByType<Image>();
            var tiles = Enumerable.Range(0, 5)
                .Select(slot => images.Single(image => image.name == "Bubble " + slot).rectTransform).ToArray();
            string[] Indices() => Object.FindObjectsByType<TextMeshProUGUI>()
                .Where(label => label.name.StartsWith("Index ")).Select(label => label.text).OrderBy(label => label).ToArray();

            LessonConfirmationSceneTests.Confirm(restart);
            var restingY = tiles.Select(tile => tile.anchoredPosition.y).ToArray();
            var peakLift = new float[tiles.Length];
            IEnumerator ObserveLift(float duration, RectTransform label = null)
            {
                var labelPosition = label ? label.anchoredPosition : Vector2.zero;
                System.Array.Clear(peakLift, 0, peakLift.Length);
                float end = Time.realtimeSinceStartup + duration;
                do
                {
                    yield return null;
                    for (int slot = 0; slot < tiles.Length; slot++)
                        peakLift[slot] = Mathf.Max(peakLift[slot], tiles[slot].anchoredPosition.y - restingY[slot]);
                    if (label) Assert.That(label.anchoredPosition, Is.EqualTo(labelPosition));
                } while (Time.realtimeSinceStartup < end);
                Assert.That(tiles.Select(tile => tile.anchoredPosition.y), Is.EqualTo(restingY).Within(.001f));
            }

            Assert.That(narration.text, Does.StartWith("Mảng"));
            Assert.That(Indices(), Is.Empty);
            ButtonNamed("Play demo").onClick.Invoke();
            Assert.That(narration.text, Does.StartWith("Mảng"));
            ButtonNamed("Play demo").onClick.Invoke();

            LessonConfirmationSceneTests.Confirm(restart);
            yield return ObserveLift(1.05f);
            Assert.That(peakLift, Is.All.GreaterThan(1));

            next.onClick.Invoke();
            Assert.That(Indices(), Is.EqualTo(new[] { "0" }));
            var indexZero = Object.FindObjectsByType<TextMeshProUGUI>().Single(label => label.name == "Index 0");
            yield return ObserveLift(1.23f, indexZero.rectTransform);
            Assert.That(peakLift[0], Is.GreaterThan(1));
            Assert.That(peakLift.Skip(1), Is.All.Zero);

            var speed = ButtonNamed("Demo speed");
            speed.onClick.Invoke();
            speed.onClick.Invoke();
            next.onClick.Invoke();
            Assert.That(Indices(), Is.EqualTo(new[] { "0", "1", "2", "3", "4" }));
            var lastIndex = Object.FindObjectsByType<TextMeshProUGUI>().Single(label => label.name == "Index 4");
            var indexOne = Object.FindObjectsByType<TextMeshProUGUI>().Single(label => label.name == "Index 1");
            Assert.That(lastIndex.alpha, Is.Zero);
            yield return ObserveLift(.85f, indexOne.rectTransform);
            Assert.That(lastIndex.alpha, Is.EqualTo(1));
            Assert.That(peakLift[1], Is.GreaterThan(1));
            Assert.That(peakLift.Where((_, slot) => slot != 1), Is.All.Zero);

            next.onClick.Invoke();
            Assert.That(Indices(), Is.Empty);
            previous.onClick.Invoke();
            Assert.That(Indices(), Has.Length.EqualTo(5));
            next.onClick.Invoke();
            next.onClick.Invoke();
            Assert.That(narration.text, Does.StartWith("So sánh 8 với 3"));
            yield return ObserveLift(.48f);
            Assert.That(peakLift.Take(2), Is.All.GreaterThan(1));
            Assert.That(peakLift.Skip(2), Is.All.Zero);
            next.onClick.Invoke();
            Assert.That(narration.text, Does.Contain("để 3 đứng bên trái"));
            Assert.That(Indices(), Is.Empty);

            LessonConfirmationSceneTests.Confirm(restart);
            Assert.That(narration.text, Does.StartWith("Mảng"));
            Assert.That(Indices(), Is.Empty);
        }

        [UnityTest]
        public IEnumerator InsertionDemoShowsTheOrderThenLiftsItsFirstTileAndSortedPrefix()
        {
            var progress = new ProgressService(new MemoryProgress());
            progress.SetSoundEnabled(false);
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = LearningScene });
            var services = new ApplicationServices(progress, navigation, new GameplaySceneTelemetryTests.TestAccount(), new SilentAudio());
            services.SelectLesson("insertion", "Insertion Sort", LearningMode.Demo);
            yield return SceneManager.LoadSceneAsync(LearningScene, LoadSceneMode.Single);
            Object.FindAnyObjectByType<LearningSceneEntry>().Initialize(services);
            yield return null;

            var narration = Object.FindObjectsByType<TextMeshProUGUI>().Single(label => label.name == "Narration");
            var next = ButtonNamed("Next step");
            var play = ButtonNamed("Play demo");
            var restart = ButtonNamed("Restart lesson");
            var tiles = Enumerable.Range(0, 5).Select(id => GameObject.Find("Insertion tile " + id).GetComponent<RectTransform>()).ToArray();
            var peak = new float[tiles.Length];
            bool AtSlot(RectTransform tile, Vector2 slot) => Vector2.Distance(tile.anchoredPosition, slot) < .02f;
            IEnumerator WaitForPose(System.Func<bool> reached, string expected)
            {
                float end = Time.realtimeSinceStartup + 5;
                while (!reached() && Time.realtimeSinceStartup < end) yield return null;
                string positions = string.Join(", ", tiles.Select(tile => tile.anchoredPosition.ToString("F3")));
                Assert.That(reached(), Is.True, $"Expected {expected}. Tile positions: {positions}. Narration: {narration.text}");
            }
            IEnumerator ObserveLift(float restY, params int[] movingIds)
            {
                System.Array.Clear(peak, 0, peak.Length);
                bool Resting() => tiles.All(tile => Mathf.Abs(tile.anchoredPosition.y - restY) < .02f);
                float end = Time.realtimeSinceStartup + 5;
                while (Time.realtimeSinceStartup < end)
                {
                    yield return null;
                    for (int id = 0; id < tiles.Length; id++)
                        peak[id] = Mathf.Max(peak[id], tiles[id].anchoredPosition.y - restY);
                    if (Resting() && movingIds.All(id => peak[id] > 1)) break;
                }
                Assert.That(Resting(), Is.True, "The lifted tiles did not return to the row.");
                Assert.That(movingIds.Select(id => peak[id]), Is.All.GreaterThan(1));
                Assert.That(peak.Where((_, id) => !movingIds.Contains(id)), Is.All.LessThan(.02f));
            }

            LessonConfirmationSceneTests.Confirm(restart);
            var firstSlot = tiles[0].anchoredPosition;
            var secondSlot = tiles[1].anchoredPosition;
            Assert.That(narration.text, Is.EqualTo("Ta sẽ xếp các số từ bé đến lớn, từ trái sang phải."));
            play.onClick.Invoke();
            Assert.That(narration.text, Does.StartWith("Ta sẽ xếp"));
            yield return ObserveLift(firstSlot.y, 0, 1, 2, 3, 4);

            next.onClick.Invoke();
            Assert.That(narration.text, Does.StartWith("Bắt đầu với số 8"));
            ButtonNamed("Demo speed").onClick.Invoke();
            ButtonNamed("Demo speed").onClick.Invoke();
            yield return WaitForPose(() => tiles[0].anchoredPosition.y > firstSlot.y + 1, $"8 to lift from {firstSlot}");
            Assert.That(tiles.Skip(1).Select(tile => tile.anchoredPosition.y), Is.All.EqualTo(firstSlot.y).Within(.02f));

            // Tua giữa lúc nâng sẽ đặt lại độ lệch dọc trước phép so sánh tiếp theo.
            next.onClick.Invoke();
            Assert.That(AtSlot(tiles[0], firstSlot), Is.True);
            Assert.That(narration.text, Does.StartWith("Xét số 3"));
            yield return ObserveLift(firstSlot.y, 0, 1);

            for (int step = 3; step <= 8; step++) next.onClick.Invoke();
            Assert.That(narration.text, Is.EqualTo("Đặt 3 vào ô trống đầu dãy."));
            var hole = GameObject.Find("Empty slot").GetComponent<RectTransform>();
            yield return WaitForPose(() => AtSlot(tiles[0], secondSlot), $"8 to shift to {secondSlot}");
            Assert.That(AtSlot(hole, firstSlot), Is.True);
            Assert.That(tiles[1].anchoredPosition.y, Is.GreaterThan(firstSlot.y));

            next.onClick.Invoke();
            Assert.That(narration.text, Does.StartWith("Sau khi thêm 3"));
            yield return WaitForPose(() => AtSlot(tiles[1], firstSlot), $"3 to be inserted at {firstSlot}");
            yield return ObserveLift(firstSlot.y, 0, 1);
            Assert.That(AtSlot(tiles[1], firstSlot), Is.True);
            Assert.That(AtSlot(tiles[0], secondSlot), Is.True);
        }

        [UnityTest]
        public IEnumerator BubbleResultOffersHardAfterMediumAndSelectionAfterHard([Values(false, true)] bool transferredHard)
        {
            var progress = new ProgressService(new MemoryProgress());
            progress.SetSoundEnabled(false);
            if (transferredHard)
            {
                progress.ApplyServerCompletions(new[] { "bubble" }, bubbleDifficulties: new[] { "easy", "hard" });
                progress.ApplyServerMapProgress(new[] { "bubble" }, new[] { "bubble", "selection" }, System.Array.Empty<string>());
            }
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = LearningScene });
            var services = new ApplicationServices(progress, navigation, new GameplaySceneTelemetryTests.TestAccount(), new SilentAudio());
            var catalog = ScriptableObject.CreateInstance<CurriculumCatalog>();
            try
            {
                catalog.topics = new[] { new TopicDefinition { lessons = new[] {
                    new LessonDefinition { id = "bubble", title = "Bubble Sort", hasPlayableContent = true },
                    new LessonDefinition { id = "selection", title = "Selection Sort", hasPlayableContent = true,
                        prerequisites = new[] { "bubble" } }
                } } };
                services.FindNextCurriculumLesson = catalog.NextPlayableLesson;
                services.SelectLesson("bubble", "Bubble Sort", transferredHard ? LearningMode.Demo : LearningMode.Challenge);
                yield return SceneManager.LoadSceneAsync(LearningScene, LoadSceneMode.Single);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;

                var learning = typeof(LearningSceneEntry).Assembly;
                var bubbleType = learning.GetType("AlgoVenture.Features.Learning.BubbleLesson", true);
                var selectionType = learning.GetType("AlgoVenture.Features.Learning.SelectionLesson", true);
                var bubble = Object.FindAnyObjectByType(bubbleType);
                const BindingFlags nonPublic = BindingFlags.NonPublic | BindingFlags.Instance;
                var showResult = bubbleType.GetMethod("ShowResult", nonPublic);
                bool HasNextAlgorithm() => Object.FindObjectsByType<Button>().Any(b => b.name == "Thuật toán tiếp theo");
                if (transferredHard)
                {
                    var lastStep = bubbleType.GetProperty("LastDemoStep", nonPublic).GetValue(bubble);
                    bubbleType.GetMethod("ShowFrame", nonPublic).Invoke(bubble, new[] { lastStep, (object)false });
                    bubbleType.GetMethod("TogglePlayback", nonPublic).Invoke(bubble, null);
                    Assert.That(ButtonNamed("Difficulty 2").IsInteractable(), Is.False);
                    ButtonNamed("Difficulty 1").onClick.Invoke();
                    for (int frame = 0; frame < 60 && services.PendingLesson.DifficultyLevel != 1; frame++) yield return null;
                    Assert.That(services.PendingLesson.DifficultyLevel, Is.EqualTo(1));
                }
                else
                {
                    progress.CompleteBubbleLevel(0);
                    showResult.Invoke(bubble, null);
                    var easyReplay = ButtonNamed("Chơi lại");
                    var playMedium = ButtonNamed("Tăng độ khó");
                    var later = ButtonNamed("Về bản đồ");
                    Assert.That(HasNextAlgorithm(), Is.False);
                    Assert.That(playMedium.GetComponentInChildren<TextMeshProUGUI>().text, Is.EqualTo("Chơi mức Thường"));
                    Assert.That(playMedium.transform.position.y, Is.EqualTo(easyReplay.transform.position.y).Within(.01f));
                    Assert.That(playMedium.transform.position.x, Is.GreaterThan(easyReplay.transform.position.x));
                    Assert.That(later.GetComponentInChildren<TextMeshProUGUI>().text, Is.EqualTo("Để sau"));
                    Assert.That(later.transform.position.y, Is.LessThan(easyReplay.transform.position.y));
                    playMedium.onClick.Invoke();
                    yield return null;
                }

                if (transferredHard)
                    progress.ApplyServerCompletions(new[] { "bubble" }, bubbleDifficulties: new[] { "easy", "medium", "hard" });
                else
                    progress.CompleteBubbleLevel(1);

                showResult.Invoke(bubble, null);
                Assert.That(HasNextAlgorithm(), Is.False);
                var difficulty = ButtonNamed("Tăng độ khó");
                Assert.That(difficulty.GetComponentInChildren<TextMeshProUGUI>().text, Is.EqualTo("Chơi mức Khó"));
                difficulty.onClick.Invoke();
                yield return null;
                Assert.That(services.PendingLesson.DifficultyLevel, Is.EqualTo(2));
                progress.CompleteBubbleLevel(2);

                showResult.Invoke(bubble, null);
                var replay = ButtonNamed("Chơi lại");
                var next = ButtonNamed("Thuật toán tiếp theo");
                Assert.That(Object.FindObjectsByType<Button>().Any(b => b.name == "Tăng độ khó"), Is.False);
                Assert.That(next.transform.position.y, Is.EqualTo(replay.transform.position.y).Within(.01f));
                Assert.That(next.transform.position.x, Is.GreaterThan(replay.transform.position.x));
                next.onClick.Invoke();
                yield return null;

                Assert.That(services.PendingLesson.LessonId, Is.EqualTo("selection"));
                Assert.That(Object.FindAnyObjectByType(selectionType), Is.Not.Null);
                Assert.That(Object.FindAnyObjectByType(bubbleType), Is.Null);
            }
            finally { Object.Destroy(catalog); }
        }

        [UnityTest]
        public IEnumerator SelectionDemoLiftsScannedTilesAndMovesTheMinimumOnlyWhenSmaller()
        {
            var progress = new ProgressService(new MemoryProgress());
            progress.SetSoundEnabled(false);
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = LearningScene });
            var services = new ApplicationServices(progress, navigation, new GameplaySceneTelemetryTests.TestAccount(), new SilentAudio());
            services.SelectLesson("selection", "Selection Sort", LearningMode.Demo);
            yield return SceneManager.LoadSceneAsync(LearningScene, LoadSceneMode.Single);
            Object.FindAnyObjectByType<LearningSceneEntry>().Initialize(services);
            yield return null;

            var narration = Object.FindObjectsByType<TextMeshProUGUI>().Single(label => label.name == "Narration");
            var next = ButtonNamed("Next step");
            var play = ButtonNamed("Play demo");
            var restart = ButtonNamed("Restart lesson");
            var tiles = Enumerable.Range(0, 5).Select(id => GameObject.Find("Selection tile " + id).GetComponent<RectTransform>()).ToArray();
            LessonConfirmationSceneTests.Confirm(restart);
            var slots = tiles.Select(tile => tile.anchoredPosition).ToArray();
            bool IsLifted(int id) => tiles[id].anchoredPosition.y - slots[id].y > 1;
            IEnumerator WaitUntilPose(System.Func<bool> expected)
            {
                float end = Time.realtimeSinceStartup + 5;
                while (!expected() && Time.realtimeSinceStartup < end) yield return null;
                Assert.That(expected(), Is.True, narration.text);
            }

            Assert.That(narration.text, Is.EqualTo("Ta sẽ xếp các số từ bé đến lớn, từ trái sang phải."));
            Assert.That(GameObject.Find("Minimum badge"), Is.Null);
            play.onClick.Invoke();
            Assert.That(narration.text, Does.StartWith("Ta sẽ xếp"));
            var lifted = new bool[tiles.Length];
            yield return WaitUntilPose(() =>
            {
                for (int id = 0; id < tiles.Length; id++) lifted[id] |= IsLifted(id);
                return lifted.All(value => value);
            });

            next.onClick.Invoke();
            var pointer = GameObject.Find("Minimum pointer").GetComponent<RectTransform>();
            bool PointsTo(int slot) => pointer.gameObject.activeInHierarchy &&
                Mathf.Abs(pointer.anchoredPosition.x + 1 - slots[slot].x - tiles[slot].rect.width / 2) < .02f;
            Assert.That(narration.text, Does.Contain("Tạm chọn 8"));
            Assert.That(PointsTo(0), Is.True);
            yield return WaitUntilPose(() => IsLifted(0));
            Assert.That(Enumerable.Range(1, 4).Any(IsLifted), Is.False);

            next.onClick.Invoke();
            Assert.That(narration.text, Does.StartWith("Xét 3"));
            Assert.That(PointsTo(0), Is.True);
            yield return WaitUntilPose(() => IsLifted(1));
            Assert.That(IsLifted(0), Is.False);
            yield return WaitUntilPose(() => PointsTo(1));

            var speed = ButtonNamed("Demo speed");
            speed.onClick.Invoke();
            speed.onClick.Invoke();
            next.onClick.Invoke();
            Assert.That(narration.text, Does.StartWith("Xét 6"));
            yield return WaitUntilPose(() => IsLifted(2));
            yield return WaitUntilPose(() => !IsLifted(2));
            Assert.That(PointsTo(1), Is.True);

            next.onClick.Invoke();
            Assert.That(narration.text, Does.StartWith("Xét 2"));
            Assert.That(PointsTo(1), Is.True);
            yield return WaitUntilPose(() => PointsTo(3));
            next.onClick.Invoke();
            Assert.That(narration.text, Does.StartWith("Xét 5"));
            yield return WaitUntilPose(() => IsLifted(4));
            yield return WaitUntilPose(() => !IsLifted(4));
            Assert.That(PointsTo(3), Is.True);

            next.onClick.Invoke();
            Assert.That(narration.text, Does.Contain("Đổi chỗ 2 với 8"));
            yield return WaitUntilPose(() => IsLifted(3));
            Assert.That(PointsTo(3), Is.True);
            next.onClick.Invoke();
            Assert.That(pointer.gameObject.activeInHierarchy, Is.False);
            yield return WaitUntilPose(() => Vector2.Distance(tiles[3].anchoredPosition, slots[0]) < .02f &&
                Vector2.Distance(tiles[0].anchoredPosition, slots[3]) < .02f);
            LessonConfirmationSceneTests.Confirm(restart);
            Assert.That(pointer.gameObject.activeInHierarchy, Is.False);
        }

        [UnityTest]
        public IEnumerator MergeDemoLiftsSplitGroupsAndTheHeadsBeingCompared()
        {
            yield return OpenSortDemo("merge");
            var next = ButtonNamed("Next step");
            var tiles = DemoTiles("Merge tile ", 7);
            LessonConfirmationSceneTests.Confirm(ButtonNamed("Restart lesson"));
            ButtonNamed("Play demo").onClick.Invoke();
            yield return CheckLift("MergeLesson", tiles, Enumerable.Range(0, 7).ToArray());

            next.onClick.Invoke();
            yield return CheckLift("MergeLesson", tiles, Enumerable.Range(0, 7).ToArray());

            var frames = MergeSort.Demonstrate(new[] { 7, 4, 2, 1, 3, 6, 5 });
            var comparison = frames.First(frame => frame.Kind == MergeFrameKind.Compare);
            for (int step = 1; frames[step] != comparison; step++) next.onClick.Invoke();
            yield return CheckLift("MergeLesson", tiles, comparison.Left[comparison.LeftTaken].Id, comparison.Right[comparison.RightTaken].Id);

            next.onClick.Invoke();
            var chosen = frames.SkipWhile(frame => frame != comparison).Skip(1).First().Chosen;
            yield return CheckLift("MergeLesson", tiles, chosen);
        }

        [UnityTest]
        public IEnumerator QuickSortDirectionAppearsInInstructionsOnly(
            [Values(SortDirection.Ascending, SortDirection.Descending)] string order)
        {
            var progress = new ProgressService(new MemoryProgress());
            progress.SetSoundEnabled(false);
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = LearningScene });
            var services = new ApplicationServices(progress, navigation, new QuickSortAccount { Order = order }, new SilentAudio());
            services.SelectLesson("quick", "Quick Sort", LearningMode.Challenge);
            yield return SceneManager.LoadSceneAsync(LearningScene, LoadSceneMode.Single);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            yield return null;

            var lesson = entry.GetComponentsInChildren<MonoBehaviour>().Single(component => component.GetType().Name == "QuickLesson");
            var title = (TMP_Text)LessonMember.Get(lesson, "_title");
            var instruction = (TMP_Text)LessonMember.Get(lesson, "_narration");
            bool descending = order == SortDirection.Descending;
            bool bilingual = GameLanguage.BilingualEnabled;
            GameLanguage.SetBilingualEnabled(true);
            bool wasEnglish = GameLanguage.IsEnglish;
            try
            {
                GameLanguage.Select(false);
                Assert.That(title.textPreprocessor.PreprocessText(title.text), Is.EqualTo("Sắp xếp nhanh"));
                Assert.That(instruction.textPreprocessor.PreprocessText(instruction.text),
                    Does.StartWith(descending ? "Xếp giảm dần." : "Xếp tăng dần.").And.Contain("ô Chốt"));
                GameLanguage.Select(true);
                Assert.That(title.textPreprocessor.PreprocessText(title.text), Is.EqualTo("Quick Sort"));
                Assert.That(instruction.textPreprocessor.PreprocessText(instruction.text),
                    Does.Contain(descending ? "descending" : "ascending").And.Contain("Pivot slot"));
            }
            finally
            {
                GameLanguage.Select(wasEnglish);
                GameLanguage.SetBilingualEnabled(bilingual);
            }
        }

        private sealed class QuickSortAccount : GameplaySceneTelemetryTests.TestAccount, IAccountGame
        {
            public string Order { get; set; }

            async Task<LessonChallenge> IAccountGame.IssueLessonChallengeAsync(string lesson, int level,
                string assignmentId, CancellationToken cancellation)
            {
                var challenge = await base.IssueLessonChallengeAsync(lesson, level, assignmentId, cancellation);
                challenge.SortOrder = Order;
                return challenge;
            }
        }

        [UnityTest]
        public IEnumerator QuickDemoLiftsThePivotThenThePairBeingCompared()
        {
            yield return OpenSortDemo("quick");
            var next = ButtonNamed("Next or replay demo");
            var tiles = DemoTiles("Number ", 5);
            LessonConfirmationSceneTests.Confirm(ButtonNamed("Restart lesson"));
            ButtonNamed("Demo primary action").onClick.Invoke();
            yield return CheckLift("QuickLesson", tiles, Enumerable.Range(0, 5).ToArray());

            next.onClick.Invoke();
            yield return CheckLift("QuickLesson", tiles, 2);

            ButtonNamed("Playback speed").onClick.Invoke();
            ButtonNamed("Playback speed").onClick.Invoke();
            next.onClick.Invoke();
            next.onClick.Invoke();
            yield return CheckLift("QuickLesson", tiles, 0, 2);
        }

        [UnityTest]
        public IEnumerator LessonDiamondsUseTheStandardButtonTap()
        {
            const string mapScene = "Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity";
            var progress = new ProgressService(new MemoryProgress());
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.WorldMap] = mapScene });
            var audio = new SilentAudio();
            var services = new ApplicationServices(progress, navigation, new UnavailableAuthenticationService(), audio);
            yield return SceneManager.LoadSceneAsync(mapScene, LoadSceneMode.Single);
            Object.FindAnyObjectByType<WorldMapFlow>().Initialize(services);
            yield return null;
            var buttons = Object.FindObjectsByType<Button>(FindObjectsInactive.Include);

            int taps = audio.TapCount, cues = audio.CueCount;
            buttons.Single(button => button.name == "Lesson_bubble").onClick.Invoke();
            Assert.That(audio.TapCount, Is.EqualTo(taps + 1));
            Assert.That(audio.CueCount, Is.EqualTo(cues));
            buttons.Single(button => button.name == "Lesson_selection").onClick.Invoke();
            Assert.That(audio.TapCount, Is.EqualTo(taps + 2));
            Assert.That(audio.CueCount, Is.EqualTo(cues));
        }

        [UnityTest]
        public IEnumerator MapDifficultyPickerLocksLevelsAndReplaysTheChosenDifficulty()
        {
            const string mapScene = "Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity";
            var progress = new ProgressService(new MemoryProgress());
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = LearningScene });
            var services = new ApplicationServices(progress, navigation, new UnavailableAuthenticationService(), new SilentAudio());
            yield return SceneManager.LoadSceneAsync(mapScene);
            Object.FindAnyObjectByType<WorldMapFlow>().Initialize(services);
            var node = Object.FindObjectsByType<Button>(FindObjectsInactive.Include).Single(button => button.name == "Lesson_bubble");
            if (!node.gameObject.activeInHierarchy) ButtonNamed("Topic_array").onClick.Invoke();
            yield return null;
            node.onClick.Invoke();
            Object.FindAnyObjectByType<MapLessonPopup>().challenge.onClick.Invoke();
            var picker = Object.FindAnyObjectByType<ChallengeDifficultyPicker>();
            Assert.That(picker, Is.Not.Null);
            var buttons = Enumerable.Range(0, 3).Select(i => ButtonNamed("Difficulty " + i)).ToArray();
            bool[] Access() => buttons.Select(button => button.interactable).ToArray();
            bool[] Checks() => buttons.Select(button => button.transform.Find("Check").gameObject.activeSelf).ToArray();
            bool[] Locks() => buttons.Select(button =>
            {
                var icon = button.transform.Find("Lock").GetComponent<RawImage>();
                Assert.That(icon.texture, Is.Not.Null);
                return icon.gameObject.activeSelf;
            }).ToArray();
            Assert.That(Access(), Is.EqualTo(new[] { true, false, false }));
            Assert.That(Locks(), Is.EqualTo(new[] { false, true, true }));
            Assert.That(Checks(), Is.EqualTo(new[] { false, false, false }));
            buttons[2].onClick.Invoke();
            Assert.That(services.PendingLesson, Is.Null);
            progress.CompleteBubbleLevel(0);
            Assert.That(Access(), Is.EqualTo(new[] { true, true, false }));
            Assert.That(Checks(), Is.EqualTo(new[] { true, false, false }));
            progress.CompleteBubbleLevel(1);
            progress.CompleteBubbleLevel(2);
            Assert.That(Locks(), Is.EqualTo(new[] { false, false, false }));
            Assert.That(Checks(), Is.EqualTo(new[] { true, true, true }));
            ButtonNamed("Close difficulty").onClick.Invoke();
            yield return null;
            Assert.That(services.PendingLesson, Is.Null);
            node.onClick.Invoke();
            Object.FindAnyObjectByType<MapLessonPopup>().challenge.onClick.Invoke();
            ButtonNamed("Difficulty 1").onClick.Invoke();
            for (int i = 0; i < 180 && SceneManager.GetActiveScene().path != LearningScene; i++) yield return null;
            Assert.That(services.PendingLesson.DifficultyLevel, Is.EqualTo(1));
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            yield return null;
            var bubble = entry.GetComponentsInChildren<MonoBehaviour>().Single(c => c.GetType().Name == "BubbleLesson");
            Assert.That(LessonMember.Get(bubble, "_level"), Is.EqualTo(1));
        }

        private sealed class MapCourseAccount : GameplaySceneTelemetryTests.TestAccount, IMapCourseAccount
        {
            public bool CanResumeMapCourse(string id) => id is "tree-basics" or "matrix";
            public int ClearedMapCourseStages(string id) => 1;
            public async Task<LessonChallenge> IssueMapCourseChallengeAsync(string id, CancellationToken cancellation, int? stage = null)
            {
                var challenge = await IssueLessonChallengeAsync(id, 0, null, cancellation);
                challenge.MapStage = stage ?? 1;
                return challenge;
            }
            public void QueueMapCourseWin(System.Guid attemptId, string id, int stage) => Assert.Fail("Unexpected win.");
            public IReadOnlyList<EarnedAchievement> Achievements => System.Array.Empty<EarnedAchievement>();
            public ServerAttemptResult RecentResult => null;
            public ServerAttemptResult ResultFor(System.Guid attemptId) => null;
            public AttemptSyncState SyncStateFor(System.Guid attemptId) => AttemptSyncState.Unknown;
        }

        [UnityTest]
        public IEnumerator MapTransitionKeepsOneOverlayThroughChallengeFailureAndRetry()
        {
            const string mapScene = "Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity";
            var owner = new GameObject("Transition test");
            Object.DontDestroyOnLoad(owner);
            var overlay = FoxLoadingScreen.CreateSceneOverlay(owner.transform);
            System.IDisposable sceneHold = null;
            var navigation = new SceneNavigator(new Dictionary<AppScene, string>
            {
                [AppScene.WorldMap] = mapScene,
                [AppScene.Learning] = LearningScene
            }, async scene =>
            {
                sceneHold = overlay.BeginSceneTransition(FoxLoadingScreen.LessonMessage, scene == AppScene.Learning);
                await overlay.WaitUntilCoveredAsync();
            }, () => { sceneHold?.Dispose(); sceneHold = null; });
            var progress = new ProgressService(new MemoryProgress());
            progress.CompleteBubbleLevel(0);
            progress.CompleteSelectionLevel(0, guest: false);
            progress.ApplyServerMapBestStars(new Dictionary<string, Dictionary<int, int>>
            {
                ["selection"] = new() { [1] = 2 }
            });
            var account = new TransitionAccount();
            var services = new ApplicationServices(progress, navigation, account, new SilentAudio());
            void Initialize(Scene scene, LoadSceneMode mode)
            {
                if (scene.path == LearningScene) Object.FindAnyObjectByType<LearningSceneEntry>().Initialize(services);
                if (scene.path == mapScene) Object.FindAnyObjectByType<WorldMapFlow>().Initialize(services);
            }
            void AssertSingleOverlay()
            {
                Assert.That(Object.FindObjectsByType<FoxLoadingScreen>(FindObjectsInactive.Exclude), Is.EqualTo(new[] { overlay }));
            }
            IEnumerator WaitFor(System.Func<bool> ready)
            {
                // Lớp phủ chạy hiệu ứng theo thời gian không phụ thuộc time scale. Chế độ chạy theo lô có thể vẽ hàng trăm khung hình trước khi hiệu ứng xong.
                float deadline = Time.realtimeSinceStartup + 5f;
                while (!ready() && Time.realtimeSinceStartup < deadline) yield return null;
            }
            SceneManager.sceneLoaded += Initialize;
            try
            {
                yield return SceneManager.LoadSceneAsync(mapScene);
                var node = Object.FindObjectsByType<Button>(FindObjectsInactive.Include).Single(button => button.name == "Lesson_selection");
                if (!node.gameObject.activeInHierarchy) ButtonNamed("Topic_array").onClick.Invoke();
                yield return null;
                node.onClick.Invoke();
                var popup = Object.FindAnyObjectByType<MapLessonPopup>();
                popup.challenge.onClick.Invoke();
                popup.challenge.onClick.Invoke();
                Assert.That(account.RulesRequests, Is.Zero);
                Assert.That(ButtonNamed("Difficulty 1").interactable, Is.True);
                var easyStars = ButtonNamed("Difficulty 0").transform.Find("Difficulty stars");
                int GoldStars() => easyStars.GetComponentsInChildren<Image>().Count(icon => icon.sprite.name == "icon-star");
                Assert.That(GoldStars(), Is.EqualTo(2));
                progress.ApplyServerMapBestStars(new Dictionary<string, Dictionary<int, int>>
                {
                    ["selection"] = new() { [1] = 3 }
                });
                Assert.That(GoldStars(), Is.EqualTo(3));
                Assert.That(overlay.gameObject.activeSelf, Is.False);
                ButtonNamed("Close difficulty").onClick.Invoke();
                yield return WaitFor(() => popup.IsShowingLesson);
                Assert.That(popup.IsShowingLesson, Is.True);
                Assert.That(services.PendingLesson, Is.Null);
                Assert.That(account.RulesRequests, Is.Zero);

                popup.challenge.onClick.Invoke();
                var normal = ButtonNamed("Difficulty 1");
                Assert.That(normal.interactable, Is.True);
                Assert.That(overlay.gameObject.activeSelf, Is.False);
                normal.onClick.Invoke();
                yield return WaitFor(() => account.RulesRequests > 0);
                Assert.That(account.RulesRequests, Is.EqualTo(1));
                Assert.That(account.Issues, Is.Zero);
                account.Rules.TrySetResult(true);
                yield return WaitFor(() =>
                {
                    if (overlay.gameObject.activeSelf) AssertSingleOverlay();
                    return account.Issues > 0;
                });
                Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(LearningScene));
                Assert.That(services.PendingLesson.DifficultyLevel, Is.EqualTo(1));
                Assert.That(account.Issues, Is.EqualTo(1));
                AssertSingleOverlay();
                var group = overlay.GetComponent<CanvasGroup>();
                Assert.That(group.alpha, Is.EqualTo(1));
                Assert.That(group.blocksRaycasts, Is.True);

                account.Issue.TrySetException(new GameServiceException("Could not issue this round."));
                yield return WaitFor(() => overlay.GetComponentsInChildren<Button>().Any(button => button.name == "Thử lại"));
                AssertSingleOverlay();
                Assert.That(ButtonNamed("Về bản đồ").interactable, Is.True);
                ButtonNamed("Thử lại").onClick.Invoke();
                Assert.That(account.Issues, Is.EqualTo(2));
                AssertSingleOverlay();
                float retryStarted = Time.realtimeSinceStartup;
                account.Issue.TrySetResult(true);
                yield return WaitFor(() => !overlay.gameObject.activeSelf);
                Assert.That(overlay.gameObject.activeSelf, Is.False, "The overlay should close after a successful retry.");
                Assert.That(group.blocksRaycasts, Is.False);
                var lesson = Object.FindAnyObjectByType<SelectionLesson>();
                Assert.That(lesson && lesson.isActiveAndEnabled, Is.True);
                Canvas.ForceUpdateCanvases();
                var tile = ButtonNamed("Selection tile 0");
                var rect = (RectTransform)tile.transform;
                var pointer = new PointerEventData(EventSystem.current)
                {
                    button = PointerEventData.InputButton.Left,
                    position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center))
                };
                var hits = new List<RaycastResult>();
                EventSystem.current.RaycastAll(pointer, hits);
                Assert.That(hits, Is.Not.Empty, "The board should receive input after retry.");
                var target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
                Assert.That(target, Is.SameAs(tile.gameObject), "The loading overlay must not intercept a board tile.");
                ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
                Assert.That(LessonMember.Get(lesson, "_selected"), Is.EqualTo(0));
                Debug.Log($"Selection retry: overlay closed and board accepted input in {Time.realtimeSinceStartup - retryStarted:F3}s after challenge issue.");

                var back = navigation.NavigateAsync(AppScene.WorldMap);
                yield return WaitFor(() => back.IsCompleted);
                Assert.That(back.IsCompletedSuccessfully, Is.True);
                node = Object.FindObjectsByType<Button>(FindObjectsInactive.Include).Single(button => button.name == "Lesson_selection");
                if (!node.gameObject.activeInHierarchy) ButtonNamed("Topic_array").onClick.Invoke();
                yield return null;
                node.onClick.Invoke();
                Object.FindAnyObjectByType<MapLessonPopup>().demo.onClick.Invoke();
                AssertSingleOverlay();
                Assert.That(Object.FindAnyObjectByType<ChallengeDifficultyPicker>(), Is.Null);
                Assert.That(account.RulesRequests, Is.EqualTo(2));
                account.Rules.TrySetResult(true);
                yield return WaitFor(() => !overlay.gameObject.activeSelf);
                Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(LearningScene));
                Assert.That(services.PendingLesson.Mode, Is.EqualTo(LearningMode.Demo));
                Assert.That(overlay.gameObject.activeSelf, Is.False);
                Assert.That(account.Issues, Is.EqualTo(2));
            }
            finally
            {
                SceneManager.sceneLoaded -= Initialize;
                sceneHold?.Dispose();
                Object.Destroy(owner);
            }
        }

        private sealed class TransitionAccount : GameplaySceneTelemetryTests.TestAccount, IAccountGame
        {
            public TaskCompletionSource<bool> Rules { get; private set; }
            public TaskCompletionSource<bool> Issue { get; private set; }
            public int RulesRequests { get; private set; }
            public int Issues { get; private set; }

            public override async Task RefreshLessonRulesAsync(ProgressService progress, CancellationToken cancellation)
            {
                RulesRequests++;
                if (RulesRequests > 2) return;
                var rules = Rules = new TaskCompletionSource<bool>();
                using var registration = cancellation.Register(() => rules.TrySetCanceled());
                await rules.Task;
            }

            async Task<LessonChallenge> IAccountGame.IssueLessonChallengeAsync(string lesson, int level,
                string assignmentId, CancellationToken cancellation)
            {
                Issues++;
                var issue = Issue = new TaskCompletionSource<bool>();
                using var registration = cancellation.Register(() => issue.TrySetCanceled());
                await issue.Task;
                return await base.IssueLessonChallengeAsync(lesson, level, assignmentId, cancellation);
            }
        }

        [UnityTest]
        public IEnumerator MapDifficultyLoadsTheSelectedStage([Values("tree-basics", "matrix", "linked-list")] string id)
        {
            var progress = new ProgressService(new MemoryProgress(new ProgressSnapshot()));
            progress.ApplyLessonRules(new[] { new LessonRule { Id = id, Published = true } });
            if (id == "linked-list") progress.ApplyServerCompletions(System.Array.Empty<string>(), new[] { 1 });
            else progress.ApplyServerCourseStages(new Dictionary<string, int> { [id] = 1 });
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = LearningScene });
            var services = new ApplicationServices(progress, navigation, new MapCourseAccount(), new SilentAudio());
            yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
            Object.FindAnyObjectByType<WorldMapFlow>().Initialize(services);
            var (topic, controllerName, stageMember, expectedStage) = id switch
            {
                "matrix" => ("array", "MatrixLesson", "_mapStage", 2),
                "linked-list" => ("linked", "LinkedConstructionLesson", "LaunchStage", 2),
                _ => ("tree", "TreeLesson", "_round", 1)
            };
            var node = Object.FindObjectsByType<Button>(FindObjectsInactive.Include).Single(button => button.name == "Lesson_" + id);
            if (!node.gameObject.activeInHierarchy) ButtonNamed("Topic_" + topic).onClick.Invoke();
            yield return null;
            node.onClick.Invoke();
            Object.FindAnyObjectByType<MapLessonPopup>().challenge.onClick.Invoke();
            Assert.That(ButtonNamed("Difficulty 0").interactable, Is.True);
            Assert.That(ButtonNamed("Difficulty 1").interactable, Is.True);
            Assert.That(ButtonNamed("Difficulty 0").transform.Find("Check").gameObject.activeSelf, Is.True);
            Assert.That(ButtonNamed("Difficulty 1").transform.Find("Check").gameObject.activeSelf, Is.False);
            var hard = ButtonNamed("Difficulty 2");
            Assert.That(hard.interactable, Is.False);
            Assert.That(hard.transform.Find("Lock").gameObject.activeSelf, Is.True);
            ButtonNamed("Difficulty 1").onClick.Invoke();
            for (int i = 0; i < 180 && SceneManager.GetActiveScene().path != LearningScene; i++) yield return null;
            Assert.That(services.PendingLesson.DifficultyLevel, Is.EqualTo(1));
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            yield return null;
            var controller = entry.GetComponentsInChildren<MonoBehaviour>().Single(c => c.GetType().Name == controllerName);
            Assert.That(LessonMember.Get(controller, stageMember), Is.EqualTo(expectedStage));
            AssertChallengeProgress(entry, 1, true, false, false);
        }

        [UnityTest]
        public IEnumerator SingleStageMapLessonShowsOnlyEasyWithTheSavedRating([Values("stack-peek", "queue-peek")] string id)
        {
            const string mapScene = "Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity";
            var progress = new ProgressService(new MemoryProgress(new ProgressSnapshot
            {
                completedLessonIds = new List<string> { id }
            }));
            progress.ApplyServerMapBestStars(new Dictionary<string, Dictionary<int, int>> { [id] = new() { [1] = 2 } });
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = LearningScene });
            var services = new ApplicationServices(progress, navigation, new GameplaySceneTelemetryTests.TestAccount(), new SilentAudio());
            yield return SceneManager.LoadSceneAsync(mapScene);
            Object.FindAnyObjectByType<WorldMapFlow>().Initialize(services);
            var node = Object.FindObjectsByType<Button>(FindObjectsInactive.Include).Single(button => button.name == "Lesson_" + id);
            if (!node.gameObject.activeInHierarchy) ButtonNamed(id == "stack-peek" ? "Topic_stack" : "Topic_queue").onClick.Invoke();
            yield return null;
            node.onClick.Invoke();
            Object.FindAnyObjectByType<MapLessonPopup>().challenge.onClick.Invoke();
            var picker = Object.FindAnyObjectByType<ChallengeDifficultyPicker>();
            Assert.That(picker, Is.Not.Null);
            var easy = picker.GetComponentsInChildren<Button>().Single(button => button.name.StartsWith("Difficulty "));
            Assert.That(easy.name, Is.EqualTo("Difficulty 0"));
            var stars = easy.transform.Find("Difficulty stars").GetComponentsInChildren<Image>();
            Assert.That(stars.Length, Is.EqualTo(3));
            Assert.That(stars.Count(icon => icon.sprite.name == "icon-star"), Is.EqualTo(2));
            easy.onClick.Invoke();
            for (int i = 0; i < 180 && SceneManager.GetActiveScene().path != LearningScene; i++) yield return null;
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(LearningScene));
            Assert.That(services.PendingLesson.LessonId, Is.EqualTo(id));
            Assert.That(services.PendingLesson.DifficultyLevel, Is.Zero);
            Assert.That(Object.FindAnyObjectByType<ChallengeDifficultyPicker>(), Is.Null);
        }

        [UnityTest]
        public IEnumerator ClassroomMarksShowOnlyTheAssignedSubsetAndItsOwnPasses()
        {
            foreach (var (id, stages, manual) in new[] {
                ("bubble", new[] { 1, 3 }, false), ("selection", new[] { 1, 3 }, false),
                ("bubble", new[] { 3 }, false), ("bubble", new[] { 1 }, true)
            })
            {
                var assignment = new ClassroomAssignment {
                    Id = "assigned", LinkedLevels = new Dictionary<string, int[]> { [id] = new[] { 1 } },
                    LessonConfigs = new Dictionary<string, PreviewLessonConfiguration> {
                        [id] = new PreviewLessonConfiguration {
                            Input = manual ? new[] { 4, 1, 3, 2, 5 } : null,
                            Stages = stages.Select(stage => new AssignedStage { Stage = stage }).ToArray()
                        }
                    }
                };
                var progress = new ProgressService(new MemoryProgress());
                var account = new GameplaySceneTelemetryTests.TestAccount { IsSignedIn = true };
                var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = LearningScene });
                var services = new ApplicationServices(progress, navigation, account, new SilentAudio());
                services.SelectLesson(id, id, LearningMode.Challenge, assignment.Id, stages.Last(), bubbleLevel: 2, assignment: assignment);
                yield return SceneManager.LoadSceneAsync(LearningScene);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;
                if (manual)
                    Assert.IsFalse(entry.GetComponentsInChildren<Image>().Any(mark => mark.name.StartsWith("Challenge progress ")));
                else if (stages.Length == 1) AssertChallengeProgress(entry, 0, false);
                else AssertChallengeProgress(entry, 1, true, false);
                Assert.IsFalse(entry.GetComponentsInChildren<Image>().Any(mark => mark.name == "Challenge progress 2"));
            }
        }

        [UnityTest]
        public IEnumerator CompletedLessonsLaunchTheChosenReplayLevelInEveryDifficultyController()
        {
            var lessons = new[]
            {
                ("bubble", "BubbleLesson"), ("selection", "SelectionLesson"), ("insertion", "InsertionLesson"),
                ("merge", "MergeLesson"), ("quick", "QuickLesson"), ("linear", "SearchLesson"), ("binary", "SearchLesson"),
                ("stack-mixed", "CollectionMixedLesson"), ("queue-mixed", "CollectionMixedLesson"),
                ("graph-basics", "GraphLesson"), ("bfs", "GraphLesson"), ("dfs", "GraphLesson"), ("dijkstra", "GraphLesson")
            };
            var completed = new ProgressSnapshot
            {
                completedLessonIds = lessons.Select(lesson => lesson.Item1).ToList(),
                bubbleLevels = 7, selectionLevels = 7, insertionLevels = 7, mergeLevels = 7, quickLevels = 7,
                searchLevels = 15, mixedStackLevels = 7, mixedQueueLevels = 7, graphLevels = 511
            };
            foreach ((string id, string controller) in lessons)
            foreach (int level in new[] { 0, 1 })
            {
                var progress = new ProgressService(new MemoryProgress(completed));
                progress.SetSoundEnabled(false);
                var account = new GameplaySceneTelemetryTests.TestAccount
                {
                    IsSignedIn = id != "bubble",
                    SortInput = level == 0 ? new[] { 4, 1, 3, 2, 5 } : new[] { 7, 2, 6, 1, 3, 5, 4 }
                };
                var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = LearningScene });
                var services = new ApplicationServices(progress, navigation, account, new SilentAudio());
                services.SelectLesson(id, id, LearningMode.Challenge, bubbleLevel: level);
                yield return SceneManager.LoadSceneAsync(LearningScene);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;
                var lesson = entry.GetComponentsInChildren<MonoBehaviour>().Single(component => component.GetType().Name == controller);
                var played = (int)LessonMember.Get(lesson, "_level");
                Assert.That(played, Is.EqualTo(level), id);
                AssertChallengeProgress(entry, level, true, true, true);
                if (account.LastIssued?.Difficulty != null)
                    Assert.That(account.LastIssued.Difficulty, Is.EqualTo(BubbleNextAction.DifficultyKey(level)), id);
            }
        }

        private static void AssertChallengeProgress(LearningSceneEntry entry, int active, params bool[] completed)
        {
            var marks = entry.GetComponentsInChildren<Image>().Where(image => image.name.StartsWith("Challenge progress "))
                .OrderBy(image => image.name).ToArray();
            Assert.That(marks.Select(mark =>
            {
                Color color = mark.transform.Find("Fill").GetComponent<Image>().color;
                return color.g > color.r && color.g > color.b;
            }), Is.EqualTo(completed));
            var pointer = entry.GetComponentsInChildren<Image>().Single(image => image.name == "Current challenge stage");
            Assert.That(pointer.transform.parent, Is.EqualTo(marks[active].transform));
        }

        private static IEnumerator OpenSortDemo(string lesson)
        {
            var progress = new ProgressService(new MemoryProgress());
            progress.SetSoundEnabled(false);
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = LearningScene });
            var services = new ApplicationServices(progress, navigation, new GameplaySceneTelemetryTests.TestAccount(), new SilentAudio());
            services.SelectLesson(lesson, lesson, LearningMode.Demo);
            yield return SceneManager.LoadSceneAsync(LearningScene, LoadSceneMode.Single);
            Object.FindAnyObjectByType<LearningSceneEntry>().Initialize(services);
            yield return null;
        }

        private static RectTransform[] DemoTiles(string prefix, int count)
        {
            var images = Object.FindObjectsByType<Image>(FindObjectsInactive.Include);
            return Enumerable.Range(0, count).Select(id => images.Single(image => image.name == prefix + id).rectTransform).ToArray();
        }

        private static IEnumerator CheckLift(string lessonType, RectTransform[] tiles, params int[] expected)
        {
            var type = typeof(LearningSceneEntry).Assembly.GetType("AlgoVenture.Features.Learning." + lessonType, true);
            var lesson = Object.FindAnyObjectByType(type);
            var motion = type.GetField("_motion", BindingFlags.Instance | BindingFlags.NonPublic);
            bool Moving()
            {
                float progress = (float)motion.GetValue(lesson);
                return lessonType == "MergeLesson" ? progress >= 0 : progress > 0;
            }
            float end = Time.realtimeSinceStartup + 5;
            while (Moving() && Time.realtimeSinceStartup < end) yield return null;
            Assert.That(Moving(), Is.False);

            var resting = tiles.Select(tile => tile.anchoredPosition.y).ToArray();
            var peak = new float[tiles.Length];
            end = Time.realtimeSinceStartup + 5;
            do
            {
                yield return null;
                for (int id = 0; id < tiles.Length; id++)
                    peak[id] = Mathf.Max(peak[id], tiles[id].anchoredPosition.y - resting[id]);
            } while (!expected.All(id => peak[id] > 1) && Time.realtimeSinceStartup < end);
            Assert.That(expected.Select(id => peak[id]), Is.All.GreaterThan(1));
            Assert.That(peak.Where((_, id) => !expected.Contains(id)), Is.All.LessThan(.02f));
        }

        [UnityTest]
        public IEnumerator SelectionWrongMovesClearTheirRedOutlineWithoutAnotherInput()
        {
            var progress = new ProgressService(new MemoryProgress());
            progress.SetSoundEnabled(false);
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = LearningScene });
            var services = new ApplicationServices(progress, navigation, new GameplaySceneTelemetryTests.TestAccount(), new SilentAudio());
            services.SelectLesson("selection", "Selection Sort", LearningMode.Challenge);
            yield return SceneManager.LoadSceneAsync(LearningScene, LoadSceneMode.Single);
            Object.FindAnyObjectByType<LearningSceneEntry>().Initialize(services);
            yield return null;

            const BindingFlags nonPublic = BindingFlags.NonPublic | BindingFlags.Instance;
            var type = typeof(LearningSceneEntry).Assembly.GetType("AlgoVenture.Features.Learning.SelectionLesson", true);
            var lesson = Object.FindAnyObjectByType(type);
            var model = (SelectionSort)LessonMember.Get(lesson, "_model");
            int first = model.SettledCount;
            var unsettled = model.Items.Skip(first).ToArray();
            int wrong = unsettled.Skip(1).First(item => unsettled.Any(other =>
                SortDirection.Compare(other.Value, item.Value, model.Order) < 0)).Id;
            var outline = ButtonNamed("Selection tile " + wrong).transform.Find("Drop outline").gameObject;
            var attempt = type.GetMethod("Attempt", nonPublic);
            foreach (bool drag in new[] { false, true })
            {
                attempt.Invoke(lesson, new object[] { wrong, first, drag });
                Assert.That(outline.activeSelf, Is.True);
                yield return new WaitForSecondsRealtime(drag ? 1.6f : .8f);
                Assert.That(outline.activeSelf, Is.False);
            }
        }

#if UNITY_EDITOR
        [TestCase("quick")]
        [TestCase("selection")]
        public void HiddenSortLessonAllowsResumeInThePublishedSearchBranch(string hiddenId)
        {
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<CurriculumCatalog>(
                "Assets/_AlgoVenture/Features/WorldMap/Data/Curriculum_Main.asset");
            var lessons = catalog.topics.SelectMany(topic => topic.lessons).ToArray();
            var progress = new ProgressService(new MemoryProgress());
            var rules = lessons.Select(lesson => new LessonRule { Id = lesson.id, Published = lesson.id != hiddenId }).ToArray();
            progress.ApplyLessonRules(rules);
            var previous = lessons.TakeWhile(lesson => lesson.id != hiddenId).ToArray();
            foreach (var lesson in previous) progress.CompleteLesson(lesson.id);

            var linear = lessons.Single(lesson => lesson.id == "linear");
            Assert.That(catalog.CanPlayLesson(progress, lessons.Single(lesson => lesson.id == hiddenId)), Is.False);
            Assert.That(catalog.CanPlayLesson(progress, linear), Is.True);
            Assert.That(catalog.Resume(progress).LessonId, Is.EqualTo("linear"));
            Assert.That(catalog.NextPlayableLesson(progress, previous.Last().id).LessonId, Is.EqualTo("linear"));

            progress.ApplyLessonRules(rules.Select(rule => rule.Id == "linear"
                ? new LessonRule { Id = "linear", Published = true, Prerequisites = new[] { hiddenId } }
                : rule).ToArray());
            Assert.That(catalog.CanPlayLesson(progress, linear), Is.False);
        }

        [Test]
        public void LegacyMapWithoutEasyReceiptsUsesCompletionPrerequisites()
        {
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<CurriculumCatalog>(
                "Assets/_AlgoVenture/Features/WorldMap/Data/Curriculum_Main.asset");
            var lessons = catalog.topics.SelectMany(topic => topic.lessons).Where(lesson => lesson.hasPlayableContent).ToArray();
            string[] expected =
            {
                "bubble", "selection", "insertion", "merge", "quick", "linear", "binary",
                "matrix", "matrix-transpose", "matrix-spiral", "matrix-bfs", "matrix-dfs",
                "linked-list", "linked-traversal", "linked-search", "linked-insertion", "linked-deletion", "linked-reversal",
                "stack-push", "stack-pop", "stack-peek", "stack-mixed", "queue-enqueue", "queue-dequeue", "queue-peek", "queue-mixed",
                "tree-basics", "tree-dfs", "tree-bfs", "bst-search", "bst-insert", "bst-delete",
                "graph-basics", "bfs", "dfs", "dijkstra"
            };
            Assert.That(lessons.Select(lesson => lesson.id), Is.EqualTo(expected));
            var progress = new ProgressService(new MemoryProgress());
            var mastered = new ProgressService(new MemoryProgress(new ProgressSnapshot
            {
                completedLessonIds = expected.ToList(), bubbleLevels = 7, selectionLevels = 7, insertionLevels = 7,
                mergeLevels = 7, quickLevels = 7, searchLevels = 15, graphLevels = 511,
                mixedStackLevels = 7, mixedQueueLevels = 7
            }));
            Assert.That(expected.GroupBy(ChallengeProgression.ForLesson).ToDictionary(group => group.Key, group => group.Count()),
                Is.EqualTo(new Dictionary<ChallengeProgression.Kind, int>
                {
                    [ChallengeProgression.Kind.SingleStage] = 6,
                    [ChallengeProgression.Kind.SequentialStages] = 17,
                    [ChallengeProgression.Kind.SelectableDifficulties] = 13
                }));

            for (int i = 0; i < lessons.Length; i++)
            {
                string id = lessons[i].id;
                bool singleStage = CollectionExercise.OperationFor(id).HasValue;
                int finalLevel = singleStage ? 0 : 2;
                Assert.That(ChallengeProgression.CanOpenNextLesson(progress, id, finalLevel), Is.False, id);
                for (int played = 0; played < 3; played++)
                {
                    Assert.That(ChallengeProgression.CanOpenNextLesson(mastered, id, played),
                        Is.EqualTo(played == finalLevel), id);
                    int? nextDifficulty = !singleStage && played < 2 ? played + 1 : null;
                    Assert.That(ChallengeProgression.NextDifficulty(mastered, id, played, canContinueStage: true),
                        Is.EqualTo(nextDifficulty), id);
                }
                string[] unlocked = CollectionMixedExercise.Supports(id)
                    ? new[] { id, lessons[i + 1].id }
                    : new[] { id };
                Assert.That(lessons.Skip(i).Where(lesson => catalog.CanPlayLesson(progress, lesson))
                    .Select(lesson => lesson.id), Is.EqualTo(unlocked));
                Assert.That(catalog.NextPlayableLesson(progress, id), Is.Null);
                if (id == "quick")
                {
                    progress.CompleteQuickLevel(0, guest: true);
                    progress.CompleteQuickLevel(1, guest: true);
                    Assert.That(catalog.CanPlayLesson(progress, lessons[i + 1]), Is.False);
                    Assert.That(catalog.NextPlayableLesson(progress, id), Is.Null);
                    progress.CompleteQuickLevel(2, guest: true);
                }
                else progress.CompleteLesson(id);
                Assert.That(catalog.NextPlayableLesson(progress, id)?.LessonId,
                    Is.EqualTo(i + 1 < lessons.Length ? lessons[i + 1].id : null));
            }

            mastered.ApplyLessonRules(new[]
            {
                new LessonRule { Id = "stack-mixed", Published = false },
                new LessonRule { Id = "queue-enqueue", Published = true }
            });
            Assert.That(catalog.NextPlayableLesson(mastered, "stack-peek")?.LessonId, Is.EqualTo("queue-enqueue"));
        }
#endif

        private static int VisibleTiles() => Object.FindObjectsByType<Button>()
            .Count(button => button.name.StartsWith("Merge tile "));

        private static Button ButtonNamed(string name) =>
            Object.FindObjectsByType<Button>().Single(button => button.name == name);

        private sealed class MemoryProgress : IProgressStore
        {
            private readonly ProgressSnapshot _snapshot;
            internal MemoryProgress(ProgressSnapshot snapshot = null) => _snapshot = snapshot ?? new ProgressSnapshot();
            public ProgressSnapshot Load() => _snapshot;
            public void Save(ProgressSnapshot snapshot) { }
        }

        private sealed class SilentAudio : IAudioService
        {
            public bool Enabled { get; set; }
            public float Volume { get; set; }
            public int TapCount { get; private set; }
            public int CueCount { get; private set; }
            public void PlayTap() => TapCount++;
            public void Play(AudioCue cue) => CueCount++;
        }
    }
}
