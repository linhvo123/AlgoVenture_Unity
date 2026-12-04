#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    public sealed partial class AdaptivePracticeSceneTests
    {
        private System.Action _cleanupDijkstraInputTest;

        [UnityTest]
        public IEnumerator DijkstraNumberLineWithMouse([Values(0, 1, 2)] int level) => PlayDijkstra(level, touch: false);

        [UnityTest]
        public IEnumerator DijkstraNumberLineWithTouch([Values(0, 1, 2)] int level) => PlayDijkstra(level, touch: true);

        [UnityTest]
        public IEnumerator DijkstraNumberLineOnNarrowPortrait() => PlayDijkstra(0, touch: true, narrowPortrait: true);

        [UnityTest]
        public IEnumerator DijkstraNumberLineOnCompactLandscape() => PlayDijkstra(1, touch: true, compactLandscape: true);

        [UnityTest]
        public IEnumerator DijkstraMistakeFlashesBeforeSharedDeadlineResult() => PlayDijkstra(0, touch: true, expireOnDrop: true);

        [UnityTest]
        public IEnumerator DijkstraCelebratesTiedPathOnPortraitTouch() => PlayDijkstra(2, touch: true, tiedPath: true);

        private IEnumerator PlayDijkstra(int level, bool touch, bool expireOnDrop = false, bool tiedPath = false,
            bool narrowPortrait = false, bool compactLandscape = false)
        {
            var (width, height) = touch ? level switch { 0 => (390, 844), 1 => (844, 390), _ => (640, 360) } : (1440, 810);
            if (tiedPath) (width, height) = (390, 844);
            if (narrowPortrait) (width, height) = (320, 568);
            if (compactLandscape) (width, height) = (480, 320);
            var phone = touch ? new ReviewPhone(width, height, 160) : null;
            _cleanupDijkstraInputTest = () => phone?.Dispose();
            yield return SceneManager.LoadSceneAsync(LearningScene);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            var canvas = entry.GetComponentInParent<Canvas>().rootCanvas;
            var camera = CameraForCapture(canvas, width, height);
            var account = new TopicAccount();
            if (tiedPath)
                account.GraphEdges = GraphLessonData.Challenge(GraphLessonKind.Dijkstra, level).Edges.Select(edge =>
                    new IssuedGraphEdge { From = edge.From - 'A', To = edge.To - 'A', Weight = edge.Id == "EG" ? 2 : edge.Weight })
                    .ToArray();
            var services = Services(account);
            services.Progress.SetSoundEnabled(true);
            services.SelectLesson("dijkstra", "Dijkstra", LearningMode.Challenge, bubbleLevel: level);
            entry.Initialize(services);
            yield return null;
            yield return null;
            var lesson = entry.GetComponentInChildren<GraphLesson>();
            Assert.That(lesson, Is.Not.Null);
            typeof(GraphLesson).GetMethod("OnApplicationFocus", Hidden).Invoke(lesson, new object[] { true });
            var round = (GraphChallengeRound)LessonMember.Get(lesson, "_round");
            Assert.That(round.Dijkstra.Board.Edges.Count, Is.EqualTo(account.LastIssued.Graph.Edges.Length));
            Assert.That(account.LastIssued.Graph.DijkstraTraceBack, Is.False);
            var model = round.Dijkstra;
            Assert.That(model.Board.Edges.Select(edge => edge.Weight), Is.All.InRange(1, 9));
            var sound = lesson.GetComponent<AudioSource>();
            var retry = Resources.Load<Sprite>("Bubble/tile-retry");
            Assert.That(retry, Is.Not.Null);
            string capture = $"dijkstra-{(touch ? "touch" : "mouse")}-{level + 1}" + (tiedPath ? "-tied-portrait" : "");
            if (narrowPortrait) capture += "-narrow-portrait";
            if (compactLandscape) capture += "-compact-landscape";
            var settings = InputSystem.settings;
            var background = settings.backgroundBehavior;
            var editorFocus = settings.editorInputBehaviorInPlayMode;
            var updateMode = settings.updateMode;
            bool runInBackground = Application.runInBackground;
            bool wasEnglish = GameLanguage.IsEnglish;
            Mouse mouse = null;
            Touchscreen touchscreen = null;
            int touchId = 0;
            bool triedErrors = false, keptDistance = false, triedWrongUpdate = false, usedTwoDigitDistance = false;
            bool selectedWrappedCell = false;
            _cleanupDijkstraInputTest = () =>
            {
                if (mouse != null) InputSystem.RemoveDevice(mouse);
                if (touchscreen != null) InputSystem.RemoveDevice(touchscreen);
                settings.updateMode = updateMode;
                settings.editorInputBehaviorInPlayMode = editorFocus;
                settings.backgroundBehavior = background;
                Application.runInBackground = runInBackground;
                if (tiedPath) GameLanguage.Select(wasEnglish);
                canvas.worldCamera = null;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                DisposeCapture(camera);
                phone?.Dispose();
            };
            try
            {
                Application.runInBackground = true;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
                if (touch) touchscreen = InputSystem.AddDevice<Touchscreen>();
                else mouse = InputSystem.AddDevice<Mouse>();
                if (tiedPath) GameLanguage.Select(false);
                AssertWeightLabels();
                sound.Stop();
                yield return Tap(RectNamed("Vertex G"));
                Assert.That(round.Mistakes, Is.EqualTo(1));
                Assert.That(((GraphFrame)LessonMember.Get(lesson, "_frame")).Rejected, Is.EqualTo('G'));
                Assert.That(sound.isPlaying, Is.True, "A wrong vertex plays the retry sound.");
                yield return new WaitForSecondsRealtime(1.2f);
                Rect boardBeforeFinish = default;
                for (int turn = 0; !model.Finished && turn < model.Board.Vertices.Count; turn++)
                {
                    char next = model.Distance.Where(pair => !model.Settled.Contains(pair.Key))
                        .OrderBy(pair => pair.Value).ThenByDescending(pair => pair.Key).First().Key;
                    var beforeSettle = model.Distance.ToArray();
                    if (next == 'G') boardBeforeFinish = ScreenBounds(RectNamed("Graph board"), camera);
                    yield return Tap(RectNamed("Vertex " + next));
                    Assert.That(model.Current, Is.EqualTo(next), capture);
                    Assert.That(model.Distance, Is.EquivalentTo(beforeSettle), "Settling leaves the tentative distances for the player to work out.");
                    for (int edgeCount = 0; model.PendingEdges.Count > 0; edgeCount++)
                    {
                        Assert.That(edgeCount, Is.LessThan(model.Board.Edges.Count));
                        var pending = model.PendingEdges.OrderByDescending(edge => edge.Weight).First();
                        var edge = model.PendingTo(pending.Other(model.Current)).Value;
                        var beforeReview = model.Distance.ToArray();
                        yield return Tap(RectNamed("Weight " + pending.Id));
                        var update = RectNamed("Update distance").GetComponent<Button>();
                        var keep = RectNamed("Keep distance").GetComponent<Button>();
                        Assert.That(update.IsInteractable() || keep.IsInteractable(), Is.False, "Select a distance before confirming.");
                        AssertBounds();
                        if (!triedErrors)
                        {
                            var token = RectNamed("Distance token").GetComponent<Image>();
                            yield return DragTo(null);
                            Assert.That(update.IsInteractable(), Is.False, "An outside drop cancels the move.");
                            Assert.That(round.Mistakes, Is.EqualTo(1));
                            sound.Stop();
                            if (expireOnDrop) round.Session.Elapsed = round.Session.TimeLimit * .9f;
                            if (expireOnDrop) yield return DragTo(edge.Candidate - 1);
                            else yield return Tap(RectNamed("Distance cell " + (edge.Candidate - 1)));
                            Assert.That(round.Mistakes, Is.EqualTo(2), "One error is recorded on release.");
                            Assert.That(token.sprite, Is.SameAs(retry));
                            Assert.That(sound.isPlaying, Is.True, "The incorrect drop plays the retry sound.");
                            if (expireOnDrop)
                            {
                                Assert.That(round.Session.TimedOut, Is.True);
                                Assert.That(round.Session.Remaining, Is.Zero);
                                Assert.That(account.Attempts.Values.Single().Log.Events.Last().Kind, Is.EqualTo("timed_out"));
                                yield return new WaitForSecondsRealtime(.4f);
                                Assert.That(token.gameObject.activeInHierarchy, Is.False);
                                Assert.That(account.QueuedCompletions, Is.Zero);
                                yield break;
                            }
                            WriteCapture(camera, capture + "-wrong-drop");
                            yield return Tap((RectTransform)(edge.Improves ? update : keep).transform);
                            Assert.That(round.Mistakes, Is.EqualTo(2));
                            Assert.That(update.IsInteractable() || keep.IsInteractable(), Is.False);
                            Assert.That(model.Distance, Is.EquivalentTo(beforeReview), "An incorrect landing cannot change the distance.");
                            Assert.That(model.PendingTo(edge.To).HasValue, Is.True);
                            yield return new WaitForSecondsRealtime(.32f);
                            Assert.That(token.sprite, Is.Not.SameAs(retry));
                            Assert.That(token.GetComponentInChildren<TMP_Text>().text, Is.EqualTo(edge.Base.ToString()));
                        }
                        bool tapDistance = !triedErrors || edgeCount % 2 == 0;
                        if (narrowPortrait && edge.Weight >= 7) tapDistance = false;
                        if (tapDistance) yield return Tap(RectNamed("Distance cell " + edge.Candidate));
                        else yield return DragTo(edge.Candidate);
                        selectedWrappedCell |= edge.Weight >= 7;
                        usedTwoDigitDistance |= edge.Candidate >= 10;
                        Assert.That(RectNamed("Distance token").GetComponentInChildren<TMP_Text>().text, Is.EqualTo(edge.Candidate.ToString()));
                        Assert.That(model.Distance, Is.EquivalentTo(beforeReview), "Selecting a distance is a preview until confirmed.");
                        if (!triedErrors || level == 0 && !edge.Improves && !triedWrongUpdate)
                        {
                            if (!triedErrors) WriteCapture(camera, capture);
                            var wrong = edge.Improves ? keep : update;
                            int mistakes = round.Mistakes;
                            sound.Stop();
                            yield return Tap((RectTransform)wrong.transform);
                            Assert.That(round.Mistakes, Is.EqualTo(mistakes + 1));
                            Assert.That(wrong.image.sprite, Is.SameAs(retry));
                            Assert.That(sound.isPlaying, Is.True, "The wrong comparison plays the retry sound.");
                            if (!triedErrors) WriteCapture(camera, capture + "-wrong-comparison");
                            Assert.That(model.Distance, Is.EquivalentTo(beforeReview), "The wrong comparison cannot change the distance.");
                            Assert.That(model.PendingTo(edge.To).HasValue, Is.True);
                            yield return new WaitForSecondsRealtime(.32f);
                            Assert.That(wrong.image.sprite, Is.Not.SameAs(retry));
                            Assert.That(RectNamed("Distance token").GetComponentInChildren<TMP_Text>().text,
                                Is.EqualTo(edge.Candidate.ToString()), "The correct landing is available for retry.");
                            triedErrors = true;
                            triedWrongUpdate |= !edge.Improves;
                        }
                        if (!edge.Improves && !keptDistance) WriteCapture(camera, capture + "-keep");
                        yield return Tap((RectTransform)(edge.Improves ? update : keep).transform);
                        Assert.That(model.PendingTo(edge.To).HasValue, Is.False, capture + " / " + pending.Id);
                        Assert.That(model.Distance[edge.To], Is.EqualTo(edge.Improves ? edge.Candidate : edge.Old.Value));
                        keptDistance |= !edge.Improves;
                    }
                }
                Assert.That(model.Finished && triedErrors, Is.True, capture);
                if (narrowPortrait || tiedPath) Assert.That(selectedWrappedCell, Is.True, "Exercise the second row.");
                if (level == 0) Assert.That(keptDistance && triedWrongUpdate && usedTwoDigitDistance, Is.True);
                Assert.That(round.Session.Won, Is.True, "Settling G finishes the round immediately.");
                if (level == 2)
                {
                    Assert.That(account.QueuedCompletions, Is.EqualTo(1));
                    float finishedAt = round.Session.Elapsed;
                    yield return AssertWinningAnimation(boardBeforeFinish);
                    Assert.That(round.Session.Elapsed, Is.EqualTo(finishedAt));
                    Assert.That(account.QueuedCompletions, Is.EqualTo(1));
                }
                var log = account.Attempts.Values.Single().Log;
                Assert.That(log.InputSnapshot["dijkstraTraceBack"].ToObject<bool>(), Is.False);
                var actions = log.Events.Where(input => input.Kind == "action").ToArray();
                Assert.That(actions.Last().Action, Is.EqualTo("settle"));
                Assert.That(actions.Last().Index, Is.EqualTo('G' - 'A'));
                Assert.That(actions.Any(input => input.Action == "trace-parent"), Is.False);
                Assert.That(actions.Where(input => input.Action == "settle" && input.ClientOutcome == "accepted").Select(input => input.Index),
                    Is.EqualTo(model.CopyActions().Select(input => (int?)input.Index)));
                Assert.That(actions.Count(input => input.ClientOutcome == "rejected"), Is.EqualTo(round.Mistakes));
            }
            finally { RestoreDijkstraInputTest(); }

            RectTransform RectNamed(string name) => lesson.GetComponentsInChildren<RectTransform>()
                .SingleOrDefault(rect => rect.name == name) ?? throw new AssertionException("Missing active UI control " + name);

            Vector2 CenterOf(RectTransform rect)
            {
                Canvas.ForceUpdateCanvases();
                return ScreenBounds(rect, camera).center;
            }

            IEnumerator Send(Vector2 position, TouchPhase phase)
            {
                if (touch)
                {
                    if (phase == TouchPhase.Began) touchId++;
                    InputSystem.QueueStateEvent(touchscreen, new TouchState { touchId = touchId, position = position,
                        phase = phase, pressure = phase == TouchPhase.Ended ? 0 : 1 });
                }
                else
                {
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = position }
                        .WithButton(MouseButton.Left, phase != TouchPhase.Ended));
                }
                InputSystem.Update();
                if (phase == TouchPhase.Began)
                {
                    var devicePosition = touch ? touchscreen.primaryTouch.position.ReadValue() : mouse.position.ReadValue();
                    Assert.That(Vector2.Distance(devicePosition, position), Is.LessThan(.1f), capture + " / queued device position");
                }
                yield return null;
                yield return null;
            }

            IEnumerator Tap(RectTransform control)
            {
                Vector2 point = Vector2Int.RoundToInt(CenterOf(control));
                var hits = new List<RaycastResult>();
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
                Assert.That(hits.FirstOrDefault().gameObject, Is.EqualTo(control.gameObject),
                    $"{capture} / raycast {control.name} at {point}");
                yield return Send(point, TouchPhase.Began);
                yield return Send(point, TouchPhase.Ended);
            }

            IEnumerator DragTo(int? distance)
            {
                Vector2 start = CenterOf(RectNamed("Distance token"));
                Rect lane = ScreenBounds(RectNamed("Distance scale"), camera);
                yield return Send(start, TouchPhase.Began);
                yield return Send(start + Vector2.right * 18, TouchPhase.Moved);
                if (!distance.HasValue)
                {
                    yield return Send(new Vector2(lane.center.x, lane.yMax + 18), TouchPhase.Ended);
                    yield break;
                }
                var cellName = "Distance cell " + distance;
                if (!VisibleDistanceCells().Any(cell => cell.name == cellName))
                {
                    Vector2 edge = new Vector2(lane.xMax - 3, lane.center.y);
                    yield return Send(edge, TouchPhase.Moved);
                    float deadline = Time.realtimeSinceStartup + 2;
                    while (!VisibleDistanceCells().Any(cell => cell.name == cellName) && Time.realtimeSinceStartup < deadline)
                        yield return null;
                }
                Vector2 destination = CenterOf(RectNamed(cellName));
                yield return Send(destination, TouchPhase.Moved);
                yield return Send(destination, TouchPhase.Ended);
            }

            IEnumerable<RectTransform> VisibleDistanceCells() => RectNamed("Distance scale")
                .Cast<RectTransform>().Where(cell => cell.gameObject.activeSelf && cell.name.StartsWith("Distance cell "));

            void AssertBounds()
            {
                Canvas.ForceUpdateCanvases();
                var panelRect = RectNamed("Dijkstra number line");
                Assert.That(panelRect.Find("Edge calculation"), Is.Null, capture);
                Assert.That(panelRect.Find("Saved distance"), Is.Null, capture);
                Rect panel = ScreenBounds(panelRect, camera);
                Rect track = ScreenBounds(RectNamed("Distance scale"), camera);
                Rect board = ScreenBounds(RectNamed("Graph board"), camera);
                Assert.That(panel.yMax - track.yMax, Is.LessThan(track.height / 4), capture);
                Assert.That(panel.yMax, Is.LessThan(board.yMin), capture);
                Assert.That(panel.xMin, Is.GreaterThanOrEqualTo(0), capture);
                Assert.That(panel.xMax, Is.LessThanOrEqualTo(width + .1f), capture);
                Assert.That(panel.yMin, Is.GreaterThanOrEqualTo(0), capture);
                Rect update = ScreenBounds(RectNamed("Update distance"), camera);
                Rect keep = ScreenBounds(RectNamed("Keep distance"), camera);
                Assert.That(panel.Contains(update.center) && panel.Contains(keep.center), Is.True, capture);
                Assert.That(update.width, Is.EqualTo(keep.width).Within(.1f), capture);
                Assert.That(update.height, Is.EqualTo(keep.height).Within(.1f), capture);
                if (!touch) return;
                var cells = VisibleDistanceCells().Select(cell => ScreenBounds(cell, camera)).ToArray();
                Assert.That(cells, Has.Length.EqualTo(10), capture);
                Assert.That(cells.Take(7).Select(cell => cell.center.y), Is.All.EqualTo(cells[0].center.y).Within(.1f), capture);
                Assert.That(cells.Skip(7).Select(cell => cell.yMax), Is.All.LessThan(cells[0].yMin), capture);
                Assert.That(cells[7].center.x, Is.EqualTo(cells[0].center.x).Within(.1f), capture);
                Assert.That(cells.Select(cell => cell.width), Is.All.GreaterThanOrEqualTo(35), capture);
            }

            IEnumerator AssertWinningAnimation(Rect before)
            {
                Canvas.ForceUpdateCanvases();
                var instruction = RectNamed("Graph instruction").GetComponent<TMP_Text>();
                instruction.ForceMeshUpdate();
                Assert.That(instruction.GetParsedText(), Is.EqualTo(GameLanguage.IsEnglish ?
                    "You found the shortest path." : "Đã tìm thấy đường đi ngắn nhất."), capture);
                Assert.That(instruction.isTextOverflowing, Is.False, capture);
                var panel = lesson.GetComponentsInChildren<RectTransform>(true).Single(rect => rect.name == "Dijkstra number line");
                Assert.That(panel.gameObject.activeInHierarchy, Is.False, capture);
                var board = RectNamed("Graph board");
                AssertWeightLabels();

                var frame = (GraphFrame)LessonMember.Get(lesson, "_frame");
                Assert.That(frame.Wave, Is.True);
                string expected = tiedPath ? "ABEG" : "ACFG";
                Assert.That(new string(frame.Path), Is.EqualTo(expected));
                var pathEdges = frame.Path.Zip(frame.Path.Skip(1), (from, to) =>
                    from < to ? string.Concat(from, to) : string.Concat(to, from)).ToArray();
                var links = model.Board.Edges.ToDictionary(edge => edge.Id,
                    edge => RectNamed("Edge " + edge.Id).GetComponent<GraphLinkGraphic>());
                var trace = lesson.GetComponentsInChildren<GraphLinkGraphic>(true)
                    .Single(link => link.name == "Active edge trace");
                var result = (LessonResultView)LessonMember.Get(LessonMember.Get(lesson, "_view"), "_result");
                var zoomFrames = new List<Rect>();
                float? pathStartY = null;
                bool drewMovingLine = false, sawPartialPath = false, capturedPath = false, capturedZoom = false;
                float deadline = Time.realtimeSinceStartup + 4;
                Assert.That(result.IsOpen, Is.False);
                while (!result.IsOpen && Time.realtimeSinceStartup < deadline)
                {
                    Rect current = ScreenBounds(board, camera);
                    bool movingLine = trace.gameObject.activeInHierarchy && IsGreen(trace) &&
                        Vector2.Distance(trace.PointAt(0), trace.PointAt(1)) > .5f;
                    drewMovingLine |= movingLine;
                    var green = pathEdges.Where(edge => IsGreen(links[edge])).ToArray();
                    if (movingLine || green.Length > 0)
                    {
                        pathStartY ??= current.center.y;
                        Assert.That(current.center.y, Is.EqualTo(pathStartY.Value).Within(.5f),
                            "The zoom settles before the green line starts.");
                    }
                    else
                    {
                        zoomFrames.Add(current);
                        if (!capturedZoom && before.center.y - current.center.y > 5)
                        {
                            capturedZoom = true;
                            WriteCapture(camera, capture + "-zoom");
                        }
                    }
                    Assert.That(green, Is.EqualTo(pathEdges.Take(green.Length)), "The green segments extend from A toward G.");
                    if (green.Length > 0 && green.Length < pathEdges.Length && !sawPartialPath)
                    {
                        sawPartialPath = true;
                        WriteCapture(camera, capture + "-path-motion");
                    }
                    if (green.Length == pathEdges.Length && !capturedPath)
                    {
                        capturedPath = true;
                        WriteCapture(camera, capture + "-path");
                    }
                    yield return null;
                }
                Rect after = ScreenBounds(board, camera);
                Assert.That(after.center.y, Is.LessThan(before.center.y - 1));
                Assert.That(zoomFrames.Any(rect => rect.center.y < before.center.y - 1 && rect.center.y > after.center.y + 1), Is.True,
                    "The graph passes through intermediate positions.");
                if (!touch)
                {
                    Assert.That(after.width, Is.GreaterThan(before.width + 1));
                    Assert.That(zoomFrames.Any(rect => rect.width > before.width + 1 && rect.width < after.width - 1), Is.True,
                        "The graph grows through intermediate sizes.");
                }
                Assert.That(after.yMin, Is.LessThan(ScreenBounds(panel, camera).yMax), capture);
                Assert.That(after.yMax, Is.LessThan(ScreenBounds(instruction.rectTransform, camera).yMin), capture);
                Assert.That(drewMovingLine && sawPartialPath, Is.True, "The green path grows before the result opens.");
                Assert.That(result.IsOpen, Is.True, "The result opens without another tap.");
                Assert.That(links.Where(link => IsGreen(link.Value)).Select(link => link.Key), Is.EquivalentTo(pathEdges));

                var overlay = (RectTransform)LessonMember.Get(result, "_overlay");
                var reveal = overlay.GetComponent<CanvasGroup>();
                Assert.That(reveal.alpha, Is.LessThan(1));
                Assert.That(reveal.interactable, Is.False);
                bool sawFade = false;
                while (reveal.alpha < 1 && Time.realtimeSinceStartup < deadline)
                {
                    if (reveal.alpha is > .12f and < .85f && !sawFade)
                    {
                        sawFade = true;
                        WriteCapture(camera, capture + "-result-fade");
                    }
                    yield return null;
                }
                Assert.That(sawFade && reveal.interactable, Is.True, "The result fades in before its buttons are enabled.");
                WriteCapture(camera, capture + "-result");

                bool IsGreen(GraphLinkGraphic link) => ((Color32)LessonMember.Get(link, "_ink")).Equals(TreeNodeDisc.Mint);
            }

            void AssertWeightLabels()
            {
                Canvas.ForceUpdateCanvases();
                var labels = lesson.GetComponentsInChildren<GraphCostBadge>()
                    .Where(badge => badge.name.StartsWith("Weight ")).ToArray();
                for (int i = 0; i < labels.Length; i++)
                for (int j = i + 1; j < labels.Length; j++)
                {
                    Rect first = ScreenBounds(labels[i].rectTransform, camera);
                    Rect second = ScreenBounds(labels[j].rectTransform, camera);
                    Assert.That(Vector2.Distance(first.center, second.center),
                        Is.GreaterThanOrEqualTo((first.width + second.width) / 2 - .5f),
                        $"{capture} / {labels[i].name} and {labels[j].name}");
                }
            }
        }

        private void RestoreDijkstraInputTest()
        {
            var cleanup = _cleanupDijkstraInputTest;
            _cleanupDijkstraInputTest = null;
            cleanup?.Invoke();
        }
    }
}
#endif
