using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.Features.WorldMap;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed class LessonConfirmationSceneTests : IPrebuildSetup, IPostBuildCleanup
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        public void Setup() => new LinkedConstructionServerTests().Setup();
        public void Cleanup() => new LinkedConstructionServerTests().Cleanup();

        internal static void Confirm(Button launch)
        {
            launch.onClick.Invoke();
            var canvas = launch.GetComponentInParent<Canvas>();
            ButtonNamed(canvas.rootCanvas.transform, "Confirm lesson action").onClick.Invoke();
        }

        private static Button ButtonNamed(Transform root, string name) => root.GetComponentsInChildren<Button>()
            .Single(button => button.name == name);

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator EveryDemoAndChallengeConfirmsBackAndRestart()
        {
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<CurriculumCatalog>(
                "Assets/_AlgoVenture/Features/WorldMap/Data/Curriculum_Main.asset");
            var lessons = catalog.topics.SelectMany(topic => topic.lessons).Where(lesson => lesson.hasPlayableContent).ToArray();
            Assert.That(lessons, Has.Length.EqualTo(36));
            var canvas = new GameObject("Lesson confirmation test canvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            var root = canvas.GetComponent<Canvas>();
            root.renderMode = RenderMode.ScreenSpaceOverlay;
            root.scaleFactor = .5f;
            try
            {
                foreach (var mode in new[] { LearningMode.Demo, LearningMode.Challenge })
                foreach (var lesson in lessons)
                {
                    string context = lesson.id + " " + mode;
                    var entry = new GameObject(lesson.id, typeof(RectTransform)).AddComponent<LearningSceneEntry>();
                    var viewport = (RectTransform)entry.transform;
                    viewport.SetParent(canvas.transform, false);
                    bool portrait = mode == LearningMode.Demo;
                    var viewportPixels = portrait ? new Vector2(390, 844) : new Vector2(1719, 967);
                    viewport.sizeDelta = viewportPixels / root.scaleFactor;
                    try
                    {
                        foreach (string font in new[] { "bubbleHeading", "bubbleBody" })
                            typeof(LearningSceneEntry).GetField(font, Members).SetValue(entry, TMP_Settings.defaultFontAsset);
                        var navigation = new Navigation();
                        var progress = new ProgressService(new MemoryProgress());
                        progress.SetSoundEnabled(false);
                        var audio = new RecordingAudio();
                        var services = new ApplicationServices(progress, navigation,
                            new GameplaySceneTelemetryTests.TestAccount(), audio);
                        services.SelectLesson(lesson.id, lesson.title, mode);
                        entry.Initialize(services);
                        yield return null;
                        var content = (RectTransform)typeof(LearningSceneEntry).GetField("_lessonContent", Members).GetValue(entry);
                        var footer = DemoFooter(content);
                        Assert.That(footer.gameObject.activeInHierarchy, Is.EqualTo(mode == LearningMode.Demo), context);
                        var controller = content.GetChild(0).GetComponents<MonoBehaviour>()
                            .Single(component => component.GetType().Name.EndsWith("Lesson", System.StringComparison.Ordinal));
                        var type = controller.GetType();
                        type.GetMethod("OnApplicationFocus", Members)?.Invoke(controller, new object[] { true });
                        string position = mode == LearningMode.Demo
                            ? new[] { "_demoCursor", "_demoPosition", "_demoStep", "_cursor", "_step", "_frame" }
                                .First(name => LessonMember.GetIfPresent(controller, name) is int)
                            : "_elapsed";
                        if (mode == LearningMode.Challenge) LessonMember.Set(controller, position, 2f);
                        var beforeConfirmation = LessonMember.Get(controller, position);

                        var back = Header(content, "icon-back");
                        var restart = Header(content, "icon-replay");
                        foreach (var button in new[] { back, restart })
                        {
                            audio.Cues.Clear();
                            button.onClick.Invoke();
                            Assert.That(audio.Cues, Is.EqualTo(new[] { AudioCue.Tap }), context);
                            Assert.That(navigation.Calls, Is.Zero, context);
                            var confirm = ButtonNamed(content, "Confirm lesson action");
                            var cancel = ButtonNamed(content, "Cancel lesson action");
                            Assert.That(confirm.image.sprite, Is.SameAs(Resources.Load<Sprite>("Bubble/button")), context);
                            Assert.That(cancel.image.sprite, Is.SameAs(Resources.Load<Sprite>("Sandbox/button-secondary")), context);
                            Canvas.ForceUpdateCanvases();
                            var card = (RectTransform)confirm.transform.parent;
                            Assert.That(card.GetComponentsInChildren<TMP_Text>(), Has.Length.EqualTo(3), context);
                            Assert.That(FitsViewport(card, viewport), Is.True, context);
                            float widthRatio = card.rect.width * card.localScale.x / viewport.rect.width;
                            Assert.That(widthRatio, portrait ? Is.InRange(.85f, .97f) : Is.InRange(.28f, .38f), context);
                            float buttonHeight = ((RectTransform)confirm.transform).rect.height * card.localScale.y * root.scaleFactor;
                            Assert.That(buttonHeight, Is.GreaterThanOrEqualTo(48), context);
                            Assert.That(type.GetProperty("Paused", Members).GetValue(controller), Is.EqualTo(true), context);
                            yield return null;
                            Assert.That(LessonMember.Get(controller, position), Is.EqualTo(beforeConfirmation), context);
                            audio.Cues.Clear();
                            cancel.onClick.Invoke();
                            Assert.That(audio.Cues, Is.EqualTo(new[] { AudioCue.Tap }), context);
                            Assert.That(confirm.gameObject.activeInHierarchy, Is.False, context);
                            Assert.That(LessonMember.Get(controller, position), Is.EqualTo(beforeConfirmation), context);
                        }
                        audio.Cues.Clear();
                        if (mode == LearningMode.Demo)
                        {
                            int start = (int)LessonMember.Get(controller, position);
                            LessonMember.Set(controller, position, start + 1);
                            Confirm(restart);
                            Assert.That(LessonMember.Get(controller, position), Is.EqualTo(start), context);
                        }
                        else
                        {
                            Confirm(restart);
                            yield return null;
                            Assert.That((float)LessonMember.Get(controller, "_elapsed"), Is.LessThan(2f), context);
                        }
                        Assert.That(audio.Cues, Is.EqualTo(new[] { AudioCue.Tap, AudioCue.Tap }), context);
                        Assert.That(DemoFooter(content), Is.SameAs(footer), context);
                        Assert.That(footer.gameObject.activeInHierarchy, Is.EqualTo(mode == LearningMode.Demo), context);
                        audio.Cues.Clear();
                        Confirm(back);
                        Assert.That(audio.Cues, Is.EqualTo(new[] { AudioCue.Tap, AudioCue.Tap }), context);
                        Assert.That(navigation.Calls, Is.EqualTo(1), context);
                        Assert.That(navigation.LastScene, Is.EqualTo(AppScene.WorldMap), context);
                    }
                    finally { Object.DestroyImmediate(entry.gameObject); }
                }
            }
            finally { Object.DestroyImmediate(canvas); }
        }

        private static RectTransform DemoFooter(RectTransform content) =>
            content.GetComponentsInChildren<RectTransform>(true)
                .Single(rect => rect.name is "Demo controls" or "Điều khiển demo");

        private static Button Header(RectTransform content, string icon)
        {
            var sprite = Resources.Load<Sprite>("Bubble/" + icon);
            return content.GetComponentsInChildren<Button>()
                .Single(button => button.transform.Find("Icon")?.GetComponent<Image>()?.sprite == sprite);
        }

        private static bool FitsViewport(RectTransform card, RectTransform viewport)
        {
            var corners = new Vector3[4];
            card.GetWorldCorners(corners);
            return corners.All(point => viewport.rect.Contains((Vector2)viewport.InverseTransformPoint(point)));
        }

        private sealed class Navigation : ISceneNavigator
        {
            public bool IsLoading => false;
            public int Calls { get; private set; }
            public AppScene LastScene { get; private set; }
            public Task NavigateAsync(AppScene scene)
            {
                LastScene = scene;
                Calls++;
                return Task.CompletedTask;
            }
        }

        private sealed class MemoryProgress : IProgressStore
        {
            public ProgressSnapshot Load() => new ProgressSnapshot();
            public void Save(ProgressSnapshot snapshot) { }
        }

        private sealed class RecordingAudio : IAudioService
        {
            public List<AudioCue> Cues { get; } = new();
            public bool Enabled { get; set; } = true;
            public float Volume { get; set; }
            public void PlayTap() => Play(AudioCue.Tap);
            public void Play(AudioCue cue)
            {
                if (Enabled) Cues.Add(cue);
            }
        }
#endif
    }
}
