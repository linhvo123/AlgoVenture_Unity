using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class MatrixLessonView
    {
        private const float TileAspect = MatrixTileArt.Aspect;
        private readonly BubbleLessonView _ui;
        internal int? VisibleTimeScore => _ui.VisibleTimeScore;
        private readonly Canvas _canvas;
        private readonly CanvasGroup _input;
        private readonly DemoControlsView _controls;
        private readonly Button _back, _restart, _gear, _challenge;
        private readonly TextMeshProUGUI _title, _prompt, _clock, _rowTitle, _columnTitle;
        private readonly Image[] _marks, _outlines = new Image[16], _pathLines = new Image[32];
        private readonly LessonProgressMarks _headerProgress;
        private readonly Button[] _cells = new Button[16], _cards = new Button[16];
        private readonly TextMeshProUGUI[] _rowLabels = new TextMeshProUGUI[4], _columnLabels = new TextMeshProUGUI[4];
        private readonly TextMeshProUGUI[] _sourceRows = new TextMeshProUGUI[4], _sourceColumns = new TextMeshProUGUI[4];
        private readonly TextMeshProUGUI[] _cardAddresses = new TextMeshProUGUI[16];
        private readonly TextMeshProUGUI _sourceTitle, _destinationTitle;
        private readonly SortGuideArrow _transposeArrow;
        private readonly RectTransform _boardViewport, _board;
        private readonly ScrollRect _boardScroll;
        private readonly Image _startIcon, _goalIcon, _demoHand;
        private readonly RectTransform _settings;
        private readonly Image _ghost, _focus, _conceptFocus, _destinationConceptFocus;
        private readonly TextMeshProUGUI _ghostValue;
        private readonly Sprite _slot;
        private readonly LessonResultView _result;
        private float _cellSize, _indexSize, _clockLimit;
        private int _clockSeconds = -1;
        private int? _clockScore;
        private string _actionCount = "";
        internal bool SettingsOpen => _settings.gameObject.activeSelf;
        internal bool ConfirmationOpen => _ui.ConfirmationOpen;
        internal bool ResultOpen => _result.IsOpen;
        internal float CanvasScale => _canvas.scaleFactor;

        internal MatrixLessonView(RectTransform root, ApplicationServices services, MatrixLesson lesson, string lessonId,
            TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _canvas = root.GetComponentInParent<Canvas>().rootCanvas;
            _ui = new BubbleLessonView(root, heading, body, services.Audio, "Matrix");
            var stage = _ui.Stage;
            _input = stage.gameObject.AddComponent<CanvasGroup>();
            _title = _ui.Text(stage, "Matrix title", "Matrix", 32, true);
            _title.color = Color.black;
            _back = _ui.HeaderButton("Back to map", "icon-back", back);
            _restart = _ui.HeaderButton("Restart Matrix", "icon-replay", lesson.Restart);
            _gear = _ui.HeaderButton("Settings", "icon-settings", () => lesson.Settings(true));
            _prompt = _ui.Text(stage, "Instruction", "", 16);
            _clock = _ui.Text(stage, "Remaining time", "", 16);
            _headerProgress = LessonProgressMarks.Create(stage, services, lessonId);
            _marks = _headerProgress.Marks;
            for (int i = 0; i < 4; i++)
            {
                _rowLabels[i] = _ui.Text(stage, "Row " + i, i.ToString(), 22);
                _columnLabels[i] = _ui.Text(stage, "Column " + i, i.ToString(), 22);
                _sourceRows[i] = _ui.Text(stage, "Source row " + i, i.ToString(), 20);
                _sourceColumns[i] = _ui.Text(stage, "Source column " + i, i.ToString(), 20);
            }
            _boardViewport = Rect(stage, "Matrix board viewport");
            var hit = _boardViewport.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            _boardViewport.gameObject.AddComponent<RectMask2D>();
            _board = Rect(_boardViewport, "Matrix board");
            _boardScroll = _boardViewport.gameObject.AddComponent<ScrollRect>();
            _boardScroll.viewport = _boardViewport;
            _boardScroll.content = _board;
            _boardScroll.horizontal = false;
            _boardScroll.movementType = ScrollRect.MovementType.Clamped;
            _boardScroll.scrollSensitivity = 35;
            _sourceTitle = _ui.Text(_board, "Source title", "", 28, true);
            _destinationTitle = _ui.Text(_board, "Destination title", "", 28, true);
            _transposeArrow = Rect(_board, "Transpose arrow").gameObject.AddComponent<SortGuideArrow>();
            _transposeArrow.raycastTarget = false;
            _transposeArrow.SetRoute(false, new Vector2(4.5f, 11), new Vector2(18, 11));
            for (int i = 0; i < _pathLines.Length; i++)
            {
                _pathLines[i] = _ui.Art(_board, "Path edge " + i, "fill");
                _pathLines[i].sprite = null;
                _pathLines[i].color = MatrixTileArt.PathColor;
                _pathLines[i].gameObject.SetActive(false);
            }
            BuildWalkLinks();
            _rowTitle = _ui.Text(stage, "Row axis", "Hàng", 15);
            _columnTitle = _ui.Text(stage, "Column axis", "Cột", 15);
            _slot = MatrixTileArt.Slot;
            var outline = MatrixTileArt.Outline;
            BuildWalkRails(lesson, outline);
            for (int i = 0; i < _cells.Length; i++)
            {
                int cell = i;
                _cells[i] = Tile(stage, "Cell " + i, () => lesson.SelectCell(cell));
                var input = _cells[i].gameObject.AddComponent<MatrixTileInput>();
                input.Lesson = lesson;
                input.Cell = cell;
                _outlines[i] = TileDecoration(_cells[i].transform, "Drop outline", outline);
                _outlines[i].color = DropHighlight;
                _outlines[i].gameObject.SetActive(false);
            }
            for (int i = 0; i < _cards.Length; i++)
            {
                int card = i;
                _cards[i] = Tile(stage, "Card " + i, () => lesson.SelectCard(card));
                var input = _cards[i].gameObject.AddComponent<MatrixTileInput>();
                input.Lesson = lesson;
                input.Card = card;
                _cardAddresses[i] = _ui.Text(stage, "Card address " + i, "", 20);
            }
            _startIcon = _ui.Art(stage, "Start marker", "icon-play");
            _goalIcon = _ui.Art(stage, "Goal marker", "icon-next");
            _startIcon.sprite = MatrixTileArt.Start;
            _goalIcon.sprite = MatrixTileArt.Goal;
            _demoHand = _ui.Art(stage, "Demo hand", "icon-next");
            _demoHand.sprite = Resources.Load<Sprite>("Search/tap-hand");
            _demoHand.preserveAspect = true;
            _demoHand.gameObject.SetActive(false);

            _controls = new DemoControlsView(_ui, () => lesson.StepDemo(-1), lesson.PlayDemo,
                () => lesson.StepDemo(1), lesson.CycleSpeed, showOperations: false);
            _controls.Previous.name = "Previous demo step";
            _controls.Next.name = "Next demo step";
            _controls.Play.image.sprite = _ui.Sprite("button-primary");
            _controls.Complexity.fontSize = 17;
            _controls.Complexity.alignment = TextAlignmentOptions.Center;
            _challenge = _ui.Action(_controls.Root, "Start challenge", _ui.DemoChallengeLabel("Thử thách"), "icon-next", lesson.Challenge);
            _challenge.image.sprite = _ui.Sprite("button-primary");

            _ghost = _ui.Art(stage, "Dragged value", "tile");
            _ghostValue = _ui.Text(_ghost.transform, "Value", "", 64, true);
            _ghostValue.color = Color.black;
            Stretch(_ghostValue.rectTransform);
            var corners = Resources.Load<Sprite>("Selection/focus-corners");
            _focus = FocusCorners(stage, corners, 14);
            _focus.gameObject.SetActive(false);
            _conceptFocus = FocusCorners(stage, corners, 14);
            _conceptFocus.gameObject.SetActive(false);
            _destinationConceptFocus = FocusCorners(stage, corners, 14);
            _destinationConceptFocus.gameObject.SetActive(false);
            HideGhost();

            _settings = _ui.CreateSettings(services, () => lesson.Settings(false));
            _result = new LessonResultView(_ui, happy, encouraging, lesson.Restart, lesson.Continue, back);
        }

        private Button Tile(Transform parent, string name, Action clicked)
        {
            // Các ô số dùng cùng sprite nguyên vẹn và cùng tỉ lệ với các bài sắp xếp.
            var image = _ui.Art(parent, name, "tile");
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => clicked());
            var value = _ui.Text(image.transform, "Label", "", 64, true);
            value.color = Color.black;
            Stretch(value.rectTransform);
            return button;
        }

        internal void SetTitle(string title) => _title.text = title;
        internal void RenderProgress(bool demo, int stage, int cleared) => _headerProgress.Render(demo, stage, cleared);

        internal void Layout(Vector2 available, MatrixExercise round, bool demo)
        {
            RestoreDemoLift();
            ClearTileTaps();
            MatrixPhase phase = round.Phase;
            if (available.x <= 0 || available.y <= 0) return;
            var (width, scale, portrait) = MeasureBubbleStage(available, CanvasScale);
            bool mobile = UnityEngine.Device.Application.isMobilePlatform;
            if (mobile)
            {
                scale = TouchStageScale(CanvasScale);
                width = available.x / scale;
            }
            float height = available.y / scale;
            bool compactDemo = demo && !portrait && height < 620;
            bool compactPortraitDemo = demo && portrait && height < 700;
            float narrationHeight = portrait ? 76 : compactDemo ? 52 : 58;
            Center(_ui.Stage, 0, 0, width, height);
            _ui.Stage.localScale = Vector3.one * scale;
            _result.Layout();
            _clock.gameObject.SetActive(!demo);
            _controls.SetVisible(demo);
            _title.enableAutoSizing = _clock.enableAutoSizing = mobile;
            if (mobile)
            {
                _title.fontSizeMin = 10;
                _title.fontSizeMax = 23;
                _title.textWrappingMode = TextWrappingModes.NoWrap;
                _clock.fontSizeMin = 14;
                _clock.fontSizeMax = 16;
                _clock.textWrappingMode = TextWrappingModes.NoWrap;
            }
            float header;
            float demoHeader = 0;
            if (demo)
            {
                header = _ui.LayoutLessonHeader(_title, _back, _restart, _gear);
                demoHeader = header;
                _prompt.fontWeight = FontWeight.Regular;
                header = _ui.LayoutLessonCopy(_prompt, 16, header + 5, width - 32, narrationHeight);
                _controls.Complexity.text = round.IsWalk ? "Độ phức tạp: <b>O(V + E)</b>" : "Độ phức tạp: <b>O(hàng × cột)</b>";
                _controls.Layout();
                if (compactDemo && !mobile)
                    _ui.LayoutLessonCopy(_prompt, 16, demoHeader + 4, width * .42f - 32, 96);

                CopyRect(RectOf(_controls.Play), RectOf(_challenge));
                FitDemoLabel(Label(_challenge), 16, 12);
                CenterButtonContent(_challenge, _challenge.transform.Find("Icon").GetComponent<Image>(), DemoPlayIconSize);
            }
            else
            {
                var bounds = _ui.LayoutChallengeHeader(available, CanvasScale, _title, _back, _restart, _gear,
                    _marks, _clock, _prompt, touchControls: true);
                header = bounds.InstructionBottom;
            }

            bool extended = round.Algorithm != MatrixAlgorithm.RowTraversal;
            _boardViewport.gameObject.SetActive(extended);
            foreach (var cell in _cells) cell.transform.SetParent(extended ? _board : _ui.Stage, false);
            foreach (var card in _cards) card.transform.SetParent(extended ? _board : _ui.Stage, false);
            foreach (var label in _rowLabels) label.transform.SetParent(extended ? _board : _ui.Stage, false);
            foreach (var label in _columnLabels) label.transform.SetParent(extended ? _board : _ui.Stage, false);
            foreach (var label in _sourceRows) label.transform.SetParent(_board, false);
            foreach (var label in _sourceColumns) label.transform.SetParent(_board, false);
            _startIcon.transform.SetParent(_board, false);
            _goalIcon.transform.SetParent(_board, false);
            _rowTitle.gameObject.SetActive(false);
            _columnTitle.gameObject.SetActive(false);
            if (extended)
            {
                float bottom = demo ? _controls.Top - 8 : height - 26;
                // Bốn hàng và các chỉ số cần khoảng 210 đơn vị. Trên điện thoại ngang,
                // đặt lời giải thích bên trái khi bàn không đủ cao để hiện trọn lưới.
                bool besideDemo = compactDemo && mobile && !round.IsWalk && width >= 720 && bottom - header - 8 < 210;
                float inset = besideDemo ? width * .42f : 0;
                if (besideDemo)
                {
                    header = demoHeader;
                    _ui.LayoutLessonCopy(_prompt, 16, header + 8, inset - 32, bottom - header - 8);
                }
                else if (compactDemo)
                    _ui.LayoutLessonCopy(_prompt, 16, demoHeader + 4, width - 32, narrationHeight);
                var viewport = new Rect(inset, header + 8, width - inset, Mathf.Max(130, bottom - header - 8));
                LayoutAlgorithm(round, viewport, portrait, demo, mobile);
                SizeNumber(_ghostValue);
                return;
            }

            bool placing = phase == MatrixPhase.Place;
            int rows = round.Rows;
            bool beside = placing && !portrait;
            float gap = portrait ? 12 : height < 500 ? 14 : 24;
            float axisSpace = demo && !compactPortraitDemo ? 54 : 34;
            float topBound = header + axisSpace + 14;
            float bottomBound = demo ? _controls.Top - 12 : height - 32;
            if (compactDemo) topBound = demoHeader + 42;
            if (mobile && demo)
            {
                topBound = Mathf.Max(topBound, header + 20);
            }
            float trayGap = portrait ? 32 : 40;
            float captionHeight = portrait ? 24 : 30;
            if (compactPortraitDemo) { trayGap = 24; captionHeight = 22; }
            float availableHeight = Mathf.Max(100, bottomBound - topBound);
            int visualRows = placing && !beside ? rows + 1 : rows;
            float extraHeight = (rows - 1) * gap + (placing && !beside ? trayGap + captionHeight : 0);
            float widthLimit = beside ? (width - 170 - 4 * gap) / 6 : (width - (portrait ? 56 : 100) - 2 * gap) / 3;
            float promptBottom = -_prompt.rectTransform.anchoredPosition.y + _prompt.rectTransform.rect.height;
            if (compactDemo) widthLimit = (width * (placing ? .42f : .54f) - 48 - 2 * gap) / 3;
            _cellSize = Mathf.Min(portrait ? 104 : 160, widthLimit,
                (availableHeight - extraHeight) / (visualRows * TileAspect));
            if (compactDemo && placing)
                _cellSize = Mathf.Min(_cellSize, (bottomBound - promptBottom - 12 - captionHeight) / TileAspect);
            _cellSize = Mathf.Max(portrait ? 44 : 36, _cellSize);
            float tileHeight = _cellSize * TileAspect;
            float gridWidth = 3 * _cellSize + 2 * gap;
            float gridHeight = rows * tileHeight + (rows - 1) * gap;
            float boardHeight = visualRows * tileHeight + extraHeight;
            float top = topBound + (availableHeight - boardHeight) / 2;
            float left = (width - gridWidth) / 2 + (portrait ? 14 : 0);
            float deckLeft = left;
            float deckTop = top + gridHeight + trayGap;
            if (beside)
            {
                const float separation = 100;
                deckLeft = (width - 2 * gridWidth - separation) / 2;
                left = deckLeft + gridWidth + separation;
                deckTop = top + (gridHeight - tileHeight - captionHeight) / 2;
            }
            if (compactDemo)
            {
                left = width * .72f - gridWidth / 2;
                deckLeft = (width * .42f - gridWidth) / 2;
                deckTop = promptBottom + 6;
            }
            _indexSize = portrait ? 18 : height < 500 ? 16 : 22;
            _rowTitle.gameObject.SetActive(demo && !compactDemo && !compactPortraitDemo);
            _columnTitle.gameObject.SetActive(demo && !compactDemo && !compactPortraitDemo);
            Box(_columnTitle.rectTransform, left, top - 54, gridWidth, 22);
            Box(_rowTitle.rectTransform, Mathf.Max(4, left - 50), top - 32, 46, 22);
            for (int i = 0; i < 3; i++)
            {
                Box(_columnLabels[i].rectTransform, left + i * (_cellSize + gap), top - 32, _cellSize, 26);
                _rowLabels[i].gameObject.SetActive(i < rows);
                Box(_rowLabels[i].rectTransform, left - 34, top + i * (tileHeight + gap), 28, tileHeight);
            }
            for (int i = 0; i < _cells.Length; i++)
            {
                Box(RectOf(_cells[i]), left + i % 3 * (_cellSize + gap), top + i / 3 * (tileHeight + gap), _cellSize, tileHeight);
                SizeNumber(Label(_cells[i]));
                _outlines[i].rectTransform.offsetMin = Vector2.one * -3;
                _outlines[i].rectTransform.offsetMax = Vector2.one * 3;
            }
            for (int i = 0; i < 3; i++)
            {
                float x = deckLeft + i * (_cellSize + gap);
                Box(RectOf(_cards[i]), x, deckTop, _cellSize, tileHeight);
                SizeNumber(Label(_cards[i]));
                Box(_cardAddresses[i].rectTransform, x - 6, deckTop + tileHeight + 6, _cellSize + 12, captionHeight);
                _cardAddresses[i].fontSize = Mathf.Min(portrait || height < 500 ? 16 : 21, Mathf.Max(12, _cellSize * .2f));
            }
            foreach (var line in _pathLines)
            {
                line.transform.SetParent(_ui.Stage, false);
                line.transform.SetAsFirstSibling();
            }
            SizeNumber(_ghostValue);
        }

        private static void CopyRect(RectTransform source, RectTransform target)
        {
            target.anchorMin = source.anchorMin; target.anchorMax = source.anchorMax;
            target.pivot = source.pivot; target.anchoredPosition = source.anchoredPosition; target.sizeDelta = source.sizeDelta;
        }

        private void LayoutAlgorithm(MatrixExercise round, Rect viewport, bool portrait, bool demo, bool mobile)
        {
            float width = viewport.width, top = viewport.y, height = viewport.height;
            bool transpose = round.IsTranspose, walk = round.IsWalk;
            bool touchTranspose = transpose && portrait && mobile && !demo;
            bool shortDemo = demo && !portrait && height < 280;
            bool compactTranspose = demo && transpose && (portrait || shortDemo);
            bool sideRails = shortDemo && walk;
            bool pinnedBacktrack = mobile && portrait && round.UsesBranchStack && !demo;
            const float backtrackSpace = 58;
            if (pinnedBacktrack) height -= backtrackSpace;
            bool compactWalk = walk && height < 390;
            bool compactDfs = compactWalk && pinnedBacktrack;
            float gap = compactWalk || compactTranspose || shortDemo ? 8 : portrait ? 10 : 18;
            if (compactTranspose && portrait) gap = 6;
            if (touchTranspose) gap = 8;
            float railWidth = sideRails ? width * .68f : width;
            bool showFrontier = demo || round.Algorithm == MatrixAlgorithm.DepthFirst;
            float railHeight = walk ? MeasureWalkRails(railWidth, portrait, compactWalk, showFrontier,
                round.UsesBranchStack && !demo && !pinnedBacktrack, compactDfs) : 0;
            float reserve = sideRails ? 0 : railHeight;
            int columns = transpose && !portrait ? round.Columns + round.SourceColumns
                : touchTranspose ? Mathf.Max(round.Columns, round.SourceColumns) : round.Columns;
            int rows = transpose && portrait ? round.Rows + round.SourceRows : Mathf.Max(round.Rows, transpose ? round.SourceRows : 0);
            float boardWidth = sideRails ? width - railWidth : width;
            float widthRoom = boardWidth - (sideRails || touchTranspose ? 24 : portrait ? 52 : transpose ? 170 : 100);
            // Thử thách trên màn hình cảm ứng ẩn cả hai chú thích. Dùng chỗ đó cho các ô nguồn và đích.
            float transposeTop = touchTranspose ? 12 : compactTranspose ? 52 : 62;
            float transposeGap = touchTranspose ? 56 : compactTranspose ? 80 : 120;
            float extra = compactDfs ? 16 : walk ? 24 : 62;
            if (transpose)
                extra = portrait ? transposeTop + transposeGap + (touchTranspose ? 12 : compactTranspose ? 10 : 18)
                    : compactTranspose ? 64 : 84;
            float minimum = compactWalk ? 27 : compactTranspose || shortDemo ? 28 : 46;
            float widthLimit = (widthRoom - (columns - 1) * gap) / columns;
            if (touchTranspose) minimum = Mathf.Min(widthLimit, height < 520 ? 52 : 64);
            int rowGaps = rows - (touchTranspose ? 2 : 1);
            _cellSize = Mathf.Clamp(Mathf.Min(widthLimit,
                (height - reserve - extra - rowGaps * gap) / (rows * TileAspect)), minimum, portrait ? 96 : 144);
            _indexSize = portrait ? 17 : 21;
            float tileHeight = _cellSize * TileAspect;
            float gw = round.Columns * _cellSize + (round.Columns - 1) * gap;
            float gh = round.Rows * tileHeight + (round.Rows - 1) * gap;
            float sw = transpose ? round.SourceColumns * _cellSize + (round.SourceColumns - 1) * gap : 0;
            float sh = transpose ? round.SourceRows * tileHeight + (round.SourceRows - 1) * gap : 0;
            float required = (transpose && portrait ? sh + gh : Mathf.Max(gh, sh)) + extra + reserve;
            float contentHeight = Mathf.Max(height, required);
            Box(_boardViewport, viewport.x, top, width, height);
            Box(_board, 0, 0, width, contentHeight);
            _boardScroll.vertical = contentHeight > height + 1;
            _boardScroll.StopMovement();
            float left = (boardWidth - gw) / 2;
            float gridTop = (transpose ? transposeTop : compactDfs ? 8 : walk ? 12 : 36) + (contentHeight - required) / 2;
            float sourceLeft = 0, sourceTop = gridTop;
            if (transpose)
            {
                if (portrait)
                {
                    sourceLeft = (width - sw) / 2 + (touchTranspose ? 0 : 12);
                    gridTop = sourceTop + sh + transposeGap;
                }
                else
                {
                    sourceLeft = (width - sw - gw - 110) / 2 + 12;
                    left = sourceLeft + sw + 110;
                    sourceTop += (Mathf.Max(sh, gh) - sh) / 2;
                    gridTop += (Mathf.Max(sh, gh) - gh) / 2;
                }
                // Giữ các chú thích bên trong bàn kể cả khi cả hai lưới đều cao.
                float titleHeight = compactTranspose ? 24 : 32;
                _sourceTitle.fontSize = _destinationTitle.fontSize = compactTranspose ? 21 : 28;
                Box(_sourceTitle.rectTransform, sourceLeft, sourceTop - transposeTop, sw, titleHeight);
                Box(_destinationTitle.rectTransform, left, gridTop - transposeTop, gw, titleHeight);
                var arrow = _transposeArrow.rectTransform;
                float arrowX = portrait ? sourceLeft + sw / 2 : sourceLeft + sw + 42;
                float arrowY = portrait ? sourceTop + sh + (touchTranspose ? transposeGap / 2 : compactTranspose ? 13 : 27)
                    : sourceTop + sh / 2;
                Box(arrow, arrowX, arrowY, 32, 22);
                arrow.pivot = new Vector2(.5f, .5f);
                arrow.localScale = Vector3.one * (portrait ? compactTranspose ? .9f : 1.5f : 2f);
                arrow.localRotation = Quaternion.Euler(0, 0, portrait ? -90 : 0);
            }
            for (int i = 0; i < 4; i++)
            {
                Box(_columnLabels[i].rectTransform, left + i * (_cellSize + gap), gridTop - 30, _cellSize, 24);
                Box(_rowLabels[i].rectTransform, left - 30, gridTop + i * (tileHeight + gap), 24, tileHeight);
                Box(_sourceColumns[i].rectTransform, sourceLeft + i * (_cellSize + gap), sourceTop - 30, _cellSize, 24);
                Box(_sourceRows[i].rectTransform, sourceLeft - 30, sourceTop + i * (tileHeight + gap), 24, tileHeight);
            }
            for (int i = 0; i < _cells.Length; i++)
            {
                Box(RectOf(_cells[i]), left + i % round.Columns * (_cellSize + gap),
                    gridTop + i / round.Columns * (tileHeight + gap), _cellSize, tileHeight);
                SizeNumber(Label(_cells[i]));
                if (transpose)
                {
                    Box(RectOf(_cards[i]), sourceLeft + i % round.SourceColumns * (_cellSize + gap),
                        sourceTop + i / round.SourceColumns * (tileHeight + gap), _cellSize, tileHeight);
                    SizeNumber(Label(_cards[i]));
                }
                _outlines[i].rectTransform.offsetMin = Vector2.one * -3;
                _outlines[i].rectTransform.offsetMax = Vector2.one * 3;
            }
            if (round.Graph != null) LayoutWalkGraph(round, left, gridTop, gw, gh, mobile && portrait && !demo);
            if (walk)
            {
                LayoutWalkRails(railWidth, sideRails ? (contentHeight - railHeight) / 2 : gridTop + gh + (compactDfs ? 10 : 14),
                    sideRails ? boardWidth : 0);
                LayoutWalkBacktrack(pinnedBacktrack, width, top + height + 8);
            }
            foreach (var line in _pathLines)
            {
                line.transform.SetParent(_board, false);
                line.transform.SetAsFirstSibling();
            }
        }

        private void SizeNumber(TextMeshProUGUI label)
        {
            label.fontSize = Mathf.Clamp(_cellSize * .43f, 20, 64);
            label.rectTransform.offsetMin = new Vector2(0, _cellSize * .08f);
        }

        internal void Render(MatrixExercise round, bool demo, int selected, int wrong, int recent, int hover,
            int cursor, bool playing, string speed, int demoSteps, bool animating, int landingCell, MatrixDemoFrame frame)
        {
            RestoreDemoLift();
            RestoreTileTapPoses();
            bool rowTraversal = round.Algorithm == MatrixAlgorithm.RowTraversal;
            bool showDiscovered = demo || round.Algorithm != MatrixAlgorithm.BreadthFirst;
            bool showLabels = rowTraversal || demo && !round.IsWalk;
            bool celebrate = round.PhaseComplete;
            _prompt.text = demo ? frame.Caption : round.PhaseComplete ? "" : round.Graph != null ? WalkInstruction(round) :
                round.Algorithm switch
            {
                MatrixAlgorithm.Transpose => "Đổi hàng thành cột. Kéo từng số vào vị trí mới.",
                MatrixAlgorithm.Spiral => "Duyệt theo đường xoắn ốc, từ vòng ngoài vào trong.",
                MatrixAlgorithm.BreadthFirst => "Từ ô bắt đầu, duyệt các ô kề theo từng lớp.",
                MatrixAlgorithm.DepthFirst => "Từ ô bắt đầu, đi sâu từng nhánh rồi quay lại.",
                _ => round.Phase switch
                {
                    MatrixPhase.Locate => "Chọn ô <b>" + round.Address(round.ExpectedCell) + "</b>.",
                    MatrixPhase.Place => "Kéo số vào đúng ô.",
                    _ => "Duyệt từng hàng →"
                }
            };
            int axisCell = hover >= 0 ? hover : landingCell >= 0 ? landingCell : demo && animating ? recent : -1;
            int source = selected;
            int currentDepth = !round.PhaseComplete && !animating ? round.DepthCurrent : -1;
            bool hideUnvisited = !demo && (round.IsWalk || round.Algorithm == MatrixAlgorithm.Spiral ||
                rowTraversal && round.Phase == MatrixPhase.Traverse);
            for (int i = 0; i < 4; i++)
            {
                _rowLabels[i].gameObject.SetActive(showLabels && i < round.Rows);
                _columnLabels[i].gameObject.SetActive(showLabels && i < round.Columns);
                _sourceRows[i].gameObject.SetActive(demo && round.IsTranspose && i < round.SourceRows);
                _sourceColumns[i].gameObject.SetActive(demo && round.IsTranspose && i < round.SourceColumns);
                bool row = axisCell >= 0 && axisCell / round.Columns == i;
                bool column = axisCell >= 0 && axisCell % round.Columns == i;
                _rowLabels[i].fontSize = row ? _indexSize + 3 : _indexSize;
                _columnLabels[i].fontSize = column ? _indexSize + 3 : _indexSize;
                _rowLabels[i].fontWeight = row ? FontWeight.Bold : FontWeight.Regular;
                _columnLabels[i].fontWeight = column ? FontWeight.Bold : FontWeight.Regular;
                _rowLabels[i].alpha = _columnLabels[i].alpha = 1;
                _sourceRows[i].fontSize = _sourceColumns[i].fontSize = _indexSize;
                _sourceRows[i].color = demo && source >= 0 && source / round.SourceColumns == i ? DropHighlight : Color.black;
                _sourceColumns[i].color = demo && source >= 0 && source % round.SourceColumns == i ? DropHighlight : Color.black;
            }
            _sourceTitle.gameObject.SetActive(demo && round.IsTranspose);
            _destinationTitle.gameObject.SetActive(demo && round.IsTranspose);
            _transposeArrow.gameObject.SetActive(round.IsTranspose &&
                !(demo && frame.Focus == MatrixDemoFocus.TransposeCell && round.IsCardPlaced(frame.Cell)));
            _sourceTitle.text = $"A<sub>{round.SourceRows}×{round.SourceColumns}</sub>";
            _destinationTitle.text = $"A<sup>T</sup><space=-0.35em><sub>{round.Rows}×{round.Columns}</sub>";
            for (int i = 0; i < _cells.Length; i++)
            {
                _cells[i].gameObject.SetActive(i < round.CellCount);
                if (i >= round.CellCount) continue;
                bool visited = round.Phase == MatrixPhase.Traverse && round.IsDone(i);
                bool empty = round.IsEmpty(i) || i == landingCell, wall = round.IsWall(i);
                var image = _cells[i].image;
                image.rectTransform.localScale = Vector3.one;
                image.sprite = empty || wall ? _slot : wrong == i ? _ui.Sprite("tile-retry") :
                    !celebrate && (round.IsPath(i) || visited || recent == i) ? MatrixTileArt.Visited :
                    showDiscovered && round.IsDiscovered(i) ? MatrixTileArt.Waiting : MatrixTileArt.Tile;
                image.color = wall ? MatrixTileArt.WallColor :
                    demo && round.IsWalk && round.PhaseComplete && !round.IsPath(i) &&
                    !(frame.ComparisonPath?.Contains(i) ?? false) ? new Color(1, 1, 1, .45f) : Color.white;
                var label = Label(_cells[i]);
                bool showStartLabel = round.IsWalk && i == round.Start;
                label.text = wall ? "×" : empty ? "+" : hideUnvisited && !showStartLabel && !visited ? "?" :
                    round.IsWalk ? WalkName(i) : round.ValueAt(i).ToString();
                label.fontSize = round.Graph != null ? Mathf.Max(13, _walkTileSize * .43f) : Mathf.Clamp(_cellSize * .43f, 20, 64);
                label.color = empty ? DropHighlight : wall ? MatrixTileArt.WallText : Color.black;
                _cells[i].interactable = !demo && !animating && !round.PhaseComplete && !wall;
                int layer = demo ? round.DistanceFromStart(i) : -1;
                _outlines[i].gameObject.SetActive(layer >= 0 || wrong == i || hover == i || currentDepth == i || demo && landingCell == i);
                _outlines[i].color = wrong == i ? new Color32(183, 46, 82, 255) :
                    layer >= 0 ? BreadthLayers[layer % BreadthLayers.Length] : DropHighlight;
            }
            for (int i = 0; i < _cards.Length; i++)
            {
                bool valid = i < round.CardCount;
                bool placed = valid && round.IsCardPlaced(i);
                _cards[i].gameObject.SetActive(valid && (!placed || round.IsTranspose));
                _cardAddresses[i].gameObject.SetActive(valid && !placed && !round.IsTranspose);
                if (!valid) continue;
                _cards[i].image.sprite = _ui.Sprite("tile");
                _cards[i].image.color = placed && !demo ? new Color(1, 1, 1, .3f) : Color.white;
                _cards[i].image.enabled = true;
                Label(_cards[i]).enabled = true;
                Label(_cards[i]).color = placed && !demo ? new Color(0, 0, 0, .35f) : Color.black;
                Label(_cards[i]).text = round.CardValue(i).ToString();
                _cardAddresses[i].text = round.Address(round.CardCell(i));
                _cards[i].interactable = !demo && !placed;
            }
            RenderWalkRails(round, demo, animating);
            RenderWalkLinks(round);
            float markerSize = round.Graph != null ? _walkTileSize : _cellSize;
            SetMarker(_startIcon, round.IsWalk ? round.Start : -1, markerSize);
            bool showGoal = round.IsWalk && (demo || round.IsDone(round.Goal));
            SetMarker(_goalIcon, showGoal ? round.Goal : -1, markerSize);
            RenderPath(round, demo, frame);
            Transform focus = source >= 0 && !round.IsCardPlaced(source) ? _cards[source].transform : null;
            PlaceHighlight(_focus, focus, 5);
            _rowTitle.alpha = _columnTitle.alpha = 1;
            _conceptFocus.gameObject.SetActive(false);
            _destinationConceptFocus.gameObject.SetActive(false);
            if (demo)
            {
                RenderDemoFocus(round, frame);
                if (_boardViewport.gameObject.activeSelf && _boardScroll.vertical && landingCell < 0)
                {
                    int demoCell = frame.Focus == MatrixDemoFocus.TransposeCell ? round.CardCell(frame.Cell) : frame.Cell;
                    if (recent >= 0 || demoCell >= 0) RevealCell(recent >= 0 ? recent : demoCell);
                }
            }
            string actionCount = !demo && rowTraversal ? $"{round.CompletedActions}/{round.RequiredActions}  ·  " : "";
            if (_actionCount != actionCount)
            {
                _actionCount = actionCount;
                RefreshClock();
            }
            bool demoFinished = demo && cursor == demoSteps && round.Finished && !animating;
            _controls.Play.gameObject.SetActive(!demoFinished);
            _challenge.gameObject.SetActive(demo && demoFinished);
            _controls.Previous.interactable = cursor > 0;
            _controls.Next.interactable = !animating && cursor < demoSteps;
            _controls.SetProgress($"{cursor + 1} / {demoSteps + 1}", cursor / (float)Mathf.Max(1, demoSteps));
            _controls.SetSpeed(speed);
            _controls.SetPlayback(cursor == 0, playing, false, TryLessonLabel);
        }

        internal void SetRemainingTime(float remaining, float limit, int? timeScore = null)
        {
            int seconds = Mathf.CeilToInt(remaining);
            if (_clockSeconds == seconds && _clockLimit == limit && _clockScore == timeScore) return;
            _clockSeconds = seconds;
            _clockLimit = limit;
            _clockScore = timeScore;
            RefreshClock();
        }

        private void RefreshClock() => _ui.UpdateChallengeClock(_clock, _clockSeconds, _clockLimit, _actionCount, timeScore: _clockScore);

        private void SetMarker(Image icon, int cell, float size)
        {
            icon.gameObject.SetActive(cell >= 0);
            if (cell < 0) return;
            icon.transform.SetParent(_cells[cell].transform, false);
            MatrixTileArt.PlaceMarker(icon.rectTransform, size);
        }

        private void RevealCell(int cell)
        {
            var corners = new Vector3[4];
            RectOf(_cells[cell]).GetWorldCorners(corners);
            float low = _boardViewport.InverseTransformPoint(corners[0]).y;
            float high = _boardViewport.InverseTransformPoint(corners[2]).y;
            float shift = low < _boardViewport.rect.yMin + 8 ? _boardViewport.rect.yMin + 8 - low :
                high > _boardViewport.rect.yMax - 8 ? _boardViewport.rect.yMax - 8 - high : 0;
            Vector2 position = _board.anchoredPosition;
            position.y = Mathf.Clamp(position.y + shift, 0, _board.rect.height - _boardViewport.rect.height);
            _board.anchoredPosition = position;
        }

        private void RenderPath(MatrixExercise round, bool demo, MatrixDemoFrame frame)
        {
            var green = MatrixTileArt.PathColor;
            var blue = new Color32(41, 85, 185, 255);
            bool row = round.Algorithm == MatrixAlgorithm.RowTraversal;
            IReadOnlyList<int> order = round.IsWalk ? round.Path :
                round.Algorithm == MatrixAlgorithm.Spiral || row && demo ? round.VisitedCells().ToArray() : Array.Empty<int>();
            if ((round.UsesBranchStack || demo && round.Algorithm == MatrixAlgorithm.DepthFirst) && !round.PhaseComplete)
                order = round.CurrentDepthPath;
            int edge = 0;
            for (int i = 0; frame.Focus != MatrixDemoFocus.BreadthTrace && i + 1 < order.Count; i++)
            {
                if (row && order[i] / round.Columns != order[i + 1] / round.Columns) continue;
                DrawPathEdge(edge++, order[i], order[i + 1], green);
            }
            if (demo && frame.Focus == MatrixDemoFocus.GridNeighbors)
                foreach (int neighbor in round.Neighbors(round.Start)) DrawPathEdge(edge++, round.Start, neighbor, blue);
            if (demo && frame.Focus == MatrixDemoFocus.BreadthParents)
                for (int cell = 0; cell < round.CellCount; cell++)
                {
                    int parent = round.ParentOf(cell);
                    if (parent >= 0) DrawPathEdge(edge++, parent, cell, blue);
                }
            if (frame.ComparisonPath != null)
                for (int i = 1; i < frame.ComparisonPath.Length; i++)
                    DrawPathEdge(edge++, frame.ComparisonPath[i - 1], frame.ComparisonPath[i], blue, _cellSize * .10f);
            for (int i = edge; i < _pathLines.Length; i++) _pathLines[i].gameObject.SetActive(false);
        }

        private void DrawPathEdge(int index, int from, int to, Color color, float offset = 0)
        {
            var image = _pathLines[index];
            image.gameObject.SetActive(true);
            image.color = color;
            MatrixTileArt.PlacePath(image, RectOf(_cells[from]), RectOf(_cells[to]), Mathf.Max(4, _cellSize * .05f), offset);
        }

        private const float WaveSpacing = .085f, WavePulse = .29f;
        internal static float WaveDuration(int count) => Mathf.Max(0, count - 1) * WaveSpacing + WavePulse + .02f;
        internal static int WaveCellAt(int count, float elapsed) =>
            Mathf.Min(count - 1, Mathf.FloorToInt(elapsed / WaveSpacing));

        internal void Wave(IReadOnlyList<int> cells, float elapsed)
        {
            for (int i = 0; i < cells.Count; i++)
            {
                float phase = (elapsed - i * WaveSpacing) / WavePulse;
                if (phase < 0) continue;
                var image = _cells[cells[i]].image;
                image.sprite = _ui.Sprite("tile-correct");
                image.color = Color.white;
                image.rectTransform.localScale = Vector3.one * (1 + .09f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(phase)));
            }
        }

        internal void DemoTap(int cell, float progress)
        {
            _demoHand.gameObject.SetActive(cell >= 0);
            if (cell < 0) return;
            float pulse = Mathf.Sin(Mathf.PI * progress);
            var tile = _cells[cell].image.rectTransform;
            tile.localScale = Vector3.one * (1 + .08f * pulse);
            var point = CellPosition(cell) + new Vector2(_cellSize * .22f, -_cellSize * (.53f - .23f * pulse));
            Center(_demoHand.rectTransform, point.x, point.y, 46, 46);
            _demoHand.transform.SetAsLastSibling();
        }

        internal void ClearDropHighlights()
        {
            foreach (var outline in _outlines) outline.gameObject.SetActive(false);
        }

        internal void HideCard(int card)
        {
            // Giữ GameObject để hệ thống sự kiện vẫn gửi EndDrag.
            _cards[card].image.enabled = false;
            Label(_cards[card]).enabled = false;
            PlaceHighlight(_focus, _ghost.transform, 5);
        }
        internal void ShowGhost(int value, Vector2 position)
        {
            _ghost.sprite = _ui.Sprite("tile");
            _ghost.gameObject.SetActive(true);
            _ghost.transform.SetAsLastSibling();
            _ghostValue.text = value.ToString();
            MoveGhost(position);
        }
        internal void SetGhostRetry() => _ghost.sprite = _ui.Sprite("tile-retry");
        internal void MoveGhost(Vector2 position)
        {
            Center(_ghost.rectTransform, 0, 0, _cellSize, _cellSize * TileAspect);
            _ghost.rectTransform.localPosition = position;
        }
        internal void HideGhost() => _ghost.gameObject.SetActive(false);
        internal Vector2 PointerPosition(PointerEventData input)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_ui.Stage, input.position, input.pressEventCamera, out var local);
            return local;
        }
        private Vector2 CenterOf(RectTransform rect) => _ui.Stage.InverseTransformPoint(rect.TransformPoint(rect.rect.center));
        internal Vector2 CardPosition(int card) => CenterOf(RectOf(_cards[card]));
        internal Vector2 CellPosition(int cell) => CenterOf(RectOf(_cells[cell]));

        // Khi hai ma trận cao hơn khung nhìn, thẻ nhận thao tác kéo thay cho ScrollRect.
        // Cuộn phần bàn phía dưới thẻ, kể cả khi ngón tay đứng yên ở sát mép.
        internal bool ScrollDuringDrag(PointerEventData input, float delta)
        {
            if (!_boardScroll.vertical) return false;
            _boardScroll.StopMovement();
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_boardViewport, input.position,
                    input.pressEventCamera, out var point)) return false;
            var bounds = _boardViewport.rect;
            if (point.x < bounds.xMin || point.x > bounds.xMax) return false;
            float edge = Mathf.Min(_cellSize * .85f, bounds.height * .18f);
            float down = Mathf.InverseLerp(bounds.yMin + edge, bounds.yMin, point.y);
            float up = Mathf.InverseLerp(bounds.yMax - edge, bounds.yMax, point.y);
            if (down == up) return false;
            Vector2 position = _board.anchoredPosition;
            float shift = (down - up) * _cellSize * 5 * Mathf.Min(delta, .05f);
            float next = Mathf.Clamp(position.y + shift, 0, _board.rect.height - bounds.height);
            if (next == position.y) return false;
            _board.anchoredPosition = new Vector2(position.x, next);
            return true;
        }

        internal int HitCell(PointerEventData input, int count)
        {
            if (_boardViewport.gameObject.activeInHierarchy &&
                !RectTransformUtility.RectangleContainsScreenPoint(_boardViewport, input.position, input.pressEventCamera)) return -1;
            for (int i = 0; i < count; i++)
                if (RectTransformUtility.RectangleContainsScreenPoint(RectOf(_cells[i]), input.position, input.pressEventCamera)) return i;
            return -1;
        }
        internal void Settings(bool open) { _settings.gameObject.SetActive(open); InputState(); }
        internal void ShowResult(string title, float elapsed, int stars, int mistakes, bool next = false, int stage = 0)
        {
            ClearTileTaps();
            _result.SetChallenge(stage);
            _result.Show(title, elapsed, stars, next, mistakes);
            InputState();
        }
        internal void HideResult() { _result.Hide(); InputState(); }
        internal void Sync(string message) => _result.Sync = message;
        internal void SetNextInteractable(bool enabled) => _result.SetNextInteractable(enabled);
        private void InputState() => _input.interactable = _input.blocksRaycasts = !SettingsOpen && !ResultOpen;
    }
}
