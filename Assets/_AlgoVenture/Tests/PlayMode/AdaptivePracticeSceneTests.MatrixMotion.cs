#if UNITY_EDITOR
using System.Collections;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed partial class AdaptivePracticeSceneTests
    {
        [UnityTest]
        public IEnumerator LandscapeMatrixDemoShowsEveryRow([Values("matrix-spiral", "matrix-transpose")] string id)
        {
            const int width = 844, height = 390;
            using var phone = new ReviewPhone(width, height, 160);
            phone.ApplyDisplayMetrics(width, height);
            yield return SceneManager.LoadSceneAsync(LearningScene);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            var camera = CameraForCapture(entry.GetComponentInParent<Canvas>().rootCanvas, width, height);
            try
            {
                yield return null;
                var launch = new LessonLaunch(id, "Matrix", LearningMode.Demo);
                var content = (RectTransform)typeof(LearningSceneEntry).GetMethod("OpenLesson", Hidden)
                    .Invoke(entry, new object[] { Services(new TopicAccount()), launch });
                yield return null;
                Canvas.ForceUpdateCanvases();
                var lesson = content.GetComponentInChildren<MatrixLesson>();
                var view = (MatrixLessonView)LessonMember.Get(lesson, "_view");
                var scroll = (ScrollRect)LessonMember.Get(view, "_boardScroll");
                var visible = ScreenBounds(scroll.viewport, camera);
                foreach (var cell in (Button[])LessonMember.Get(view, "_cells"))
                {
                    if (!cell.gameObject.activeInHierarchy) continue;
                    var tile = ScreenBounds((RectTransform)cell.transform, camera);
                    Assert.That(tile.yMin, Is.GreaterThanOrEqualTo(visible.yMin - 1), cell.name);
                    Assert.That(tile.yMax, Is.LessThanOrEqualTo(visible.yMax + 1), cell.name);
                }
                Assert.That(scroll.vertical, Is.False, id);
            }
            finally { DisposeCapture(camera); }
        }

        [UnityTest]
        public IEnumerator MatrixTransposeEasesRejectedDropAndScrollsToLastCell()
        {
            using var phone = new ReviewPhone(320, 640, 160);
            yield return SceneManager.LoadSceneAsync(LearningScene);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            var camera = CameraForCapture(entry.GetComponentInParent<Canvas>().rootCanvas, 320, 640);
            try
            {
                yield return null;
                var launch = new LessonLaunch("matrix-transpose", "Matrix Transpose", LearningMode.Challenge, bubbleLevel: 2);
                var content = (RectTransform)typeof(LearningSceneEntry).GetMethod("OpenLesson", Hidden)
                    .Invoke(entry, new object[] { Services(new TopicAccount()), launch });
                yield return null;
                yield return null;
                Canvas.ForceUpdateCanvases();
                var lesson = content.GetComponentInChildren<MatrixLesson>();
                typeof(MatrixLesson).GetMethod("OnApplicationFocus", Hidden)?.Invoke(lesson, new object[] { true });
                var tick = typeof(MatrixLesson).GetMethod("Tick", Hidden);
                void Advance(float delta) => tick.Invoke(lesson, new object[] { delta });
                var model = (MatrixExercise)LessonMember.Get(lesson, "_round");
                var view = (MatrixLessonView)LessonMember.Get(lesson, "_view");
                var scroll = (ScrollRect)LessonMember.Get(view, "_boardScroll");
                var cards = (Button[])LessonMember.Get(view, "_cards");
                var cells = (Button[])LessonMember.Get(view, "_cells");
                var ghost = ((Image)LessonMember.Get(view, "_ghost")).rectTransform;
                Vector2 Center(Button tile) => ScreenBounds((RectTransform)tile.transform, camera).center;
                var pointer = new PointerEventData(EventSystem.current)
                {
                    pointerPressRaycast = new RaycastResult { module = content.GetComponentInParent<GraphicRaycaster>() }
                };
                MatrixTileInput DragTo(int card, Vector2 target)
                {
                    pointer.position = pointer.pressPosition = Center(cards[card]);
                    var gesture = cards[card].GetComponent<MatrixTileInput>();
                    gesture.OnBeginDrag(pointer);
                    pointer.position = target;
                    gesture.OnDrag(pointer);
                    return gesture;
                }

                var first = DragTo(0, Center(cells[1]) + Vector2.right * 8);
                var release = view.PointerPosition(pointer);
                var target = view.CellPosition(1);
                first.OnEndDrag(pointer);
                Assert.That(Vector2.Distance(ghost.localPosition, release), Is.LessThan(.1f));
                Advance(.07f);
                Assert.That(Vector2.Distance(ghost.localPosition, target), Is.GreaterThan(0).And.LessThan(Vector2.Distance(release, target)));
                Advance(.7f);
                Assert.That(ghost.gameObject.activeSelf, Is.False);
                Assert.That(model.IsCardPlaced(0), Is.False);
                Assert.That(model.StageMistakes, Is.EqualTo(1));

                var visible = ScreenBounds(scroll.viewport, camera);
                int last = model.CardCount - 1;
                var destination = cells[model.CardCell(last)];
                Assert.That(Center(destination).y, Is.LessThan(visible.yMin));
                var drag = DragTo(last, new Vector2(visible.center.x, visible.yMin + 2));
                float limit = scroll.content.rect.height - scroll.viewport.rect.height;
                Advance(.05f);
                Assert.That(scroll.content.anchoredPosition.y, Is.GreaterThan(0).And.LessThan(limit));
                for (int i = 0; i < 30; i++) Advance(.05f);
                Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(limit).Within(.1f));
                Assert.That(Vector2.Distance(ghost.localPosition, view.PointerPosition(pointer)), Is.LessThan(.1f));
                Assert.That(visible.Contains(Center(destination)), Is.True);
                pointer.position = Center(destination);
                drag.OnDrag(pointer);
                drag.OnEndDrag(pointer);
                Assert.That(model.IsCardPlaced(last), Is.True);
                Assert.That(model.StageMistakes, Is.EqualTo(1));
            }
            finally { DisposeCapture(camera); }
        }
    }
}
#endif
