using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;
using static AlgoVenture.Features.Learning.TreeNodeDisc;

namespace AlgoVenture.Features.Learning
{
    internal sealed class TreeLessonView
    {
        private sealed class NodeControl
        {
            public UnityEngine.UI.Button Button;
            public TreeNodeDisc Face;
            public CanvasGroup Art;
            public UnityEngine.UI.Image TagCard;
            public TextMeshProUGUI Number, Tag;
            public TreeDragSource Drag;
        }

        private sealed class RailTile
        {
            public UnityEngine.UI.Image Face;
            public CanvasGroup Round;
            public TextMeshProUGUI Number;
            public Button StackButton;
            public Outline StackFocus;
        }

        internal sealed class TraversalTransfer
        {
            internal const float PushDuration = .40f, PushGap = .13f;
            internal readonly int[] Before, After;
            internal readonly int Slot, TakeIndex;
            internal readonly bool Opening;
            internal readonly float TakeAt, DropAt, PushAt, Duration;

            internal TraversalTransfer(TreeLessonRound round, TreeMove move, bool dragged)
            {
                Slot = move.Slot;
                Before = round.VisitFrontier.ToArray();
                After = round.PendingAfterVisit(move).ToArray();
                Opening = round.Pending.Count == 0;
                TakeIndex = Array.IndexOf(Before, Slot);
                if (TakeIndex < 0) TakeIndex = Array.IndexOf(Before, ~Slot);
                TakeAt = dragged ? 0 : Opening ? PushDuration + (Before.Length - 1) * PushGap + .08f : .28f;
                DropAt = TakeAt + (dragged ? .35f : .52f);
                PushAt = DropAt + .08f;
                int arrivals = After.Count(node => !Before.Contains(node));
                Duration = PushAt + (arrivals > 0 ? PushDuration + (arrivals - 1) * PushGap : 0) + .09f;
            }
        }

        private readonly BubbleLessonView _ui;
        internal int? VisibleTimeScore => _ui.VisibleTimeScore;
        private readonly Canvas _canvas;
        private readonly TreeLesson _lesson;
        private readonly RectTransform _board, _wires, _nodes, _footer, _settings;
        private readonly LessonResultView _result;
        private readonly CanvasGroup _stageInput;
        private readonly TextMeshProUGUI _title, _notice, _clock, _stats, _complexity, _position;
        private readonly TextMeshProUGUI _pendingName, _outputName, _ghostText, _comparison;
        private readonly TextMeshProUGUI _pendingEnd;
        private readonly TextMeshProUGUI _insertDockLabel;
        private readonly RectTransform _comparisonCard;
        private readonly RectTransform _insertDock;
        private const float ComparisonHeight = 33;
        private readonly UnityEngine.UI.Button _back, _gear, _restart, _previous, _play, _next, _speed, _tray;
        private readonly UnityEngine.UI.Image _track, _fill, _nextIcon, _pendingLine, _outputLine;
        private readonly UnityEngine.UI.Image _supplyLine, _hand;
        private readonly UnityEngine.UI.Image _ghostBadge;
        private readonly UnityEngine.UI.Image[] _levels;
        private readonly LessonProgressMarks _headerProgress;
        private readonly Sprite _conceptTag, _conceptCard;
        private readonly TreeNodeDisc _ring, _ghost;
        private readonly GraphLinkGraphic _cueArrow;
        private readonly List<NodeControl> _nodePool = new();
        private readonly List<GraphLinkGraphic> _wirePool = new();
        private readonly List<UnityEngine.UI.Button> _supply = new();
        private readonly List<TreeNodeDisc> _supplyFaces = new();
        private readonly List<RailTile> _pending = new(), _output = new();
        private readonly List<TextMeshProUGUI> _teachingGuide = new();
        private readonly TextMeshProUGUI _dfsGuide;
        private readonly Dictionary<int, Vector2> _points = new();
        private readonly Dictionary<int, (Vector2 Point, CanvasGroup Art)> _supplyItems = new();
        private CanvasGroup _movingSource;
        private bool _restoreRing;
        private int[] _visibleSlots = Array.Empty<int>();
        private float _width, _height, _nodeSize, _railY, _railSize, _railLeft, _railStep, _headerBottom, _footerTop;
        private float _pendingSize, _pendingLeft;
        private float _hudBottom, _boardBottom;
        private Rect _supplyReturnArea;
        private Rect _insertDockBounds;
        private Vector2 _supplyLineCenter;
        private float _supplyLineWidth, _supplyLineRestWidth, _supplyLineExpandedWidth;
        private bool _supplyLineExpanded;
        private bool _demo, _narrow, _shortScreen;

        internal bool SettingsOpen => _settings.gameObject.activeSelf;
        internal bool ConfirmationOpen => _ui.ConfirmationOpen;
        internal float CanvasScale => _canvas.scaleFactor;
        private bool CompactBstDemo => _demo && _shortScreen && _width >= 700;
        private bool InsertionDemo => _demo && _lesson.Kind == TreeLessonKind.Insert;
        private bool DfsDemo => _demo && _lesson.Kind == TreeLessonKind.Dfs;
        private bool BfsDemo => _demo && _lesson.Kind == TreeLessonKind.Bfs;
        private bool TraversalDemo => _demo && _lesson.Traversal;
        private bool CompactTraversalDemo => TraversalDemo && _height <= 600;
        private float DemoNodeDiameter => _shortScreen ? 68 : _narrow ? 82 : 108;
        private float DemoTextSize => _shortScreen || _narrow ? 17 : 20;
        private float DemoTextHeight => Mathf.Ceil(DemoTextSize * 1.25f);
        private float BfsLevelFontSize => _shortScreen ? 14 : DemoTextSize;
        private float BfsLevelTextHeight => Mathf.Ceil(BfsLevelFontSize * 1.25f);
        private const float RailGap = 4;
        private const float RailBaselineGap = 3;
        private const float TraversalRailGroupGap = 16;
        private const float BfsLevelLabelGap = 8;
        private const float BfsLevelGuideOffset = 4;
        private const float BfsLevelGuideHeight = 2;
        private const float BfsDemoRowGap = BfsLevelGuideOffset + BfsLevelGuideHeight + 2;
        private float _bfsLevelLabelWidth;
        private float _pendingDemoLabelWidth, _resultDemoLabelWidth;
        private float _traversalDemoNodeSize;
        private bool DfsStack => _lesson.Kind == TreeLessonKind.Dfs;
        private bool SideInsertionSupply => InsertionDemo && (_width >= 700 || _shortScreen && _width >= 480);
        private bool SideDeletionTray => CompactBstDemo && _lesson.Kind == TreeLessonKind.Delete;
        private const float InsertionDockGap = 22;
        private const float CompactDeletionTraySize = 44;
        private const float CompactDeletionSideSpace = CompactDeletionTraySize + 28;
        private float BstSideSpace => SideDeletionTray ? CompactDeletionSideSpace : 0;

        internal TreeLessonView(RectTransform root, ApplicationServices services, TreeLesson lesson, string lessonId,
            TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _lesson = lesson;
            _canvas = root.GetComponentInParent<Canvas>().rootCanvas;
            _ui = new BubbleLessonView(root, heading, body, services.Audio, "Tree");
            var stage = _ui.Stage;
            _stageInput = stage.gameObject.AddComponent<CanvasGroup>();
            _title = _ui.Text(stage, "Lesson title", "", 32, true);
            _back = _ui.HeaderButton("Back to map", "icon-back", back);
            _gear = _ui.HeaderButton("Settings", "icon-settings", () => Settings(true));
            _restart = _ui.HeaderButton("Restart round", "icon-replay", _lesson.Restart);
            _notice = _ui.Text(stage, "Tree instruction", "", 16);
            _notice.fontWeight = FontWeight.SemiBold;
            _clock = _ui.Text(stage, "Remaining time", "", 15);
            _conceptTag = Resources.Load<Sprite>("LinkedConstruction/concept-tag");
            _conceptCard = Resources.Load<Sprite>("Search/remember-pill");
            _headerProgress = LessonProgressMarks.Create(stage, services, lessonId);
            _levels = _headerProgress.Marks;
            _board = Rect(stage, "Tree board");
            Stretch(_board);
            _wires = Rect(_board, "Wires");
            Stretch(_wires);
            _cueArrow = Rect(_wires, "Demo direction").gameObject.AddComponent<GraphLinkGraphic>();
            _cueArrow.raycastTarget = false;
            Stretch(_cueArrow.rectTransform);
            _nodes = Rect(_board, "Nodes");
            Stretch(_nodes);
            _ring = Disc(_board, "Current node ring", false);
            _pendingLine = Line(_board, "Pending baseline");
            _outputLine = Line(_board, "Result baseline");
            _pendingName = _ui.Text(_board, "Pending label", "", 12, true);
            _outputName = _ui.Text(_board, "Output label", "Kết quả", 12, true);
            if (_lesson.Traversal)
            {
                _pendingEnd = _ui.Text(_board, "Pending end", DfsStack ? "Top" : "Front", 13, true);
                _pendingEnd.gameObject.SetActive(false);
            }
            _supplyLine = Line(_board, "Supply baseline");
            if (_lesson.Kind == TreeLessonKind.Insert)
            {
                _insertDock = _ui.Art(_board, "Insertion supply panel", "panel", true).rectTransform;
                _insertDockLabel = _ui.Text(_insertDock, "Insertion supply label", "Thẻ mới", 14, true);
            }
            if (_lesson.Kind == TreeLessonKind.Dfs)
            {
                _dfsGuide = _ui.Text(_board, "DFS order", "Gốc → Trái → Phải", 16);
                _dfsGuide.color = Color.black;
                _dfsGuide.fontStyle = FontStyles.Bold;
                _dfsGuide.textWrappingMode = TextWrappingModes.NoWrap;
                _dfsGuide.gameObject.SetActive(false);
            }
            _tray = _ui.Action(_board, "Remove tray", null, null, _lesson.RemoveSelected);
            _tray.image.sprite = Resources.Load<Sprite>("LinkedDeletion/trash");
            _tray.image.type = UnityEngine.UI.Image.Type.Simple;
            _tray.image.preserveAspect = true;
            _tray.transition = UnityEngine.UI.Selectable.Transition.None;
            _ghost = Disc(_board, "Moving node", false);
            _ghostBadge = Line(_ghost.transform, "Moving label");
            _ghostBadge.sprite = _conceptTag;
            Stretch(_ghostBadge.rectTransform);
            _ghostText = _ui.Text(_ghost.transform, "Value", "", 18, true);
            Stretch(_ghostText.rectTransform);
            _hand = Line(_board, "Tay minh họa");
            _hand.sprite = Resources.Load<Sprite>("Search/tap-hand");
            _hand.color = Color.white;
            _hand.preserveAspect = true;
            var comparisonArt = _ui.Art(_board, "BST comparison", "panel", true);
            comparisonArt.pixelsPerUnitMultiplier = comparisonArt.sprite.rect.height / (ComparisonHeight * comparisonArt.pixelsPerUnit);
            _comparisonCard = comparisonArt.rectTransform;
            _comparison = _ui.Text(_comparisonCard, "Comparison", "", 16, true);
            _comparison.textWrappingMode = TextWrappingModes.NoWrap;
            Stretch(_comparison.rectTransform);
            _comparison.rectTransform.anchoredPosition = Vector2.up * 2;
            _footer = Rect(stage, "Demo controls");
            _stats = _ui.Text(_footer, "Step count", "", 14);
            _stats.alignment = TextAlignmentOptions.Left;
            _complexity = _ui.Text(_footer, "Complexity", "", 14);
            _complexity.alignment = TextAlignmentOptions.Right;
            _position = _ui.Text(_footer, "Demo position", "", 14, true);
            _position.alignment = TextAlignmentOptions.Left;
            _previous = _ui.Action(_footer, "Previous step", null, "icon-previous", () => _lesson.Step(-1));
            _play = _ui.Action(_footer, "Play demo", "Bắt đầu", "icon-play", _lesson.Play);
            _next = _ui.Action(_footer, "Next step", null, "icon-next", () => _lesson.Step(1));
            _nextIcon = _next.transform.Find("Icon").GetComponent<UnityEngine.UI.Image>();
            _speed = _ui.Action(_footer, "Demo speed", "1x", null, _lesson.CycleSpeed);
            _track = _ui.Art(_footer, "Progress track", "track", true);
            _fill = _ui.Art(_footer, "Progress fill", "fill", true);

            _settings = _ui.CreateSettings(services, () => Settings(false));

            _result = new LessonResultView(_ui, happy, encouraging, _lesson.Restart, _lesson.Advance, back,
                _lesson.Traversal ? "Khu vườn tiếp theo" : "Tăng độ khó");
            HideResult();
        }

