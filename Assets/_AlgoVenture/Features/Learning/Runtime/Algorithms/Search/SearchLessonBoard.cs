using AlgoVenture.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    public sealed partial class SearchLesson
    {
        private const int CoveredFace = 0, OpenFace = 1, FoundFace = 2, WrongFace = 3;
        private SearchBound? _dragBound;
        private int _dropIndex = -1;
        private const float BoundSlideDuration = .18f;
        private readonly Vector2[] _boundFrom = new Vector2[2], _boundTo = new Vector2[2];
        private float _boundSlide;
        private bool _boundsPlaced;

        private void RenderCards()
        {
            float turn = IntroTurn();
            bool revealTarget = Intro && _intro >= LiftEnd + TurnDuration && _intro < CoverStart;
            bool won = _round.Found >= 0;
            bool revealAll = _demo
                ? Frame.Step == SearchDemoStep.Sorted || (!Linear && won)
                : Linear ? _round.Missed >= 0 && _outcome >= .65f : won;
            int revealThrough = Linear && won && (_demo ? _frame >= _frames.Count - 2 : _outcome >= .5f) ? _round.Found : -1;
            bool preview = _wrongBound.HasValue && _wrongCard >= 0;
            int low = preview && _wrongBound == SearchBound.Left ? _wrongCard : _round.Low;
            int high = preview && _wrongBound == SearchBound.Right ? _wrongCard : _round.High;
            for (int i = 0; i < _round.Values.Count; i++)
            {
                var card = _cards[i];
                bool targetTurning = Intro && i == _round.TargetIndex;
                bool targetFaceUp = targetTurning && turn >= .5f;
                bool open = revealAll || i <= revealThrough || _round.IsOpen(i) || targetFaceUp;
                int key = (_round.Missed == i || _wrongCard == i) ? WrongFace
                    : _round.Found == i ? FoundFace : open ? OpenFace : CoveredFace;
                SetFace(card, key, open, i);
                // Giữ mặt đang hiển thị hướng về người xem. Chỉ đổi mặt khi xoay đến vị trí thấy cạnh.
                float yaw = targetTurning ? (turn - (targetFaceUp ? 1 : 0)) * 180 : 0;
                card.Art.rectTransform.localRotation = Quaternion.Euler(0, yaw, 0);
                bool inRange = i >= low && i <= high;
                card.Group.alpha = Linear || Intro || inRange || won ? 1 : .22f;
                card.Button.interactable = CanTap && (Linear || inRange && (!_round.HasBoundaryMove || _bound.HasValue));
                bool showSlots = !Intro && _round.HasBoundaryMove && (!_demo || Frame.Step == SearchDemoStep.Compare &&
                    i == (_round.Values[_round.Middle] < _round.Target ? _round.Middle + 1 : _round.Middle - 1));
                card.Slot.gameObject.SetActive(showSlots);
                float slotOffset = i == low ? (_boundWidth + 6) / 2 : i == high ? -(_boundWidth + 6) / 2 : 0;
                Box(RectOf(card.Slot), (_cardWidth - _boundWidth) / 2 + slotOffset,
                    -_boundHeight - 11, _boundWidth, _boundHeight);
                card.Slot.interactable = CanMove && _bound.HasValue;
                card.Slot.image.color = _dropIndex == i ? new Color32(255, 219, 59, 255) : Color.white;

                var position = card.Position;
                float scale = 1, angle = 0;
                if (Intro) IntroCard(i, ref position, ref scale, ref angle);
                else if (won && !_demo)
                {
                    float time = _outcome - (Linear ? .78f : .2f) - i * .09f;
                    if (i <= _round.Found && time is >= 0 and < .32f)
                    {
                        float lift = Mathf.Sin(Mathf.PI * time / .32f);
                        position.y -= lift * 12;
                        scale += .045f * lift;
                    }
                }
                Box(card.Root, position.x + _cardWidth * (1 - scale) / 2,
                    position.y + _cardHeight * (1 - scale) / 2, _cardWidth, _cardHeight);
                card.Root.localScale = Vector3.one * scale;
                card.Root.localRotation = Quaternion.Euler(0, 0, angle);
            }

            if (!Linear) RenderBounds(low, high);
            int guide = _demo && Linear ? Frame.Guide : -1;
            _guide.gameObject.SetActive(guide >= 0);
            if (guide >= 0)
            {
                var pos = _cards[guide].Position;
                float size = _compact ? 30 : 42;
                Box(_guide.rectTransform, pos.x + (_cardWidth - size) / 2, pos.y - size - 9, size, size * .8f);
            }
            _rememberBadge.gameObject.SetActive(revealTarget);
            if (revealTarget)
            {
                var rect = _cards[_round.TargetIndex].Root;
                float w = _compact ? 140 : 184;
                float h = RememberHeight;
                float y = -rect.anchoredPosition.y + rect.rect.height * rect.localScale.y + 9;
                if (UnityEngine.Device.Application.isMobilePlatform)
                {
                    const float padding = 9;
                    string caption = AlgoVenture.UI.GameLanguage.Text(_rememberLabel.text);
                    w = Mathf.Min(_width - 16, Mathf.Max(w, _rememberLabel.GetPreferredValues(caption).x + 2 * padding));
                    h = Mathf.Max(h, _rememberLabel.GetPreferredValues(caption, w - 2 * padding, float.PositiveInfinity).y + 2 * padding);
                    _rememberLabel.margin = new Vector4(padding, 0, padding, 0);
                    _rememberBadge.pixelsPerUnitMultiplier = _rememberBadge.sprite.rect.height / (h * _rememberBadge.pixelsPerUnit);
                    if (y + h > _height - 8) y = Mathf.Max(8, -rect.anchoredPosition.y - h - 9);
                }
                else _rememberLabel.margin = Vector4.zero;
                float x = rect.anchoredPosition.x + (rect.rect.width * rect.localScale.x - w) / 2;
                if (UnityEngine.Device.Application.isMobilePlatform) x = Mathf.Clamp(x, 8, _width - w - 8);
                Box(_rememberBadge.rectTransform, x, y, w, h);
            }
        }

        private void SetFace(SearchCard card, int key, bool open, int index)
        {
            if (card.FaceKey != key)
            {
                if (card.FaceKey >= 0 && ((card.FaceKey == CoveredFace) != (key == CoveredFace)) && !Intro)
                    card.Flip = .24f;
                card.FaceKey = key;
                card.Art.sprite = key switch { OpenFace => _face, FoundFace => _found, WrongFace => _missed, _ => _covered };
            }
            string value = open ? _round.Values[index].ToString() : Linear ? "?" : "";
            if (card.ShownValue != value) card.Value.text = card.ShownValue = value;
            card.Check.gameObject.SetActive(key == FoundFace);
        }

        private void ResetCardMotion()
        {
            _boundsPlaced = false;
            _boundSlide = 0;
            foreach (var card in _cards)
            {
                card.FaceKey = -1;
                card.Flip = 0;
                card.Art.rectTransform.localScale = Vector3.one;
                card.Art.rectTransform.localRotation = Quaternion.identity;
            }
        }

        private void AnimateCards(float dt)
        {
            if (_boundSlide > 0)
            {
                _boundSlide = Mathf.Max(0, _boundSlide - dt);
                PositionBounds();
            }
            foreach (var card in _cards)
            {
                if (card.Flip <= 0) continue;
                card.Flip = Mathf.Max(0, card.Flip - dt);
                float width = 1 - .82f * Mathf.Sin(Mathf.PI * card.Flip / .24f);
                card.Art.rectTransform.localScale = new Vector3(width, 1, 1);
            }
        }

        private void IntroCard(int index, ref Vector2 pos, ref float scale, ref float angle)
        {
            int count = _round.Values.Count;
            Vector2 initial = _cards[(index + (count + 1) / 2) % count].Position;
            Vector2 center = (_cards[0].Position + _cards[count - 1].Position) / 2;
            center.x = (_width - _cardWidth) / 2;
            Vector2 stack = center + new Vector2((index - count / 2f) * 1.2f, -index * 1.4f);
            Vector2 lift = center - new Vector2(0, Mathf.Min(45, _cardHeight * .3f));
            bool target = index == _round.TargetIndex;
            float zoom = Mathf.Max(1.35f, Mathf.Min(3.2f, 100 / _cardWidth));
            if (_intro < ReturnEnd)
            {
                float returnStart = CoverStart + TurnDuration;
                float t = !target ? 0 : _intro < returnStart ? Ease(_intro / LiftEnd)
                    : 1 - Ease((_intro - returnStart) / (ReturnEnd - returnStart));
                pos = Vector2.Lerp(initial, lift, t);
                scale = Mathf.Lerp(1, zoom, t);
            }
            else if (_intro < GatherEnd)
            {
                float t = Ease((_intro - ReturnEnd) / (GatherEnd - ReturnEnd));
                pos = Vector2.Lerp(initial, stack, t);
                angle = (index % 3 - 1) * 3 * t;
            }
            else if (_intro < ShuffleEnd)
            {
                bool cut = _intro < CutEnd;
                float t = cut ? (_intro - GatherEnd) / (CutEnd - GatherEnd) : (_intro - CutEnd) / (ShuffleEnd - CutEnd);
                float split = (index % 2 == 0 ? -1 : 1) * Mathf.Sin(Mathf.PI * t);
                float width = cut ? Mathf.Min(120, _width * .12f) : Mathf.Min(95, _width * .1f) * (1 - t * .65f);
                pos = stack + new Vector2(split * width, -Mathf.Abs(split) * (cut ? 18 : 28));
                angle = split * (cut ? 12 : 8);
            }
            else
            {
                float delay = (index % 2 == 0 ? index : count - index) * .022f;
                float t = Ease((_intro - ShuffleEnd - delay) / .85f);
                pos = Vector2.Lerp(stack, pos, t);
                pos.y -= Mathf.Sin(Mathf.PI * t) * Mathf.Min(30, _cardHeight * .2f);
                angle = (index - count / 2f) * 3 * (1 - t);
            }
        }

        private float IntroTurn()
        {
            if (!Intro) return 0;
            return _intro < CoverStart ? Ease((_intro - LiftEnd) / TurnDuration)
                : 1 - Ease((_intro - CoverStart) / TurnDuration);
        }

        private static float Ease(float fraction)
        {
            float t = Mathf.Clamp01(fraction);
            return t * t * (3 - 2 * t);
        }

        private void PositionBounds()
        {
            float t = Mathf.SmoothStep(0, 1, 1 - _boundSlide / BoundSlideDuration);
            for (int i = 0; i < _bounds.Length; i++)
                RectOf(_bounds[i]).anchoredPosition = Vector2.Lerp(_boundFrom[i], _boundTo[i], t);
        }

        private void RenderBounds(int low, int high)
        {
            bool visible = !Intro;
            bool changed = false;
            for (int i = 0; i < _bounds.Length; i++)
            {
                var bound = (SearchBound)i;
                var button = _bounds[i];
                button.gameObject.SetActive(visible);
                if (!visible) continue;
                int index = bound == SearchBound.Left ? low : high;
                var pos = _cards[index].Position;
                float x = pos.x + (_cardWidth - _boundWidth) / 2;
                if (low != high && _round.HasBoundaryMove)
                    x += (i == 0 ? -1 : 1) * (_boundWidth + 6) / 2;
                if (low == high) x += (i == 0 ? -1 : 1) * (_boundWidth / 2 + 2);
                x = Mathf.Clamp(x, i == 0 && low == high ? 5 : low == high ? _boundWidth + 8 : 5,
                    _width - (i == 0 && low == high ? 2 * _boundWidth + 8 : _boundWidth + 5));
                var destination = new Vector2(x, -pos.y + _boundHeight + 11);
                changed |= _boundTo[i] != destination;
                _boundTo[i] = destination;
                button.interactable = CanMove;
                button.image.sprite = _wrongBound == bound ? _badgeWrong : _badge;
                button.image.color = _dragBound == bound ? new Color(1, 1, 1, .4f)
                    : _bound == bound ? new Color32(255, 222, 146, 255) : Color.white;
                Label(button).fontSize = _compact ? _demo ? 12 : 10 : _boundWidth <= 50 ? 13 : 16;
            }

            // Hai biên cùng dịch khi khoảng tìm kiếm thu hẹp. Giữ vị trí đang vẽ
            // nếu người chơi đổi biên lần nữa trước khi chuyển động kết thúc.
            if (visible && (!_boundsPlaced || changed))
            {
                _boundSlide = _boundsPlaced && !_demo ? BoundSlideDuration : 0;
                for (int i = 0; i < _bounds.Length; i++)
                {
                    var rect = RectOf(_bounds[i]);
                    _boundFrom[i] = rect.anchoredPosition;
                    Box(rect, _boundTo[i].x, -_boundTo[i].y, _boundWidth, _boundHeight);
                }
                if (_boundSlide > 0) PositionBounds();
            }
            _boundsPlaced = visible;

            int mid = _round.Middle;
            if (_demo && Frame.Step is SearchDemoStep.Midpoint or SearchDemoStep.Reveal) mid = Frame.Guide;
            _middle.transform.parent.gameObject.SetActive(mid >= 0 && visible);
            if (mid >= 0 && visible)
            {
                Vector2 pos = _cards[mid].Position;
                float w = _compact ? 62 : 92;
                float h = _compact ? 34 : 42;
                Box((RectTransform)_middle.transform.parent, pos.x + (_cardWidth - w) / 2,
                    pos.y + _cardHeight + 11, w, h);
                _middle.fontSize = _compact ? 12 : 16;
            }

            bool relation = _demo && Frame.Step is SearchDemoStep.Compare or SearchDemoStep.Found or SearchDemoStep.Checked;
            _relation.gameObject.SetActive(relation);
            if (relation)
            {
                int value = _round.Values[mid];
                _relation.text = $"{value} {(value < _round.Target ? "<" : value > _round.Target ? ">" : "=")} {_round.Target}";
                float x = _cards[mid].Position.x + _cardWidth / 2;
                Box(_relation.rectTransform, Mathf.Clamp(x - 60, 0, _width - 120),
                    _cards[mid].Position.y + _cardHeight + (_compact ? 46 : 54), 120, 29);
            }
        }

        private void RenderHand()
        {
            SearchDemoFrame next = _demo && _demoMotion > 0 && !DemoDone ? _frames[_frame + 1] : null;
            bool idle = _demo && Linear && _frame == 0 && next == null;
            _hand.gameObject.SetActive(next != null || idle);
            if (next == null && !idle) return;
            float size = _compact ? 45 : 65;
            int index = next == null ? 0 : Linear ? next.Round.Cursor : next.Guide;
            Vector2 target = _cards[index].Position + new Vector2(_cardWidth * .32f, _cardHeight * .3f);
            Vector2 start = _cards[Frame.Guide >= 0 ? Frame.Guide : index].Position + new Vector2(-.45f * size, 0);
            if (next?.MovedBound is SearchBound bound)
            {
                var rect = RectOf(_bounds[(int)bound]);
                start = new Vector2(rect.anchoredPosition.x + _boundWidth / 2, -rect.anchoredPosition.y + _boundHeight / 2);
                target = _cards[index].Position + new Vector2(_cardWidth / 2, -_boundHeight / 2);
            }
            Vector2 pos = idle ? start : Vector2.Lerp(start, target - new Vector2(size * .25f, size * .25f), Ease(1 - _demoMotion / DemoContact));
            Box(_hand.rectTransform, pos.x, pos.y, size, size);
        }

        internal bool BeginBoundaryDrag(SearchBound bound, PointerEventData pointer)
        {
            if (!CanMove || _dragBound.HasValue) return false;
            _dragBound = bound;
            _bound = null;
            _ghostLabel.text = BoundName(bound);
            _ghostLabel.fontSize = _compact ? 12 : 16;
            _ghost.gameObject.SetActive(true);
            _ghost.transform.SetAsLastSibling();
            DragBoundary(pointer);
            return true;
        }

        internal void DragBoundary(PointerEventData pointer)
        {
            if (!_dragBound.HasValue || !RectTransformUtility.ScreenPointToLocalPointInRectangle(_board,
                pointer.position, pointer.pressEventCamera, out Vector2 local)) return;
            var point = new Vector2(local.x - _board.rect.xMin, _board.rect.yMax - local.y);
            Box(_ghost.rectTransform, point.x - _boundWidth / 2, point.y - _boundHeight / 2, _boundWidth, _boundHeight);
            _dropIndex = -1;
            for (int i = 0; i < _round.Values.Count; i++)
            {
                var slot = _cards[i].Slot;
                if (!slot.gameObject.activeSelf || !RectTransformUtility.RectangleContainsScreenPoint(
                    RectOf(slot), pointer.position, pointer.pressEventCamera)) continue;
                _dropIndex = i;
                break;
            }
            for (int i = 0; _dropIndex < 0 && i < _round.Values.Count; i++)
            {
                Vector2 pos = _cards[i].Position;
                var hit = new Rect(pos.x, pos.y - _boundHeight - 13, _cardWidth, _cardHeight + _boundHeight + 13);
                if (!hit.Contains(point)) continue;
                _dropIndex = i;
                break;
            }
            RenderCards();
        }

        internal void EndBoundaryDrag(PointerEventData pointer)
        {
            if (!_dragBound.HasValue) return;
            DragBoundary(pointer);
            var bound = _dragBound.Value;
            int target = _dropIndex;
            var release = _ghost.rectTransform.anchoredPosition;
            HideGhost();
            if (target >= 0) MoveBoundary(bound, target);
            RenderCards();
            // Thả ngoài vùng hợp lệ cũng đưa nhãn từ con trỏ về vị trí thật.
            for (int i = 0; i < _bounds.Length; i++)
                _boundFrom[i] = i == (int)bound ? release : RectOf(_bounds[i]).anchoredPosition;
            _boundSlide = BoundSlideDuration;
            PositionBounds();
        }

        private void HideGhost()
        {
            _dragBound = null;
            _dropIndex = -1;
            if (_ghost) _ghost.gameObject.SetActive(false);
        }
    }
}
