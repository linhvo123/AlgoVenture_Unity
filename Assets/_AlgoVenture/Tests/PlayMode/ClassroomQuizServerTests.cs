using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.Infrastructure.Authentication;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed class ClassroomQuizServerTests : IPrebuildSetup, IPostBuildCleanup
    {
        private const string StartSceneKey = "ClassroomQuizServerTests.StartScene";

        public void Setup()
        {
#if UNITY_EDITOR
            var previous = UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene;
            UnityEditor.SessionState.SetString(StartSceneKey, UnityEditor.AssetDatabase.GetAssetPath(previous));
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
            UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene =
                UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(scene);
#endif
        }

        public void Cleanup()
        {
#if UNITY_EDITOR
            string previous = UnityEditor.SessionState.GetString(StartSceneKey, "");
            UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene =
                UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(previous);
            UnityEditor.SessionState.EraseString(StartSceneKey);
#endif
        }

        [UnityTest]
        public IEnumerator PublishedQuizAcceptsOneSubmissionAndRetriesReturnTheSameReceipt()
        {
            var file = Environment.GetEnvironmentVariable("ALGOVENTURE_UNITY_QUIZ_FIXTURE");
            if (string.IsNullOrWhiteSpace(file)) Assert.Ignore("The isolated quiz fixture has not been configured.");
            var fixture = JsonUtility.FromJson<Fixture>(File.ReadAllText(file));
            Assert.AreEqual("http://127.0.0.1:28132", fixture.baseUrl, "Use the dedicated quiz Backend fixture.");
            var directory = Path.Combine(Path.GetTempPath(), "av-quiz-playmode-" + Guid.NewGuid().ToString("N"));
            var account = new GameAccountService(fixture.baseUrl, directory);
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(75));
            var test = ExerciseQuizAsync(account, fixture, cancellation.Token);
            try
            {
                yield return new WaitUntil(() => test.IsCompleted);
                test.GetAwaiter().GetResult();
            }
            finally
            {
                cancellation.Cancel();
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
        }

        private static async Task ExerciseQuizAsync(GameAccountService account, Fixture fixture, CancellationToken cancellation)
        {
            var signedIn = await account.LoginAsync(fixture.email, fixture.password, cancellation);
            var progress = await account.OpenAsync(signedIn, cancellation);
            try
            {
                if (!string.IsNullOrEmpty(fixture.inviteCode))
                    await JoinThroughClassroomAsync(account, progress, fixture, cancellation);
                var assignments = await account.LoadClassroomAssignmentsAsync(fixture.classroomId, cancellation);
                Assert.IsTrue(assignments.Any(item => item.Id == fixture.publishedId && item.IsUnarchivedQuiz));
                Assert.IsFalse(assignments.Any(item => item.Id == fixture.draftId || item.Id == fixture.closedId));

                var quiz = await account.LoadClassroomQuizAsync(fixture.classroomId, fixture.publishedId, cancellation);
                var attempt = new ClassroomQuizAttempt(quiz);
                attempt.Select(0, 0);
                var answer = attempt.PrepareSubmission();
                var result = await account.SubmitClassroomQuizAsync(quiz.Id, answer, cancellation);
                Assert.AreEqual(100, result.ScorePercent);
                Assert.AreEqual(1, result.CorrectCount);
                var retry = await account.SubmitClassroomQuizAsync(quiz.Id, attempt.PrepareSubmission(), cancellation);
                Assert.AreEqual(result.Id, retry.Id);
                var history = await account.LoadClassroomQuizAttemptsAsync(quiz.Id, cancellation);
                var saved = history.Single(item => item.Id == result.Id);
                Assert.AreEqual(100, saved.ScorePercent);
                Assert.IsTrue(DateTimeOffset.TryParse(saved.SubmittedAt, out _));

                await ExpectStatusAsync(() => account.LoadClassroomQuizAsync(fixture.classroomId, fixture.draftId, cancellation), 409);
                await ExpectStatusAsync(() => account.LoadClassroomQuizAsync(fixture.classroomId, fixture.closedId, cancellation), 409);

                var newSubmission = new ClassroomQuizAttempt(quiz).PrepareSubmission();
                await ExpectStatusAsync(() => account.LoadClassroomQuizAsync(fixture.classroomId, quiz.Id, cancellation), 409);
                await ExpectStatusAsync(() => account.SubmitClassroomQuizAsync(quiz.Id, newSubmission, cancellation), 409);
                Assert.AreEqual(1, (await account.LoadClassroomQuizAttemptsAsync(quiz.Id, cancellation)).Length);
                await ExpectStatusAsync(() => account.SubmitClassroomQuizAsync(fixture.draftId, newSubmission, cancellation), 404);
                await ExpectStatusAsync(() => account.SubmitClassroomQuizAsync(fixture.closedId, newSubmission, cancellation), 409);
                if (!string.IsNullOrEmpty(fixture.inviteCode))
                {
                    await account.LeaveClassroomAsync(fixture.classroomId, cancellation);
                    Assert.IsFalse((await account.LoadClassroomsAsync(cancellation)).Any(item => item.Id == fixture.classroomId));
                    await ExpectStatusAsync(() => account.LoadClassroomQuizAttemptsAsync(quiz.Id, cancellation), 404);
                    await account.JoinClassroomAsync(fixture.inviteCode, cancellation);
                    Assert.IsTrue((await account.LoadClassroomQuizAttemptsAsync(quiz.Id, cancellation)).Any(item => item.Id == result.Id));
                    await account.LeaveClassroomAsync(fixture.classroomId, cancellation);
                }
            }
            finally
            {
                await account.CloseAsync();
            }
        }

        private static async Task JoinThroughClassroomAsync(GameAccountService account, ProgressService progress,
            Fixture fixture, CancellationToken cancellation)
        {
            Assert.IsFalse((await account.LoadClassroomsAsync(cancellation)).Any(item => item.Id == fixture.classroomId));
            var catalog = ScriptableObject.CreateInstance<CurriculumCatalog>();
            catalog.topics = new[] { new TopicDefinition { lessons = new[] {
                new LessonDefinition { id = "matrix-transpose", title = "Matrix", hasPlayableContent = true },
            } } };
            var canvas = new GameObject("Classroom test", typeof(RectTransform), typeof(Canvas));
            try
            {
                var services = new ApplicationServices(progress, new Navigation(), account, new Audio());
                var screenType = typeof(CurriculumCatalog).Assembly.GetType("AlgoVenture.Features.WorldMap.ClassroomScreen", true);
                var font = TMP_Settings.defaultFontAsset;
                var screen = (Component)screenType.GetMethod("Create", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { canvas.transform, services, catalog, font, font, (Action)(() => { }) });
                Button FindButton(string name) => screen.GetComponentsInChildren<Button>()
                    .FirstOrDefault(button => button.name == name && button.interactable);
                Button Assignment(string title) => screen.GetComponentsInChildren<Button>().FirstOrDefault(button =>
                    button.name == "Assignment card" && button.GetComponentInChildren<TMP_Text>()?.text == title);
                bool HasMessage(string text) => screen.GetComponentsInChildren<TMP_Text>().Any(label => label.text == text);

                await WaitUntilAsync(() => HasMessage("Chưa có lớp học nào"), cancellation);
                Assert.IsNull(screen.GetComponentInChildren<TMP_InputField>());
                FindButton("Open join").onClick.Invoke();
                Assert.IsNotNull(screen.GetComponentInChildren<TMP_InputField>());
                FindButton("Classroom back").onClick.Invoke();
                Assert.IsTrue(HasMessage("Chưa có lớp học nào"));
                FindButton("Open join").onClick.Invoke();
                var input = screen.GetComponentInChildren<TMP_InputField>();
                input.text = "123";
                FindButton("Join classroom").onClick.Invoke();
                Assert.IsTrue(HasMessage("Mã lớp phải gồm 8 chữ cái hoặc chữ số."));

                input = screen.GetComponentInChildren<TMP_InputField>();
                input.text = " " + fixture.inviteCode.ToLowerInvariant() + " ";
                FindButton("Join classroom").onClick.Invoke();
                await WaitUntilAsync(() => FindButton("Quiz tab"), cancellation);
                Assert.IsNull(screen.GetComponentInChildren<TMP_InputField>());

                if (!string.IsNullOrEmpty(fixture.challengeId))
                {
                    FindButton("Challenge tab").onClick.Invoke();
                    Assignment("Matrix enrollment challenge").onClick.Invoke();
                    Assert.IsNull(FindButton("Assigned lesson"), "The lesson must be disabled while refreshing access.");
                    await WaitUntilAsync(() => FindButton("Assigned lesson"), cancellation);
                    FindButton("Assigned lesson").onClick.Invoke();
                    await WaitUntilAsync(() => services.PendingLesson?.AssignmentId == fixture.challengeId, cancellation);
                    Assert.AreEqual("matrix-transpose", services.PendingLesson.LessonId);
                    Assert.AreEqual((fixture.classroomId, fixture.challengeId), services.TakeClassroomReturn());
                    await WaitUntilAsync(() => FindButton("Classroom back"), cancellation);
                    FindButton("Classroom back").onClick.Invoke();
                }
                FindButton("Quiz tab").onClick.Invoke();
                Assignment("Quiz published").onClick.Invoke();
                await WaitUntilAsync(() => FindButton("Start quiz"), cancellation);
                FindButton("Start quiz").onClick.Invoke();
                await WaitUntilAsync(() => FindButton("Quiz option"), cancellation);
                FindButton("Quiz option").onClick.Invoke();
                FindButton("Classroom back").onClick.Invoke();
                FindButton("Confirm quiz action").onClick.Invoke();
                Assert.IsNotNull(FindButton("Start quiz"));
            }
            finally
            {
                UnityEngine.Object.Destroy(canvas);
                UnityEngine.Object.Destroy(catalog);
            }
        }

        private static async Task WaitUntilAsync(Func<bool> ready, CancellationToken cancellation)
        {
            var timeout = DateTime.UtcNow.AddSeconds(12);
            while (!ready() && DateTime.UtcNow < timeout) await Task.Delay(50, cancellation);
            Assert.IsTrue(ready(), "The expected Classroom screen did not appear.");
        }

        private static async Task ExpectStatusAsync(Func<Task> operation, long expected)
        {
            try
            {
                await operation();
                Assert.Fail($"Expected HTTP {expected} or the equivalent quiz availability error.");
            }
            catch (GameServiceException error)
            {
                Assert.AreEqual(expected, error.StatusCode);
            }
        }

        [Serializable]
        private sealed class Fixture
        {
            public string baseUrl, email, password, classroomId, publishedId, draftId, closedId;
            public string inviteCode, challengeId;
        }

        private sealed class Navigation : ISceneNavigator
        {
            public bool IsLoading => false;
            public Task NavigateAsync(AppScene scene) => Task.CompletedTask;
        }

        private sealed class Audio : IAudioService
        {
            public bool Enabled { get; set; }
            public float Volume { get; set; }
            public void PlayTap() { }
            public void Play(AudioCue cue) { }
        }
    }
}