        private static UnityEngine.UI.Image Line(Transform parent, string name)
        {
            var image = Rect(parent, name).gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color = Ink;
            image.raycastTarget = false;
            return image;
        }

        private static TreeNodeDisc Disc(Transform parent, string name, bool interactive)
        {
            var disc = Rect(parent, name).gameObject.AddComponent<TreeNodeDisc>();
            disc.raycastTarget = interactive;
            return disc;
        }

        internal void Configure(string title)
        {
            _title.text = title;
        }

        internal void RenderProgress(bool demo, int round, int cleared) => _headerProgress.Render(demo, round, cleared);

        internal void Layout(Vector2 available, bool demo)
        {
            if (available.x <= 0 || available.y <= 0) return;
            _demo = demo;
            float scale = _ui.FitWebStage(available, CanvasScale);
            _width = _ui.Stage.rect.width;
            _height = _ui.Stage.rect.height;
            _narrow = _width <= 650;
            _shortScreen = _height <= 500;
            _result.Layout();

            if (demo)
            {
                _headerBottom = _ui.LayoutLessonHeader(_title, _back, _restart, _gear);
                float captionWidth = Mathf.Min(_width - 26, 1020);
                float captionY = _headerBottom + 4;
                float captionHeight = _shortScreen ? 32 : 46;
                _hudBottom = _ui.LayoutLessonCopy(_notice, (_width - captionWidth) / 2, captionY, captionWidth, captionHeight);
            }
            else
            {
                bool emphasizeRule = !_lesson.IsBasics;
                if (emphasizeRule) _notice.textWrappingMode = TextWrappingModes.Normal;
                (_headerBottom, _hudBottom) = _ui.LayoutChallengeHeader(available, CanvasScale, _title, _back, _restart,
                    _gear, _levels, _clock, _notice, emphasizeInstruction: emphasizeRule, touchControls: true);
            }
            _clock.gameObject.SetActive(!demo);
            _footer.gameObject.SetActive(demo);
            if (demo)
            {
                _ui.LayoutDemoFooter(_footer, _stats, _complexity, _position, _track, _previous, _play, _next, _speed);
            }
            _footerTop = demo ? -_footer.anchoredPosition.y : _height;
            _railStep = _shortScreen ? 44 : _narrow ? 61 : 86;
            _railY = _lesson.Traversal && !demo ? _height - (_shortScreen ? 28 : _narrow ? 36 : 51)
                : demo ? _footerTop - (_shortScreen ? 38 : 58)
                : _height - (_shortScreen ? 58 : _narrow ? 102 : 86);
            if (_lesson.Traversal && demo)
            {
                _railY = _footerTop - (_shortScreen ? 18 : 26);
                _railStep = _shortScreen ? 28 : 39;
            }
            if (_lesson.IsBasics && !demo && !_shortScreen && !_narrow) _railY -= 18;
        }

        private void LayoutInsertionDock()
        {
            _insertDockLabel.fontSize = DemoTextSize;
            float labelWidth = Mathf.Max(61, DemoLabelWidth(_insertDockLabel, _insertDockLabel.text));
            float width = SideInsertionSupply ? Mathf.Max(_shortScreen ? 96 : 112, labelWidth + 8) : labelWidth + 77;
            float height = SideInsertionSupply ? Mathf.Max(_shortScreen ? 88 : 108, DemoTextHeight + 64) : 62;
            float contentWidth = Mathf.Min(1010, _width - 32);
            float x = SideInsertionSupply ? (_width + contentWidth) / 2 - width : (_width - width) / 2;
            float y = SideInsertionSupply ? (_hudBottom + _footerTop - height) / 2 : _footerTop - height - 10;
            _insertDockBounds = new Rect(x, y, width, height);
            Box(_insertDock, x, y, width, height);
            if (SideInsertionSupply) Box(_insertDockLabel.rectTransform, 4, 6, width - 8, DemoTextHeight);
            else Box(_insertDockLabel.rectTransform, 8, 0, labelWidth, height);
        }

        internal void Render(TreeLessonRound round, int? selectedItem, int selectedNode, bool interactive, bool removable)
        {
            ClearGhost();
            var open = new HashSet<int>(round.OpenSlots);
            _visibleSlots = round.Nodes.Keys.Concat(open).Distinct().OrderBy(slot => slot).ToArray();
            bool traversal = _lesson.Traversal;
            string pendingLabel = DfsStack ? "Stack" : "Queue";
            if (InsertionDemo) LayoutInsertionDock();
            float railWidth = Mathf.Min(820, _width - 24), railLabel = _narrow ? 72 : 108;
            _railLeft = (_width - railWidth) / 2 + railLabel;
            _railSize = Mathf.Min(_shortScreen ? 37 : _narrow ? 42 : 72, (railWidth - railLabel - 5) / Mathf.Max(1, round.Nodes.Count) - 4);
            if (_demo) _railSize = Mathf.Min(_railSize, _shortScreen ? 29 : 42);
            _pendingSize = _railSize;
            _pendingLeft = _railLeft;
            if (TraversalDemo)
            {
                LayoutTraversalDemoRails();
                CenterTraversalDemoRails(round.Pending.Count, round.Output.Count);
            }

            bool deletion = _lesson.Kind == TreeLessonKind.Delete;
            bool showBin = deletion && !round.Finished;
            bool findingReplacement = !_demo && showBin && open.Count > 0 && round.Expected.Kind == TreeMoveKind.Visit;
            float bin = _shortScreen ? CompactDeletionTraySize : _narrow ? 54 : 69;
            float binX = SideDeletionTray ? _width - bin / 2 - 16 :
                _demo ? Mathf.Min(_width - bin / 2 - 12, _width / 2 + 220) : _width / 2;
            var binPoint = new Vector2(binX, _footerTop - bin / 2 - 12);
            var supply = InsertionDemo ? default : SupplyLayout(round);
            _boardBottom = InsertionDemo
                ? (SideInsertionSupply ? _footerTop - 6 : _insertDockBounds.yMin - 12)
                : Mathf.Min(_footerTop, supply.Top);
            if (deletion && !_demo) _boardBottom = Mathf.Min(_boardBottom, binPoint.y - bin / 2);
            if (traversal)
            {
                _boardBottom = Mathf.Min(_boardBottom, TraversalRailTop(_railY, _railStep, _pendingSize, _railSize));
            }
            var concepts = _visibleSlots.ToDictionary(slot => slot, slot => round.LabelAt(slot).Replace(" · ", "\n"));
            BuildPoints(round.LayoutSlots, concepts);
            if (deletion && _demo) binPoint.y = _points[0].y;
            int drawnEdges = 0;
            for (int i = 0; i < _visibleSlots.Length; i++)
            {
                int slot = _visibleSlots[i];
                bool exists = round.Nodes.ContainsKey(slot);
                var node = GetNode(i);
                node.Face.name = "Node " + slot;
                node.Drag.Item = slot;
                node.Button.interactable = interactive && (exists || !findingReplacement);
                bool guideChild = _lesson.GuideChildren && round.ChildrenToAdd.Contains(slot);
                bool recorded = round.Lit.Contains(slot);
                node.Face.Paint(_lesson.Kind == TreeLessonKind.Dfs && recorded ? Mint :
                    slot == selectedNode ? new Color32(255, 170, 69, 255) :
                    !exists ? Empty : guideChild ? new Color32(126, 207, 255, 255) : recorded ? Mint : Gold);
                node.Face.rectTransform.localScale = Vector3.one;
                node.Art.alpha = 1;
                At(node.Face.rectTransform, _points[slot], _nodeSize);
                node.Face.raycastPadding = UnityEngine.Device.Application.isMobilePlatform
                    ? Vector4.one * ((_nodeSize - NodeTouchSize(slot)) / 2) : Vector4.zero;
                node.Number.text = !exists && findingReplacement ? string.Empty : NodeText(round, slot);
                node.Number.fontSize = _nodeSize * (_demo && _lesson.Traversal ? .42f : .46f);
                bool role = DfsDemo && !CompactTraversalDemo && slot < 3;
                bool emptyRoot = _lesson.IsBasics && slot == 0 && !exists && !_demo;
                DrawNodeLabel(node, concepts[slot], role ? (slot == 0 ? "Gốc" : slot == 1 ? "Trái" : "Right") : emptyRoot ? "Gốc" : "", emptyRoot);
                if (slot != 0 && (round.Nodes.ContainsKey(BinaryTreeSlots.Parent(slot)) || open.Contains(BinaryTreeSlots.Parent(slot))))
                    DrawWire(drawnEdges++, _points[BinaryTreeSlots.Parent(slot)], _points[slot], recorded, exists);
            }
            for (int i = _visibleSlots.Length; i < _nodePool.Count; i++) _nodePool[i].Face.gameObject.SetActive(false);
            for (int i = drawnEdges; i < _wirePool.Count; i++) _wirePool[i].gameObject.SetActive(false);
            bool showCursor = !_demo && (!deletion || round.Nodes.ContainsKey(round.Cursor));
            SetRing(showCursor ? round.Cursor : -1, new Color32(255, 240, 161, 255));
            _hand.gameObject.SetActive(false);
            _cueArrow.gameObject.SetActive(false);
            _comparisonCard.gameObject.SetActive(false);

            DrawRail(_pending, _pendingName, _pendingLine, pendingLabel,
                round.Pending.Select(entry => PendingText(round, entry)), _railY - _railStep, traversal);
            if (traversal) ShowPendingEnd(PendingEndIndex(round.Pending.Count));
            if (interactive && _lesson.Kind == TreeLessonKind.Dfs && round.ManualTraversal &&
                round.Pending.Count > 0 && round.Expected.Kind != TreeMoveKind.AddChild)
            {
                var top = _pending[round.Pending.Count - 1];
                top.StackButton.interactable = true;
                top.StackFocus.enabled = true;
                top.Face.raycastTarget = true;
                if (UnityEngine.Device.Application.isMobilePlatform)
                    top.Face.raycastPadding = Vector4.one * Mathf.Min(0, (_pendingSize - 44) / 2);
            }
            DrawRail(_output, _outputName, _outputLine, "Kết quả", round.Output.Select(value => value.ToString()), _railY, traversal);
            DrawTeachingGuide();
            bool mobileInsertion = InsertionDemo && UnityEngine.Device.Application.isMobilePlatform;
            if (_insertDock != null) _insertDock.gameObject.SetActive(InsertionDemo && round.Supply.Count > 0 && !mobileInsertion);
            if (InsertionDemo)
            {
                float size = Mathf.Min(_nodeSize * .9f, SideInsertionSupply ? _insertDockBounds.height - 38 : 46);
                Vector2 point = _insertDockBounds.center;
                if (!mobileInsertion)
                {
                    if (SideInsertionSupply) point.y += 12;
                    else point.x = _insertDockBounds.xMax - 33;
                }
                supply = (round.Supply.Count > 0, false, 1, size, size, 0, point.x, point.y, _boardBottom);
            }
            DrawSupply(round, selectedItem, interactive, _lesson.IsBasics && removable, supply);
            _tray.gameObject.SetActive(showBin);
            _tray.interactable = interactive && removable;
            _tray.image.color = deletion && removable ? new Color32(255, 247, 205, 255) : Color.white;
            if (_demo && UnityEngine.Device.Application.isMobilePlatform) bin = Mathf.Max(bin, 48);
            At(RectOf(_tray), binPoint, bin, bin);
        }

