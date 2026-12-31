using System;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class GraphLessonView
    {
        private readonly GraphLesson _lesson;
        private readonly BubbleLessonView _ui;
        internal int? VisibleTimeScore => _ui.VisibleTimeScore;
        private readonly Canvas _canvas;
        private readonly CanvasGroup _input;
        private readonly DemoControlsView _controls;
        private readonly RectTransform _settings;
        private readonly LessonResultView _result;
        private readonly DijkstraNumberLine _numberLine;
        private readonly TextMeshProUGUI _title, _notice, _clock;
        private readonly UnityEngine.UI.Button _back, _restart, _gear, _dfsAction;
        private readonly UnityEngine.UI.Image[] _levels;
        private readonly LessonProgressMarks _headerProgress;
        private float _width, _height;

        internal bool SettingsOpen => _settings.gameObject.activeSelf;
        internal bool ConfirmationOpen => _ui.ConfirmationOpen;
        internal float CanvasScale => _canvas.scaleFactor;
        private bool ShortLandscape => _height <= 500 && _width >= 440 && _width > _height * 1.35f;

        internal GraphLessonView(RectTransform root, ApplicationServices services, GraphLesson lesson, string lessonId,
            TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _lesson = lesson;
            _edgeLayout = new GraphEdgeLayout(lesson.Kind, _points);
            _canvas = root.GetComponentInParent<Canvas>().rootCanvas;
            _ui = new BubbleLessonView(root, heading, body, services.Audio, "Graph");
            var stage = _ui.Stage;
            _input = stage.gameObject.AddComponent<CanvasGroup>();
            _title = _ui.Text(stage, "Lesson title", lesson.IsBasics ? "Graph Basics" : lesson.IsDijkstra ? "Dijkstra" :
                lesson.DepthFirst ? "DFS" : "BFS", 30, true);
            _back = _ui.HeaderButton("Back to map", "icon-back", back);
            _gear = _ui.HeaderButton("Settings", "icon-settings", () => Settings(true));
            _restart = _ui.HeaderButton("Restart level", "icon-replay", _lesson.Restart);
            _notice = _ui.Text(stage, "Graph instruction", "", 16);
            _notice.fontWeight = FontWeight.SemiBold;
            _clock = _ui.Text(stage, "Remaining time", "", 15);
            _headerProgress = LessonProgressMarks.Create(stage, services, lessonId);
            _levels = _headerProgress.Marks;
            BuildBoard(stage);
            if (lesson.IsDijkstra)
                _numberLine = DijkstraNumberLine.Create(_ui, _lesson.ConfirmDijkstraEdge, _lesson.DijkstraTokenPlaced,
                    _lesson.CanUseDijkstraNumberLine);
            if (lesson.DepthFirst)
            {
                _dfsAction = _ui.Action(stage, "DFS path action", "Quay lui", null, lesson.DfsPathAction);
                _dfsAction.gameObject.SetActive(false);
            }

            _controls = new DemoControlsView(_ui, () => _lesson.Step(-1), _lesson.Play,
                () => _lesson.Step(1), _lesson.CycleSpeed);

            _settings = _ui.CreateSettings(services, () => Settings(false));

            _result = new LessonResultView(_ui, happy, encouraging, _lesson.Restart, null, back,
                playDifficulty: _lesson.StartChallenge);
            HideResult();
        }

        internal void Layout(Vector2 available, bool demo, int level)
        {
            _ui.FitWebStage(available, CanvasScale);
            _width = _ui.Stage.rect.width;
            _height = _ui.Stage.rect.height;
            bool narrow = _width <= 650, shortScreen = _height <= 500;
            _result.Layout();
            float header;
            float captionBottom = 0;
            _headerProgress.Render(demo, level);
            _clock.gameObject.SetActive(!demo);
            if (_lesson.IsDijkstra) _clock.textWrappingMode = TextWrappingModes.Normal;
            _controls.SetVisible(demo);
            if (demo)
            {
                header = _ui.LayoutLessonHeader(_title, _back, _restart, _gear);
                float captionWidth = Mathf.Min(900, _width - 28);
                captionBottom = _ui.LayoutLessonCopy(_notice, (_width - captionWidth) / 2, header + 5, captionWidth,
                    shortScreen ? 40 : narrow ? 62 : 56);
                _controls.Layout();
            }
            else
            {
                var challenge = _ui.LayoutChallengeHeader(available, CanvasScale, _title, _back, _restart, _gear,
                    _levels, _clock, _notice, touchControls: true);
                header = challenge.InstructionBottom;
                if (ShortLandscape && _lesson.IsDijkstra)
                {
                    float infoTop = challenge.HeaderBottom + 4;
                    float infoLeft = (_width - 412) / 2;
                    for (int i = 0; i < _levels.Length; i++)
                        Box(_levels[i].rectTransform, infoLeft + i * 42, infoTop + 8, 35, 11);
                    _clock.textWrappingMode = TextWrappingModes.NoWrap;
                    Box(_clock.rectTransform, infoLeft + 126, infoTop, 286, 26);
                    Box(_notice.rectTransform, 12, infoTop + 25, _width - 24, 34);
                    header = infoTop + 59;
                }
                else if (ShortLandscape && !_lesson.IsBasics)
                {
                    var instruction = _notice.rectTransform;
                    float height = Mathf.Min(instruction.rect.height, 46);
                    header -= instruction.rect.height - height;
                    instruction.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
                }
            }
            if (!demo && _dfsAction)
            {
                float buttonHeight = shortScreen ? 30 : 38;
                Box((RectTransform)_dfsAction.transform, (_width - 138) / 2, _height - buttonHeight - 8, 138, buttonHeight);
            }
            if (!demo && _numberLine) _numberLine.Layout(_width, _height, ShortLandscape);
            LayoutBoard(demo, narrow, shortScreen, header, captionBottom, level);
        }

        internal void Demo(int step, int count, int operations, bool playing, bool finished, string speed)
        {
            _controls.Complexity.text = _lesson.IsDijkstra ? "Độ phức tạp: <b>O(V²)</b>" : "Độ phức tạp: <b>O(V + E)</b>";
            _controls.RenderSteps(step, count - 1, operations, playing, finished, speed);
            _controls.Play.image.sprite = _ui.Sprite(finished ? "button-primary" : "button");
        }

        internal void Clock(int seconds, float limit, int timeScore) => _ui.UpdateChallengeClock(_clock, seconds, limit, timeScore: timeScore);
        internal void DfsAction(bool visible, bool interactable)
        {
            if (!_dfsAction) return;
            _dfsAction.gameObject.SetActive(visible);
            if (!visible) return;
            _dfsAction.interactable = interactable;
        }

        internal void Notice(string text) => _notice.text = text;
        internal void Sync(string text) => _result.Sync = text;
        internal bool DijkstraInputBusy => _numberLine && _numberLine.Busy;
        internal bool DijkstraRetryVisible => _numberLine && _numberLine.ShowingRetry;
        internal void CancelDijkstraDrag() => _numberLine?.CancelInput();
        internal void DijkstraInput(GraphRelaxation? review) => _numberLine.Show(review);

        internal void Settings(bool visible)
        {
            if (visible) CancelDijkstraDrag();
            _settings.gameObject.SetActive(visible);
            StageInput();
        }

        internal void SetTitle(string title) => _title.text = title;

        internal void ShowResult(string title, float elapsed, int stars, int level, int mistakes)
        {
            _result.SetChallenge(level);
            _result.Show(title, elapsed, stars, false, mistakes);
            StageInput();
        }

        internal void HideResult()
        {
            _result.Hide();
            StageInput();
        }

        internal void RevealResult(float progress) => _result.Reveal(progress);

        private void StageInput() => _input.interactable = _input.blocksRaycasts = !SettingsOpen && !_result.IsOpen;
    }
}
