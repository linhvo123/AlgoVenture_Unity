using System;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed class DijkstraNumberLine : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private const int MaxVisibleCells = 13;
        private const float TrackHeight = 48;
        internal const float RetryDuration = .28f;
        private readonly TMP_Text[] _cells = new TMP_Text[MaxVisibleCells];
        private RectTransform _panel, _scale;
        private Image _token, _moreLeft, _moreRight, _retrying;
        private TMP_Text _value;
        private Button _update, _keep;
        private Sprite _cellSprite, _savedSprite, _retrySprite, _beforeRetry;
        private Func<bool, bool> _confirm;
        private Func<int, bool> _placed;
        private Func<bool> _canUse;
        private GraphRelaxation? _review;
        private int _first, _visibleCells, _maxOffset, _panDirection;
        private int? _candidate, _pointerId;
        private float _pitch, _cellWidth, _panDelay, _dragOffset, _retryUntil;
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
            var line = token.gameObject.AddComponent<DijkstraNumberLine>();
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
            line._moreLeft = ui.Art(panel, "More distance cells left", "icon-previous");
            line._moreRight = ui.Art(panel, "More distance cells right", "icon-next");
            line._moreLeft.preserveAspect = line._moreRight.preserveAspect = true;
            line._update = ui.Action(panel, "Update distance", "Cập nhật", null, () => line.Confirm(true));
            line._keep = ui.Action(panel, "Keep distance", "Giữ khoảng cách", null, () => line.Confirm(false));
            FitDemoLabel(Label(line._update), 16, 12);
            FitDemoLabel(Label(line._keep), 16, 12);
            for (int i = 0; i < line._cells.Length; i++)
            {
                var card = ui.Art(scale, "Distance cell", "tile", true);
                card.sprite = line._cellSprite;
                line._cells[i] = Number(ui, card.transform, "Cell value");
            }
            token.transform.SetAsLastSibling();
            panel.gameObject.SetActive(false);
            return line;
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
            bool inline = shortLandscape && stageWidth >= 560;
            const float inset = 17, scaleY = 8, actionHeight = 42;
            float width = Mathf.Min(stageWidth - 18, inline ? 830 : 650);
            float actionsY = scaleY + (inline ? 3 : TrackHeight + 3);
            float height = actionsY + actionHeight + (inline ? 10 : 12);
            Box(_panel, (stageWidth - width) / 2, stageHeight - height - 8, width, height);

            float actionWidth = inline ? 100 : Mathf.Min(136, (width - 30) / 2);
            float scaleWidth = width - 2 * inset - (inline ? 2 * actionWidth + 12 : 0);
            Box(_scale, inset, scaleY, scaleWidth, TrackHeight);
            Box(_moreLeft.rectTransform, 4, scaleY + 17, 12, 13);
            Box(_moreRight.rectTransform, inset + scaleWidth + 1, scaleY + 17, 12, 13);
            float actionsLeft = inline ? width - 2 * actionWidth - 18 : (width - 2 * actionWidth - 10) / 2;
            Box(RectOf(_update), actionsLeft, actionsY, actionWidth, actionHeight);
            Box(RectOf(_keep), actionsLeft + actionWidth + 10, actionsY, actionWidth, actionHeight);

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
            _visibleCells = Mathf.Clamp(Mathf.FloorToInt(width / 31), 10, Mathf.Min(_maxOffset + 1, MaxVisibleCells));
            _pitch = width / _visibleCells;
            _cellWidth = Mathf.Min(_pitch - 4, 46);
            RestoreToken();
        }

        public void OnBeginDrag(PointerEventData input)
        {
            if (input.button != PointerEventData.InputButton.Left || Busy || !_review.HasValue ||
                !_canUse() || !LocalPoint(input.pressPosition, input.pressEventCamera, out var press)) return;
            _pointerId = input.pointerId;
            _dragOffset = SlotCenter((_candidate ?? 0) - _first) - press.x;
            _panDirection = 0;
            input.eligibleForClick = false;
            OnDrag(input);
            UpdateActions();
        }

        public void OnDrag(PointerEventData input)
        {
            if (_pointerId != input.pointerId || !LocalPoint(input.position, input.pressEventCamera, out _pointer)) return;
            PaintToken(OffsetAt(_pointer.x + _dragOffset));
        }

        public void OnEndDrag(PointerEventData input)
        {
            if (_pointerId != input.pointerId) return;
            if (!LocalPoint(input.position, input.pressEventCamera, out var point) || !_scale.rect.Contains(point) || !_canUse())
            {
                CancelInput();
                return;
            }

            _pointerId = null;
            _panDirection = 0;
            int offset = OffsetAt(point.x + _dragOffset);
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
            float edgeWidth = _pitch * .55f;
            var bounds = _scale.rect;
            int direction = !bounds.Contains(_pointer) ? 0 :
                _pointer.x >= bounds.xMax - edgeWidth && _first < LastWindow ? 1 :
                _pointer.x <= bounds.xMin + edgeWidth && _first > 0 ? -1 : 0;
            if (direction != _panDirection)
            {
                _panDirection = direction;
                _panDelay = .22f;
            }
            if (direction == 0) return;
            _panDelay -= Time.unscaledDeltaTime;
            if (_panDelay > 0) return;
            _panDelay = .085f;
            _first = Mathf.Clamp(_first + direction, 0, LastWindow);
            PaintCells();
            PaintToken(OffsetAt(_pointer.x + _dragOffset));
        }

        private int LastWindow => Mathf.Max(0, _maxOffset + 1 - _visibleCells);
        private bool LocalPoint(Vector2 screen, Camera camera, out Vector2 local) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_scale, screen, camera, out local);
        private int OffsetAt(float x) => _first + Mathf.Clamp(Mathf.FloorToInt(x / _pitch), 0, _visibleCells - 1);
        private float SlotCenter(int index) => (index + .5f) * _pitch;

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
                Box(image.rectTransform, SlotCenter(i) - _cellWidth / 2, 5, _cellWidth, 37);
            }
            _moreLeft.gameObject.SetActive(_first > 0);
            _moreRight.gameObject.SetActive(_first < LastWindow);
        }

        private void PaintToken(int offset)
        {
            float width = _cellWidth;
            Box(_token.rectTransform, SlotCenter(offset - _first) - width / 2, 3, width, 42);
            float horizontalPadding = Mathf.Min(0, (width - 44) / 2);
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
