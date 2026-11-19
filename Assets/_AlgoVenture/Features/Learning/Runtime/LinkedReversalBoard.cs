using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static AlgoVenture.Core.LinkedReversal;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    public sealed partial class LinkedInsertionLesson
    {
        private const int LeftNull = -1, RightNull = -2;
        private const float ReversalRelease = 1.12f;
        private const float ReversalWaveDelay = .65f, ReversalWaveGap = .40f;
        private static readonly string[] PointerNames = { "prev", "curr", "next" };

        private sealed class ReversalNode
        {
            internal Card Card;
            internal Button Body, Input, Output, Wire;
            internal ReversalWireGrip Grip;
        }

        private LinkedReversal _reversal;
        private IReadOnlyList<LinkedReversal.Frame> _reversalFrames;
        private Attempt _reversalRejected;
        private readonly Dictionary<int, ReversalNode> _reversalNodes = new();
        private readonly Dictionary<int, Button> _reversalTargets = new();
        private readonly Dictionary<int, Rect> _targetBoxes = new(), _wireDropBoxes = new();
        private readonly Button[] _pointerButtons = new Button[3], _reversalNull = new Button[2];
        private readonly Image[] _pointerArt = new Image[3], _reversalNullArt = new Image[2];
        private readonly TextMeshProUGUI[] _pointerText = new TextMeshProUGUI[3], _reversalNullText = new TextMeshProUGUI[2];
        private readonly Sprite[] _pointerSkins = new Sprite[4];
        private readonly Vector2[] _pointerDrawn = new Vector2[3];
        private readonly Vector2[] _pointerOffsets = new Vector2[3];
        private RectTransform _wireHits, _pointerLayer, _targetLayer;
        private TextMeshProUGUI _reverseHead, _reverseTail;
        private LinkedConstructionWire _targetLines, _errorWires;
        private Image _reversePulse;
        private Sprite _greenPulse, _redPulse;
        private float _reverseCompact;

        private LinkedReversal.Frame ReversalFrame => _reversalFrames[_step];
        private DemoFocus ReversalDemoFocus => _demo && !DemoDone ? ReversalFrame.Focus : DemoFocus.None;
        private bool HasReversalOperation => _demo && !DemoDone && ReversalFrame.Operation.HasValue;
        private bool ReversalReleased => !HasReversalOperation || _frameTime >= ReversalRelease;
        private LinkedReversal.Frame ShownReversalFrame => _reversalFrames[DemoDone ? _reversalFrames.Count - 1 : ReversalReleased ? _step : _step - 1];
        private Move? ReversalGesture => HasReversalOperation && _frameTime < 1.4f ? ReversalFrame.Operation : null;
        private bool DemoHolding => _demo && _frameTime >= .28f && !ReversalReleased;
        private float ReversalGestureProgress => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.28f, ReversalRelease, _frameTime));

        private void BeginReversal(int stage, int[] input)
        {
            _reversal = new LinkedReversal(stage, input);
            _reversalFrames = _demo ? LinkedReversal.Demo(stage) : null;
            _reversalRejected = null;
        }

        private string ReversalDemoCaption() => ReversalFrame.Note;

        private void BuildReversal()
        {
            _wireHits = Rect(_board, "Vùng kéo dây");
            Stretch(_wireHits);
            _wireHits.SetSiblingIndex(_cards.GetSiblingIndex());
            _errorWires = Wires("Dây báo lỗi");
            _errorWires.StrokeColor = Rose;
            _errorWires.transform.SetSiblingIndex(_cards.GetSiblingIndex());
            _targetLines = Wires("Viền ô con trỏ", cable: false);
            _targetLines.StrokeColor = Ink;
            _targetLines.HighlightColor = new Color32(255, 243, 162, 255);
            _targetLayer = Rect(_board, "Ô đặt con trỏ");
            Stretch(_targetLayer);
            _pointerLayer = Rect(_board, "Các thẻ con trỏ");
            Stretch(_pointerLayer);
            _greenPulse = Resources.Load<Sprite>("LinkedTraversal/pulse");
            _redPulse = Resources.Load<Sprite>("LinkedReversal/pulse-error");
            _reversePulse = Picture(_board, "Xung lần theo mũi tên", _greenPulse);
            _reverseHead = Text(_ports, "HEAD", "HEAD", 21, true);
            _reverseTail = Text(_ports, "TAIL", "TAIL", 21, true);
            _pointerSkins[3] = Resources.Load<Sprite>("LinkedReversal/pointer-error");
            for (int i = 0; i < PointerNames.Length; i++)
            {
                int index = i;
                string name = PointerNames[i];
                _pointerSkins[i] = Resources.Load<Sprite>("LinkedReversal/pointer-" + name);
                var card = _pointerButtons[i] = Hit(_pointerLayer, "Di chuyển " + name, () => Select(Pick.Pointer, index),
                    data => BeginReversalPointerDrag(data, index));
                _pointerArt[i] = Picture(card.transform, "Thẻ " + name, _pointerSkins[i]);
                Stretch(_pointerArt[i].rectTransform);
                _pointerText[i] = Text(card.transform, "Nhãn " + name, name, 28, true);
            }
            for (int i = 0; i < _reversalNull.Length; i++)
            {
                int key = i == 0 ? LeftNull : RightNull;
                string side = i == 0 ? "NULL bên trái" : "NULL bên phải";
                var button = _reversalNull[i] = Hit(_ports, side, () => TapReversalDrop(key, false),
                    data => BeginReversalArrowDrag(data, key));
                _reversalNullArt[i] = Picture(button.transform, "Thẻ NULL", _nullSkins[0]);
                Stretch(_reversalNullArt[i].rectTransform);
                _reversalNullText[i] = Text(button.transform, "NULL", "NULL", 23, true);
                Stretch(_reversalNullText[i].rectTransform);
            }
        }

        private void EnsureReversalTarget(int key, string label)
        {
            if (!_reversalTargets.ContainsKey(key))
                _reversalTargets.Add(key, Hit(_targetLayer, "Đặt thẻ vào ô " + label, () => TapReversalDrop(key, true)));
        }

        private void EnsureReversalNodes()
        {
            foreach (int value in _reversal.Values)
            {
                if (_reversalNodes.ContainsKey(value)) continue;
                var card = CreateCard(_cards, $"Khối {value}");
                card.Group = card.Root.gameObject.AddComponent<CanvasGroup>();
                var body = Hit(card.Root, $"Nút {value}", () => TapReversalDrop(value, false));
                Stretch(RectOf(body));
                var input = Socket(_ports, $"Điểm nối vào nút {value}", () => TapReversalDrop(value, false),
                    data => BeginReversalArrowDrag(data, value));
                var output = Socket(_ports, $"Nối next của {value}", () => Select(Pick.Link, value),
                    data => BeginDrag(data, Pick.Link, value));
                var wire = Hit(_wireHits, $"Kéo dây của {value}", () => Select(Pick.Link, value),
                    data => BeginDrag(data, Pick.Link, value));
                Stretch(RectOf(wire));
                var grip = wire.gameObject.AddComponent<ReversalWireGrip>();
                _reversalNodes.Add(value, new ReversalNode { Card = card, Body = body, Input = input, Output = output, Wire = wire, Grip = grip });
                EnsureReversalTarget(value, value.ToString());
            }
        }

        private void TapReversalDrop(int key, bool slot)
        {
            if (!CanEdit || _dragging) return;
            if (_pick == Pick.Pointer || !slot && _pick == Pick.Link) ApplyReversalDrop(key);
        }

        private bool BeginReversalArrowDrag(PointerEventData data, int destination)
        {
            if (!CanEdit || _dragging) return false;
            int? incoming = null;
            foreach (int source in _reversal.Values)
            {
                int target = _reversal.Link(source) ?? (Backwards(_reversal, source) ? LeftNull : RightNull);
                if (target != destination) continue;
                // Prefer curr when multiple arrows share the same socket.
                if (source == _reversal.Current) return BeginDrag(data, Pick.Link, source);
                incoming ??= source;
            }
            return BeginDrag(data, Pick.Link, incoming);
        }

        private bool BeginReversalPointerDrag(PointerEventData data, int card)
        {
            if (!CanEdit || _dragging) return false;
            Vector2 grabbed = _pointerDrawn[card];
            for (int i = 0; i < _pointerOffsets.Length; i++) _pointerOffsets[i] = _pointerDrawn[i] - grabbed;
            return BeginDrag(data, Pick.Pointer, card);
        }

        private void EndReversalDrag()
        {
            int? target = _pick == Pick.Pointer ? PointerDropAt() : ReversalDropAt(_wireDropBoxes);
            if (target is int key) ApplyReversalDrop(key);
            else
            {
                ClearInput();
                Render();
            }
        }

        private int? PointerDropAt()
        {
            int? key = ReversalDropAt(_targetBoxes) ?? ReversalDropAt(_wireDropBoxes);
            return key.HasValue ? PointerTarget(key.Value) : null;
        }

        private int PointerTarget(int key) => key == LeftNull ? _reversal.Values[0] : key == RightNull ? _reversal.Values[^1] : key;

        private int? ReversalDropAt(Dictionary<int, Rect> boxes)
        {
            int? key = null;
            float nearest = float.PositiveInfinity;
            foreach (var entry in boxes)
            {
                if (!entry.Value.Contains(_dragPoint)) continue;
                float distance = (_dragPoint - entry.Value.center).sqrMagnitude;
                if (distance >= nearest) continue;
                key = entry.Key;
                nearest = distance;
            }
            return key;
        }

        private void ApplyReversalDrop(int key)
        {
            var move = _pick == Pick.Pointer ? new Move((Pointer)_selection, PointerTarget(key))
                : new Move(_selection, key < 0 ? null : key);
            ClearInput();
            var attempt = _reversal.Try(move);
            _telemetry.Action(move.Card.HasValue ? "pointer" : "link", move.Card.HasValue ? (int)move.Card.Value : move.Source,
                move.Target ?? 0, attempt.Error == null, new { reason = attempt.Error });
            if (attempt.Error != null)
            {
                _lossTime = 0;
                _reversalRejected = attempt.State == _reversal ? null : attempt;
                Reject();
                return;
            }
            _reversal = attempt.State;
            Sound(_placeSound);
            Render();
        }

        private void FitReversalBoard(int count)
        {
            _boardWidth = _portrait ? 480 : count * 300 + 390;
            _boardHeight = _portrait ? 190 + (count * 300 + 180) * .56f : 500;
            float top = _demo ? (_portrait ? 132 : 124) : (_portrait ? 128 : 163);
            if (!_demo)
                top = Mathf.Max(top, -_caption.rectTransform.anchoredPosition.y + _caption.rectTransform.rect.height + 6);
            float bottom = _height - (_demo ? (_portrait ? 162 : 168) : _portrait ? 28 : 50);
            float limit = _portrait ? .94f : _height * (_height <= 600 ? .36f : .47f) / _boardHeight;
            _boardScale = Mathf.Min(limit, Mathf.Min((_width - 24) / _boardWidth, (bottom - top) / _boardHeight));
            _boardOrigin = new Vector2((_width - _boardWidth * _boardScale) / 2, (top + bottom - _boardHeight * _boardScale) / 2);
            Box(_board, _boardOrigin.x, _boardOrigin.y, _boardWidth, _boardHeight);
            _board.localScale = Vector3.one * _boardScale;
        }

        private Vector2 ReversePoint(int key, LinkedReversal shown)
        {
            int count = shown.Values.Count;
            int index = key < 0 ? -1 : Index(shown, key);
            float x = key == LeftNull ? 70 : key == RightNull ? count * 300 + 250 : 280 + index * 300;
            var lost = _reversalRejected?.Lost;
            if (_reverseCompact > 0 && lost != null && lost.Count > 0 && !lost.Contains(key))
            {
                int removedBefore = key == RightNull ? lost.Count : lost.Count(value => Index(shown, value) < index);
                x += (lost.Count * 150 - removedBefore * 300) * _reverseCompact;
            }
            var point = _portrait ? new Vector2(190, 85 + (x - 70) * .56f) : new Vector2(x + 35, 280);
            return point + Vector2.down * ReversalLift(key, shown);
        }

        private float ReversalBob(float delay = 0)
        {
            float phase = Mathf.Max(0, _frameTime - delay) / 1.2f;
            return Mathf.Min(10, 8 / _boardScale) * (.5f - .5f * Mathf.Cos(2 * Mathf.PI * phase));
        }

        private float ReversalLift(int key, LinkedReversal state) => ReversalDemoFocus switch
        {
            DemoFocus.Prev when key == LeftNull => ReversalBob(),
            DemoFocus.Curr when key == state.Current => ReversalBob(),
            DemoFocus.Next when key == (state.At(Pointer.Next) ?? RightNull) => ReversalBob(),
            _ => 0
        };

        private float LostSuffixFade => ReversalDemoFocus == DemoFocus.LostSuffix
            ? Mathf.InverseLerp(.65f, 1.2f, _frameTime) : 0;

        private bool InReversalSuffix(LinkedReversal state, int index)
        {
            return state.At(Pointer.Next) is int next && index >= Index(state, next);
        }

        private static int Index(LinkedReversal state, int value)
        {
            for (int i = 0; i < state.Values.Count; i++)
                if (state.Values[i] == value) return i;
            return -1;
        }

        private static bool Backwards(LinkedReversal state, int value)
        {
            int? next = state.Link(value);
            return next.HasValue ? Index(state, next.Value) < Index(state, value) : state.Values[^1] != value;
        }

        private Vector2 ReversePort(int value, LinkedReversal state, bool output)
        {
            var p = ReversePoint(value, state);
            int sign = Backwards(state, value) ? -1 : 1;
            if (_portrait) return p + (output ? new Vector2(0, sign > 0 ? 45 : -43) : new Vector2(0, -62 * sign));
            return p + new Vector2((output ? 51 : -77) * sign, -2);
        }

        private Vector2[] ReversePath(LinkedReversal state, int value)
        {
            int index = Index(state, value);
            int? to = state.Link(value);
            bool backward = Backwards(state, value);
            bool otherBack = to.HasValue ? Backwards(state, to.Value) : backward;
            float exit = backward ? -1 : 1, enter = otherBack ? 1 : -1;
            Vector2 from = ReversePort(value, state, true);
            Vector2 end;
            if (to.HasValue) end = ReversePort(to.Value, state, false);
            else
            {
                end = ReversePoint(backward ? LeftNull : RightNull, state);
                end += _portrait ? new Vector2(0, enter * 31) : new Vector2(enter * 47, -2);
            }
            if (to.HasValue) end += _portrait ? new Vector2(0, enter * 12) : new Vector2(enter * 12, 0);
            int targetIndex = to.HasValue ? Index(state, to.Value) : backward ? -1 : state.Values.Count;
            if (Mathf.Abs(index - targetIndex) == 1 && backward == otherBack) return new[] { from, end };
            if (_portrait)
            {
                float lane = 92 - index * 7;
                float startY = from.y + 19 * exit, endY = end.y + 18 * enter;
                return new[] { from, new Vector2(from.x, startY), new Vector2(lane, startY), new Vector2(lane, endY), new Vector2(end.x, endY), end };
            }
            float x0 = from.x + exit * 43, x1 = end.x + enter * 28, y = 388 + index * 15;
            return new[] { from, new Vector2(x0, from.y), new Vector2(x0, y), new Vector2(x1, y), new Vector2(x1, end.y), end };
        }

        private Vector2 PointerPoint(LinkedReversal state, int card)
        {
            var pointer = (Pointer)card;
            int key = ReversalDemoFocus switch
            {
                DemoFocus.Prev when pointer == Pointer.Prev => LeftNull,
                DemoFocus.Next when pointer == Pointer.Next && !state.At(pointer).HasValue => RightNull,
                _ => state.PointerAnchor(pointer)
            };
            var p = ReversePoint(key, state);
            p.y += ReversalLift(key, state);
            Vector2 anchor = _portrait ? new Vector2(355, p.y + 44) : new Vector2(p.x, 168);
            if (!state.At(pointer).HasValue && key >= 0)
            {
                // Stack out-of-range cards behind the card on the boundary, keeping each label exposed.
                int depth = state.Current.HasValue || pointer == Pointer.Curr ? 1 : 2;
                anchor.y -= depth * (_portrait ? 50 : 42);
            }
            return anchor;
        }

        private Rect PointerSlot(LinkedReversal state, int key)
        {
            var p = ReversePoint(key, state);
            float x = _portrait ? 355 : p.x, minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
            for (int i = 0; i < PointerNames.Length; i++)
            {
                if (state.PointerAnchor((Pointer)i) != key) continue;
                float y = PointerPoint(state, i).y;
                minY = Mathf.Min(y, minY);
                maxY = Mathf.Max(y, maxY);
            }
            if (float.IsPositiveInfinity(minY)) minY = maxY = _portrait ? p.y + 44 : 168;
            float width = _portrait ? 170 : 133, pad = _portrait ? 35 : 30;
            return new Rect(x - width / 2, minY - pad, width, maxY - minY + 2 * pad + 5);
        }

        private void RenderReversalBoard(float dt)
        {
            bool snap = _boardScale <= 0;
            _boardMoving = false;
            var actual = _demo ? ShownReversalFrame.State : _reversal;
            var shown = _reversalRejected != null && _lossTime < 2f ? _reversalRejected.State : actual;
            bool consequence = shown != actual;
            bool red = consequence && _lossTime >= .9f;
            _reverseCompact = consequence ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.45f, 1.05f, _lossTime)) : 0;
            bool done = actual.Finished;
            float wave = (_demo ? _frameTime - ReversalRelease : _waveTime) - ReversalWaveDelay;
            int painted = done ? Mathf.Clamp(1 + Mathf.FloorToInt(wave / ReversalWaveGap), 0, shown.Values.Count + 1) : 0;
            var gesture = ReversalGesture;
            int? heldCard = _dragging && _pick == Pick.Pointer ? _selection
                : DemoHolding && gesture?.Card is Pointer demoCard ? (int)demoCard : null;
            int? heldWire = _dragging && _pick == Pick.Link ? _selection
                : DemoHolding && gesture.HasValue && !gesture.Value.Card.HasValue ? gesture.Value.Source : null;
            bool showSlots = !done && (_pick == Pick.Pointer || DemoHolding && gesture?.Card != null);
            FitReversalBoard(shown.Values.Count);
            DrawReversalNodes(shown, consequence, red, painted, heldWire);
            DrawReversalTargets(shown, red, painted, done, showSlots);
            var hand = DrawReversalHand(shown, gesture, heldWire);
            DrawReversalPointers(shown, red, heldCard, hand, snap, dt);
            DrawReversalLabels(shown);
            DrawReversalPulse(shown, painted, wave, consequence);
        }

        private void DrawReversalNodes(LinkedReversal shown, bool consequence, bool red, int painted, int? heldWire)
        {
            _links.Clear();
            _errorWires.Clear();
            _wireDropBoxes.Clear();
            bool interact = CanEdit;
            foreach (var entry in _reversalNodes)
            {
                int value = entry.Key;
                var node = entry.Value;
                int index = Index(shown, value);
                bool visible = index >= 0;
                node.Card.Root.gameObject.SetActive(visible);
                node.Input.gameObject.SetActive(visible);
                node.Output.gameObject.SetActive(visible);
                node.Wire.gameObject.SetActive(visible && interact);
                node.Wire.targetGraphic.raycastTarget = !_dragging;
                if (!visible) continue;
                var point = ReversePoint(value, shown);
                bool backwards = Backwards(shown, value);
                bool lost = consequence && _reversalRejected.Lost.Contains(value);
                float alpha = lost ? 1 - Mathf.InverseLerp(0, .45f, _lossTime) : 1;
                bool previewLost = LostSuffixFade > 0 && index > 0;
                if (previewLost) alpha = Mathf.Lerp(1, .45f, LostSuffixFade);
                node.Card.Group.alpha = alpha;
                node.Body.interactable = interact;
                int tone = red ? 2 : painted > shown.Values.Count - index - 1 ? 1 : 0;
                PaintCard(node.Card, value, point, CardWidth, _portrait, tone);
                var art = node.Card.Art.rectTransform;
                art.localScale = new Vector3(backwards ? -1 : 1, 1, 1);
                art.localRotation = Quaternion.Euler(0, 0, _portrait ? -90 : 0);
                if (_portrait)
                {
                    node.Card.Art.sprite = _skins[0, tone];
                    Center(art, 0, 0, node.Card.Root.rect.height, CardWidth);
                    node.Card.Value.fontSize = 62;
                }
                else Stretch(art);
                if (backwards)
                {
                    var label = node.Card.Value.rectTransform;
                    float height = node.Card.Root.rect.height;
                    Box(label, CardWidth * (_portrait ? .16f : .29f), height * (_portrait ? .32f : .13f), CardWidth * .7f, height * .56f);
                }
                PlaceSocket(node.Input, ReversePort(value, shown, false), interact, alpha);
                PlaceSocket(node.Output, ReversePort(value, shown, true), interact, alpha, _pick == Pick.Link && _selection == value);
                _wireDropBoxes[value] = new Rect(point.x - CardWidth / 2 - 8, point.y - 70, CardWidth + 16, 141);
                var path = ReversePath(shown, value);
                node.Grip.Path = path;
                node.Grip.Radius = Mathf.Max(14, 8 / _boardScale);
                if (heldWire == value || lost && alpha <= 0 || LostSuffixFade > 0 && index == 0) continue;
                bool error = previewLost || red || consequence && _reversalRejected.Cycle.Contains(value);
                bool saved = ReversalDemoFocus == DemoFocus.Next && InReversalSuffix(shown, index);
                (error ? _errorWires : _links).Add(saved || painted > shown.Values.Count - index, path);
            }
            _links.SetVerticesDirty();
            _errorWires.SetVerticesDirty();
        }

        private void DrawReversalTargets(LinkedReversal shown, bool red, int painted, bool done, bool showSlots)
        {
            for (int i = 0; i < _reversalNull.Length; i++)
            {
                int key = i == 0 ? LeftNull : RightNull;
                var button = _reversalNull[i];
                button.gameObject.SetActive(i == 0 || !done);
                if (i > 0 && done) continue;
                var p = ReversePoint(key, shown);
                float width = _portrait ? 130 : 104;
                Box(RectOf(button), p.x - width / 2, p.y - 35, width, 70);
                button.interactable = CanEdit;
                _reversalNullArt[i].sprite = _nullSkins[red ? 2 : painted > shown.Values.Count ? 1 : 0];
                _reversalNullText[i].fontSize = _portrait ? 31 : 23;
                _wireDropBoxes[key] = new Rect(p.x - width / 2 - 8, p.y - 43, width + 16, 86);
            }
            _targetBoxes.Clear();
            _targetLines.Clear();
            foreach (var entry in _reversalTargets)
            {
                int key = entry.Key;
                bool visible = showSlots && Index(shown, key) >= 0;
                entry.Value.gameObject.SetActive(visible);
                if (!visible) continue;
                var slot = PointerSlot(shown, key);
                _targetBoxes[key] = slot;
                Box(RectOf(entry.Value), slot.x, slot.y, slot.width, slot.height);
                entry.Value.interactable = CanEdit;
            }
            int? pointerHover = _dragging && _pick == Pick.Pointer ? PointerDropAt() : null;
            foreach (var entry in _targetBoxes)
            {
                var slot = entry.Value;
                bool hover = entry.Key == pointerHover;
                var bottomLeft = new Vector2(slot.xMin, slot.yMax);
                var topRight = new Vector2(slot.xMax, slot.yMin);
                Dash(slot.min, topRight, hover);
                Dash(topRight, slot.max, hover);
                Dash(slot.max, bottomLeft, hover);
                Dash(bottomLeft, slot.min, hover);
            }
            if (_dragging && _pick == Pick.Link && ReversalDropAt(_wireDropBoxes) is int hovered)
            {
                var area = _wireDropBoxes[hovered];
                _targetLines.Add(true, false, area.min, new Vector2(area.xMax, area.yMin), area.max,
                    new Vector2(area.xMin, area.yMax), area.min);
            }
            _targetLines.SetVerticesDirty();
        }

        private void Dash(Vector2 a, Vector2 b, bool highlight)
        {
            float length = Vector2.Distance(a, b);
            var axis = (b - a).normalized;
            for (float d = 2; d < length - 2; d += 14)
                _targetLines.Add(highlight, false, a + axis * d, a + axis * Mathf.Min(d + 8, length - 2));
        }

        private Vector2 DrawReversalHand(LinkedReversal shown, Move? gesture, int? heldWire)
        {
            var hand = _dragPoint;
            _hand.gameObject.SetActive(gesture.HasValue);
            if (gesture is Move move)
            {
                var before = _reversalFrames[_step - 1].State;
                var after = _reversalFrames[_step].State;
                var from = move.Card is Pointer card ? PointerPoint(before, (int)card) : ReversePath(before, move.Source)[^1];
                var to = move.Card is Pointer targetCard ? PointerPoint(after, (int)targetCard)
                    : move.Target.HasValue ? ReversePort(move.Target.Value, before, false) : ReversePoint(LeftNull, before);
                hand = Vector2.Lerp(from, to, ReversalGestureProgress);
                _hand.sprite = DemoHolding ? _closedHand : _openHand;
                float size = Mathf.Clamp(45 / _boardScale, 52, 100);
                Box(_hand.rectTransform, hand.x - size * .24f, hand.y - size * .12f, size, size);
            }
            _heldWire.Clear();
            if (heldWire is int source)
            {
                var start = ReversePort(source, shown, true);
                DrawHeldWire(start, hand);
            }
            _heldWire.SetVerticesDirty();
            return hand;
        }

        private void DrawReversalPointers(LinkedReversal shown, bool red, int? heldCard, Vector2 hand, bool snap, float dt)
        {
            for (int i = 0; i < _pointerButtons.Length; i++)
            {
                var button = _pointerButtons[i];
                bool hidden = LostSuffixFade > 0 && i == (int)Pointer.Next;
                button.gameObject.SetActive(!hidden);
                Vector2 target = PointerPoint(shown, i);
                if (heldCard.HasValue)
                    target = _demo ? Vector2.Lerp(PointerPoint(_reversalFrames[_step - 1].State, i),
                        PointerPoint(_reversalFrames[_step].State, i), ReversalGestureProgress) : hand + _pointerOffsets[i];
                _pointerDrawn[i] = snap || _demo || heldCard.HasValue ? target : Approach(_pointerDrawn[i], target, dt);
                var p = _pointerDrawn[i];
                var focus = ReversalDemoFocus;
                bool focused = focus == DemoFocus.Pointers || focus == DemoFocus.Prev && i == (int)Pointer.Prev
                    || focus == DemoFocus.Curr && i == (int)Pointer.Curr || focus == DemoFocus.Next && i == (int)Pointer.Next;
                float lift = focused ? ReversalBob(focus == DemoFocus.Pointers ? i * .15f : 0) : 0;
                p.y -= lift;
                float width = _portrait ? 164 : 122, height = _portrait ? 69 : 55;
                Box(RectOf(button), p.x - width / 2, p.y - height / 2, width, height);
                _pointerArt[i].rectTransform.localScale = Vector3.one * (1 + lift * .003f);
                Box(_pointerText[i].rectTransform, 0, 0, width, height - 7);
                _pointerText[i].fontSize = _portrait ? 36 : 28;
                _pointerArt[i].sprite = _pointerSkins[red ? 3 : i];
                button.targetGraphic.raycastTarget = !heldCard.HasValue;
                button.interactable = CanEdit;
            }
            _pointerButtons[(int)Pointer.Curr].transform.SetAsLastSibling();
            Pointer front = shown.Current.HasValue ? Pointer.Curr : shown.At(Pointer.Prev).HasValue ? Pointer.Prev : Pointer.Next;
            if (ReversalDemoFocus == DemoFocus.Prev) front = Pointer.Prev;
            if (ReversalDemoFocus == DemoFocus.Next) front = Pointer.Next;
            _pointerButtons[heldCard ?? (int)front].transform.SetAsLastSibling();
        }

        private void DrawReversalLabels(LinkedReversal shown)
        {
            var tail = shown.Tail;
            _reverseTail.gameObject.SetActive(tail.HasValue);
            DrawEndpoint(_reverseHead, shown, shown.Head, tail == shown.Head ? -1 : 0);
            if (tail.HasValue) DrawEndpoint(_reverseTail, shown, tail.Value, tail == shown.Head ? 1 : 0);
        }

        private void DrawEndpoint(TMP_Text label, LinkedReversal shown, int value, int shared)
        {
            var p = ReversePoint(value, shown);
            label.fontSize = _portrait ? 33 : 21;
            if (_portrait) Box(label.rectTransform, 7, p.y - 15 + shared * 26, 110, 39);
            else Box(label.rectTransform, p.x - 62, p.y + 124 + shared * 18, 124, 34);
        }

        private void DrawReversalPulse(LinkedReversal shown, int painted, float time, bool consequence)
        {
            bool looping = consequence && _reversalRejected.Cycle.Count > 0;
            int index = shown.Values.Count - painted;
            bool wave = painted > 0 && index >= 0;
            _reversePulse.gameObject.SetActive(looping || wave);
            if (!looping && !wave) return;
            int source = looping ? _reversalRejected.Cycle[(int)(_lossTime * 2) % _reversalRejected.Cycle.Count] : shown.Values[index];
            float t = looping ? Mathf.Repeat(_lossTime * 2, 1) : Mathf.Repeat(Mathf.Max(0, time) / ReversalWaveGap, 1);
            var path = ReversePath(shown, source);
            float distance = 0;
            for (int i = 1; i < path.Length; i++) distance += Vector2.Distance(path[i - 1], path[i]);
            float remaining = distance * t;
            var point = path[^1];
            for (int i = 1; i < path.Length; i++)
            {
                float length = Vector2.Distance(path[i - 1], path[i]);
                if (remaining <= length && length > 0) { point = Vector2.Lerp(path[i - 1], path[i], remaining / length); break; }
                remaining -= length;
            }
            Box(_reversePulse.rectTransform, point.x - 10, point.y - 10, 20, 20);
            _reversePulse.sprite = looping ? _redPulse : _greenPulse;
        }
    }

    internal sealed class ReversalWireGrip : MonoBehaviour, ICanvasRaycastFilter
    {
        internal Vector2[] Path;
        internal float Radius;

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera camera)
        {
            if (Path == null) return false;
            var rect = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screenPoint, camera, out Vector2 local)) return false;
            var point = new Vector2(local.x - rect.rect.xMin, rect.rect.yMax - local.y);
            for (int i = 1; i < Path.Length; i++)
            {
                Vector2 start = Path[i - 1], segment = Path[i] - start;
                float t = Vector2.Dot(point - start, segment) / Mathf.Max(.01f, segment.sqrMagnitude);
                if ((point - start - segment * Mathf.Clamp01(t)).sqrMagnitude <= Radius * Radius) return true;
            }
            return false;
        }
    }
}
