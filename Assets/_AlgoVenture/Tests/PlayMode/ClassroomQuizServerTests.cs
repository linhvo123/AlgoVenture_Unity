using System;
using System.Collections;
using System.IO;
using System.Linq;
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

        [UnityTest]
        public IEnumerator LinkedMakeupKeepsOriginalClosedAndPublishesOneOfficialScore()
        {
            var path = Environment.GetEnvironmentVariable("ALGOVENTURE_UNITY_RECOVERY_FIXTURE");
            if (string.IsNullOrWhiteSpace(path)) Assert.Ignore("The isolated recovery fixture has not been configured.");
            var fixture = JsonUtility.FromJson<Fixture>(File.ReadAllText(path));
            Assert.That(new Uri(fixture.baseUrl).IsLoopback, Is.True, "Use a local test backend.");
            var directory = Path.Combine(Path.GetTempPath(), "av-recovery-" + Guid.NewGuid().ToString("N"));
            var account = new GameAccountService(fixture.baseUrl, directory);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(75));
            var exercise = ExerciseRecoveryAsync(account, fixture, timeout.Token);
            try
            {
                yield return new WaitUntil(() => exercise.IsCompleted);
                exercise.GetAwaiter().GetResult();
            }
            finally
            {
                timeout.Cancel();
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
        }

        private static async Task ExerciseRecoveryAsync(GameAccountService account, Fixture fixture, CancellationToken token)
        {
            var signedIn = await account.LoginAsync(fixture.email, fixture.password, token);
            await account.OpenAsync(signedIn, token);
            try
            {
                var assignments = await account.LoadClassroomAssignmentsAsync(fixture.classroomId, token);
                var original = assignments.Single(item => item.Id == fixture.parentId);
                var child = assignments.Single(item => item.Id == fixture.publishedId);
                Assert.That(original.IsClosed && original.CanPlay == false, Is.True);
                Assert.That(child.ParentId, Is.EqualTo(original.Id));
                Assert.That(child.ParentTitle, Is.EqualTo(original.Title));
                Assert.That(child.CanPlay, Is.True);
                var game = assignments.Single(item => item.Id == fixture.challengeId);
                Assert.That(game.ParentId, Is.EqualTo(fixture.challengeParentId));
                Assert.That(game.ParentTitle, Is.EqualTo(assignments.Single(item => item.Id == game.ParentId).Title));
                var canceled = assignments.Single(item => item.Id == fixture.canceledId);
                Assert.That(canceled.IsCanceled && canceled.CanPlay == false, Is.True);
                Assert.That(canceled.Score, Is.Zero);
                var canceledHistory = await account.LoadClassroomQuizAttemptsAsync(canceled.Id, token);
                Assert.That(canceledHistory, Is.Not.Empty);
                Assert.That(canceledHistory.All(row => row.Points == 0 && row.Reason == "CANCELED"), Is.True);
                var session = await account.StartClassroomQuizAsync(child.Id, token);
                assignments = await account.LoadClassroomAssignmentsAsync(fixture.classroomId, token);
                Assert.That(assignments.Single(item => item.Id == child.Id).QuizAttemptId, Is.EqualTo(session.ClientAttemptId));
                child.Questions = session.Questions;
                var attempt = new ClassroomQuizAttempt(child, session);
                attempt.Select(0, Array.IndexOf(session.Questions[0].Options, "Four"));
                var receipt = await account.SubmitClassroomQuizAsync(child.Id, attempt.PrepareSubmission(), token);
                Assert.That(receipt.Points, Is.EqualTo(100));
                assignments = await account.LoadClassroomAssignmentsAsync(fixture.classroomId, token);
                original = assignments.Single(item => item.Id == original.Id);
                Assert.That(original.IsClosed && original.CanPlay == false, Is.True);
                Assert.That(original.Score, Is.EqualTo(receipt.Points));
                Assert.That(assignments.Single(item => item.Id == child.Id).CanPlay, Is.False);
            }
            finally { await account.CloseAsync(); }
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
                Assert.IsFalse(assignments.Any(item => item.Id == fixture.draftId));

                var quiz = assignments.Single(item => item.Id == fixture.publishedId);
                Assert.IsTrue(quiz.Questions == null || quiz.Questions.Length == 0);
                var start = await account.StartClassroomQuizAsync(quiz.Id, cancellation);
                quiz.Questions = start.Questions;
                var attempt = new ClassroomQuizAttempt(quiz, start);
                attempt.Select(0, 0);
                var savedDraft = await account.SaveClassroomQuizDraftAsync(quiz.Id, attempt.Snapshot(), cancellation);
                Assert.AreEqual(1, savedDraft.Revision);
                var reopened = await account.StartClassroomQuizAsync(quiz.Id, cancellation);
                Assert.AreEqual(start.ClientAttemptId, reopened.ClientAttemptId);
                Assert.IsTrue(new ClassroomQuizAttempt(quiz, reopened).IsSelected(0, 0));
                var answer = attempt.PrepareSubmission();
                var result = await account.SubmitClassroomQuizAsync(quiz.Id, answer, cancellation);
                Assert.That(result.Points, Is.InRange(0d, 100d));
                Assert.That(result.Answers == null || result.Answers.Length == 0, Is.True);
                var retry = await account.SubmitClassroomQuizAsync(quiz.Id, attempt.PrepareSubmission(), cancellation);
                Assert.AreEqual(result.Id, retry.Id);
                var history = await account.LoadClassroomQuizAttemptsAsync(quiz.Id, cancellation);
                var saved = history.Single(item => item.Id == result.Id);
                Assert.AreEqual(result.Points, saved.Points);
                Assert.IsTrue(DateTimeOffset.TryParse(saved.SubmittedAt, out _));

                await ExpectStatusAsync(() => account.StartClassroomQuizAsync(fixture.closedId, cancellation), 409);
                var newSubmission = new ClassroomQuizAttempt(quiz).PrepareSubmission();
                await ExpectStatusAsync(() => account.StartClassroomQuizAsync(quiz.Id, cancellation), 409);
                await ExpectStatusAsync(() => account.SubmitClassroomQuizAsync(quiz.Id, newSubmission, cancellation), 409);
                Assert.AreEqual(1, (await account.LoadClassroomQuizAttemptsAsync(quiz.Id, cancellation)).Length);
                await ExpectStatusAsync(() => account.SubmitClassroomQuizAsync(fixture.draftId, newSubmission, cancellation), 404);
                await ExpectStatusAsync(() => account.SubmitClassroomQuizAsync(fixture.closedId, newSubmission, cancellation), 409);
                if (!string.IsNullOrEmpty(fixture.inviteCode))
                {
                    var classroom = (await account.LoadClassroomsAsync(cancellation)).Single(room => room.Id == fixture.classroomId);
                    var latest = await account.LoadClassroomAssignmentsAsync(fixture.classroomId, cancellation);
                    await account.LeaveClassroomAsync(new ClassroomLeaveConfirmation(classroom, latest), cancellation);
                    Assert.IsFalse((await account.LoadClassroomsAsync(cancellation)).Any(item => item.Id == fixture.classroomId));
                    await ExpectStatusAsync(() => account.LoadClassroomQuizAttemptsAsync(quiz.Id, cancellation), 404);
                    await ExpectStatusAsync(() => account.JoinClassroomAsync(fixture.inviteCode, cancellation), 409);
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
                var font = TMP_Settings.defaultFontAsset;
                var screen = ClassroomScreen.Create(canvas.transform, services, catalog, font, font, () => { }, false);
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
                FindButton("Classroom back").onClick.Invoke();
                FindButton("Continue quiz").onClick.Invoke();
                Assert.IsNotNull(FindButton("Quiz option"));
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
            public string parentId, challengeParentId, canceledId;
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