        private void LayoutTraversalDemoRails()
        {
            _outputName.fontSize = BfsLevelFontSize;
            _bfsLevelLabelWidth = Mathf.Max(DemoLabelWidth(_outputName, "Tầng 0"),
                DemoLabelWidth(_outputName, "Tầng 1"), DemoLabelWidth(_outputName, "Tầng 2"));
            _pendingName.fontSize = _outputName.fontSize = DemoTextSize;
            _pendingDemoLabelWidth = DemoLabelWidth(_pendingName, DfsDemo ? "Stack" : "Queue");
            _resultDemoLabelWidth = DemoLabelWidth(_outputName, "Kết quả");
            var dfs = MeasureTraversalDemoRails(3, 5, "Stack");
            var bfs = MeasureTraversalDemoRails(4, 7, "Queue");
            var rails = DfsDemo ? dfs : bfs;
            _pendingSize = rails.PendingSize;
            _railSize = rails.ResultSize;
            _railY = rails.ResultY;
            _railStep = rails.RowStep;

            // Fit the same diameter to the five-node DFS example and the four-leaf BFS example.
            float dfsHeight = TraversalRailTop(dfs.ResultY, dfs.RowStep, dfs.PendingSize, dfs.ResultSize) - _hudBottom - DfsGuideHeight;
            float dfsRoleSpace = CompactTraversalDemo ? 0 : 2 * (DemoTextHeight + 4);
            const int depth = 2;
            float dfsSize = Mathf.Min(DemoNodeDiameter * 1.30f,
                FitNodeDiameter(depth, DfsDemoSpan * .87f / 3, dfsHeight, 11, .55f, 4, dfsRoleSpace));

            float bfsHeight = TraversalRailTop(bfs.ResultY, bfs.RowStep, bfs.PendingSize, bfs.ResultSize) - _hudBottom;
            float bfsWidthLimit = BfsDemoSpan * .94f / 4;
            float levelGuideSpace = BfsLevelGuideOffset + BfsLevelGuideHeight;
            float bfsSize = FitNodeDiameter(depth, bfsWidthLimit, bfsHeight, 4, .50f, BfsDemoRowGap, levelGuideSpace);
            _traversalDemoNodeSize = Mathf.Max(16, Mathf.Min(dfsSize, bfsSize));
        }

        private float DfsDemoSpan => Mathf.Min(820, _width * .95f);
        private float BfsLevelGutter => _bfsLevelLabelWidth + BfsLevelLabelGap;
        private float BfsDemoSpan => Mathf.Min(650, _width * .92f, _width - BfsLevelGutter - 24);

        private static float RailCardWidth(float count, float size) => size + Mathf.Max(0, count - 1) * (size + RailGap);

        private void CenterTraversalDemoRails(float pendingCount, float resultCount)
        {
            float pendingWidth = _pendingDemoLabelWidth + RailCardWidth(pendingCount, _pendingSize);
            float resultWidth = _resultDemoLabelWidth + RailCardWidth(resultCount, _railSize);
            if (_railStep == 0)
            {
                float left = (_width - pendingWidth - TraversalRailGroupGap - resultWidth) / 2;
                _pendingLeft = left + _pendingDemoLabelWidth;
                _railLeft = left + pendingWidth + TraversalRailGroupGap + _resultDemoLabelWidth;
            }
            else
            {
                _pendingLeft = (_width - pendingWidth) / 2 + _pendingDemoLabelWidth;
                _railLeft = (_width - resultWidth) / 2 + _resultDemoLabelWidth;
            }
        }

        private static float FitNodeDiameter(int depth, float widthLimit, float height,
            float padding, float radiusScale, float rowGap, float labelSpace)
        {
            float vertical = (height - 2 * padding - depth * rowGap - labelSpace) / (depth + 2 * radiusScale);
            return Mathf.Min(widthLimit, vertical);
        }

        private float TraversalRailTop(float resultY, float rowStep, float pendingSize, float resultSize)
        {
            float upperTileSize = rowStep == 0 ? Mathf.Max(pendingSize, resultSize) : pendingSize;
            if (TraversalDemo) upperTileSize = Mathf.Max(upperTileSize, DemoTextHeight);
            return resultY - rowStep - upperTileSize / 2 - TraversalRailMarker.Clearance - (TraversalDemo ? 7 : 2);
        }

        private (float PendingSize, float ResultSize, float ResultY, float RowStep) MeasureTraversalDemoRails(
            int waitingSlots, int resultSlots, string pendingLabel)
        {
            var reference = GraphLessonView.MeasureTraversalCards(_width, _height);
            float textWidth = Mathf.Max(DemoLabelWidth(_pendingName, pendingLabel), DemoLabelWidth(_outputName, "Kết quả"));
            float labelWidth = Mathf.Max(_narrow ? 72 : 108, textWidth);
            float maxSize(int slots, float label) => (_width - 24 - label - (slots - 1) * RailGap) / slots;
            float pendingSize = Mathf.Min(reference.Pending, maxSize(waitingSlots, labelWidth));
            float resultSize = Mathf.Min(reference.Result, maxSize(resultSlots, labelWidth));
            float pendingWidth = waitingSlots * (pendingSize + RailGap) - RailGap;
            float resultWidth = resultSlots * (resultSize + RailGap) - RailGap;
            float inlineLabel = Mathf.Max(78, textWidth);
            float inlineWidth = 2 * inlineLabel + pendingWidth + TraversalRailGroupGap + resultWidth;
            if (CompactTraversalDemo && inlineWidth <= _width - 24)
            {
                float resultY = _footerTop - Mathf.Max(15, Mathf.Max(pendingSize, resultSize) / 2) - 10;
                return (pendingSize, resultSize, resultY, 0);
            }
            float step = Mathf.Max((pendingSize + resultSize) / 2 + 9, DemoTextHeight + 6);
            return (pendingSize, resultSize, _footerTop - Mathf.Max(15, resultSize / 2) - 8, step);
        }

        private static float DemoLabelWidth(TMP_Text label, string text) =>
            Mathf.Ceil(label.GetPreferredValues(AlgoVenture.UI.GameLanguage.Text(text)).x) + 8;

