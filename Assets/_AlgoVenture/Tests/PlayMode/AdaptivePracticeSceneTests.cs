using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.Features.WorldMap;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    public sealed class AdaptivePracticeSceneTests
    {
        private GameObject _canvas, _listener;
        private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        private const string LearningScene = "Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity";

        [UnityTearDown] public IEnumerator TearDown()
        {
            if (_canvas) Object.Destroy(_canvas);
            if (_listener) Object.Destroy(_listener);
            yield return null;
        }

        [UnityTest] public IEnumerator RecommendedExerciseLaunchesRealBubbleAndRetainsRecommendationTelemetry()
        {
            var account = Account(); var services = Services(account);
            CreateScreen(services); yield return null;
            Named("Request AI practice").onClick.Invoke(); yield return null;
            Assert.That(Named("Play AI recommendation").gameObject.activeInHierarchy, Is.True);
            Assert.That(_canvas.GetComponentsInChildren<TMP_Text>().Any(t => t.text.Contains("70%")), Is.True);
            if (Environment.GetEnvironmentVariable("ALGOVENTURE_CAPTURE_UI") == "true")
            {
                CapturePractice(390, 844, "practice-mobile.png");
                CapturePractice(1280, 720, "practice-desktop.png");
            }
            Named("Play AI recommendation").onClick.Invoke(); yield return null;
            Assert.That(services.PendingLesson.PracticeExercise.Id, Is.EqualTo("bubble-short-v1"));
            Assert.That(services.PendingLesson.RecommendationId, Is.EqualTo(RecommendationId));

            _listener = new GameObject("Practice telemetry listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            yield return SceneManager.LoadSceneAsync(LearningScene, LoadSceneMode.Single);
            Object.FindAnyObjectByType<LearningSceneEntry>().Initialize(services); yield return null;
            var controller = Object.FindAnyObjectByType<LearningSceneEntry>().GetComponentsInChildren<MonoBehaviour>()
                .Single(component => component.GetType().Name == "BubbleLesson");
            controller.GetType().GetField("_focused", Hidden).SetValue(controller, true);
            controller.GetType().GetField("_applicationPaused", Hidden).SetValue(controller, false);
            controller.GetType().GetMethod("MoveAdjacent", Hidden).Invoke(controller, new object[] { 0, 1 });
            Assert.That(account.Bubble, Is.Not.Null);
            Assert.That(account.Bubble.Log.Activity, Is.EqualTo("supplementary"));
            Assert.That(account.Bubble.Log.ExerciseId, Is.EqualTo("bubble-short-v1"));
            Assert.That(account.Bubble.Log.RecommendationId, Is.EqualTo(RecommendationId));
            Assert.That(account.Bubble.Log.Input, Is.EqualTo(account.PracticeExercises[0].Input));
        }

        [UnityTest] public IEnumerator ColdStartKeepsManualPracticeAvailableAndNeverDisplaysAProbability()
        {
            var account = Account();
            account.Knowledge = new KnowledgeState { SchemaVersion = 1, LessonId = "bubble", KnowledgeComponents = Array.Empty<KnowledgeComponentState>() };
            account.PracticeReply = _ => Task.FromResult(new PracticeRecommendation { Id = RecommendationId, Status = "insufficient_history", ReasonCode = "no_known_history" });
            var services = Services(account); CreateScreen(services); yield return null;
            Named("Request AI practice").onClick.Invoke(); yield return null;
            Assert.That(Named("Play AI recommendation").gameObject.activeSelf, Is.False);
            Named("Play bubble-short-v1").onClick.Invoke(); yield return null;
            Assert.That(services.PendingLesson.PracticeExercise.Id, Is.EqualTo("bubble-short-v1"));
            Assert.That(services.PendingLesson.RecommendationId, Is.Null);
        }

        [UnityTest] public IEnumerator RetryUsesSameRequestIdAndAccountSwitchClearsTheRecommendation()
        {
            var account = Account(); var calls = 0;
            account.PracticeReply = _ => ++calls == 1
                ? Task.FromException<PracticeRecommendation>(new GameServiceException("Temporary network failure"))
                : Task.FromResult(Reply());
            CreateScreen(Services(account)); yield return null;
            Named("Request AI practice").onClick.Invoke(); yield return null;
            Named("Request AI practice").onClick.Invoke(); yield return null;
            Assert.That(account.PracticeRequests.Count, Is.EqualTo(2));
            Assert.That(account.PracticeRequests[0], Is.EqualTo(account.PracticeRequests[1]));
            account.AccountId = "different-user"; yield return null;
            Assert.That(Named("Play AI recommendation").gameObject.activeSelf, Is.False);
            Assert.That(Named("Request AI practice").interactable, Is.False);
        }

        [UnityTest] public IEnumerator MinigameHistoryActionDoesNotTagTheAttemptAsSupplementary()
        {
            var services = Services(Account()); CreateScreen(services); yield return null;
            Named("Play Bubble minigame").onClick.Invoke(); yield return null;
            Assert.That(services.PendingLesson.LessonId, Is.EqualTo("bubble"));
            Assert.That(services.PendingLesson.PracticeExercise, Is.Null);
            Assert.That(services.PendingLesson.RecommendationId, Is.Null);
        }

        private const string RecommendationId = "cd4e1235-1d01-4df1-a453-bbeb80aaa5b4";
        private static PracticeRecommendation Reply() => new() { Id = RecommendationId, Status = "ready", LessonId = "bubble",
            ExerciseId = "bubble-short-v1", PredictedCorrectness = .68, PolicyVersion = AdaptivePractice.Policy,
            PredictionTarget = AdaptivePractice.Target, EncodingVersion = "bubble-board-v1", ReasonCode = "experimental_target_correctness",
            ModelVersion = "test-fixture-only", ModelArchitecture = "simplekt", Experimental = true, HistoryUsed = 4, HistorySkipped = 2 };

        private static GameplaySceneTelemetryTests.TestAccount Account() => new() {
            PracticeExercises = new[] { new PracticeExercise { Id = "bubble-short-v1", LessonId = "bubble", Title = "Bubble practice",
                CandidateKind = "playable_exercise", Version = 1, Difficulty = "easy", Input = new[] { 4, 1, 3, 2 } } },
            PracticeReply = _ => Task.FromResult(Reply()),
            Knowledge = new KnowledgeState { SchemaVersion = 1, LessonId = "bubble", ObservationCount = 6, ModelObservationCount = 6,
                KnowledgeComponents = new[] { new KnowledgeComponentState { KcId = "bubble.next_swap.v1", ObservationCount = 6,
                    CorrectCount = 4, ObservedCorrectnessRate = 4d / 6, PredictedCorrectnessMean = .66, ReferenceExerciseCount = 3 } } } };
        private static ApplicationServices Services(IAccountGame account) => new(new ProgressService(new Memory()), new Navigation(), account, new Audio());

        private void CreateScreen(ApplicationServices services)
        {
            _canvas = new GameObject("Adaptive practice test", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            _canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var font = TMP_Settings.defaultFontAsset;
            var type = typeof(WorldMapFlow).Assembly.GetType("AlgoVenture.Features.WorldMap.AdaptivePracticeScreen", true);
            Func<PracticeExercise, string, Task> open = (exercise, id) => { services.SelectPracticeLesson(exercise, id); return Task.CompletedTask; };
            Func<Task> minigame = () => { services.SelectLesson("bubble", "Bubble Sort", LearningMode.Challenge); return Task.CompletedTask; };
            type.GetMethod("Create", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null,
                new object[] { _canvas.transform, services, font, font, (Action)(() => Object.Destroy(_canvas)), open, minigame });
            Canvas.ForceUpdateCanvases();
        }
        private Button Named(string name) => _canvas.GetComponentsInChildren<Button>(true).Single(b => b.name == name && b.gameObject.activeSelf || b.name == name && name == "Play AI recommendation");

        private void CapturePractice(int width, int height, string filename)
        {
            var cameraObject = new GameObject("Practice screenshot camera", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false; camera.orthographic = true; camera.orthographicSize = height / 2f;
            camera.transform.position = new Vector3(0, 0, -10);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            var target = new RenderTexture(width, height, 24);
            target.Create(); camera.targetTexture = target;
            var canvas = _canvas.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            Canvas.ForceUpdateCanvases();
            var screen = _canvas.GetComponentsInChildren<MonoBehaviour>().Single(component => component.GetType().Name == "AdaptivePracticeScreen");
            screen.GetType().GetMethod("Layout", Hidden).Invoke(screen, null);
            Canvas.ForceUpdateCanvases();
            var request = new RenderPipeline.StandardRequest { destination = target };
            Assert.That(RenderPipeline.SupportsRenderRequest(camera, request), Is.True);
            RenderPipeline.SubmitRenderRequest(camera, request);
            var old = RenderTexture.active; RenderTexture.active = target;
            var capture = new Texture2D(width, height, TextureFormat.RGB24, false);
            capture.ReadPixels(new Rect(0, 0, width, height), 0, 0); capture.Apply();
            System.IO.File.WriteAllBytes(System.IO.Path.GetFullPath(".runtime/adaptive-unity/" + filename), capture.EncodeToPNG());
            RenderTexture.active = old;
            canvas.worldCamera = null; canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            camera.targetTexture = null; target.Release();
            Object.Destroy(target); Object.Destroy(capture); Object.Destroy(cameraObject);
            Canvas.ForceUpdateCanvases(); screen.GetType().GetMethod("Layout", Hidden).Invoke(screen, null);
        }
        private sealed class Memory : IProgressStore { public ProgressSnapshot Load() => new(); public void Save(ProgressSnapshot snapshot) { } }
        private sealed class Navigation : ISceneNavigator { public bool IsLoading => false; public Task NavigateAsync(AppScene scene) => Task.CompletedTask; }
        private sealed class Audio : IAudioService { public bool Enabled { get; set; } public float Volume { get; set; } public void PlayTap() { } public void Play(AudioCue cue) { } }
    }
}
