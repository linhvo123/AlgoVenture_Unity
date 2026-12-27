#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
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

        [UnityTest]
        public IEnumerator TreeTraversalDemoAdaptsToResizeAndLanguage([Values("tree-dfs", "tree-bfs")] string id)
        {
            using var phone = new ReviewPhone(844, 390, 160);
            yield return SceneManager.LoadSceneAsync(LearningScene);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            var camera = CameraForCapture(entry.GetComponentInParent<Canvas>().rootCanvas, 844, 390);
            bool bilingual = GameLanguage.BilingualEnabled;
            GameLanguage.SetBilingualEnabled(true);
            bool english = GameLanguage.IsEnglish;
            try
            {
                GameLanguage.Select(false);
                yield return null;
                var open = typeof(LearningSceneEntry).GetMethod("OpenLesson", Hidden);
                var row = MainCurriculum.topics.SelectMany(topic => topic.lessons).Single(item => item.id == id);
                var launch = new LessonLaunch(id, row.title, LearningMode.Demo);
                var content = (RectTransform)open.Invoke(entry, new object[] { Services(new TopicAccount()), launch });
                var lesson = content.GetComponentInChildren<TreeLesson>();
                var view = (TreeLessonView)LessonMember.Get(lesson, "_view");
                var label = (TMP_Text)LessonMember.Get(view, "_outputName");
                yield return null;
                Verify(844, 390, "Kết quả");
                WriteCapture(camera, $"landscape-{id}-vi");

                // Change the available space on the existing lesson without restarting the demo.
                content.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 390 / view.CanvasScale);
                content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 844 / view.CanvasScale);
                yield return null;
                GameLanguage.Select(true);
                Verify(390, 844, "Result");
                content.sizeDelta = Vector2.zero;
                yield return null;
                Verify(844, 390, "Result");
                WriteCapture(camera, $"landscape-{id}-en");

                void Verify(int width, int height, string caption)
                {
                    Assert.That((float)LessonMember.Get(view, "_width"), Is.EqualTo(width).Within(.1f));
                    Assert.That((float)LessonMember.Get(view, "_height"), Is.EqualTo(height).Within(.1f));
                    Assert.That(label.textPreprocessor.PreprocessText(label.text), Is.EqualTo(caption));
                    Assert.That(CheckTreeGeometry(view, $"{id} {width}x{height} {caption}"), Is.Positive);
                }
            }
            finally
            {
                GameLanguage.Select(english);
                GameLanguage.SetBilingualEnabled(bilingual);
                DisposeCapture(camera);
            }
        }

        [UnityTest]
        public IEnumerator TreeBasicsDropsShrinkOnlyTheTag([Values(false, true)] bool landscape)
        {
            int width = landscape ? 844 : 1366, height = landscape ? 390 : 768;
            using var phone = landscape ? new ReviewPhone(width, height, 160) : null;
            yield return SceneManager.LoadSceneAsync(LearningScene);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            var canvas = entry.GetComponentInParent<Canvas>().rootCanvas;
            var camera = CameraForCapture(canvas, width, height);
            bool bilingual = GameLanguage.BilingualEnabled;
            GameLanguage.SetBilingualEnabled(true);
            bool english = GameLanguage.IsEnglish;
            try
            {
                GameLanguage.Select(!landscape);
                yield return null;
                var launch = new LessonLaunch("tree-basics", "Tree Basics", LearningMode.Challenge, bubbleLevel: 1);
                var root = (RectTransform)typeof(LearningSceneEntry).GetMethod("OpenLesson", Hidden)
                    .Invoke(entry, new object[] { Services(new TopicAccount()), launch });
                yield return null;
                var lesson = root.GetComponentInChildren<TreeLesson>();
                typeof(TreeLesson).GetMethod("OnApplicationFocus", Hidden).Invoke(lesson, new object[] { true });
                var view = (TreeLessonView)LessonMember.Get(lesson, "_view");
                var slots = (int[])LessonMember.Get(view, "_visibleSlots");
                var positions = new Dictionary<int, Vector2>((Dictionary<int, Vector2>)LessonMember.Get(view, "_points"));
                var controls = (IList)LessonMember.Get(view, "_nodePool");
                var ghost = (TreeNodeDisc)LessonMember.Get(view, "_ghost");
                var items = (Dictionary<int, (Vector2 point, CanvasGroup art)>)LessonMember.Get(view, "_supplyItems");
                float diameter = (float)LessonMember.Get(view, "_nodeSize");
                var renderMotion = typeof(TreeLesson).GetMethod("RenderMotion", Hidden);
                var land = typeof(TreeLesson).GetMethod("Land", Hidden);

                WriteCapture(camera, $"tree-tags-{width}");
                var outside = new PointerEventData(EventSystem.current)
                {
                    pointerId = 1, position = new Vector2(10, 10),
                    pointerPressRaycast = new RaycastResult { module = canvas.GetComponent<UnityEngine.UI.GraphicRaycaster>() }
                };
                Assert.That(lesson.BeginDrag(0, true, outside), Is.True);
                lesson.Drop(outside);
                view.UpdateSupplyMotion(.09f);
                Assert.That(ghost.gameObject.activeSelf, Is.True);
                Assert.That(items[0].art.alpha, Is.Zero);
                view.UpdateSupplyMotion(.12f);
                Assert.That(ghost.gameObject.activeSelf, Is.False);
                Assert.That(items[0].art.alpha, Is.EqualTo(1));
                Assert.That(LessonMember.Get(lesson, "_move"), Is.Null);
                // Sai vị trí trước, sau đó đặt ba nhãn ở gốc và hai nhãn trên cùng một lá.
                Drop(0, 3, false);
                Drop(0, 0, true);
                Drop(2, 0, true);
                Drop(4, 0, true);
                Drop(1, 3, true);
                Drop(3, 3, true);
                Drop(5, 2, true);
                Assert.That(items, Is.Empty);
                WriteCapture(camera, $"tree-labels-{width}");
                view.Wave((TreeLessonRound)LessonMember.Get(lesson, "_state"), .15f);
                CheckNodes();

                void Drop(int item, int slot, bool accepted)
                {
                    var face = (TreeNodeDisc)LessonMember.Get(controls[System.Array.IndexOf(slots, slot)], "Face");
                    var pointer = new PointerEventData(EventSystem.current)
                    {
                        pointerId = 1,
                        position = RectTransformUtility.WorldToScreenPoint(camera, items[item].art.transform.position),
                        pointerPressRaycast = new RaycastResult { module = canvas.GetComponent<UnityEngine.UI.GraphicRaycaster>() }
                    };
                    Assert.That(lesson.BeginDrag(item, true, pointer), Is.True);
                    pointer.position = RectTransformUtility.WorldToScreenPoint(camera, face.transform.position);
                    lesson.Drag(pointer);
                    CheckNodes();
                    lesson.Drop(pointer);
                    Assert.That(LessonMember.Get(lesson, "_accepted"), Is.EqualTo(accepted), $"tag {item} → {slot}");
                    Assert.That(ghost.rectTransform.localScale.x, Is.EqualTo(1));
                    LessonMember.Set(lesson, "_motion", .5f);
                    renderMotion.Invoke(lesson, null);
                    if (accepted)
                    {
                        Assert.That(ghost.rectTransform.localScale.x, Is.InRange(.35f, .99f));
                        Assert.That(-ghost.rectTransform.anchoredPosition.y, Is.GreaterThan(positions[slot].y));
                        if (items.Count > 1)
                        {
                            var other = items.First(pair => pair.Key != item).Value;
                            Assert.That(((RectTransform)other.art.transform).anchoredPosition.x, Is.Not.EqualTo(other.point.x));
                        }
                    }
                    else Assert.That(ghost.rectTransform.localScale.x, Is.EqualTo(1));
                    CheckNodes();
                    LessonMember.Set(lesson, "_motion", .95f);
                    renderMotion.Invoke(lesson, null);
                    land.Invoke(lesson, null);
                    Assert.That(items.ContainsKey(item), Is.EqualTo(!accepted));
                    Assert.That(ghost.gameObject.activeSelf, Is.False);
                    CheckNodes();
                }

                void CheckNodes()
                {
                    foreach (int slot in slots)
                    {
                        var control = controls[System.Array.IndexOf(slots, slot)];
                        var rect = ((TreeNodeDisc)LessonMember.Get(control, "Face")).rectTransform;
                        Assert.That(rect.rect.width * rect.localScale.x, Is.EqualTo(diameter).Within(.01f));
                        Assert.That(rect.anchoredPosition, Is.EqualTo(new Vector2(positions[slot].x, -positions[slot].y)));
                    }
                }
            }
            finally
            {
                GameLanguage.Select(english);
                GameLanguage.SetBilingualEnabled(bilingual);
                DisposeCapture(camera);
            }
        }

        private static StreamWriter TreeGeometryReport(string screen)
        {
            string path = System.Environment.GetEnvironmentVariable("ALGOVENTURE_REVIEW_CAPTURES");
            if (string.IsNullOrEmpty(path)) return null;
            Directory.CreateDirectory(path);
            var report = new StreamWriter(Path.Combine(path, $"tree-{screen}.tsv"));
            report.WriteLine("Frame\tSlot\tX\tY\tDiameter\tHit");
            return report;
        }

        private static IEnumerator AuditTreeBranches(int width, int height, int dpi, string screen)
        {
            using var phone = dpi > 0 ? new ReviewPhone(width, height, dpi) : null;
            using var report = TreeGeometryReport(screen);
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
                    CheckTreeRound(lesson, view, capture, camera, report);

                    if (row.id == "bst-delete" && stage == 2)
                    {
                        account.LastIssued.Rounds[stage] = SparseDeletion();
                        typeof(TreeLesson).GetMethod("BeginRound", Hidden).Invoke(lesson, new object[] { stage, true });
                        WriteCapture(camera, $"{screen}-bst-delete-sparse");
                        CheckTreeRound(lesson, view, $"{screen}-bst-delete-sparse", camera, report);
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
                    CheckTreeGeometry(demoView, $"{screen}-{row.id}-demo-{i + 1}", report);
                    finishStep.Invoke(demoLesson, null);
                    int nodes = CheckTreeGeometry(demoView, $"{screen}-{row.id}-demo-{i + 1}-complete", report);
                    if (nodes <= mostNodes) continue;
                    mostNodes = nodes;
                    WriteCapture(camera, $"{screen}-{row.id}-demo");
                }
                demoContent.gameObject.SetActive(false);
                Object.Destroy(demoContent.gameObject);
            }
            DisposeCapture(camera);
        }

        private static void CheckTreeRound(TreeLesson lesson, TreeLessonView view, string context, Camera camera, TextWriter report)
        {
            var state = (TreeLessonRound)LessonMember.Get(lesson, "_state");
            var render = typeof(TreeLesson).GetMethod("Render", Hidden);
            float diameter = (float)LessonMember.Get(view, "_nodeSize");
            int step = 0;
            int mostNodes = CheckTreeGeometry(view, context, report);
            while (!state.Finished)
            {
                Assert.That(step++, Is.LessThan(100), context);
                Assert.That(state.TryApply(state.Expected), Is.True, context);
                render.Invoke(lesson, null);
                Assert.That((float)LessonMember.Get(view, "_nodeSize"), Is.EqualTo(diameter).Within(.1f),
                    $"{context}, diameter at step {step}");
                int visible = CheckTreeGeometry(view, $"{context}, step {step}", report);
                if (visible <= mostNodes) continue;
                mostNodes = visible;
                WriteCapture(camera, context + "-expanded");
            }
        }

        private static int CheckTreeGeometry(TreeLessonView view, string context, TextWriter report = null)
        {
            var points = (Dictionary<int, Vector2>)LessonMember.Get(view, "_points");
            var slots = (int[])LessonMember.Get(view, "_visibleSlots");
            float size = (float)LessonMember.Get(view, "_nodeSize");
            var lesson = (TreeLesson)LessonMember.Get(view, "_lesson");
            if (lesson.Traversal && !(bool)LessonMember.Get(view, "_demo"))
            {
                Assert.That((float)LessonMember.Get(view, "_pendingSize"), Is.LessThan(size), context);
                Assert.That((float)LessonMember.Get(view, "_railSize"), Is.LessThan(size), context);
            }
            float width = (float)LessonMember.Get(view, "_width");
            float height = (float)LessonMember.Get(view, "_height");
            var visible = new HashSet<int>(slots);
            for (int i = 0; i < slots.Length; i++)
            {
                int slot = slots[i], parent = BinaryTreeSlots.Parent(slot);
                Vector2 point = points[slot];
                Assert.That(point.x, Is.InRange(size / 2 - .1f, width - size / 2 + .1f), context);
                Assert.That(point.y, Is.InRange(size / 2 - .1f, height - size / 2 + .1f), context);
                int hit = view.SlotAt(point);
                Assert.That(hit, Is.EqualTo(slot), $"{context}, center of node {slot}");
                report?.WriteLine(System.FormattableString.Invariant($"{context}\t{slot}\t{point.x:R}\t{point.y:R}\t{size:R}\t{hit}"));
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
                if (i > 0)
                {
                    var previous = points[slots[i - 1]];
                    if (previous.y == point.y && point.x - previous.x > size + 1)
                    {
                        var middle = (point + previous) / 2;
                        int expected = -1;
                        if (UnityEngine.Device.Application.isMobilePlatform)
                        {
                            // Trên màn hình thấp, vùng chạm mở rộng của nút cha có thể phủ giữa hai nút con.
                            var controls = (IList)LessonMember.Get(view, "_nodePool");
                            for (int j = 0; j < slots.Length; j++)
                            {
                                var face = (TreeNodeDisc)LessonMember.Get(controls[j], "Face");
                                float half = size / 2 - face.raycastPadding.x;
                                Vector2 delta = middle - points[slots[j]];
                                if (Mathf.Abs(delta.x) > half || Mathf.Abs(delta.y) > half) continue;
                                Assert.That(expected, Is.EqualTo(-1), $"{context}, overlapping targets before {slot}");
                                expected = slots[j];
                            }
                        }
                        Assert.That(view.SlotAt(middle), Is.EqualTo(expected), $"{context}, gap before {slot}");
                    }
                }
            }
            if (slots.Length > 0)
            {
                int left = slots.OrderBy(s => points[s].x).First();
                Assert.That(view.SlotAt(points[left] + Vector2.left * (size / 2 - .1f)), Is.EqualTo(left), context);
                Assert.That(view.SlotAt(points[left] + Vector2.left * (Mathf.Max(size, 48) / 2 + .1f)), Is.EqualTo(-1), context);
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