        private void BuildPoints(IEnumerable<int> layout, IReadOnlyDictionary<int, string> concepts)
        {
            _points.Clear();
            var slots = new HashSet<int>(layout);
            if (slots.Count == 0) return;
            bool touchPortrait = !_demo && _width < 540 && _height > _width && UnityEngine.Device.Application.isMobilePlatform;
            // Include the comparison route even while a deleted node leaves a temporary hole.
            foreach (int slot in slots.ToArray())
                for (int parent = BinaryTreeSlots.Parent(slot); parent >= 0; parent = BinaryTreeSlots.Parent(parent)) slots.Add(parent);
            if (!_lesson.IsBasics && !touchPortrait)
                foreach (int slot in slots.ToArray())
                    if (slot > 0) slots.Add(slot % 2 == 1 ? slot + 1 : slot - 1);
            // A single child still needs room on the missing side so the edge shows left or right.
            const float emptyBranchWidth = .72f;
            var weights = new Dictionary<int, float>();
            float Weight(int slot)
            {
                if (!slots.Contains(slot)) return 0;
                float left = Weight(BinaryTreeSlots.Left(slot)), right = Weight(BinaryTreeSlots.Right(slot));
                return weights[slot] = left + right == 0 ? 1
                    : (left > 0 ? left : emptyBranchWidth) + (right > 0 ? right : emptyBranchWidth);
            }
            float leaves = Weight(0);
            int depth = slots.Max(BinaryTreeSlots.Depth);
            bool insertion = _lesson.Kind == TreeLessonKind.Insert;
            bool deletion = _lesson.Kind == TreeLessonKind.Delete;
            bool balancedBst = _lesson.Kind == TreeLessonKind.Search || insertion || deletion;
            float leftLeaves = weights.GetValueOrDefault(BinaryTreeSlots.Left(0));
            float rightLeaves = weights.GetValueOrDefault(BinaryTreeSlots.Right(0));
            bool splitRoot = (insertion || deletion) && leftLeaves > 0 && rightLeaves > 0;
            float span = Mathf.Min(_lesson.IsBasics ? 936 : 840, _width * .90f);
            float centerX = _width / 2;
            float top, bottom;
            float diameter = DefaultNodeDiameter(_narrow, _shortScreen) * 1.20f;
            int layers = depth;
            if (_demo)
            {
                float middle = (_headerBottom + _footerTop) / 2;
                top = middle - (_shortScreen ? 43 : _narrow ? 96 : 88);
                bottom = middle + (_shortScreen ? 71 : _narrow ? 115 : 95);
                if (DfsDemo)
                {
                    span = DfsDemoSpan;
                }
                else if (BfsDemo)
                {
                    bottom = middle + (_shortScreen ? 91 : _narrow ? 173 : 156);
                    span = BfsDemoSpan;
                    centerX = Mathf.Max(centerX, 12 + BfsLevelGutter + span / 2);
                }
                else if (_lesson.IsBasics)
                {
                    top = Mathf.Max(top, _shortScreen ? 133 : 165);
                    bottom = _railY - (_shortScreen ? 38 : 65);
                    diameter = DemoNodeDiameter * 1.25f;
                    if (depth == 0) bottom = top;
                }
                else
                {
                    diameter = _shortScreen ? 57 : _narrow ? 66 : 86;
                    span = Mathf.Min(696, _width * .88f);
                }
            }
            else if (_lesson.Traversal)
            {
                diameter = _shortScreen ? 84 : _narrow ? 100 : 132;
                span = Mathf.Min(900, _width * (touchPortrait ? .97f : .94f));
                top = _shortScreen ? 126 : _narrow ? 193 : 186;
                bottom = _railY - _railStep - (_shortScreen ? 48 : _narrow ? 115 : 119);
                bottom = Mathf.Min(bottom, top + 450);
            }
            else
            {
                top = _shortScreen ? 158 : _narrow ? 235 : 217;
                bottom = _height - (_shortScreen ? 106 : _narrow ? 172 : 164);
                if (insertion) layers = Mathf.Max(2, depth);
            }

            if (balancedBst)
            {
                float boardWidth = _demo ? 880 : Mathf.Lerp(928, 1080, Mathf.InverseLerp(2, 4, depth));
                span = Mathf.Min(boardWidth, _width * .96f, _width - 2 * BstSideSpace);
                diameter = _demo ? (_shortScreen ? 84 : _narrow ? 98 : 124) : (_shortScreen ? 92 : _narrow ? 108 : 140);
            }
            if (SideInsertionSupply)
                span = Mathf.Min(720, 2 * (_insertDockBounds.xMin - InsertionDockGap - centerX));

            var columns = touchPortrait ? CompactTreeColumns(slots) : null;
            float firstColumn = touchPortrait ? columns.Values.Min() : 0;
            float lastColumn = touchPortrait ? columns.Values.Max() : 0;
            float columnPitch = touchPortrait ? span / (lastColumn - firstColumn + 1.12f) : 0;
            bool demoBst = _demo && balancedBst;
            float safeTop = _hudBottom + (demoBst ? DemoTextHeight + 10 : DfsDemo ? DfsGuideHeight : 0);
            var labelSpace = new float[layers + 1];
            if (DfsDemo && !CompactTraversalDemo)
                for (int row = 0; row <= Mathf.Min(1, layers); row++) labelSpace[row] = DemoTextHeight + 4;
            if (BfsDemo)
                labelSpace[layers] = BfsLevelGuideOffset + BfsLevelGuideHeight;
            // In the complete Tree Basics board, adjacent rows are offset by at least half a leaf lane.
            float diameterBetweenLabels = (touchPortrait ? columnPitch : span / leaves) - ConceptWidthLimit - 8;
            bool cardsFitBetweenNodes = _lesson.IsBasics && diameterBetweenLabels >= (_demo ? DemoNodeDiameter : diameter);
            if (cardsFitBetweenNodes) diameter = Mathf.Min(diameter, diameterBetweenLabels);
            foreach (var (slot, concept) in concepts)
            {
                if (concept.Length == 0) continue;
                int row = BinaryTreeSlots.Depth(slot);
                float room = ConceptHeight(concept) + 9;
                if (cardsFitBetweenNodes)
                    labelSpace[layers] = Mathf.Max(labelSpace[layers], room - (layers - row) * 16);
                else labelSpace[row] = Mathf.Max(labelSpace[row], room);
            }
            float gapSpace = labelSpace.Take(layers).Sum();
            float edgePadding = BfsDemo ? 4 : balancedBst ? (_demo ? 5 : 8) : 11;
            // Give the busier branch more room while reserving space for the other side.
            float leftShare = splitRoot && insertion && !_demo
                ? Mathf.Clamp(leftLeaves / leaves, .28f, .72f) : .5f;
            float leftSpan = span * leftShare;
            float leftLane = splitRoot ? leftSpan / leftLeaves : 0;
            float rightLane = splitRoot ? (span - leftSpan) / rightLeaves : 0;
            float lane = touchPortrait ? columnPitch : InsertionDemo ? span / 4 : splitRoot ? Mathf.Min(leftLane, rightLane) : span / leaves;
            float rowGap = BfsDemo ? BfsDemoRowGap : 4;
            float radiusScale = BfsDemo ? .50f : .55f;
            float nodeLaneShare = touchPortrait ? .96f : balancedBst ? .92f : .87f;
            _nodeSize = TraversalDemo ? _traversalDemoNodeSize : Mathf.Max(16, Mathf.Min(diameter,
                FitNodeDiameter(layers, lane * nodeLaneShare, _boardBottom - safeTop, edgePadding, radiusScale,
                    rowGap, labelSpace[layers] + gapSpace)));
            float radius = _nodeSize * radiusScale + edgePadding;
            float firstY = safeTop + radius;
            float lastY = Mathf.Max(firstY, _boardBottom - radius - labelSpace[layers]);
            if (DfsDemo)
            {
                // Keep the last row above the stack and use the space above to spread out the tree.
                bottom = lastY;
                top = Mathf.Max(firstY, bottom - layers * _nodeSize * 1.35f - gapSpace);
            }
            else if (balancedBst)
            {
                float middle = Mathf.Lerp(firstY, lastY, _demo ? .5f : .42f);
                float preferredPitch = InsertionDemo ? _nodeSize * 1.45f + 10 :
                    Mathf.Max(_nodeSize + 14, Mathf.Min(_demo ? 140 : 175, lane * .72f + 16));
                float height = Mathf.Min(lastY - firstY, layers * preferredPitch);
                top = Mathf.Clamp(middle - height / 2, firstY, lastY - height);
                bottom = top + height;
            }
            else if (_lesson.IsBasics && !_demo)
            {
                float middle = (firstY + lastY) / 2;
                float halfTree = Mathf.Min((_shortScreen ? 82 : 115) * Mathf.Max(1, layers) / 2f, (lastY - firstY) / 2);
                top = middle - halfTree;
                bottom = layers == 0 ? top : middle + halfTree;
            }
            float pitch = layers == 0 ? 0 : Mathf.Max(0, Mathf.Min((lastY - firstY - gapSpace) / layers,
                Mathf.Max(_nodeSize + rowGap, (bottom - top - gapSpace) / layers)));
            var rowY = new float[layers + 1];
            rowY[0] = layers == 0 ? Mathf.Clamp((top + bottom) / 2, firstY, lastY)
                : Mathf.Clamp(top, firstY, Mathf.Max(firstY, lastY - layers * pitch - gapSpace));
            for (int row = 1; row <= layers; row++) rowY[row] = rowY[row - 1] + pitch + labelSpace[row - 1];
            void Assign(int slot, float startX, float laneWidth)
            {
                if (!weights.TryGetValue(slot, out float length)) return;
                int left = BinaryTreeSlots.Left(slot);
                _points[slot] = new Vector2(startX + length * laneWidth / 2, rowY[BinaryTreeSlots.Depth(slot)]);
                Assign(left, startX, laneWidth);
                Assign(BinaryTreeSlots.Right(slot), startX + weights.GetValueOrDefault(left, emptyBranchWidth) * laneWidth, laneWidth);
            }
            if (touchPortrait)
            {
                float step = Mathf.Min(columnPitch, _nodeSize * 1.65f);
                float origin = centerX - (firstColumn + lastColumn) / 2 * step;
                foreach (var (slot, column) in columns)
                    _points[slot] = new Vector2(origin + column * step, rowY[BinaryTreeSlots.Depth(slot)]);
            }
            else if (InsertionDemo)
            {
                // Reserve the last row from the start so opening or filling the slot never shifts the tree.
                foreach (int slot in slots)
                {
                    int row = BinaryTreeSlots.Depth(slot), count = 1 << row;
                    float x = centerX + span * ((slot - count + 1.5f) / count - .5f);
                    _points[slot] = new Vector2(x, rowY[row]);
                }
            }
            else if (splitRoot)
            {
                float leftEdge = centerX - span / 2;
                _points[0] = new Vector2(centerX, rowY[0]);
                Assign(BinaryTreeSlots.Left(0), leftEdge, leftLane);
                Assign(BinaryTreeSlots.Right(0), leftEdge + leftSpan, rightLane);
            }
            else Assign(0, centerX - span / 2, lane);
        }

        private static Dictionary<int, float> CompactTreeColumns(HashSet<int> slots)
        {
            const float branchOffset = .42f, nodeSpacing = 1.12f;
            var ordered = new List<int>();
            void VisitInOrder(int slot)
            {
                if (!slots.Contains(slot)) return;
                VisitInOrder(BinaryTreeSlots.Left(slot));
                ordered.Add(slot);
                VisitInOrder(BinaryTreeSlots.Right(slot));
            }
            VisitInOrder(0);

            // In each direction, pack from the edge while keeping adjacent nodes apart
            // and each child on the correct side of its parent.
            Dictionary<int, float> Pack(IEnumerable<int> order, bool fromLeft)
            {
                var packed = new Dictionary<int, float>();
                var lastInRow = new Dictionary<int, float>();
                foreach (int slot in order)
                {
                    int depth = BinaryTreeSlots.Depth(slot);
                    float x = lastInRow.TryGetValue(depth, out float neighbor) ? neighbor + nodeSpacing : 0;
                    int child = fromLeft ? BinaryTreeSlots.Left(slot) : BinaryTreeSlots.Right(slot);
                    if (packed.TryGetValue(child, out float childColumn))
                        x = Mathf.Max(x, childColumn + branchOffset);
                    if (packed.TryGetValue(BinaryTreeSlots.Parent(slot), out float parentColumn))
                        x = Mathf.Max(x, parentColumn + branchOffset);
                    packed[slot] = lastInRow[depth] = x;
                }
                return packed;
            }

            var left = Pack(ordered, true);
            ordered.Reverse();
            var right = Pack(ordered, false);
            float end = left.Values.Max();
            return ordered.ToDictionary(slot => slot, slot => (left[slot] + end - right[slot]) / 2);
        }

        private NodeControl GetNode(int i)
        {
            if (i == _nodePool.Count)
            {
                var face = Disc(_nodes, "Node", true);
                var art = face.gameObject.AddComponent<CanvasGroup>();
                var button = face.gameObject.AddComponent<UnityEngine.UI.Button>();
                button.targetGraphic = face;
                button.transition = UnityEngine.UI.Selectable.Transition.None;
                var drag = face.gameObject.AddComponent<TreeDragSource>();
                drag.Lesson = _lesson;
                button.onClick.AddListener(() => _lesson.Node(drag.Item));
                var number = _ui.Text(face.transform, "Value", "", 20, true);
                Stretch(number.rectTransform);
                var card = Line(face.transform, "Concept card");
                card.sprite = _conceptCard;
                card.color = Color.white;
                card.type = UnityEngine.UI.Image.Type.Sliced;
                var tag = _ui.Text(card.transform, "Concept labels", "", 10, true);
                Stretch(tag.rectTransform);
                tag.textWrappingMode = TextWrappingModes.NoWrap;
                _nodePool.Add(new NodeControl { Button = button, Face = face, Art = art, Number = number, TagCard = card, Tag = tag, Drag = drag });
            }
            _nodePool[i].Face.gameObject.SetActive(true);
            return _nodePool[i];
        }

        private float ConceptFont => _demo ? DemoTextSize : _narrow || _shortScreen ? 13 : 17;
        private float ConceptWidthLimit => _demo ? Mathf.Min(120, _width * .28f) :
            _narrow ? Mathf.Min(82, _width * .21f) : _shortScreen ? 90 : 120;

        private float ConceptHeight(string text) => (1 + text.Count(ch => ch == '\n')) * ConceptFont * 1.42f + 10;

        private void DrawNodeLabel(NodeControl node, string concept, string hint, bool above)
        {
            bool attached = concept.Length > 0;
            node.TagCard.enabled = attached;
            node.Tag.text = attached ? concept : hint;
            node.Tag.fontSize = attached ? ConceptFont : DfsDemo ? DemoTextSize : 10;
            node.Tag.alignment = attached ? TextAlignmentOptions.Center : TextAlignmentOptions.Top;
            node.Tag.margin = attached ? new Vector4(0, 2, 0, 6) : Vector4.zero;
            if (!attached)
            {
                float hintHeight = DfsDemo ? DemoTextHeight : 30;
                Box(node.TagCard.rectTransform, (_nodeSize - 76) / 2, above ? -22 : _nodeSize + 4, 76, hintHeight);
                return;
            }
            float width = Mathf.Clamp(node.Tag.GetPreferredValues().x + 22, 44, ConceptWidthLimit);
            float height = ConceptHeight(concept);
            Box(node.TagCard.rectTransform, (_nodeSize - width) / 2, _nodeSize + 7, width, height);
            float corner = _narrow || _shortScreen ? 9 : 12;
            node.TagCard.pixelsPerUnitMultiplier = _conceptCard.border.x / (corner * node.TagCard.pixelsPerUnit);
        }

