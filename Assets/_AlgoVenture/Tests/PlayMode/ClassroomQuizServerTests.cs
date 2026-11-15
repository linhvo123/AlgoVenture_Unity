using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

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
        public IEnumerator PublishedQuizSubmitsAndRetriesWhileDraftAndClosedQuizzesAreUnavailable()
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
            await account.OpenAsync(signedIn, cancellation);
            try
            {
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

                await ExpectStatusAsync(() => account.LoadClassroomQuizAsync(fixture.classroomId, fixture.draftId, cancellation), 409);
                await ExpectStatusAsync(() => account.LoadClassroomQuizAsync(fixture.classroomId, fixture.closedId, cancellation), 409);

                var newSubmission = new ClassroomQuizAttempt(quiz).PrepareSubmission();
                await ExpectStatusAsync(() => account.SubmitClassroomQuizAsync(fixture.draftId, newSubmission, cancellation), 404);
                await ExpectStatusAsync(() => account.SubmitClassroomQuizAsync(fixture.closedId, newSubmission, cancellation), 409);
            }
            finally
            {
                await account.CloseAsync();
            }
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
        }
    }
}
