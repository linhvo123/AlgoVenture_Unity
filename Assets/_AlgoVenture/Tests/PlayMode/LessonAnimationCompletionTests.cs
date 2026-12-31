using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    public sealed partial class LessonAnimationCompletionTests : IPrebuildSetup, IPostBuildCleanup
    {
        private const string Scene = "Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity";
        private const string Assignment = "local-animation-test";
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private CountingAccount _account;
        private MonoBehaviour _lesson;
        private MemoryProgress _store;

        public void Setup() => new GameplaySceneTelemetryTests().Setup();
        public void Cleanup() => new GameplaySceneTelemetryTests().Cleanup();

        [UnityTest]
        public IEnumerator BinarySearchSlidesTheBoundaryAcrossRenders()
        {
            yield return Open("binary", "SearchLesson");
            Set("_intro", 7f);
            Call("Render");
            var round = Read<SearchRound>("_round");
            int middle = (round.Low + round.High) / 2;
            Call("TapCard", middle);
            Call("TapCard", middle);
            Assert.That(round.HasBoundaryMove, Is.True);
            var objective = Read<TMPro.TextMeshProUGUI>("_objective");
            Assert.That(objective.text, Is.EqualTo("Dời mốc Trái hoặc Phải để thu hẹp vùng tìm kiếm."));
            Call("AnimateCards", .3f);
            bool left = round.Values[middle] < round.Target;
            var bound = left ? SearchBound.Left : SearchBound.Right;
            var tab = (RectTransform)Read<UnityEngine.UI.Button[]>("_bounds")[(int)bound].transform;
            var from = tab.anchoredPosition;
            Call("MoveBoundary", bound, left ? middle + 1 : middle - 1);
            Assert.That(objective.text, Does.Not.Contain("Dời mốc"));
            Assert.That(tab.anchoredPosition, Is.EqualTo(from));
            Call("AnimateCards", .09f);
            var midpoint = tab.anchoredPosition;
            Call("Render");
            Assert.That(tab.anchoredPosition, Is.EqualTo(midpoint));
            Call("AnimateCards", .12f);
            var to = tab.anchoredPosition;
            Assert.That(Vector2.Distance(from, to), Is.GreaterThan(1));
            Assert.That(Vector2.Distance(midpoint, Vector2.Lerp(from, to, .5f)), Is.LessThan(.01f));
            Object.Destroy(_lesson.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SearchPersistsTheWinBeforeLeavingDuringTheReveal()
        {
            foreach (string id in new[] { "linear", "binary" })
            {
                yield return Open(id, "SearchLesson");
                Set("_intro", 7f);
                var round = Read<SearchRound>("_round");
                if (id == "linear")
                {
                    for (int i = 0; i <= round.TargetIndex; i++) Call("TapCard", i);
                    Call("TapCard", round.TargetIndex);
                }
                else
                {
                    for (int step = 0; step < round.Values.Count && !round.Finished; step++)
                    {
                        int middle = (round.Low + round.High) / 2;
                        Call("TapCard", middle);
                        Call("TapCard", middle);
                        if (round.Finished) break;
                        bool discardLeft = round.Values[middle] < round.Target;
                        Call("MoveBoundary", discardLeft ? SearchBound.Left : SearchBound.Right,
                            discardLeft ? middle + 1 : middle - 1);
                    }
                }

                Assert.That(round.Found, Is.EqualTo(round.TargetIndex), id);
                AssertProof(round.CopyActions());
                yield return Leave();
            }
        }

        [UnityTest]
        public IEnumerator QuickPersistsTheLastPartitionBeforeTheTilesLand()
        {
            yield return Open("quick", "QuickLesson");
            var model = Read<QuickSort>("_model");
            for (int step = 0; step < model.Items.Count && !model.Finished; step++)
            {
                var ids = model.Order.Skip(model.Start).Take(model.Count).OrderBy(id => model.Items[id].Value).ToArray();
                int pivot = ids[ids.Length / 2];
                Call("Place", pivot, QuickLane.Equal);
                foreach (int id in ids.Where(id => id != pivot)) Call("Place", id, model.Compare(id));
                Assert.That(Read<object>("_phase").ToString(), Is.EqualTo("Settling"));
                if (model.Finished)
                {
                    Assert.That(_account.Submissions, Is.EqualTo(1), "Final input must persist before settling starts");
                    break;
                }
                Assert.That(_account.Submissions, Is.Zero);
                float deadline = Time.realtimeSinceStartup + 8;
                while (Read<object>("_phase").ToString() != "Playing" && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.That(Read<object>("_phase").ToString(), Is.EqualTo("Playing"));
            }

            float end = Time.realtimeSinceStartup + 8;
            while (Read<object>("_phase").ToString() != "Result" && Time.realtimeSinceStartup < end)
                yield return null;
            Assert.That(model.Finished, Is.True);
            Assert.That(Read<object>("_phase").ToString(), Is.EqualTo("Result"));
            AssertProof(model.CopyActions());
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator AllStackAndQueueLessonsCreditTheFinalInputBeforeTheDeadline()
        {
            foreach (CollectionOperation operation in Enum.GetValues(typeof(CollectionOperation)))
            {
                yield return Open(CollectionExercise.LessonId(operation), "CollectionLesson");
                var state = Read<CollectionExercise>("_state");
                for (int step = 0; step < state.TotalSteps - 1; step++)
                {
                    var next = state.NextDemoOperation;
                    Call("Act", next);
                    Assert.That(_account.Submissions, Is.Zero);
                    Call("Land", next);
                }

                Set("_elapsed", Read<int>("_timeLimit") - .2f);
                Call("RenderClock");
                var last = state.NextDemoOperation;
                Call("Act", last);
                Assert.That(state.Finished, Is.True, operation.ToString());
                Assert.That(Read<CollectionOperation?>("_action"), Is.EqualTo(last), "Visual is still in flight");
                AssertProof(state.CopyActions());
                if (operation == CollectionOperation.PeekFront)
                {
                    float end = Time.realtimeSinceStartup + 4;
                    while (Read<CollectionOperation?>("_action").HasValue && Time.realtimeSinceStartup < end)
                        yield return null;
                    Assert.That(Read<CollectionOperation?>("_action"), Is.Null);
                }
                yield return Leave();
            }
        }

        [UnityTest]
        public IEnumerator BubbleGuestWinSurvivesQuitBeforeTheLastSwapLands()
        {
            yield return Open("bubble", "BubbleLesson", guest: true);
            Call("OnApplicationFocus", true);
            var model = Read<BubbleSort>("_model");
            while (!model.Finished)
            {
                int swaps = model.Swaps;
                Call("Move", model.Items[model.Pair].Id, model.Pair + 1, "keyboard");
                Assert.That(model.Swaps, Is.GreaterThan(swaps));
                if (!model.Finished) Call("UpdateFlight", 2f);
            }
            Assert.That(Read<int>("_movingA"), Is.GreaterThanOrEqualTo(0));
            Assert.That(Read<bool>("_finished"), Is.False);
            Assert.That(new ProgressService(_store).IsBubbleLevelCompleted(0), Is.True);
            _lesson.gameObject.SendMessage("OnApplicationQuit");
            Object.Destroy(_lesson.gameObject);
            yield return null;
            var log = _account.GuestBubbleAttempts.Values.Single().Log;
            Assert.That(log.Events.Last().Kind, Is.EqualTo("completed"));
            Assert.That(log.Events.Count(item => item.Kind == "completed"), Is.EqualTo(1));
            Assert.That(new ProgressService(_store).BubbleNextAction, Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator SelectionSubmitsOnceBeforeQuitDuringTheLastSwap()
        {
            yield return Open("selection", "SelectionLesson");
            var model = Read<SelectionSort>("_model");
            while (!model.Finished)
            {
                var best = model.Items.Skip(model.SettledCount)
                    .OrderBy(item => model.Order == SortDirection.Descending ? -item.Value : item.Value).First();
                int before = model.SettledCount;
                Call("Attempt", best.Id, before, false);
                Assert.That(model.SettledCount, Is.GreaterThan(before), "Selection must accept a valid move on the local board.");
                if (!model.Finished) Call("UpdateFlight", 2f);
            }
            Assert.That(Read<int>("_movingA"), Is.GreaterThanOrEqualTo(0));
            Assert.That(Read<bool>("_finished"), Is.False);
            AssertProof(model.CopyActions());
            _lesson.gameObject.SendMessage("OnApplicationQuit");
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator InsertionSubmitsAsSoonAsTheLastCardIsInserted()
        {
            yield return Open("insertion", "InsertionLesson");
            var model = Read<InsertionSort>("_state");
            for (int moves = 0; !model.Finished && moves < 100; moves++)
            {
                Call("Act", model.NextItem.Id, (int?)model.NextTarget);
                if (!model.Finished) Call("CompleteMotion");
            }
            Assert.That(model.Finished, Is.True);
            AssertProof(model.CopyActions());
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator MergeRecordsSplitAndFinalMergeBeforeTheCardsLand()
        {
            yield return Open("merge", "MergeLesson");
            var model = Read<MergeSort>("_model");
            for (int moves = 0; !model.Finished && moves < 150; moves++)
            {
                int before = model.Moves;
                if (model.Phase == MergePhase.Split)
                    Call("Split", model.Groups.First(model.CanSplit).Id);
                else
                {
                    var group = model.Groups.First(candidate => model.Expected(candidate).HasValue);
                    Call("Place", model.Expected(group).Value.Id, (group.Id, group.Items.Count));
                }
                Assert.That(model.Moves, Is.GreaterThan(before));
                if (!model.Finished) Call("Layout");
            }
            Assert.That(model.Finished, Is.True);
            AssertProof(model.CopyActions());
            yield return Leave();
        }

        private IEnumerator Open(string id, string controllerName, bool guest = false, LearningMode mode = LearningMode.Challenge)
        {
            yield return SceneManager.LoadSceneAsync(Scene);
            _account = new CountingAccount { IsSignedIn = !guest };
            _store = new MemoryProgress();
            var progress = new ProgressService(_store);
            if (guest) progress.ApplyLessonRules(new[] { new LessonRule { Id = id, Published = true, SortOrder = "ascending" } });
            progress.SetSoundEnabled(false);
            var services = new ApplicationServices(progress, new Navigation(), _account, new SilentAudio());
            services.SelectLesson(id, id, mode, guest ? null : Assignment);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            yield return null;
            _lesson = entry.GetComponentsInChildren<MonoBehaviour>().Single(component => component.GetType().Name == controllerName);
        }

        private void AssertProof(GameplayAction[] expected)
        {
            Assert.That(expected, Is.Not.Empty);
            Assert.That(_account.CompletedAssignment, Is.EqualTo(Assignment));
            Assert.That(_account.Submissions, Is.EqualTo(1));
            Assert.That(_account.Proof.Select(action => (action.Action, action.Index, action.Target)),
                Is.EqualTo(expected.Select(action => (action.Action, action.Index, action.Target))));
        }

        private IEnumerator Leave()
        {
            Object.Destroy(_lesson.gameObject);
            yield return null;
            Assert.That(_account.Attempts.Values.Single().Log.Events.Last().Kind, Is.EqualTo("completed"));
            Assert.That(_account.Submissions, Is.EqualTo(1));
        }

        private T Read<T>(string name) => (T)LessonMember.Get(_lesson, name);
        private void Set(string name, object value) => LessonMember.Set(_lesson, name, value);
        private void Call(string name, params object[] args) => _lesson.GetType().GetMethod(name, Private).Invoke(_lesson, args);

        private sealed class CountingAccount : GameplaySceneTelemetryTests.TestAccount, IAccountGame
        {
            public int Submissions { get; private set; }
            public GameplayAction[] Proof { get; private set; }
            void IAccountGame.QueueCompletion(Guid attemptId, string lessonId, string assignmentId, int stage, GameplayAction[] actions)
            {
                Submissions++;
                Proof = actions;
                base.QueueCompletion(attemptId, lessonId, assignmentId, stage, actions);
            }
        }

        private sealed class MemoryProgress : IProgressStore
        {
            private ProgressSnapshot _data = new();
            public ProgressSnapshot Load() => _data.Copy();
            public void Save(ProgressSnapshot snapshot) => _data = snapshot.Copy();
        }

        private sealed class Navigation : ISceneNavigator
        {
            public bool IsLoading => false;
            public Task NavigateAsync(AppScene scene) => Task.CompletedTask;
        }

        private sealed class SilentAudio : IAudioService
        {
            public bool Enabled { get; set; }
            public float Volume { get; set; }
            public void PlayTap() { }
            public void Play(AudioCue cue) { }
        }
    }
}