        private void DrawWire(int index, Vector2 from, Vector2 to, bool lit, bool connected)
        {
            if (index == _wirePool.Count)
            {
                var edge = Rect(_wires, "Parent–child wire").gameObject.AddComponent<GraphLinkGraphic>();
                Stretch(edge.rectTransform);
                edge.raycastTarget = false;
                _wirePool.Add(edge);
            }
            var line = _wirePool[index];
            line.gameObject.SetActive(true);
            float stroke = connected ? (_shortScreen ? 6 : _narrow ? 7 : _demo ? 11 : 9) : 3;
            var core = !connected ? new Color32(85, 72, 135, 200) : lit ? Mint : new Color32(107, 114, 128, 255);
            float trim = _nodeSize * (BfsDemo ? .48f : .42f);
            line.Draw(from, to, (from + to) / 2, trim, core, stroke, false,
                connected ? new Color32(48, 52, 59, 255) : null, dashed: !connected);
        }

        private (bool Show, bool Labels, int Columns, float Width, float Height, float Gap, float Center, float Y, float Top) SupplyLayout(
            TreeLessonRound round)
        {
            var items = round.Supply;
            bool insertion = _lesson.Kind == TreeLessonKind.Insert;
            float right = _width - 16;
            bool labels = items.Count > 0 && round.ItemText(items[0]) != items[0].ToString();
            bool show = items.Count > 0;
            int columns = labels ? 6 : 7;
            float gap = _narrow || _shortScreen ? 6 : 12;
            int largestRow = Mathf.Max(1, Mathf.Min(columns, items.Count));
            float cap = labels ? (_narrow || _shortScreen ? 52 : 68) : _shortScreen ? 56 : _narrow ? 76 : _demo ? 88 : 100;
            if (insertion) cap = _shortScreen ? 66 : _narrow ? 86 : 118;
            // Reserve gap space on the build rail so returning another node lengthens even a nearly full row.
            int gaps = _lesson.IsBasics && !_demo && !labels ? columns - 1 : largestRow - 1;
            float width = Mathf.Min(cap, (right - 16 - gaps * gap) / largestRow);
            float height = labels ? width * _conceptTag.rect.height / _conceptTag.rect.width : width;
            int rows = (items.Count + columns - 1) / columns;
            float center = Mathf.Min(_width / 2, right - largestRow * (width + gap) / 2);
            float y = _demo && labels ? Mathf.Min(_railY, _footerTop - height / 2 - 12) : _railY;
            bool reserve = show || insertion;
            float top = reserve ? y - Mathf.Max(0, rows - 1) * (height + 5) - height / 2 : float.PositiveInfinity;
            return (show, labels, columns, width, height, gap, center, y, top);
        }

        private void DrawSupply(TreeLessonRound round, int? selected, bool enabled, bool returnNodes,
            (bool Show, bool Labels, int Columns, float Width, float Height, float Gap, float Center, float Y, float Top) layout)
        {
            var items = round.Supply;
            _supplyItems.Clear();
            var (show, labels, columns, width, height, gap, center, y, _) = layout;
            int rows = (items.Count + columns - 1) / columns;
            for (int i = 0; i < items.Count; i++)
            {
                if (i == _supply.Count)
                {
                    var button = _ui.Action(_board, "Supply", "", null, () => { });
                    button.gameObject.AddComponent<CanvasGroup>();
                    button.transition = UnityEngine.UI.Selectable.Transition.None;
                    var input = button.gameObject.AddComponent<TreeDragSource>();
                    input.Lesson = _lesson;
                    input.Supply = true;
                    button.onClick.AddListener(() => _lesson.Supply(input.Item));
                    _supply.Add(button);
                    var face = Disc(button.transform, "Node face", false);
                    Stretch(face.rectTransform);
                    face.transform.SetAsFirstSibling();
                    _supplyFaces.Add(face);
                }
                int item = items[i];
                var tile = _supply[i];
                tile.gameObject.SetActive(show);
                tile.name = "Supply " + item;
                tile.GetComponent<TreeDragSource>().Item = item;
                tile.interactable = enabled;
                tile.image.type = UnityEngine.UI.Image.Type.Simple;
                tile.image.sprite = labels ? _conceptTag : null;
                tile.image.color = !labels ? Color.clear : item == selected ? new Color32(255, 215, 125, 255) : Color.white;
                var disc = _supplyFaces[i];
                disc.gameObject.SetActive(!labels);
                disc.Paint(item == selected ? new Color32(255, 170, 69, 255) : Gold);
                TokenText(Label(tile), round.ItemText(item), new Vector2(width, height), labels);
                int row = i / columns;
                int rowCount = Mathf.Min(columns, items.Count - row * columns);
                var point = new Vector2(center + (i % columns - (rowCount - 1) * .5f) * (width + gap),
                    y - (rows - row - 1) * (height + 5));
                if (show) _supplyItems.Add(item, (point, tile.GetComponent<CanvasGroup>()));
                At(RectOf(tile), point, width, height);
            }
            for (int i = items.Count; i < _supply.Count; i++) _supply[i].gameObject.SetActive(false);
            _supplyLine.gameObject.SetActive(!InsertionDemo && (show || returnNodes));
            _supplyLine.color = new Color32(85, 72, 135, 255);
            float step = width + gap;
            int count = Mathf.Min(columns, items.Count);
            _supplyLineCenter = new Vector2(center, y + height / 2 + 7);
            _supplyLineRestWidth = width + Mathf.Max(0, count - 1) * step;
            float maxWidth = 2 * Mathf.Min(center - 4, _width - center - 4);
            _supplyLineExpandedWidth = Mathf.Min(maxWidth, _supplyLineRestWidth + step);
            float halfTarget = Mathf.Min(maxWidth / 2, _supplyLineExpandedWidth / 2 + 12);
            _supplyReturnArea = returnNodes ? UnityEngine.Rect.MinMaxRect(center - halfTarget, y - height / 2 - 10,
                center + halfTarget, _supplyLineCenter.y + 24) : default;
            _supplyLineWidth = _supplyLineRestWidth;
            PositionSupplyLine();
        }

        private void PositionSupplyLine() => Box(_supplyLine.rectTransform, _supplyLineCenter.x - _supplyLineWidth / 2,
            _supplyLineCenter.y, _supplyLineWidth, 2);

        internal void UpdateSupplyLine(float delta)
        {
            float target = _supplyLineExpanded ? _supplyLineExpandedWidth : _supplyLineRestWidth;
            if (_supplyLineWidth == target) return;
            _supplyLineWidth = Mathf.MoveTowards(_supplyLineWidth, target, 850 * delta);
            PositionSupplyLine();
        }

        private float DfsGuideHeight => Mathf.Ceil(_notice.fontSizeMax * 1.25f) + 4;
        private float BstGuideOffset => DemoTextHeight / 2 + 6;

        private void DrawTeachingGuide()
        {
            if (_dfsGuide)
            {
                _dfsGuide.gameObject.SetActive(DfsDemo);
                if (DfsDemo)
                {
                    _dfsGuide.fontSize = _notice.fontSize;
                    Box(_dfsGuide.rectTransform, 0, _hudBottom, _width, DfsGuideHeight);
                }
            }

            bool bst = _demo && !_lesson.IsBasics && !_lesson.Traversal;
            int count = BfsDemo ? 3 : bst ? 1 : 0;
            for (int i = 0; i < count; i++)
            {
                if (i == _teachingGuide.Count)
                {
                    var host = BfsDemo ? Line(_board, "Level guide").rectTransform :
                        _ui.Art(_board, "Traversal step", "tile").rectTransform;
                    var label = _ui.Text(host, "Guide label", "", 14, true);
                    Stretch(label.rectTransform);
                    _teachingGuide.Add(label);
                }
                var text = _teachingGuide[i];
                var rect = (RectTransform)text.transform.parent;
                var image = rect.GetComponent<UnityEngine.UI.Image>();
                rect.gameObject.SetActive(true);
                text.fontSize = DemoTextSize;
                if (BfsDemo)
                {
                    var nodes = _points.Where(pair => BinaryTreeSlots.Depth(pair.Key) == i).Select(pair => pair.Value).ToArray();
                    rect.gameObject.SetActive(nodes.Length > 0);
                    if (nodes.Length == 0) continue;
                    float left = nodes.Min(point => point.x) - _nodeSize / 2;
                    float right = nodes.Max(point => point.x) + _nodeSize / 2;
                    Box(rect, left, nodes[0].y + _nodeSize / 2 + BfsLevelGuideOffset,
                        right - left, BfsLevelGuideHeight);
                    image.color = new Color32(81, 71, 138, 255);
                    text.text = $"Tầng {i}";
                    text.alignment = TextAlignmentOptions.MidlineRight;
                    text.fontSize = BfsLevelFontSize;
                    Box(text.rectTransform, -BfsLevelGutter, -(_nodeSize + BfsLevelTextHeight) / 2 - BfsLevelGuideOffset,
                        _bfsLevelLabelWidth, BfsLevelTextHeight);
                }
                else
                {
                    image.color = Color.clear;
                    text.text = "Trái < Gốc < Phải";
                    At(rect, new Vector2(_points[0].x, _points[0].y - _nodeSize / 2 - BstGuideOffset),
                        DemoLabelWidth(text, text.text), DemoTextHeight);
                }
            }
            for (int i = count; i < _teachingGuide.Count; i++) _teachingGuide[i].transform.parent.gameObject.SetActive(false);
        }

        private void DrawRail(List<RailTile> pool, TextMeshProUGUI label, UnityEngine.UI.Image line,
            string title, IEnumerable<string> values, float y, bool visible)
        {
            bool pending = pool == _pending;
            float size = pending ? _pendingSize : _railSize;
            var entries = visible ? values.ToArray() : Array.Empty<string>();
            for (int i = 0; i < entries.Length; i++)
                PaintRailTile(pool, i, entries[i], RailPoint(i, y, pending), Vector2.one * size, 1);
            HideRailTiles(pool, entries.Length);
            label.text = title;
            label.gameObject.SetActive(visible);
            line.gameObject.SetActive(visible);
            label.alignment = TextAlignmentOptions.Left;
            label.fontSize = TraversalDemo ? DemoTextSize : 12;
            PositionRailLabel(label, y, pending);
            line.color = new Color32(85, 72, 135, 255);
            int slots = visible && !pending && !_demo
                ? Mathf.Min(entries.Length + 1, _visibleSlots.Length) : entries.Length;
            RailLength(line, y, slots, pending);
        }

        private void PositionRailLabel(TextMeshProUGUI label, float y, bool pending)
        {
            float left = pending ? _pendingLeft : _railLeft;
            float labelRoom = TraversalDemo ? (pending ? _pendingDemoLabelWidth : _resultDemoLabelWidth) : _narrow ? 70 : 108;
            float height = TraversalDemo ? Mathf.Max(30, DemoTextHeight) : 30;
            Box(label.rectTransform, Mathf.Max(8, left - labelRoom), y - height / 2, labelRoom - 5, height);
        }

        private void MoveTraversalDemoRails(TreeLessonRound round, float pendingCount, float outputCount)
        {
            CenterTraversalDemoRails(pendingCount, outputCount);
            PositionRailLabel(_pendingName, _railY - _railStep, pending: true);
            DrawRail(_output, _outputName, _outputLine, "Kết quả",
                round.Output.Select(value => value.ToString()), _railY, true);
        }

