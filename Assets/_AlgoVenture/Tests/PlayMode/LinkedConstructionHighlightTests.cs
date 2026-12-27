using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.Infrastructure.Scenes;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed class LinkedConstructionHighlightTests : IPrebuildSetup, IPostBuildCleanup
    {
        private const string Scene = "Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity";

        public void Setup() => new LinkedConstructionServerTests().Setup();
        public void Cleanup() => new LinkedConstructionServerTests().Cleanup();

        [UnityTest]
        public IEnumerator DataAndNextTintTheNodeArtworkUsingTheCurrentLayout()
        {
            var progress = new ProgressService(new MemoryProgress());
            progress.SetSoundEnabled(false);
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = Scene });
            var services = new ApplicationServices(progress, navigation, new GameplaySceneTelemetryTests.TestAccount(), new SilentAudio());
            services.SelectLesson("linked-list", "Linked List Construction", LearningMode.Challenge);
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            Object.FindAnyObjectByType<LearningSceneEntry>().Initialize(services);
            yield return null;

            var lesson = Object.FindAnyObjectByType<LinkedConstructionLesson>();
            var host = (RectTransform)lesson.transform;
            host.anchorMin = host.anchorMax = new Vector2(.5f, .5f);
            host.sizeDelta = new Vector2(1080, 720);
            yield return null;

            var buttons = lesson.GetComponentsInChildren<Button>();
            var data = buttons.Single(button => button.name == "Data:1");
            var next = buttons.Single(button => button.name == "Next:1");
            var art = data.transform.parent.GetComponent<Image>();
            var highlight = art.transform.Find("Node highlight").GetComponent<Image>();

            data.onClick.Invoke();
            CheckHighlight(data, art, highlight, Image.FillMethod.Horizontal, (int)Image.OriginHorizontal.Left);
            next.onClick.Invoke();
            CheckHighlight(next, art, highlight, Image.FillMethod.Horizontal, (int)Image.OriginHorizontal.Right);

            host.sizeDelta = new Vector2(390, 780);
            yield return null;
            CheckHighlight(next, art, highlight, Image.FillMethod.Vertical, (int)Image.OriginVertical.Bottom);
            data.onClick.Invoke();
            CheckHighlight(data, art, highlight, Image.FillMethod.Vertical, (int)Image.OriginVertical.Top);

            buttons.Single(button => button.name == "Data:0").onClick.Invoke();
            Assert.That(highlight.enabled, Is.False);
        }

        [UnityTest]
        public IEnumerator ExploringEachPartKeepsTheBoardLabelsStable()
        {
            var progress = new ProgressService(new MemoryProgress());
            progress.SetSoundEnabled(false);
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = Scene });
            var services = new ApplicationServices(progress, navigation, new GameplaySceneTelemetryTests.TestAccount(), new SilentAudio());
            services.SelectLesson("linked-list", "Linked List Construction", LearningMode.Challenge);
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            Object.FindAnyObjectByType<LearningSceneEntry>().Initialize(services);
            yield return null;

            var lesson = Object.FindAnyObjectByType<LinkedConstructionLesson>();
            var board = lesson.GetComponentsInChildren<Button>().Single(button => button.name == "Head:0").transform.parent;
            var buttons = board.GetComponentsInChildren<Button>().ToDictionary(button => button.name);
            var caption = lesson.GetComponentsInChildren<TMP_Text>().Single(label => label.name == "Hướng dẫn");
            string[] BoardLabels() => board.GetComponentsInChildren<TMP_Text>()
                .Select(label => label.text).Where(text => !string.IsNullOrEmpty(text)).ToArray();

            var originalLabels = BoardLabels();
            var parts = new[] { "Next:0", "Tail:0", "Null:0", "Data:0", "Head:0", "Node:0" };
            for (int i = 0; i < parts.Length; i++)
            {
                var part = buttons[parts[i]];
                Assert.That(part.IsInteractable(), Is.True, part.name);
                part.onClick.Invoke();
                Assert.That(caption.text, Does.Contain($"({i + 1}/6)"), part.name);
                Assert.That(BoardLabels(), Is.EqualTo(originalLabels), part.name);
                yield return null;
                Assert.That(BoardLabels(), Is.EqualTo(originalLabels), part.name);
            }
        }

        [UnityTest]
        public IEnumerator StageTwoTagsDisplayOneLabelDuringPlacementFeedback() => CheckPlacementFeedback(2);

        [UnityTest]
        public IEnumerator StageThreeTagsDisplayOneLabelDuringPlacementFeedback() => CheckPlacementFeedback(3);

        private static IEnumerator CheckPlacementFeedback(int stage)
        {
            int lastNode = stage + 2;
            var placements = new[]
            {
                (Text: "data", Target: $"Data:{lastNode}"),
                (Text: "next", Target: $"Next:{lastNode}"),
                (Text: "NULL", Target: "Null:0"),
                (Text: "HEAD", Target: "Head:0"),
                (Text: "TAIL", Target: "Tail:0")
            };
            foreach (bool drag in new[] { true, false })
            {
                var progress = new ProgressService(new MemoryProgress());
                progress.SetSoundEnabled(false);
                for (int completed = 1; completed < stage; completed++)
                    progress.CompleteGuestLinkedConstructionStage(completed);
                var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = Scene });
                var services = new ApplicationServices(progress, navigation, new GameplaySceneTelemetryTests.TestAccount(), new SilentAudio());
                services.SelectLesson("linked-list", "Linked List Construction", LearningMode.Challenge);
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                Object.FindAnyObjectByType<LearningSceneEntry>().Initialize(services);
                yield return null;

                var lesson = Object.FindAnyObjectByType<LinkedConstructionLesson>();
                var buttons = lesson.GetComponentsInChildren<Button>();
                Canvas.ForceUpdateCanvases();
                foreach (var placement in placements)
                {
                    var source = buttons.Single(button => button.name == "Thẻ " + placement.Text);
                    var target = buttons.Single(button => button.name == placement.Target);
                    if (drag) DragTag(source, target);
                    else
                    {
                        source.onClick.Invoke();
                        target.onClick.Invoke();
                    }
                    var tag = CheckAttachedLabel(lesson, source, placement.Text);
                    if (placement.Text == "data")
                    {
                        var origin = (RectTransform)(drag ? target : source).transform;
                        Vector3 start = origin.TransformPoint(origin.rect.center);
                        Assert.That(Vector3.Distance(tag.TransformPoint(tag.rect.center), start), Is.LessThan(.05f));
                        float width = drag ? 58 : origin.rect.width;
                        Assert.That(tag.rect.width, Is.EqualTo(width).Within(.01f));
                        lesson.SendMessage("AdvanceAttachments", .1f);
                        Vector3 halfway = tag.TransformPoint(tag.rect.center);
                        Assert.That(tag.rect.width, Is.InRange(34.1f, width - .1f));
                        lesson.SendMessage("AdvanceAttachments", .1f);
                        Vector3 end = tag.TransformPoint(tag.rect.center);
                        Assert.That(Vector3.Distance(end, start), Is.GreaterThan(1));
                        Assert.That(Vector3.Distance(halfway, (start + end) / 2), Is.LessThan(.05f));
                        Assert.That(tag.rect.size, Is.EqualTo(new Vector2(34, 42)));
                    }
                    yield return null;
                    CheckAttachedLabel(lesson, source, placement.Text);
                }
            }
        }

        private static void DragTag(Button source, Button target)
        {
            var sourceRect = (RectTransform)source.transform;
            var targetRect = (RectTransform)target.transform;
            var pointer = new PointerEventData(EventSystem.current)
            {
                pointerId = -1,
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null, sourceRect.TransformPoint(sourceRect.rect.center))
            };
            ExecuteEvents.Execute(source.gameObject, pointer, ExecuteEvents.beginDragHandler);
            pointer.position = RectTransformUtility.WorldToScreenPoint(null, targetRect.TransformPoint(targetRect.rect.center));
            ExecuteEvents.Execute(source.gameObject, pointer, ExecuteEvents.dragHandler);
            ExecuteEvents.Execute(source.gameObject, pointer, ExecuteEvents.endDragHandler);
        }

        private static RectTransform CheckAttachedLabel(LinkedConstructionLesson lesson, Button source, string text)
        {
            Assert.That(source.gameObject.activeSelf, Is.False, "The placed tag should leave the tray.");
            var labels = lesson.GetComponentsInChildren<TMP_Text>().Where(label => label.text == text).ToArray();
            Assert.That(labels, Has.Length.EqualTo(1), "Only the attached tag should display " + text + ".");
            Assert.That(labels[0].transform.parent.name, Is.EqualTo("Thẻ đã gắn " + text));
            return (RectTransform)labels[0].transform.parent;
        }

        private static void CheckHighlight(Button button, Image art, Image highlight, Image.FillMethod direction, int origin)
        {
            bool vertical = direction == Image.FillMethod.Vertical;
            var hit = (RectTransform)button.transform;
            float expectedFill = vertical ? hit.rect.height / art.rectTransform.rect.height : hit.rect.width / art.rectTransform.rect.width;
            Assert.That(button.image.color.a, Is.Zero);
            Assert.That(highlight.enabled, Is.True);
            Assert.That(highlight.raycastTarget, Is.False);
            Assert.That(highlight.sprite, Is.SameAs(art.sprite));
            Assert.That(highlight.rectTransform.rect.size, Is.EqualTo(art.rectTransform.rect.size));
            Assert.That(highlight.fillMethod, Is.EqualTo(direction));
            Assert.That(highlight.fillOrigin, Is.EqualTo(origin));
            Assert.That(highlight.fillAmount, Is.EqualTo(expectedFill).Within(.001f));
            Shader palette = Resources.Load<Shader>("LinkedConstruction/CorrectHighlight");
            Assert.That(palette, Is.Not.Null);
            Assert.That(highlight.material.shader, Is.SameAs(palette));
            Assert.That(highlight.color, Is.EqualTo(Color.white));
        }

        [Test]
        public void CorrectPaletteRendersTheReferenceGreenAndPreservesInkAndTransparency()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Requires a graphics device for pixel readback.");
            var palette = Resources.Load<Shader>("LinkedConstruction/CorrectHighlight");
            Assert.That(palette, Is.Not.Null);
            Assert.That(palette.isSupported, Is.True);
            var material = new Material(palette);
            var source = new Texture2D(3, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var output = new Texture2D(3, 1, TextureFormat.RGBA32, false);
            var target = RenderTexture.GetTemporary(3, 1, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previousTarget = RenderTexture.active;
            bool previousSrgb = GL.sRGBWrite;
            try
            {
                var ink = new Color32(32, 35, 38, 255);
                source.SetPixels32(new[] { new Color32(255, 211, 55, 255), ink, new Color32(255, 211, 55, 0) });
                source.Apply();
                material.mainTexture = source;
                RenderTexture.active = target;
                GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;
                GL.Clear(false, true, Color.clear);
                GL.PushMatrix();
                GL.LoadOrtho();
                material.SetPass(0);
                GL.Begin(GL.QUADS);
                GL.Color(Color.white);
                GL.TexCoord2(0, 0); GL.Vertex3(0, 0, 0);
                GL.TexCoord2(1, 0); GL.Vertex3(1, 0, 0);
                GL.TexCoord2(1, 1); GL.Vertex3(1, 1, 0);
                GL.TexCoord2(0, 1); GL.Vertex3(0, 1, 0);
                GL.End();
                GL.PopMatrix();
                output.ReadPixels(new Rect(0, 0, 3, 1), 0, 0);
                var pixels = output.GetPixels32();
                Assert.That(pixels[0].r, Is.EqualTo(72).Within(1));
                Assert.That(pixels[0].g, Is.EqualTo(199).Within(1));
                Assert.That(pixels[0].b, Is.EqualTo(142).Within(1));
                Assert.That(pixels[1], Is.EqualTo(ink));
                Assert.That(pixels[2].a, Is.Zero);
            }
            finally
            {
                GL.sRGBWrite = previousSrgb;
                RenderTexture.active = previousTarget;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(source);
                Object.DestroyImmediate(output);
                Object.DestroyImmediate(material);
            }
        }

        private sealed class MemoryProgress : IProgressStore
        {
            public ProgressSnapshot Load() => new();
            public void Save(ProgressSnapshot snapshot) { }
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
