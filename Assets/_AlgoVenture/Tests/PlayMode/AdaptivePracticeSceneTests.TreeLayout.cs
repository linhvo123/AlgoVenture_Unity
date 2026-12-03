#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AlgoVenture.Tests
{
    public sealed partial class AdaptivePracticeSceneTests
    {
        [UnityTest]
        public IEnumerator AuditTreeBranchesOnDesktop() => AuditTreeBranches(1366, 768, 0, "desktop");

        [UnityTest]
        public IEnumerator AuditTreeBranchesOnPhone() => AuditTreeBranches(1170, 2532, 460, "phone");

        [UnityTest]
        public IEnumerator AuditTreeBranchesOnSmallPhone() => AuditTreeBranches(320, 640, 160, "small");

        private static IEnumerator AuditTreeBranches(int width, int height, int dpi, string screen)
        {
            using var phone = dpi > 0 ? new ReviewPhone(width, height, dpi) : null;
            Assert.That(UnityEngine.Device.Application.isMobilePlatform, Is.EqualTo(dpi > 0));
            yield return SceneManager.LoadSceneAsync(LearningScene);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            var camera = CameraForCapture(entry.GetComponentInParent<Canvas>().rootCanvas, width, height);
            yield return null;
            var open = typeof(LearningSceneEntry).GetMethod("OpenLesson", Hidden);
            var treeLessons = MainCurriculum.topics.SelectMany(topic => topic.lessons)
                .Where(row => TreeLessonRound.TryGetLesson(row.id, out _)).ToArray();
            Assert.That(treeLessons.Length, Is.EqualTo(6));

            foreach (var row in treeLessons)
            {
                for (int stage = 0; stage < 3; stage++)
                {
                    var account = new TopicAccount();
                    var launch = new LessonLaunch(row.id, row.title, LearningMode.Challenge, bubbleLevel: stage);
                    var content = (RectTransform)open.Invoke(entry, new object[] { Services(account), launch });
                    yield return null;
                    yield return null;
                    var lesson = content.GetComponentInChildren<TreeLesson>();
                    var view = (TreeLessonView)LessonMember.Get(lesson, "_view");
                    string capture = $"{screen}-{row.id}-{stage + 1}";
                    WriteCapture(camera, capture);
                    CheckTreeRound(lesson, view, capture, camera);

                    if (row.id == "bst-delete" && stage == 2)
                    {
                        account.LastIssued.Rounds[stage] = SparseDeletion();
                        typeof(TreeLesson).GetMethod("BeginRound", Hidden).Invoke(lesson, new object[] { stage, true });
                        WriteCapture(camera, $"{screen}-bst-delete-sparse");
                        CheckTreeRound(lesson, view, $"{screen}-bst-delete-sparse", camera);
                    }

                    content.gameObject.SetActive(false);
                    Object.Destroy(content.gameObject);
                }

                var demo = new LessonLaunch(row.id, row.title, LearningMode.Demo);
                var demoContent = (RectTransform)open.Invoke(entry, new object[] { Services(new TopicAccount()), demo });
                yield return null;
                var demoLesson = demoContent.GetComponentInChildren<TreeLesson>();
                typeof(TreeLesson).GetMethod("OnApplicationFocus", Hidden).Invoke(demoLesson, new object[] { true });
                var demoView = (TreeLessonView)LessonMember.Get(demoLesson, "_view");
                var steps = (IReadOnlyList<TreeDemoStep>)LessonMember.Get(demoLesson, "_demoSteps");
                var finishStep = typeof(TreeLesson).GetMethod("FinishDemoStep", Hidden);
                int mostNodes = 0;
                for (int i = 0; i < steps.Count; i++)
                {
                    demoLesson.Step(1);
                    CheckTreeGeometry(demoView, $"{screen}-{row.id}-demo-{i + 1}");
                    finishStep.Invoke(demoLesson, null);
                    int nodes = CheckTreeGeometry(demoView, $"{screen}-{row.id}-demo-{i + 1}-complete");
                    if (nodes <= mostNodes) continue;
                    mostNodes = nodes;
                    WriteCapture(camera, $"{screen}-{row.id}-demo");
                }
                demoContent.gameObject.SetActive(false);
                Object.Destroy(demoContent.gameObject);
            }
            DisposeCapture(camera);
        }

        private static void CheckTreeRound(TreeLesson lesson, TreeLessonView view, string context, Camera camera)
        {
            var state = (TreeLessonRound)LessonMember.Get(lesson, "_state");
            var render = typeof(TreeLesson).GetMethod("Render", Hidden);
            int step = 0;
            int mostNodes = CheckTreeGeometry(view, context);
            while (!state.Finished)
            {
                Assert.That(step++, Is.LessThan(100), context);
                Assert.That(state.TryApply(state.Expected), Is.True, context);
                render.Invoke(lesson, null);
                int visible = CheckTreeGeometry(view, $"{context}, step {step}");
                if (visible <= mostNodes) continue;
                mostNodes = visible;
                WriteCapture(camera, context + "-expanded");
            }
        }

        private static int CheckTreeGeometry(TreeLessonView view, string context)
        {
            var points = (Dictionary<int, Vector2>)LessonMember.Get(view, "_points");
            var slots = (int[])LessonMember.Get(view, "_visibleSlots");
            float size = (float)LessonMember.Get(view, "_nodeSize");
            float width = (float)LessonMember.Get(view, "_width");
            var visible = new HashSet<int>(slots);
            for (int i = 0; i < slots.Length; i++)
            {
                int slot = slots[i], parent = BinaryTreeSlots.Parent(slot);
                Vector2 point = points[slot];
                Assert.That(point.x, Is.InRange(size / 2 - .1f, width - size / 2 + .1f), context);
                if (visible.Contains(parent))
                {
                    Vector2 delta = point - points[parent];
                    float side = slot == BinaryTreeSlots.Left(parent) ? -1 : 1;
                    Assert.That(delta.x * side, Is.GreaterThanOrEqualTo(size * .24f), $"{context}, branch {parent} → {slot}");
                    Assert.That(delta.y, Is.Positive, $"{context}, branch {parent} → {slot}");
                }
                for (int j = 0; j < i; j++)
                    Assert.That(Vector2.Distance(point, points[slots[j]]), Is.GreaterThanOrEqualTo(size - .1f),
                        $"{context}, nodes {slots[j]} and {slot}");
            }
            return slots.Length;
        }

        private static TreeChallengeRound SparseDeletion()
        {
            var nodes = new Dictionary<int, int>
            {
                [0] = 35, [1] = 12, [2] = 72, [4] = 26, [5] = 41,
                [9] = 19, [11] = 38, [12] = 63, [20] = 22, [25] = 55, [26] = 68
            };
            return new TreeChallengeRound { Nodes = nodes, Tasks = new[] { 41 }, LayoutSlots = nodes.Keys.ToArray() };
        }
    }
}
#endif