        private void RailLength(UnityEngine.UI.Image line, float y, float count, bool pending)
        {
            float size = pending ? _pendingSize : _railSize;
            float left = pending ? _pendingLeft : _railLeft;
            Box(line.rectTransform, left, y + size / 2 + RailBaselineGap, RailCardWidth(count, size), 3);
        }

        private int PendingEndIndex(int count) => count <= 0 ? -1 : DfsStack ? count - 1 : 0;

        private Vector2? PendingEndOrigin(int count, float y)
        {
            int index = PendingEndIndex(count);
            if (index < 0) return null;
            Vector2 point = RailPoint(index, y, true);
            return TraversalRailMarker.Above(new Vector2(point.x, -point.y), _pendingSize);
        }

        private void ShowPendingEnd(int index, Vector2? origin = null, float progress = 1) =>
            TraversalRailMarker.Follow(_pendingEnd, index < 0 ? null : _pending[index].Face.rectTransform, origin, progress);

        private static void HideRailTiles(List<RailTile> pool, int from)
        {
            for (int i = from; i < pool.Count; i++) pool[i].Face.gameObject.SetActive(false);
        }

        private static string PendingText(TreeLessonRound round, int entry) =>
            round.Nodes[entry < 0 ? ~entry : entry].ToString();

        private void PaintRailTile(List<RailTile> pool, int index, string value, Vector2 point, Vector2 size, float square)
        {
            while (index >= pool.Count)
            {
                bool waiting = pool == _pending;
                bool dfsWaiting = waiting && _lesson.Kind == TreeLessonKind.Dfs;
                var face = _ui.Art(_board, waiting ? "Waiting tile" : "Result tile", dfsWaiting ? "tile" : "tile-correct");
                var disc = Disc(face.transform, "Round face", false);
                disc.Paint(dfsWaiting ? Gold : Mint);
                Stretch(disc.rectTransform);
                var art = disc.gameObject.AddComponent<CanvasGroup>();
                var number = _ui.Text(face.transform, "Value", "", 16, true);
                Stretch(number.rectTransform);
                var newTile = new RailTile { Face = face, Round = art, Number = number };
                if (dfsWaiting)
                {
                    newTile.StackButton = face.gameObject.AddComponent<Button>();
                    newTile.StackButton.targetGraphic = face;
                    newTile.StackButton.transition = Selectable.Transition.None;
                    newTile.StackButton.onClick.AddListener(_lesson.TakeStackTop);
                    newTile.StackFocus = face.gameObject.AddComponent<Outline>();
                    newTile.StackFocus.effectColor = new Color32(255, 244, 183, 255);
                    newTile.StackFocus.effectDistance = new Vector2(2, -2);
                }
                pool.Add(newTile);
            }
            var tile = pool[index];
            tile.Face.gameObject.SetActive(true);
            if (tile.StackButton)
            {
                tile.StackButton.interactable = false;
                tile.StackFocus.enabled = false;
                tile.Face.raycastTarget = false;
                tile.Face.raycastPadding = Vector4.zero;
            }
            tile.Face.color = new Color(1, 1, 1, square);
            tile.Round.gameObject.SetActive(square < 1);
            tile.Round.alpha = 1 - square;
            tile.Number.text = value;
            tile.Number.fontSize = Mathf.Clamp(size.x * Mathf.Lerp(.36f, .45f, square), 11, 37);
            At(tile.Face.rectTransform, point, size.x, size.y);
            if (size.x != (pool == _pending ? _pendingSize : _railSize) || square < 1) tile.Face.transform.SetAsLastSibling();
        }

