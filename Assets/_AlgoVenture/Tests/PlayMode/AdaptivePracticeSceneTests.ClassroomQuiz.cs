using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.WorldMap;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    public sealed partial class AdaptivePracticeSceneTests
    {
        private sealed class QuizAccount : GameplaySceneTelemetryTests.TestAccount, IAccountGame
        {
            internal readonly ClassroomAssignment Quiz = new()
            {
                Id = "quiz", ClassroomId = "room", Title = "Quiz", Kind = "quiz",
                Questions = new[]
                {
                    new ClassroomQuizQuestion { Id = "one", Prompt = "1 + 1", Options = new[] { "2", "3" } },
                    new ClassroomQuizQuestion { Id = "two", Prompt = "2 + 2", Options = new[] { "3", "4" } }
                }
            };

            internal ClassroomQuizSubmission First, Retry;

            Task<LearnerClassroom[]> IAccountGame.LoadClassroomsAsync(CancellationToken cancellation) =>
                Task.FromResult(new[] { new LearnerClassroom { Id = Quiz.ClassroomId, Title = "Class" } });

            Task<ClassroomAssignment[]> IAccountGame.LoadClassroomAssignmentsAsync(string id, CancellationToken cancellation) =>
                Task.FromResult(new[] { Quiz });

            Task<ClassroomAssignment> IAccountGame.LoadClassroomQuizAsync(string room, string quiz, CancellationToken cancellation) =>
                Task.FromResult(Quiz);

            Task<ClassroomQuizResult[]> IAccountGame.LoadClassroomQuizAttemptsAsync(string id, CancellationToken cancellation) =>
                Task.FromResult(Array.Empty<ClassroomQuizResult>());

            Task<ClassroomQuizResult> IAccountGame.SubmitClassroomQuizAsync(string id, ClassroomQuizSubmission submission,
                CancellationToken cancellation)
            {
                if (First == null)
                {
                    First = submission;
                    throw new GameServiceException("timeout", 408);
                }
                Retry = submission;
                return Task.FromResult(new ClassroomQuizResult
                    { Id = "receipt", AssignmentId = id, ScorePercent = 100, CorrectCount = 2, Total = 2 });
            }
        }

        [Test]
        public void ClassroomKeepsDraftOnTabSwitchAndRetriesTheSameSubmission()
        {
            var account = new QuizAccount();
            var services = Services(account);
            services.SetClassroomReturn(account.Quiz.ClassroomId, null);
            var catalog = ScriptableObject.CreateInstance<CurriculumCatalog>();
            var canvas = new GameObject("Quiz QA", typeof(RectTransform), typeof(Canvas));
            try
            {
                var font = TMP_Settings.defaultFontAsset;
                var screen = ClassroomScreen.Create(canvas.transform, services, catalog, font, font, () => { }, true);
                Button[] Buttons(string name) => screen.GetComponentsInChildren<Button>()
                    .Where(button => button.name == name && button.interactable).ToArray();
                void Click(string name, int index = 0)
                {
                    var buttons = Buttons(name);
                    Assert.That(buttons.Length, Is.GreaterThan(index), name);
                    buttons[index].onClick.Invoke();
                }

                Click("Assignment card");
                Click("Start quiz");
                Click("Quiz option");
                Assert.That(screen.CanLeaveBottomTab(), Is.False);
                Click("Continue quiz");
                Click("Next");
                Click("Quiz option", 1);
                Click("Submit quiz");
                Click("Confirm quiz action");
                Assert.That(Buttons("Quiz option"), Is.Empty);
                Assert.That(account.First.Answers.Select(answer => answer.SelectedIndex), Is.EqualTo(new[] { 0, 1 }));
                Click("Retry quiz submission");
                Assert.That(account.Retry.ClientAttemptId, Is.EqualTo(account.First.ClientAttemptId));
                Assert.That(account.Retry.Answers, Is.EqualTo(account.First.Answers));
                Assert.That(screen.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "100%"), Is.True);
                Click("Return to quiz");
                Assert.That(Buttons("Start quiz"), Is.Empty);
                Assert.That(screen.CanLeaveBottomTab(), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(canvas);
                Object.DestroyImmediate(catalog);
            }
        }
    }
}
