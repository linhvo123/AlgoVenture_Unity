using System;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed class DijkstraNumberLine : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private const int MobileColumns = 7;
        private const int MobileRows = 2;
        private const int DesktopCellLimit = 13;
        private const float ArrowWidth = 12;
        internal const float RetryDuration = .28f;
        private readonly TMP_Text[] _cells = new TMP_Text[MobileColumns * MobileRows];
        private RectTransform _panel, _scale;
        private Image _token, _moreLeft, _moreRight, _retrying;
        private TMP_Text _value;
        private Button _update, _keep;
        private Sprite _cellSprite, _savedSprite, _retrySprite, _beforeRetry;
        private Func<bool, bool> _confirm;
        private Func<int, bool> _placed;
        private Func<bool> _canUse;
        private GraphRelaxation? _review;
        private int _first, _columns, _visibleCells, _maxOffset, _panDirection;
        private int? _candidate, _pointerId;
        private float _pitch, _rowHeight, _cellWidth, _panDelay, _dragOffset, _retryUntil;
        private bool _mobile;
        private Vector2 _pointer;

        internal float Top => -_panel.anchoredPosition.y;
        internal bool Busy => _pointerId.HasValue || _retrying;
        internal bool ShowingRetry => _retrying;

        internal static DijkstraNumberLine Create(BubbleLessonView ui, Func<bool, bool> confirm, Func<int, bool> placed,
            Func<bool> canUse)
        {
            var panel = ui.Art(ui.Stage, "Dijkstra number line", "panel", true).rectTransform;
            var scale = Rect(panel, "Distance scale");
            var token = ui.Art(scale, "Distance token", "tile", true);
            token.raycastTarget = true;
            var line = scale.gameObject.AddComponent<DijkstraNumberLine>();
            line._panel = panel;
            line._scale = scale;
            line._token = token;
            line._confirm = confirm;
            line._placed = placed;
            line._canUse = canUse;
            line._cellSprite = MatrixTileArt.Slot;
            line._savedSprite = ui.Sprite("tile-correct");
            line._retrySprite = ui.Sprite("tile-retry");
            line._value = Number(ui, token.transform, "Token value");
            line._moreLeft = line.PanArrow(ui, "More distance cells left", "icon-previous", -1);
            line._moreRight = line.PanArrow(ui, "More distance cells right", "icon-next", 1);
            line._update = ui.Action(panel, "Update distance", "Cập nhật", null, () => line.Confirm(true));
            line._keep = ui.Action(panel, "Keep distance", "Giữ khoảng cách", null, () => line.Confirm(false));
            FitDemoLabel(Label(line._update), 16, 12);
            FitDemoLabel(Label(line._keep), 16, 12);
            for (int i = 0; i < line._cells.Length; i++)
            {
                var card = ui.Art(scale, "Distance cell", "tile", true);
                card.sprite = line._cellSprite;
                card.raycastTarget = true;
                line._cells[i] = Number(ui, card.transform, "Cell value");
            }
            token.transform.SetAsLastSibling();
            panel.gameObject.SetActive(false);
            return line;
        }

        private Image PanArrow(BubbleLessonView ui, string name, string sprite, int direction)
        {
            var arrow = ui.Art(_panel, name, sprite);
            arrow.preserveAspect = arrow.raycastTarget = true;
            var button = arrow.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() =>
            {
                if (Busy || !_review.HasValue || !_canUse()) return;
                Pan(direction * (_mobile ? MobileColumns : _visibleCells));
                PaintToken(_candidate ?? 0);
            });
            return arrow;
        }

        private static TMP_Text Number(BubbleLessonView ui, Transform parent, string name)
        {
            var text = ui.Text(parent, name, "", 16, true, literal: true);
            Stretch(text.rectTransform);
            text.rectTransform.offsetMin = new Vector2(2, 4);
            text.rectTransform.offsetMax = new Vector2(-2, 0);
            FitDemoLabel(text, 16, 11);
            return text;
        }

        internal void Layout(float stageWidth, float stageHeight, bool shortLandscape)
        {
            CancelInput();
            _mobile = UnityEngine.Device.Application.isMobilePlatform;
            // Compact touch stages already have room for seven cells and a stacked action column.
            bool inline = shortLandscape && (_mobile || stageWidth >= 560);
            bool stackedActions = inline && _mobile && stageWidth < 580;
            const float inset = 17, scaleY = 8, actionGap = 10;
            const float stackedGap = 6;
            _rowHeight = _mobile ? (shortLandscape ? 44 : 52) : 48;
            float trackHeight = _rowHeight * (_mobile ? MobileRows : 1);
            float actionHeight = stackedActions ? 40 : _mobile ? 48 : 42;
            float actionBlockHeight = stackedActions ? 2 * actionHeight + stackedGap : actionHeight;
            float width = Mathf.Min(stageWidth - 18, inline ? 830 : 650);
            float actionsY = scaleY + (inline ? (_mobile ? (trackHeight - actionBlockHeight) / 2 : 3) : trackHeight + 3);
            float height = Mathf.Max(scaleY + trackHeight, actionsY + actionBlockHeight) + (inline ? 7 : 12);
            Box(_panel, (stageWidth - width) / 2, stageHeight - height - 8, width, height);

            float actionWidth = inline ? (_mobile ? 120 : 100) :
                Mathf.Min(_mobile ? 180 : 136, (width - (_mobile ? 2 * inset + actionGap : 30)) / 2);
            float actionBlockWidth = stackedActions ? actionWidth : 2 * actionWidth + actionGap;
            float scaleWidth = width - 2 * inset - (inline ? actionBlockWidth + 2 : 0);
            Box(_scale, inset, scaleY, scaleWidth, trackHeight);
            float arrowsY = scaleY + (trackHeight - 14) / 2;
            Box(_moreLeft.rectTransform, 4, arrowsY, ArrowWidth, 13);
            Box(_moreRight.rectTransform, inset + scaleWidth + 1, arrowsY, ArrowWidth, 13);
            float actionsLeft = inline ? width - actionBlockWidth - (_mobile ? 6 : 8) : (width - actionBlockWidth) / 2;
            Box(RectOf(_update), actionsLeft, actionsY, actionWidth, actionHeight);
            Box(RectOf(_keep), stackedActions ? actionsLeft : actionsLeft + actionWidth + actionGap,
                stackedActions ? actionsY + actionHeight + stackedGap : actionsY, actionWidth, actionHeight);

            FitDemoLabel(_value, _mobile ? 21 : 16, _mobile ? 14 : 11);
            foreach (var cell in _cells)
                FitDemoLabel(cell, _mobile ? 21 : 16, _mobile ? 14 : 11);

            if (_review.HasValue) LayoutCells();
        }

        internal void Show(GraphRelaxation? review)
        {
            bool changed = _review?.From != review?.From || _review?.To != review?.To;
            if (changed) CancelInput();
            _review = review;
            _panel.gameObject.SetActive(review.HasValue);
            if (review is not GraphRelaxation edge || !changed) return;
            _candidate = null;
            _first = 0;
            _maxOffset = edge.Weight <= 9 ? 9 : (edge.Weight + 12) / 10 * 10;
            LayoutCells();
        }

        private void LayoutCells()
        {
            float width = _scale.rect.width;
            _columns = _mobile ? MobileColumns :
                Mathf.Clamp(Mathf.FloorToInt(width / 31), 10, Mathf.Min(_maxOffset + 1, DesktopCellLimit));
            _visibleCells = Mathf.Min(_maxOffset + 1, _columns * (_mobile ? MobileRows : 1));
            _pitch = width / _columns;
            _cellWidth = Mathf.Min(_pitch - (_mobile ? 3 : 4), _mobile ? 54 : 46);
            RestoreToken();
        }

        public void OnPointerClick(PointerEventData input)
        {
            if (input.button != PointerEventData.InputButton.Left || Busy || !_review.HasValue || !_canUse() ||
                !LocalPoint(input.position, input.pressEventCamera, out var point) || !_scale.rect.Contains(point)) return;
            int? offset = OffsetAt(point);
            if (offset.HasValue && offset != _candidate) SelectDistance(offset.Value);
        }

        public void OnBeginDrag(PointerEventData input)
        {
            if (input.button != PointerEventData.InputButton.Left) return;
            input.eligibleForClick = false;
            if (Busy || !_review.HasValue || !_canUse() || input.pointerPressRaycast.gameObject != _token.gameObject ||
                !LocalPoint(input.pressPosition, input.pressEventCamera, out var press)) return;
            _pointerId = input.pointerId;
            _dragOffset = SlotX((_candidate ?? 0) - _first) - press.x;
            _panDirection = 0;
            OnDrag(input);
            UpdateActions();
        }

        public void OnDrag(PointerEventData input)
        {
            if (_pointerId != input.pointerId || !LocalPoint(input.position, input.pressEventCamera, out _pointer)) return;
            var offset = DragOffsetAt(_pointer);
            if (offset.HasValue) PaintToken(offset.Value);
        }

        public void OnEndDrag(PointerEventData input)
        {
            if (_pointerId != input.pointerId) return;
            if (!LocalPoint(input.position, input.pressEventCamera, out var point) || !_scale.rect.Contains(point) || !_canUse())
            {
                CancelInput();
                return;
            }

            int? offset = DragOffsetAt(point);
            if (!offset.HasValue) { CancelInput(); return; }
            _pointerId = null;
            _panDirection = 0;
            SelectDistance(offset.Value);
        }

        private void SelectDistance(int offset)
        {
            _candidate = _placed(_review.Value.Base + offset) ? offset : null;
            if (_candidate.HasValue) RestoreToken();
            else
            {
                PaintToken(offset);
                FlashRetry(_token);
                UpdateActions();
            }
        }

        internal void CancelInput()
        {
            ClearRetry();
            if (!_pointerId.HasValue) return;
            _pointerId = null;
            _panDirection = 0;
            if (_review.HasValue) RestoreToken();
        }

        private void OnDisable() => CancelInput();

        private void Update()
        {
            if (_retrying && Time.unscaledTime >= _retryUntil) ClearRetry();
            if (!_pointerId.HasValue) return;
            if (!_canUse()) { CancelInput(); return; }
            // On touch screens the center of either end cell remains a drop target.
            float edgeWidth = _pitch * (_mobile ? .28f : .55f);
            var bounds = _scale.rect;
            int direction = !bounds.Contains(_pointer) ? 0 :
                _pointer.x >= bounds.xMax - edgeWidth && _first < LastWindow ? 1 :
                _pointer.x <= bounds.xMin + edgeWidth && _first > 0 ? -1 : 0;
            if (direction != _panDirection)
            {
                _panDirection = direction;
                _panDelay = _mobile ? .30f : .22f;
            }
            if (direction == 0) return;
            _panDelay -= Time.unscaledDeltaTime;
            if (_panDelay > 0) return;
            _panDelay = .085f;
            Pan(direction);
            var offset = DragOffsetAt(_pointer);
            if (offset.HasValue) PaintToken(offset.Value);
        }

        private void Pan(int direction)
        {
            _first = Mathf.Clamp(_first + direction, 0, LastWindow);
            PaintCells();
        }

        private int LastWindow => Mathf.Max(0, _maxOffset + 1 - _visibleCells);
        private bool LocalPoint(Vector2 screen, Camera camera, out Vector2 local) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_scale, screen, camera, out local);
        private int? OffsetAt(Vector2 point)
        {
            int row = _mobile ? Mathf.Clamp(Mathf.FloorToInt(-point.y / _rowHeight), 0, MobileRows - 1) : 0;
            int column = Mathf.Clamp(Mathf.FloorToInt(point.x / _pitch), 0, _columns - 1);
            int index = row * _columns + column;
            return index < _visibleCells ? _first + index : null;
        }

        private int? DragOffsetAt(Vector2 point) => OffsetAt(point + Vector2.right * _dragOffset);
        private float SlotX(int index) => (index % _columns + .5f) * _pitch;

        private void RestoreToken()
        {
            int selected = _candidate ?? 0;
            _first = Mathf.Clamp(_first, Mathf.Max(0, selected - _visibleCells + 1), Mathf.Min(selected, LastWindow));
            PaintCells();
            PaintToken(selected);
            UpdateActions();
        }

        private void PaintCells()
        {
            var edge = _review.Value;
            for (int i = 0; i < _cells.Length; i++)
            {
                var text = _cells[i];
                var image = text.transform.parent.GetComponent<Image>();
                bool visible = i < _visibleCells;
                image.gameObject.SetActive(visible);
                if (!visible) continue;
                int number = edge.Base + _first + i;
                image.name = "Distance cell " + number;
                image.sprite = edge.Old == number ? _savedSprite : _cellSprite;
                text.text = number.ToString();
                float y = i / _columns * _rowHeight + 5;
                Box(image.rectTransform, SlotX(i) - _cellWidth / 2, y, _cellWidth, _mobile ? _rowHeight - 10 : 37);
            }
            _moreLeft.gameObject.SetActive(_first > 0);
            _moreRight.gameObject.SetActive(_first < LastWindow);
        }

        private void PaintToken(int offset)
        {
            int index = offset - _first;
            bool visible = index >= 0 && index < _visibleCells;
            _token.gameObject.SetActive(visible);
            if (!visible) return;
            float width = _cellWidth;
            float y = index / _columns * _rowHeight + 3;
            Box(_token.rectTransform, SlotX(index) - width / 2, y, width, _mobile ? _rowHeight - 6 : 42);
            float horizontalPadding = Mathf.Min(0, (width - Mathf.Min(44, _pitch)) / 2);
            _token.raycastPadding = new Vector4(horizontalPadding, -1, horizontalPadding, -1);
            _value.text = (_review.Value.Base + offset).ToString();
        }

        private void UpdateActions() => _update.interactable = _keep.interactable =
            _candidate.HasValue && !_pointerId.HasValue;

        private void FlashRetry(Image target)
        {
            _retrying = target;
            _retryUntil = Time.unscaledTime + RetryDuration;
            _beforeRetry = target.sprite;
            target.sprite = _retrySprite;
        }

        private void ClearRetry()
        {
            if (!_retrying) return;
            _retrying.sprite = _beforeRetry;
            bool resetToken = _retrying == _token && _review.HasValue;
            _retrying = null;
            if (!resetToken) return;
            _first = 0;
            RestoreToken();
        }

        private void Confirm(bool update)
        {
            if (_review.HasValue && _candidate.HasValue && !Busy && _canUse() && !_confirm(update))
                FlashRetry((update ? _update : _keep).image);
        }
    }
}