        private void FlyToRail(List<RailTile> pool, int index, int value, Vector2 from, Vector2 to, float size,
            float arc, float progress, bool round)
        {
            float t = Mathf.SmoothStep(0, 1, progress);
            Vector2 point = Vector2.Lerp(from, to, t);
            point.y -= arc * Mathf.Sin(Mathf.PI * t);
            float landing = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.82f, 1, progress));
            float width = Mathf.Lerp(size, pool == _pending ? _pendingSize : _railSize, t);
            var shape = new Vector2(width * (1 + .07f * landing), width * (1 - .09f * landing));
            float square = round ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.22f, .84f, progress)) : 1;
            PaintRailTile(pool, index, value.ToString(), point, shape, square);
        }

        internal void AddChildMotion(TreeLessonRound before, TreeLessonRound after, int slot, bool accepted, float progress)
        {
            if (!accepted)
            {
                SetRing(slot, Red);
                return;
            }

            float y = _railY - _railStep;
            int start = before.Pending.Count;
            int end = PendingEndIndex(start);
            Vector2? origin = null;
            float handoff = 1;
            float waitingCount = start;
            float stagger = after.Pending.Count - start > 1 ? .20f : 0;
            for (int i = start; i < after.Pending.Count; i++)
            {
                float delay = (i - start) * stagger;
                if (progress < delay) break;
                int entry = after.Pending[i];
                int node = entry < 0 ? ~entry : entry;
                float arrival = Mathf.InverseLerp(delay, delay + 1 - stagger, progress);
                FlyToRail(_pending, i, after.Nodes[node], _points[node], RailPoint(i, y, true), _nodeSize, 20, arrival, true);
                waitingCount = i + Mathf.SmoothStep(0, 1, arrival);
                if ((DfsStack || end < 0) && arrival >= TraversalRailMarker.ArrivalStart)
                {
                    origin = end < 0 ? null : TraversalRailMarker.Above(_pending[end].Face.rectTransform);
                    end = i;
                    handoff = Mathf.InverseLerp(TraversalRailMarker.ArrivalStart, 1, arrival);
                }
            }
            RailLength(_pendingLine, y, waitingCount, true);
            ShowPendingEnd(end, origin, handoff);
        }

        internal void RemoveStackTopMotion(int before, int after, float progress)
        {
            if (after == before) return;
            float y = _railY - _railStep;
            HideRailTiles(_pending, after);
            RailLength(_pendingLine, y, Mathf.SmoothStep(before, after, progress), true);
            ShowPendingEnd(PendingEndIndex(after), PendingEndOrigin(before, y), progress);
        }

        internal void Transfer(TreeLessonRound round, TraversalTransfer transfer, int[] route, float progress, Vector2? dropPoint)
        {
            float time = progress * transfer.Duration;
            float pendingY = _railY - _railStep;
            float collect = Mathf.InverseLerp(transfer.TakeAt, transfer.DropAt, time);
            if (TraversalDemo)
            {
                float count = time >= transfer.TakeAt
                    ? Mathf.SmoothStep(transfer.Before.Length, transfer.After.Length,
                        Mathf.InverseLerp(transfer.TakeAt, transfer.Duration, time))
                    : transfer.Opening ? Mathf.Min(transfer.Before.Length, time / TraversalTransfer.PushGap) : transfer.Before.Length;
                MoveTraversalDemoRails(round, count, round.Output.Count + Mathf.SmoothStep(0, 1, collect));
            }
            float travel = Mathf.InverseLerp(0, Mathf.Max(.24f, transfer.TakeAt), time);
            bool recorded = _lesson.Kind == TreeLessonKind.Dfs && time >= transfer.DropAt;
            PlaceRing(_demo ? _points[transfer.Slot] : RoutePoint(route, travel), recorded ? Mint : Gold);
            if (recorded)
            {
                int index = Array.IndexOf(_visibleSlots, transfer.Slot);
                if (index >= 0) _nodePool[index].Face.Paint(Mint);
            }

            if (time < transfer.TakeAt)
            {
                int shown = 0;
                int arrived = 0;
                float arrivalProgress = 1;
                for (int i = 0; i < transfer.Before.Length; i++)
                {
                    int slot = transfer.Before[i];
                    float start = i * TraversalTransfer.PushGap;
                    if (transfer.Opening && time < start) break;
                    Vector2 destination = RailPoint(i, pendingY, true);
                    if (transfer.Opening)
                    {
                        float arrival = Mathf.InverseLerp(start, start + TraversalTransfer.PushDuration, time);
                        FlyToRail(_pending, i, round.Nodes[slot], _points[slot], destination, _nodeSize, 20, arrival, true);
                        if (arrival >= TraversalRailMarker.ArrivalStart)
                        {
                            arrived++;
                            if (DfsStack || i == 0) arrivalProgress = Mathf.InverseLerp(TraversalRailMarker.ArrivalStart, 1, arrival);
                        }
                    }
                    else PaintRailTile(_pending, i, PendingText(round, slot), destination, Vector2.one * _pendingSize, 1);
                    shown++;
                }
                HideRailTiles(_pending, shown);
                RailLength(_pendingLine, pendingY, shown, true);
                ShowPendingEnd(PendingEndIndex(transfer.Opening ? arrived : shown),
                    transfer.Opening && DfsStack ? PendingEndOrigin(arrived - 1, pendingY) : null, arrivalProgress);
                if (_demo) DrawDemoHand(_points[transfer.Slot], travel, _nodeSize / 2);
                return;
            }

            if (dropPoint.HasValue && collect < 1) MoveSource(transfer.Slot, false);
            else RestoreSource();
            int outputIndex = round.Output.Count;
            FlyToRail(_output, outputIndex, round.Nodes[transfer.Slot], dropPoint ?? RailPoint(transfer.TakeIndex, pendingY, true),
                RailPoint(outputIndex, _railY, false), dropPoint.HasValue ? _nodeSize : _pendingSize, dropPoint.HasValue ? 14 : 26,
                collect, dropPoint.HasValue);
            RailLength(_outputLine, _railY, outputIndex + Mathf.SmoothStep(0, 1, collect), false);
            if (_demo && time < transfer.PushAt)
            {
                float t = Mathf.SmoothStep(0, 1, collect);
                Vector2 start = RailPoint(transfer.TakeIndex, pendingY, true), end = RailPoint(outputIndex, _railY, false);
                Vector2 hand = Vector2.Lerp(start, end, t) - Vector2.up * (26 * Mathf.Sin(Mathf.PI * t));
                DrawDemoHand(hand, collect, Mathf.Lerp(_pendingSize, _railSize, t) / 2);
            }
            else if (_demo) _hand.gameObject.SetActive(false);

            float slide = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(transfer.TakeAt, transfer.TakeAt + .24f, time));
            int arrivals = 0;
            float waitingCount = 0;
            int endIndex = -1;
            Vector2? endOrigin = PendingEndOrigin(transfer.Before.Length, pendingY);
            float endProgress = Mathf.InverseLerp(transfer.TakeAt, transfer.TakeAt + .22f, time);
            for (int i = 0; i < transfer.After.Length; i++)
            {
                int slot = transfer.After[i];
                int previous = Array.IndexOf(transfer.Before, slot);
                Vector2 destination = RailPoint(i, pendingY, true);
                if (previous >= 0 && !(transfer.Opening && dropPoint.HasValue))
                {
                    PaintRailTile(_pending, i, PendingText(round, slot), Vector2.Lerp(RailPoint(previous, pendingY, true), destination, slide),
                        Vector2.one * _pendingSize, 1);
                    waitingCount = Mathf.Max(waitingCount, Mathf.Lerp(previous + 1, i + 1, slide));
                    if (DfsStack || i == 0) endIndex = i;
                    continue;
                }
                float start = previous >= 0 ? previous * .06f : transfer.PushAt + arrivals++ * TraversalTransfer.PushGap;
                var arrival = Mathf.InverseLerp(start, start + TraversalTransfer.PushDuration, time);
                if (time >= start)
                {
                    FlyToRail(_pending, i, round.Nodes[slot], _points[slot], destination, _nodeSize, 20, arrival, true);
                    waitingCount = Mathf.Max(waitingCount, i + Mathf.SmoothStep(0, 1, arrival));
                    if ((DfsStack || i == 0) && arrival >= TraversalRailMarker.ArrivalStart)
                    {
                        endOrigin = endIndex >= 0 ? TraversalRailMarker.Above(_pending[endIndex].Face.rectTransform) : null;
                        endIndex = i;
                        endProgress = Mathf.InverseLerp(TraversalRailMarker.ArrivalStart, 1, arrival);
                    }
                }
                else if (i < _pending.Count) _pending[i].Face.gameObject.SetActive(false);
            }
            HideRailTiles(_pending, transfer.After.Length);
            RailLength(_pendingLine, pendingY, waitingCount, true);
            ShowPendingEnd(endIndex, endOrigin, endProgress);
        }

        private Vector2 RoutePoint(int[] route, float progress)
        {
            float along = progress * (route.Length - 1);
            int index = Mathf.FloorToInt(along);
            return Vector2.Lerp(_points[route[index]], _points[route[Mathf.Min(index + 1, route.Length - 1)]], along - index);
        }

        private Vector2 RailPoint(int index, float y, bool pending)
        {
            float size = pending ? _pendingSize : _railSize;
            return new Vector2((pending ? _pendingLeft : _railLeft) + size / 2 + index * (size + RailGap), y);
        }

        internal Vector2 Local(Vector2 screen, Camera camera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_ui.Stage, screen, camera, out var point);
            return new Vector2(point.x + _width / 2, _height / 2 - point.y);
        }

        internal int SlotAt(Vector2 point)
        {
            if (UnityEngine.Device.Application.isMobilePlatform)
            {
                foreach (int slot in _visibleSlots)
                {
                    Vector2 delta = _points[slot] - point;
                    float half = NodeTouchSize(slot) / 2;
                    if (Mathf.Abs(delta.x) <= half && Mathf.Abs(delta.y) <= half) return slot;
                }
                return -1;
            }
            foreach (int slot in _visibleSlots)
                if ((_points[slot] - point).sqrMagnitude <= _nodeSize * _nodeSize / 4) return slot;
            return -1;
        }

        private float NodeTouchSize(int slot) =>
            TouchNodeSize(_points[slot], _nodeSize, _visibleSlots.Select(other => _points[other]));

        internal bool OverResult(Vector2 point) => _outputLine.gameObject.activeSelf &&
            point.x >= _railLeft - 4 && point.x <= _railLeft + _outputLine.rectTransform.rect.width + 4 &&
            Mathf.Abs(point.y - _railY) <= _railSize / 2 + 6;
        internal bool OverSupply(Vector2 point) => _supplyReturnArea.Contains(point);
        private Vector2 TrayPoint => new(RectOf(_tray).anchoredPosition.x, -RectOf(_tray).anchoredPosition.y);
        internal bool OverTray(Vector2 point) => _tray.gameObject.activeSelf &&
            (point - TrayPoint).sqrMagnitude <= Mathf.Pow(RectOf(_tray).rect.width / 2 + 10, 2);

        private static string NodeText(TreeLessonRound round, int slot)
        {
            if (!round.Nodes.TryGetValue(slot, out int value)) return "+";
            return round.IsValueRevealed(slot) ? value.ToString() : "?";
        }

        internal void DragToken(TreeLessonRound round, int item, bool supply, Vector2 point)
        {
            _supplyLineExpanded = !supply && OverSupply(point);
            Vector2 size = MoveSource(item, supply, !supply && _lesson.Kind == TreeLessonKind.Delete && item == round.Cursor);
            if (_supplyLineExpanded) point.y = Mathf.Min(point.y, _height - size.y / 2 - 4);
            Ghost(supply ? round.ItemText(item) : NodeText(round, item), point, size, Gold,
                supply && round.Expected.Kind == TreeMoveKind.Label);
        }

        private Vector2 MoveSource(int item, bool supply, bool hideRing = false)
        {
            CanvasGroup source = null;
            if (supply)
                source = _supplyItems.GetValueOrDefault(item).Art;
            else
            {
                int index = Array.IndexOf(_visibleSlots, item);
                if (index >= 0) source = _nodePool[index].Art;
            }
            if (_movingSource != source)
            {
                RestoreSource();
                _movingSource = source;
                if (source) source.alpha = 0;
                _restoreRing = source && hideRing && _ring.gameObject.activeSelf;
                if (_restoreRing) _ring.gameObject.SetActive(false);
            }
            return source ? ((RectTransform)source.transform).rect.size : Vector2.one * _nodeSize;
        }

        private void RestoreSource()
        {
            if (_movingSource) _movingSource.alpha = 1;
            _movingSource = null;
            if (_restoreRing) _ring.gameObject.SetActive(true);
            _restoreRing = false;
        }

        internal void ClearGhost()
        {
            _supplyLineExpanded = false;
            RestoreSource();
            _ghost.gameObject.SetActive(false);
        }

        internal bool Wave(TreeLessonRound round, float elapsed)
        {
            const float stagger = .07f, pulse = .30f, hold = .30f;
            int nodeIndex = 0;
            for (int i = 0; i < _visibleSlots.Length; i++)
            {
                if (!round.Nodes.ContainsKey(_visibleSlots[i])) continue;
                float phase = Mathf.Clamp01((elapsed - nodeIndex++ * stagger) / pulse);
                if (phase <= 0) continue;
                var face = _nodePool[i].Face;
                face.Paint(Mint);
                face.rectTransform.localScale = Vector3.one * (1 + .09f * Mathf.Sin(phase * Mathf.PI));
            }
            return elapsed >= Mathf.Max(0, nodeIndex - 1) * stagger + pulse + hold;
        }

        internal void DemoCue(TreeLessonRound round, TreeDemoStep step, float progress, bool animating, TraversalTransfer transfer)
        {
            float travel = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.1f, .82f, progress));
            float lift = Mathf.Min(7, _nodeSize * .13f) *
                Mathf.Pow(Mathf.Sin(Mathf.PI * progress * (step.Teaching ? 2 : 1)), 2);
            if (_lesson.Kind == TreeLessonKind.Bfs)
            {
                int level = BinaryTreeSlots.Depth(step.To);
                for (int i = 0; i < _teachingGuide.Count; i++)
                    _teachingGuide[i].transform.parent.GetComponent<UnityEngine.UI.Image>().color =
                        i == level ? Mint : new Color32(81, 71, 138, 255);
            }

            switch (step.Cue)
            {
                case TreeDemoCue.Follow:
                    if (!_points.TryGetValue(step.From, out var from) || !_points.TryGetValue(step.To, out var to)) break;
                    if (round.ComparisonValue.HasValue && !_lesson.IsBasics && BinaryTreeSlots.Parent(step.To) == step.From)
                    {
                        int other = step.To == BinaryTreeSlots.Left(step.From)
                            ? BinaryTreeSlots.Right(step.From) : BinaryTreeSlots.Left(step.From);
                        int sibling = Array.IndexOf(_visibleSlots, other);
                        if (sibling >= 0) _nodePool[sibling].Art.alpha = .5f;
                    }
                    Vector2 control = (from + to) / 2;
                    if (step.From != BinaryTreeSlots.Parent(step.To) && step.To != BinaryTreeSlots.Parent(step.From))
                        control.y -= Mathf.Min(30, _nodeSize * .52f);
                    bool opening = !round.Nodes.ContainsKey(step.To);
                    DrawDemoArrow(from, to, control, opening ? _nodeSize * .33f : _nodeSize * .56f + 3);
                    Vector2 point = _cueArrow.PointAt(travel);
                    float arrival = Mathf.InverseLerp(.86f, 1, travel);
                    DrawDemoHand(Vector2.Lerp(point, to, arrival), progress, _nodeSize * .42f * arrival);
                    if (progress >= .80f) FloatDemoNode(step.To, lift);
                    break;
                case TreeDemoCue.Frontier:
                    var waiting = round.VisitFrontier;
                    float y = _railY - _railStep;
                    if (round.Pending.Count == 0)
                    {
                        MoveTraversalDemoRails(round, waiting.Count, round.Output.Count);
                        DrawRail(_pending, _pendingName, _pendingLine, _lesson.Kind == TreeLessonKind.Bfs ? "Queue" : "Stack",
                            waiting.Select(entry => PendingText(round, entry)), y, true);
                    }
                    for (int i = 0; i < waiting.Count; i++)
                    {
                        if (waiting[i] != step.To) continue;
                        Vector2 tilePoint = RailPoint(i, y, true) - Vector2.up * lift;
                        At(_pending[i].Face.rectTransform, tilePoint, _pendingSize);
                        break;
                    }
                    ShowPendingEnd(PendingEndIndex(waiting.Count));
                    FloatDemoNode(step.To, lift);
                    break;
                case TreeDemoCue.Explain:
                case TreeDemoCue.Inspect:
                case TreeDemoCue.Pick:
                    if (_points.TryGetValue(step.To, out var focusPoint))
                    {
                        FloatDemoNode(step.To, lift);
                        if (!step.Teaching) DrawDemoHand(focusPoint - Vector2.up * lift, progress, _nodeSize / 2);
                        if (progress >= .30f && step.Card != null && !_comparisonCard.gameObject.activeSelf)
                            DrawComparison(round, step.To, step.Card);
                    }
                    else if (_supplyItems.TryGetValue(step.Move.Kind == TreeMoveKind.Visit
                        ? round.ComparisonValue ?? -1 : step.Move.Item, out var item))
                    {
                        var art = (RectTransform)item.Art.transform;
                        At(art, item.Point - Vector2.up * lift, art.rect.width, art.rect.height);
                        if (!step.Teaching) DrawDemoHand(item.Point - Vector2.up * lift, progress, art.rect.width / 2);
                    }
                    break;
                case TreeDemoCue.Record:
                    if (transfer != null)
                        Transfer(round, transfer, null, progress, null);
                    else SetRing(step.To, Mint);
                    break;
                case TreeDemoCue.Edit:
                    TreeMove move = step.Move;
                    if (animating)
                    {
                        const float dragStart = .16f;
                        if (progress < dragStart)
                        {
                            Vector2 slot = _points[move.Slot];
                            Vector2 source = move.Kind == TreeMoveKind.Replace ? _points[move.Item] : slot;
                            if (_supplyItems.TryGetValue(move.Item, out var supply)) source = supply.Point;
                            Vector2 destination = move.Kind == TreeMoveKind.Remove ? TrayPoint : slot;
                            var bend = InsertionDemo ? InsertionDragControl(source, destination) : (source + destination) / 2;
                            DrawDemoArrow(source, destination, bend, Mathf.Min(20, _nodeSize * .38f));
                        }
                        else if (_cueArrow.gameObject.activeSelf)
                            _cueArrow.gameObject.SetActive(false);
                        Motion(round, move, null, true, Mathf.InverseLerp(dragStart, .90f, progress), null);
                    }
                    else if (round.Nodes.ContainsKey(move.Slot))
                        FloatDemoNode(move.Slot, lift);
                    break;
            }
        }

        private void FloatDemoNode(int slot, float lift)
        {
            if (!_points.TryGetValue(slot, out var origin)) return;
            Vector2 point = origin - Vector2.up * lift;
            int index = Array.IndexOf(_visibleSlots, slot);
            if (index >= 0) At(_nodePool[index].Face.rectTransform, point, _nodeSize);
            PlaceRing(point, Mint);
        }

        private Vector2 InsertionDragControl(Vector2 from, Vector2 to) =>
            SideInsertionSupply ? new Vector2(from.x, _boardBottom + 14) : (from + to) / 2;

        private void DrawDemoArrow(Vector2 from, Vector2 to, Vector2 control, float trim)
        {
            if (_cueArrow.gameObject.activeSelf) return;
            _cueArrow.gameObject.SetActive(true);
            _cueArrow.transform.SetAsLastSibling();
            _cueArrow.Draw(from, to, control, trim, Mint, 7, true, Ink, arrowScale: 1.55f);
        }

        internal void Motion(TreeLessonRound round, TreeMove move, int[] route, bool accepted, float progress, Vector2? dropPoint)
        {
            float eased = accepted || dropPoint.HasValue ? Mathf.SmoothStep(0, 1, progress) : Mathf.Sin(progress * Mathf.PI) * .65f;
            if (move.Kind is TreeMoveKind.Visit or TreeMoveKind.Expand)
            {
                if (route.Length == 0 || !_points.TryGetValue(move.Slot, out var visited)) return;
                if (dropPoint is Vector2 drop)
                {
                    Ghost(NodeText(round, move.Slot), Vector2.Lerp(drop, visited, eased), MoveSource(move.Slot, false), Red);
                    return;
                }
                float travel = round.PendingName.Length > 0 && accepted ? Mathf.Clamp01(progress / .48f) : eased;
                Vector2 point = RoutePoint(route, travel);
                PlaceRing(point, accepted ? Gold : Red);
                if (_demo && accepted && progress >= .48f) DrawComparison(round, move.Slot);
                return;
            }

            if (!_points.TryGetValue(move.Slot, out Vector2 slotPoint)) return;
            bool fromSupply = move.Kind is TreeMoveKind.Place or TreeMoveKind.Label;
            bool remove = move.Kind == TreeMoveKind.Remove;
            int item = remove ? move.Slot : move.Item;
            Vector2 from = _points.GetValueOrDefault(item, slotPoint);
            if (fromSupply) from = _supplyItems.TryGetValue(item, out var supply) ? supply.Point : slotPoint;
            Vector2 to = remove ? TrayPoint : slotPoint;
            if (dropPoint.HasValue)
            {
                if (!accepted) to = from;
                from = dropPoint.Value;
            }
            string label = fromSupply ? round.ItemText(item) : NodeText(round, item);
            bool isLabel = move.Kind == TreeMoveKind.Label;
            Vector2 size = MoveSource(item, fromSupply,
                !fromSupply && _lesson.Kind == TreeLessonKind.Delete && item == round.Cursor);
            if (accepted && move.Kind == TreeMoveKind.Place) size = Vector2.Lerp(size, Vector2.one * _nodeSize, eased);
            Vector2 position = Vector2.Lerp(from, to, eased);
            if (InsertionDemo)
            {
                Vector2 bend = InsertionDragControl(from, to);
                position = Vector2.Lerp(Vector2.Lerp(from, bend, eased), Vector2.Lerp(bend, to, eased), eased);
            }
            else if (!dropPoint.HasValue) position.y -= Mathf.Sin(eased * Mathf.PI) * 16;
            Ghost(label, position, size, accepted ? Gold : Red, isLabel);
            if (_demo) DrawDemoHand(position, progress, size.x / 2);
        }

        private void DrawDemoHand(Vector2 point, float progress, float clearance = 0)
        {
            float size = (_narrow || _shortScreen ? 39 : 51) * (1 - .1f * Mathf.Sin(Mathf.PI * progress));
            size = Mathf.Min(size, Mathf.Max(20, (_footerTop - point.y) * 1.05f));
            float side = point.x + clearance + size > _width ? -1 : 1;
            float x = point.x + side * (size * .15f + clearance * .66f);
            float y = point.y + size * .39f;
            _hand.gameObject.SetActive(true);
            _hand.transform.SetAsLastSibling();
            _hand.rectTransform.localScale = new Vector3(side, 1, 1);
            At(_hand.rectTransform, new Vector2(Mathf.Clamp(x, size / 2, _width - size / 2),
                Mathf.Min(_footerTop - size * .59f, y)), size, size * 1.16f);
        }

        private void DrawComparison(TreeLessonRound round, int slot, string cue = null)
        {
            if (!_points.TryGetValue(slot, out var node)) return;
            if (cue == null)
            {
                if (round.ComparisonValue is not int target || !round.Nodes.TryGetValue(slot, out int value)) return;
                cue = $"{target} {(target == value ? "=" : target < value ? "<" : ">")} {value}";
            }
            _comparison.fontSize = DemoTextSize;
            _comparison.text = cue;
            var size = new Vector2(DemoLabelWidth(_comparison, cue) + 16, Mathf.Max(ComparisonHeight, DemoTextHeight + 8));
            float radius = _nodeSize * .55f + 6;
            bool balancedBst = _lesson.Kind is TreeLessonKind.Search or TreeLessonKind.Insert or TreeLessonKind.Delete;
            Vector2 min = new(8 + size.x / 2, _hudBottom + 4 + size.y / 2);
            float boardRight = SideInsertionSupply ? _insertDockBounds.xMin - 6 : _width - BstSideSpace;
            Vector2 max = new(boardRight - min.x, _boardBottom - 4 - size.y / 2);
            bool hasGuide = balancedBst && _demo && _teachingGuide.Count > 0;
            float guideY = hasGuide ? _points[0].y - _nodeSize / 2 - BstGuideOffset : 0;
            float guideHalfWidth = hasGuide ? _teachingGuide[0].GetPreferredValues().x / 2 + 5 : 0;

            bool Clear(Vector2 center)
            {
                if (center.x < min.x || center.x > max.x || center.y < min.y || center.y > max.y) return false;
                if (hasGuide && Mathf.Abs(center.x - _points[0].x) < guideHalfWidth + size.x / 2 &&
                    Mathf.Abs(center.y - guideY) < DemoTextHeight / 2 + size.y / 2 + 2) return false;
                if (_demo && _tray.gameObject.activeSelf)
                {
                    Vector2 bin = RectOf(_tray).rect.size;
                    Vector2 gap = center - TrayPoint;
                    if (Mathf.Abs(gap.x) < (bin.x + size.x) / 2 + 5 &&
                        Mathf.Abs(gap.y) < (bin.y + size.y) / 2 + 5) return false;
                }
                foreach (int other in _visibleSlots)
                    if (Mathf.Abs(_points[other].x - center.x) < radius + size.x / 2 &&
                        Mathf.Abs(_points[other].y - center.y) < radius + size.y / 2) return false;
                if (InsertionDemo)
                {
                    var card = new Rect(center - size / 2 - Vector2.one * 5, size + Vector2.one * 10);
                    foreach (int child in _visibleSlots)
                    {
                        int parent = BinaryTreeSlots.Parent(child);
                        if (parent < 0) continue;
                        Vector2 a = _points[parent], b = _points[child];
                        for (int i = 1; i < 12; i++)
                            if (card.Contains(Vector2.Lerp(a, b, i / 12f))) return false;
                    }
                }
                return true;
            }

            void Show(Vector2 center)
            {
                _comparisonCard.gameObject.SetActive(true);
                _comparisonCard.SetAsLastSibling();
                At(_comparisonCard, center, size.x, size.y);
            }

            var above = new Vector2(0, -radius - size.y / 2 - 5);
            var right = new Vector2(radius + size.x / 2 + 8, 0);
            var offsets = balancedBst
                ? new[] { above, right, -right, -above, above + right, above - right, right - above, -right - above }
                : new[] { above, right, -right, -above };
            foreach (var offset in offsets)
            {
                Vector2 center = node + offset;
                if (!Clear(center)) continue;
                Show(center);
                return;
            }

            if (!balancedBst) return;
            Vector2 nearest = default;
            float distance = float.PositiveInfinity;
            for (float y = min.y; y <= max.y; y += 8)
            for (float x = min.x; x <= max.x; x += 8)
            {
                Vector2 point = new(x, y);
                float offset = (point - node).sqrMagnitude;
                if (offset >= distance || !Clear(point)) continue;
                nearest = point;
                distance = offset;
            }
            if (distance < float.PositiveInfinity) Show(nearest);
        }

        private void SetRing(int slot, Color32 color)
        {
            bool visible = _points.TryGetValue(slot, out var point);
            _ring.gameObject.SetActive(visible);
            if (visible) PlaceRing(point, color);
        }

        private void PlaceRing(Vector2 point, Color32 color)
        {
            _ring.gameObject.SetActive(true);
            _ring.Paint(color, ring: true);
            At(_ring.rectTransform, point, _nodeSize + 10);
        }

        private void Ghost(string text, Vector2 point, Vector2 size, Color32 color, bool label = false)
        {
            _ghost.gameObject.SetActive(true);
            _ghost.transform.SetAsLastSibling();
            _ghost.enabled = !label;
            _ghost.Paint(color);
            _ghostBadge.gameObject.SetActive(label);
            if (label) _ghostBadge.color = color.Equals(Red) ? new Color32(255, 160, 165, 255) : Color.white;
            At(_ghost.rectTransform, point, size.x, size.y);
            TokenText(_ghostText, text, size, label);
        }

        private static void TokenText(TextMeshProUGUI label, string text, Vector2 size, bool tag)
        {
            label.text = text;
            label.fontSize = tag ? Mathf.Clamp(size.x * .22f, 10, 15) : size.x * .36f;
            label.textWrappingMode = tag ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            label.rectTransform.offsetMin = tag ? new Vector2(4, size.y * .24f) : new Vector2(0, 4);
            label.rectTransform.offsetMax = tag ? new Vector2(-4, -size.y * .18f) : Vector2.zero;
        }

        private static void At(RectTransform rect, Vector2 point, float size) => At(rect, point, size, size);

        private static void At(RectTransform rect, Vector2 point, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(point.x, -point.y);
            rect.sizeDelta = new Vector2(width, height);
        }

        internal void Notice(string text)
        {
            _notice.text = text;
            if (_demo && _notice.havePropertiesChanged) _notice.ForceMeshUpdate();
        }
        internal void Clock(int seconds, float limit) => _ui.UpdateChallengeClock(_clock, seconds, limit);
        internal void Sync(string text) => _result.Sync = text;
        internal void SetNextInteractable(bool enabled) => _result.SetNextInteractable(enabled);

        internal void Settings(bool visible)
        {
            _settings.gameObject.SetActive(visible);
            StageInput();
        }

        internal void Demo(int step, int count, int operations, bool playing, bool finished, string speed, string complexity)
        {
            _stats.text = DemoStepTotal(operations);
            _complexity.text = $"Độ phức tạp: <b>{complexity}</b>";
            _position.text = $"{step + 1} / {count + 1}";
            RenderDemoProgress(_track, _fill, (float)step / Mathf.Max(1, count));
            _ui.WebDemoPlay(_play, finished ? _ui.DemoChallengeLabel(TryLessonLabel) :
                playing ? "Tạm dừng" : step == 0 ? "Bắt đầu" : "Tiếp tục", playing, finished);
            _previous.interactable = step > 0;
            _nextIcon.sprite = _ui.Sprite(finished ? "icon-replay" : "icon-next");
            Label(_speed).text = speed;
        }

        internal void ShowResult(string title, float elapsed, int mistakes, int stars, bool next, int round)
        {
            _result.SetChallenge(round - 1);
            _result.Show(title, elapsed, stars, next, mistakes);
            StageInput();
        }

        internal void HideResult()
        {
            _result.Hide();
            StageInput();
        }

        private void StageInput() =>
            _stageInput.interactable = _stageInput.blocksRaycasts = !SettingsOpen && !_result.IsOpen;
    }
}
