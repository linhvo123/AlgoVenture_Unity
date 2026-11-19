using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed class AssignmentPreviewSceneTests : IPrebuildSetup, IPostBuildCleanup
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        public void Setup() => new LinkedConstructionServerTests().Setup();
        public void Cleanup() => new LinkedConstructionServerTests().Cleanup();

        [UnityTest]
        public IEnumerator ConfiguredSortAndStackPreviewsFinishWithoutSavingRealProgress()
        {
            var store = new CountingStore();
            var original = new ApplicationServices(new ProgressService(store), new Navigation(),
                new UnavailableAuthenticationService(), new Audio());
            var canvas = new GameObject("Preview gameplay test", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(AudioListener));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            int[] input = { 8, 3, -1, 3, 2 };
            try
            {
                foreach (string id in new[] { "bubble", "selection", "insertion", "merge", "quick", "stack-push" })
                {
                    var preview = new AssignmentPreview {
                        Assignment = new ClassroomAssignment { Id = "preview", Kind = "challenge", LessonIds = new[] { id },
                            LessonConfigs = new() { [id] = new PreviewLessonConfiguration {
                                Input = input, Difficulty = "easy", TimeLimitSeconds = 90, SortOrder = "ascending" } } },
                        LessonRules = new[] { new SearchLessonRule { Id = id, Published = true, TimeLimit = 300 } }
                    };
                    var isolated = preview.CreateLessonServices(original, id, id);
                    var screen = new GameObject(id, typeof(RectTransform));
                    var rect = (RectTransform)screen.transform;
                    rect.SetParent(canvas.transform, false);
                    rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                    rect.offsetMin = rect.offsetMax = Vector2.zero;
                    yield return null;
                    var lesson = AllLessonsServerTests.Open(screen, id, isolated, isolated.PendingLesson);
                    lesson.enabled = false;
                    int[] values = id switch {
                        "bubble" => Get<BubbleSort>(lesson, "_model").Items.Select(i => i.Value).ToArray(),
                        "selection" => Get<SelectionSort>(lesson, "_model").Items.Select(i => i.Value).ToArray(),
                        "insertion" => Get<InsertionSort>(lesson, "_state").Items.Select(i => i.Value.Value).ToArray(),
                        "merge" => Get<MergeSort>(lesson, "_model").Input.Select(i => i.Value).ToArray(),
                        "stack-push" => Get<int[]>(lesson, "_deck"),
                        _ => Get<QuickSort>(lesson, "_model").Items.Select(i => i.Value).ToArray()
                    };
                    Assert.That(values, Is.EqualTo(input), id + " input");
                    if (id != "stack-push") Assert.That(Get<int>(lesson, "_level"), Is.Zero, id + " difficulty");
                    float time = id switch {
                        "bubble" => Get<float>(lesson, "_timeLimit"),
                        "stack-push" => Get<int>(lesson, "_timeLimit"),
                        _ => (float)lesson.GetType().GetProperty("TimeLimit", Fields).GetValue(lesson)
                    };
                    Assert.That(time, Is.EqualTo(90), id + " time limit");
                    AllLessonsServerTests.Solve(lesson, id);
                    string finish = id == "bubble" ? "Finish" : id == "selection" ? "Win" : "SaveWin";
                    lesson.GetType().GetMethod(finish, Fields).Invoke(lesson, null);
                    Assert.That(store.Writes, Is.Zero, id + " persisted preview progress");
                    Assert.That(original.Progress.CompletedCount, Is.Zero);
                    bool completed = id switch {
                        "bubble" => isolated.Progress.IsBubbleLevelCompleted(0),
                        "selection" => isolated.Progress.IsSelectionLevelCompleted(0),
                        "insertion" => isolated.Progress.IsInsertionLevelCompleted(0),
                        "merge" => isolated.Progress.IsMergeLevelCompleted(0),
                        "stack-push" => isolated.Progress.IsCompleted(id),
                        _ => isolated.Progress.IsQuickLevelCompleted(0)
                    };
                    Assert.That(completed, Is.True, id + " preview did not finish");
                    Assert.That(preview.Configuration(id).Input, Is.EqualTo(input));
                    UnityEngine.Object.DestroyImmediate(screen);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }

        private static T Get<T>(object value, string name) => (T)value.GetType().GetField(name, Fields).GetValue(value);
        private sealed class CountingStore : IProgressStore
        {
            public int Writes;
            public ProgressSnapshot Load() => new ProgressSnapshot();
            public void Save(ProgressSnapshot snapshot) { Writes++; }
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
