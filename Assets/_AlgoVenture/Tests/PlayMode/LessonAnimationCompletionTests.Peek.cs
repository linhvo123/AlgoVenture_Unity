using System.Collections;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed partial class LessonAnimationCompletionTests
    {
        [UnityTest]
        public IEnumerator PeekRevealsOneStationaryCardAndOnlyTheRemoveButtonTakesItOut()
        {
            foreach (var lesson in new[] { CollectionOperation.Peek, CollectionOperation.PeekFront })
            {
                bool queue = CollectionExercise.IsQueue(lesson);
                yield return Open(CollectionExercise.LessonId(lesson), "CollectionLesson");
                var state = Read<CollectionExercise>("_state");
                var deck = Read<int[]>("_deck");
                var buttons = _lesson.GetComponentsInChildren<Button>();
                var peek = buttons.Single(button => button.name == "PEEK");
                var take = buttons.Single(button => button.name == (queue ? "DEQUEUE" : "POP"));
                var images = _lesson.GetComponentsInChildren<Image>(true);
                string prefix = queue ? "Queue card " : "Stack card ";
                var cards = Enumerable.Range(0, deck.Length).Select(id => images.Single(image => image.name == prefix + id)).ToArray();
                var numbers = cards.Select(card => card.GetComponentInChildren<TextMeshProUGUI>()).ToArray();
                var ghost = images.Single(image => image.name == "Moving card");
                var click = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };

                for (int step = 0; step < deck.Length; step++)
                {
                    int current = queue ? step : deck.Length - 1 - step;
                    Assert.That(state.ReadIndex, Is.EqualTo(current));
                    Assert.That(state.Count, Is.EqualTo(deck.Length - step));
                    Assert.That(peek.IsInteractable(), Is.True);
                    Assert.That(take.IsInteractable(), Is.False);
                    take.OnPointerClick(click);
                    Assert.That(state.Steps, Is.EqualTo(2 * step));
                    for (int i = 0; i < deck.Length; i++)
                        Assert.That(numbers[i].text, Is.EqualTo(state.ContainsCard(i) ? "?" : deck[i].ToString()));

                    var rect = cards[current].rectTransform;
                    var original = rect.TransformPoint(rect.rect.center);
                    peek.OnPointerClick(click);
                    RenderMotionAt(.6f);
                    Assert.That(state.Count, Is.EqualTo(deck.Length - step));
                    Assert.That(Vector3.Distance(rect.TransformPoint(rect.rect.center), original), Is.LessThan(.05f));
                    Assert.That(numbers[current].text, Is.EqualTo(deck[current].ToString()));
                    Assert.That(ghost.gameObject.activeInHierarchy, Is.False);
                    Assert.That(_account.Submissions, Is.Zero);
                    RenderMotionAt(1);
                    Assert.That(peek.IsInteractable(), Is.False);
                    Assert.That(take.IsInteractable(), Is.True);

                    take.OnPointerClick(click);
                    RenderMotionAt(.5f);
                    Assert.That(ghost.gameObject.activeInHierarchy, Is.True);
                    Assert.That(ghost.GetComponentInChildren<TextMeshProUGUI>().text, Is.EqualTo(deck[current].ToString()));
                    Assert.That(Vector3.Distance(ghost.rectTransform.TransformPoint(ghost.rectTransform.rect.center), original), Is.GreaterThan(1));
                    RenderMotionAt(1);
                    Assert.That(ghost.gameObject.activeInHierarchy, Is.False);
                    Assert.That(state.Finished, Is.EqualTo(step + 1 == deck.Length));
                }
                Assert.That(state.Count, Is.Zero);
                Assert.That(state.Steps, Is.EqualTo(2 * deck.Length));
                AssertProof(state.CopyActions());
                yield return Leave();
            }
        }

        private void RenderMotionAt(float progress)
        {
            Set("_motion", progress);
            // A real frame delta could advance past the selected pose on a slow runner.
            Call("Tick", 0f);
        }

        [UnityTest]
        public IEnumerator PeekDemoRewindsTheLastRemovalAndConcealsTheCardAgainBeforeItsReveal()
        {
            foreach (var lesson in new[] { CollectionOperation.Peek, CollectionOperation.PeekFront })
            {
                yield return Open(CollectionExercise.LessonId(lesson), "CollectionLesson", mode: LearningMode.Demo);
                var deck = Read<int[]>("_deck");
                var buttons = _lesson.GetComponentsInChildren<Button>();
                var next = buttons.Single(button => button.name == "Next step");
                var previous = buttons.Single(button => button.name == "Previous step");
                bool queue = CollectionExercise.IsQueue(lesson);
                int last = queue ? deck.Length - 1 : 0;
                var labels = _lesson.GetComponentsInChildren<TextMeshProUGUI>();
                var number = labels.Single(label => label.transform.parent.name == (queue ? "Queue card " : "Stack card ") + last);
                var notice = labels.Single(label => label.name == "Lesson instruction");

                for (int i = 1; i < CollectionLessonView.DemoIntroCount; i++)
                    next.onClick.Invoke();
                Assert.That(Read<CollectionExercise>("_state").Steps, Is.Zero);

                for (int i = 0; i < deck.Length * 2; i++)
                {
                    next.onClick.Invoke();
                    RenderMotionAt(1);
                }
                Assert.That(Read<CollectionExercise>("_state").Count, Is.Zero);
                Assert.That(notice.text, Does.Contain("rỗng"));
                previous.onClick.Invoke();
                Assert.That(Read<CollectionExercise>("_state").Count, Is.EqualTo(1));
                Assert.That(number.text, Is.EqualTo(deck[last].ToString()));
                previous.onClick.Invoke();
                Assert.That(number.text, Is.EqualTo("?"));
                Assert.That(notice.text, Does.Not.Contain(deck[last].ToString()));
                Assert.That(_account.Submissions, Is.Zero);
            }
        }
    }
}
