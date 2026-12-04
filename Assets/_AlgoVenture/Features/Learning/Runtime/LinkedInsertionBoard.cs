using System.Linq;
using AlgoVenture.Core;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Core.LinkedInsertion;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    public sealed partial class LinkedInsertionLesson
    {
        private Vector2 _nullPosition, _nilPoint, _headPoint;
        private int[] _available = System.Array.Empty<int>();
        private bool _frontPreview;
        private bool LossPreview => _rejectedEdit.Lost != null && _lossTime < 2.7f;
        private bool LossRed => LossPreview && _lossTime >= 1.2f;
        private int? DisplayHead => ActiveDemoCue == DemoCue.EarlyHead && PreviewFade > 0 ? Frame.Value
            : LossPreview && _lossSource == HeadSource ? _lossTarget : Shown.Head;
        private DemoCue ActiveDemoCue => _demo && !DemoDone ? Frame.Cue : DemoCue.None;
        private float PreviewFade => ActiveDemoCue is DemoCue.EarlyHead or DemoCue.EarlyDiscard
            ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.55f, 1.25f, _frameTime)) : 0;
        private int SuffixStart => Frame.Successor is int successor ? Shown.IndexOf(successor) : -1;

        private float DemoLift(float delay = 0)
        {
            float phase = Mathf.Max(0, _frameTime - delay) / 1.2f;
            return 7 * (.5f - .5f * Mathf.Cos(phase * 2 * Mathf.PI));
        }

        private float NodeDemoLift(int value, int index) => ActiveDemoCue switch
        {
            DemoCue.Roles when value == Frame.Value => DemoLift(.15f),
            DemoCue.Roles when value == Frame.Source => DemoLift(),
            DemoCue.Roles when value == Frame.Successor => DemoLift(.3f),
            DemoCue.Incoming when value == Frame.Source || value == Frame.Value => DemoLift(),
            DemoCue.Suffix when !IsDeletion && Frame.Motion == Gesture.DropLink && value == Frame.Value => DemoLift(),
            DemoCue.Suffix when SuffixStart >= 0 && index >= SuffixStart => DemoLift((index - SuffixStart) * .15f),
            _ => 0
        };
        private int MaxNodes => IsDeletion
            ? Shown.Slots.Count + ((_demo ? Frame.Motion is Gesture.DropNode or Gesture.Complete : _round.Finished) ? 1 : 0)
            : _demo ? Shown.Slots.Count + (Shown.IndexOf(Frame.Value) < 0 ? 1 : 0) : 4 + _round.Stage;
        private const float CardHeightRatio = 104f / 120;
        private bool SideSupply => _demo && (_portrait || _height <= 550);
        private float CardWidth => _portrait ? 144 : 160;
        private float CaptionBottom => -_caption.rectTransform.anchoredPosition.y + _caption.rectTransform.rect.height;
        private float LandscapeBankTop => Mathf.Max(CaptionBottom + 6, Mathf.Max(162, _height * .296f));
        private float PortraitBankTop => Mathf.Max(CaptionBottom + 6, 150);
        private Vector2 OutputOffset => _portrait ? new Vector2(0, 40) : new Vector2(51, -2);
        private Vector2 InputOffset => _portrait ? new Vector2(0, -58) : new Vector2(-77, -2);
        private Vector2 HeadInputOffset => _portrait ? new Vector2(-42, -58) : new Vector2(-23, -64);
        private int? HeadSocketTarget => IsDeletion ? DeletionHeadSocket
            : DisplayHead.HasValue && (_frontPreview || Shown.IndexOf(DisplayHead.Value) > 0) ? DisplayHead : null;
        private bool HasHeadSocket => DisplayHead.HasValue && HeadSocketTarget == DisplayHead;
        private int PreviewGap => IsDeletion ? -1 : _demo ? Frame.Motion == Gesture.DragNode ? 0 : -1 : _hoverGap;

        private Vector2 Slot(int index, int count) => _portrait
            ? new Vector2(180, 110 + 184 * index)
            : new Vector2(220 + 250 * index + (MaxNodes - count) * 125, 160);

        private Vector2 GapPoint(int index) => Slot(index, Shown.Slots.Count) - (_portrait ? new Vector2(0, 92) : new Vector2(125, 2));

        private Vector2 SlotTarget(int index, int count)
        {
            var point = Slot(index, count);
            int gap = PreviewGap;
            if (gap < 0) return point;
            return point + (_portrait
                ? new Vector2(0, index < gap ? -92 : 92)
                : new Vector2(index < gap ? -125 : 125, 0));
        }

        private int FindGap(Vector2 point)
        {
            for (int i = 0; i <= _round.Slots.Count; i++)
            {
                Vector2 offset = point - GapPoint(i);
                if (Mathf.Abs(offset.x) <= 99 && Mathf.Abs(offset.y) <= (_portrait ? 56 : 80)) return i;
            }
            return -1;
        }

        private bool FindLinkTarget(Vector2 point, out int? target)
        {
            if (InBox(point - _nilPoint, 65, 41)) { target = null; return true; }
            foreach (int value in _round.Slots)
            {
                var center = _drawn[value];
                if (InBox(point - center, CardWidth / 2 + 9, _portrait ? 63 : 66) ||
                    InBox(point - center - InputOffset, 32, 31) ||
                    value == HeadSocketTarget && InBox(point - center - HeadInputOffset, 32, 31))
                {
                    target = value;
                    return true;
                }
            }
            foreach (int source in _round.Slots)
            {
                if (BypassSocketTarget(source) is int dest &&
                    InBox(point - _drawn[dest] - BypassOffset(source, dest), 31, 30))
                {
                    target = dest;
                    return true;
                }
            }
            target = null;
            return false;
        }

        private static bool InBox(Vector2 delta, float x, float y) => Mathf.Abs(delta.x) <= x && Mathf.Abs(delta.y) <= y;

        private int? Incoming(int target)
        {
            if (_round.Head == target && !HasHeadSocket) return HeadSource;
            foreach (int source in _round.Slots)
                if (_round.Destination(source) == target && !Bypasses(source, target, out _)) return source;
            return null;
        }

        private int? Destination(int source) => LossPreview && _lossSource == source ? _lossTarget : Shown.Destination(source);
        private bool Bypasses(int source, int? target, out int value)
        {
            value = target.GetValueOrDefault();
            return target.HasValue && Shown.IndexOf(value) > Shown.IndexOf(source) + 1;
        }

        private int? BypassSocketTarget(int source)
        {
            var destination = Destination(source);
            return !LossPreview && Bypasses(source, destination, out _) ? destination : PreviewBypassTarget(source);
        }

        private Vector2 BypassOffset(int source, int value)
        {
            int offset = 0;
            foreach (int prior in Shown.Slots)
            {
                if (prior == source) break;
                if (Destination(prior) == value && Bypasses(prior, value, out _)) offset++;
            }
            return _portrait ? new Vector2(72, -26 + offset * 28) : new Vector2(-42 + offset * 28, 64);
        }

        private bool Retained(int value) => _rejectedEdit.Retained?.Contains(value) == true;
        private float LossCenter => _lossTime < 2 ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.5f, 1.2f, _lossTime))
            : 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(2, 2.7f, _lossTime));
        private float LostAlpha => _rejectedEdit.Lost == null ? 1 : _lossTime < .5f ? 1 - _lossTime / .5f
            : Mathf.InverseLerp(2.7f, LossDuration, _lossTime);

        private Vector2 RetainedPoint(int index)
        {
            int count = _rejectedEdit.Retained.Count;
            float offset = (index - (count - 1) * .5f) * (_portrait ? 154 : 218);
            return _portrait ? new Vector2(180, _boardHeight / 2 + offset - 20)
                : new Vector2(_boardWidth / 2 + offset - 30, 178);
        }

        private Vector2 Approach(Vector2 current, Vector2 target, float dt)
        {
            if ((current - target).sqrMagnitude < .09f) return target;
            _boardMoving = true;
            return Vector2.Lerp(current, target, 1 - Mathf.Exp(-dt * 16));
        }

        private void FitBoard(float dt, bool snap)
        {
            _boardWidth = _portrait ? 360 : 360 + 250 * MaxNodes;
            _boardHeight = _portrait ? 190 + 184 * MaxNodes : 380;
            bool supply = _available.Length > 0;
            float top = IsDeletion ? DeletionBoardTop
                : _portrait ? (_demo ? 155 : supply ? 220 : 155) : _demo ? 145 : 138;
            top = Mathf.Max(top, CaptionBottom + 4);
            float bottom = IsDeletion ? BinBottom - BinSize - 16
                : _demo ? -_footer.anchoredPosition.y - 6 : _height - 18;
            float reserve = supply && SideSupply && !_portrait ? 96 : 0;
            float fit = Mathf.Min(_portrait ? .61f : .975f, Mathf.Min((_width - (_portrait ? 12 : 64) - reserve) / _boardWidth,
                (bottom - top) / _boardHeight));
            if (supply && !_demo)
            {
                float cardHeight = CardWidth * CardHeightRatio;
                float clearance = _portrait ? PortraitBankTop + 32 : LandscapeBankTop + 15;
                float bankDepth = _portrait ? cardHeight : cardHeight - (Slot(0, Shown.Slots.Count).y - cardHeight * .46f);
                fit = Mathf.Min(fit, (bottom - clearance) / (_boardHeight + bankDepth));
                top = Mathf.Max(top, clearance + bankDepth * fit);
            }
            float half = fit * _boardHeight / 2;
            float desired = _portrait ? top + half : IsDeletion ? (_demo ? (top + bottom) / 2 : _height * .55f)
                : _height * (_demo ? supply ? .567f : .47f : supply ? .667f : .58f);
            float y = Mathf.Clamp(desired, top + half, bottom - half);
            Vector2 origin = new Vector2((_width + reserve - _boardWidth * fit) / 2, y - half);
            if (snap) { _boardScale = fit; _boardOrigin = origin; }
            else
            {
                if (Mathf.Abs(_boardScale - fit) < .0003f) _boardScale = fit;
                else
                {
                    _boardMoving = true;
                    _boardScale = Mathf.Lerp(_boardScale, fit, 1 - Mathf.Exp(-dt * 16));
                }
                _boardOrigin = Approach(_boardOrigin, origin, dt);
            }
            Box(_board, _boardOrigin.x, _boardOrigin.y, _boardWidth, _boardHeight);
            _board.localScale = Vector3.one * _boardScale;
        }

        private void RenderBoard(float dt)
        {
            if (_width <= 0) return;
            if (IsReversal) { RenderReversalBoard(dt); return; }
            bool snap = _boardScale <= 0;
            _boardMoving = false;
            var shown = Shown;
            int count = shown.Slots.Count;
            _available = _demo
                ? shown.IndexOf(Frame.Value) < 0 ? new[] { Frame.Value } : System.Array.Empty<int>()
                : shown.Supply.Where(value => shown.IndexOf(value) < 0).ToArray();
            FitBoard(dt, snap);
            if (IsDeletion) LayoutDeletion();
            else LayoutBank();
            _drawn.Clear();

            bool wave = _demo ? !DemoDone && Frame.Motion == Gesture.Complete : _round.Finished;
            float waveTime = _demo ? _frameTime : _waveTime;
            int painted = DemoDone ? count + 1 : wave ? Mathf.Min(count + 1, Mathf.FloorToInt(waveTime / WaveGap) + 1) : 0;
            for (int index = 0; index < count; index++)
            {
                int value = shown.Slots[index];
                Vector2 target = SlotTarget(index, count);
                _positions[value] = _positions.TryGetValue(value, out var current) ? Approach(current, target, dt) : target;
                var draw = _positions[value];
                if (LossPreview && Retained(value))
                {
                    var retained = _rejectedEdit.Retained;
                    int j = 0;
                    while (retained[j] != value) j++;
                    draw = Vector2.Lerp(draw, RetainedPoint(j), LossCenter);
                }
                if (wave) draw.y -= Bounce(waveTime, index) * 14;
                draw.y -= NodeDemoLift(value, index) / _boardScale;
                if (ActiveDemoCue == DemoCue.EarlyHead && value != Frame.Value)
                    draw += (_portrait ? Vector2.down : Vector2.right) * (PreviewFade * 14 / _boardScale);
                _drawn.Add(value, draw);
            }
            Vector2 nil = SlotTarget(count, count);
            _nullPosition = snap ? nil : Approach(_nullPosition, nil, dt);
            _nilPoint = LossPreview ? Vector2.Lerp(_nullPosition, RetainedPoint(_rejectedEdit.Retained.Count), LossCenter) : _nullPosition;
            if (wave) _nilPoint.y -= Bounce(waveTime, count) * 14;

            _frontPreview = PreviewGap == 0;
            Vector2 first = LossPreview && _rejectedEdit.Retained.Count > 0
                ? _drawn[_rejectedEdit.Retained[0]] : _drawn[shown.Slots[0]];
            _headPoint = first - (_portrait ? new Vector2(0, 110) : new Vector2(155, 2));
            if (_frontPreview) _headPoint = Slot(0, count) - (_portrait ? new Vector2(0, 110) : new Vector2(280, 2));
            if ((ActiveDemoCue is DemoCue.Roles or DemoCue.Incoming) && Frame.Source == HeadSource)
                _headPoint.y -= DemoLift() / _boardScale;

            bool interact = CanEdit;
            if (!IsDeletion) LayoutGaps(count, interact);
            foreach (var entry in _nodes)
            {
                int value = entry.Key;
                Node node = entry.Value;
                bool visible = _drawn.TryGetValue(value, out Vector2 point);
                node.Card.Root.gameObject.SetActive(visible);
                node.Input.gameObject.SetActive(visible);
                node.Output.gameObject.SetActive(visible);
                int? bypass = visible ? BypassSocketTarget(value) : null;
                node.Bypass.gameObject.SetActive(bypass.HasValue);
                if (!visible) continue;
                node.Body.interactable = interact;
                float alpha = HiddenForDeletionDrag(value) ? 0 : DraggingDeletionNode(value) ? .2f : Retained(value) ? 1 : LostAlpha;
                int index = shown.IndexOf(value);
                if (PreviewFade > 0 && SuffixStart >= 0 && index >= SuffixStart)
                    alpha *= Mathf.Lerp(1, .35f, PreviewFade);
                if (ActiveDemoCue == DemoCue.EarlyDiscard && value == Frame.Value && _frameTime >= .55f)
                    alpha = 0;
                node.Group.alpha = alpha;
                node.Group.blocksRaycasts = alpha >= 1;
                bool suffix = ActiveDemoCue == DemoCue.Suffix && SuffixStart >= 0 && index >= SuffixStart
                    && _frameTime >= (index - SuffixStart) * .15f;
                int tone = LossRed && Retained(value) ? 2 : painted > index || suffix ? 1 : 0;
                PaintCard(node.Card, value, point, CardWidth, _portrait, tone);
                ScaleDemoCard(node.Card, NodeDemoLift(value, index));
                node.Card.Art.color = IsDeletion && _pick == Pick.Node && value == _selection
                    ? new Color32(255, 239, 187, 255) : Color.white;
                bool sharesHead = IsDeletion && value == HeadSocketTarget;
                PlaceSocket(node.Input, point + InputOffset, interact && alpha > 0, alpha, compact: sharesHead);
                PlaceSocket(node.Output, point + OutputOffset, interact && alpha > 0, alpha, _pick == Pick.Link && _selection == value);
                if (bypass is int dest)
                    PlaceSocket(node.Bypass, _drawn[dest] + BypassOffset(value, dest), interact, 1,
                        _pick == Pick.Link && _selection == value);
            }

            PlaceSocket(_head, _headPoint, interact, 1, _pick == Pick.Link && _selection == HeadSource);
            int? headSocket = HeadSocketTarget;
            _headInput.gameObject.SetActive(headSocket.HasValue);
            if (headSocket.HasValue)
                PlaceSocket(_headInput, _drawn[headSocket.Value] + HeadInputOffset, interact, 1, compact: IsDeletion);
            float markerSize = Mathf.Max(17, 9 / _boardScale);
            _headLabel.fontSize = _tailLabel.fontSize = markerSize;
            Box(_headLabel.rectTransform, _headPoint.x - 65, _headPoint.y - markerSize - 26, 130, markerSize + 14);
            int tail = shown.Slots[count - 1];
            bool tailVisible = Destination(tail) == null;
            _tailLabel.gameObject.SetActive(tailVisible);
            _tailLabel.color = new Color(0, 0, 0, PreviewFade > 0 ? Mathf.Lerp(1, .35f, PreviewFade) : Retained(tail) ? 1 : LostAlpha);
            Vector2 tailPoint = _drawn[tail];
            _tailLabel.alignment = _portrait ? TMPro.TextAlignmentOptions.MidlineRight : TMPro.TextAlignmentOptions.Center;
            Box(_tailLabel.rectTransform, _portrait ? tailPoint.x - 205 : tailPoint.x - 50,
                _portrait ? tailPoint.y - 15 : tailPoint.y + 86, 100, 32);
            _null.interactable = interact;
            _nullArt.sprite = _nullSkins[LossRed ? 2 : painted > count ? 1 : 0];
            Box(RectOf(_null), _nilPoint.x - 52, _nilPoint.y - 35, 104, 70);
            DrawWires(painted);
        }

        private void LayoutBank()
        {
            bool side = SideSupply;
            float width = CardWidth * _boardScale;
            float height = width * CardHeightRatio;
            float gap = _portrait ? 12 : 20;
            float row = (_width - (_available.Length * width + (_available.Length - 1) * gap)) / 2;
            float y = side ? (_portrait ? _height * .49f : (_height - 24) / 2)
                : (_demo ? Mathf.Max(139, _height * .223f)
                    : _portrait ? PortraitBankTop : LandscapeBankTop) + height * .46f;
            if (!side && !_portrait)
            {
                float firstCardTop = _boardOrigin.y + SlotTarget(0, Shown.Slots.Count).y * _boardScale - height * .46f;
                y = Mathf.Min(y, firstCardTop - 15 - height * .54f);
            }
            foreach (var entry in _bank)
            {
                int value = entry.Key;
                var card = entry.Value;
                int i = System.Array.IndexOf(_available, value);
                bool ghost = _dragging && _pick == Pick.Node && value == _selection || _demo && Frame.Motion == Gesture.DragNode;
                card.Root.gameObject.SetActive(i >= 0);
                if (i < 0) continue;
                card.Group.alpha = ghost ? 0 : 1;
                card.Group.blocksRaycasts = !ghost;
                var point = new Vector2(side ? 13 + width / 2 : row + width / 2 + i * (width + gap), y);
                float lift = NodeDemoLift(value, -1);
                point.y -= lift;
                PaintCard(card, value, point, width, _portrait, 0);
                ScaleDemoCard(card, lift);
                var dot = (RectTransform)card.Root.Find("Chấm tím");
                PlaceOutputDot(dot, width, _portrait);
                _supplies[value].interactable = CanEdit;
                card.Art.color = _pick == Pick.Node && _selection == value ? new Color32(255, 239, 187, 255) : Color.white;
            }
            _newLabel.gameObject.SetActive(_demo && _available.Length > 0 && Frame.Motion != Gesture.DragNode);
            if (_newLabel.gameObject.activeSelf)
            {
                float x = side ? 13 + width / 2 : _width / 2;
                Box(_newLabel.rectTransform, x - 48, y - height * .46f - 23, 96, 21);
            }
        }

        private Vector2 BankPoint(int value)
        {
            if (!_bank.TryGetValue(value, out var card)) return GapPoint(0);
            var rect = card.Root;
            Vector2 center = new Vector2(rect.anchoredPosition.x + rect.rect.width / 2, -rect.anchoredPosition.y + rect.rect.height * .46f);
            return (center - _boardOrigin) / _boardScale;
        }

        private void PaintCard(Card card, int value, Vector2 point, float width, bool vertical, int tone)
        {
            float height = width * CardHeightRatio;
            Box(card.Root, point.x - width / 2, point.y - height * .46f, width, height);
            card.Art.sprite = _skins[vertical ? 1 : 0, tone];
            string number = value.ToString();
            if (card.Value.text != number) card.Value.text = number;
            card.Value.fontSize = width * .34f;
            Box(card.Value.rectTransform, width * (vertical ? .16f : .01f), height * (vertical ? .07f : .13f), width * .70f, height * .56f);
        }

        private static void ScaleDemoCard(Card card, float lift) =>
            card.Art.rectTransform.localScale = Vector3.one * (1 + .03f * lift / 7);

        private static void PlaceOutputDot(RectTransform dot, float width, bool vertical)
        {
            float side = width * .1625f;
            Box(dot, width * (vertical ? .50f : .819f) - side / 2, width * (vertical ? .676f : .386f) - side / 2, side, side);
        }

        private void PlaceSocket(Button socket, Vector2 center, bool interact, float alpha, bool selected = false, bool compact = false)
        {
            float width = Mathf.Max(48, (compact && _portrait ? 28 : 37) / _boardScale);
            float height = Mathf.Min(_portrait ? 65 : 86, Mathf.Max(44, 26 / _boardScale));
            Box(RectOf(socket), center.x - width / 2, center.y - height / 2, width, height);
            socket.interactable = interact;
            socket.targetGraphic.raycastTarget = alpha > 0;
            var image = socket.transform.Find("Chấm tím").GetComponent<Image>();
            image.color = selected ? new Color(1, .78f, .55f, alpha) : new Color(1, 1, 1, alpha);
            Center(image.rectTransform, 0, 0, 26, 26);
        }

        private void LayoutGaps(int count, bool interact)
        {
            bool draggingNode = _dragging && _pick == Pick.Node && interact;
            for (int i = 0; i < _gaps.Length; i++)
            {
                var gap = _gaps[i];
                gap.gameObject.SetActive(i <= count && (draggingNode || PreviewGap == i));
                if (!gap.gameObject.activeSelf) continue;
                var point = GapPoint(i);
                float height = _portrait ? 76 : 104;
                Box(RectOf(gap), point.x - 56, point.y - height / 2, 112, height);
                var art = gap.transform.Find("Khe chèn").GetComponent<Image>();
                Stretch(art.rectTransform);
                art.gameObject.SetActive(draggingNode && (PreviewGap < 0 || PreviewGap == i));
            }
        }

        private void DrawWires(int painted)
        {
            var shown = Shown;
            int? moving = _dragging && _pick == Pick.Link ? _selection
                : _demo && Frame.Motion is Gesture.Detach or Gesture.DragLink ? Frame.Source : null;
            _links.Clear();
            _links.StrokeColor = LossRed || PreviewFade > 0 ? Rose : LinkedConstructionWire.IdleCable;
            if (moving != HeadSource && (DisplayHead.HasValue || LossPreview))
                DrawHead(painted > 0 || ActiveDemoCue == DemoCue.Incoming && Frame.Source == HeadSource);
            for (int i = 0; i < shown.Slots.Count; i++)
            {
                int source = shown.Slots[i];
                var target = Destination(source);
                if (moving == source || HiddenForDeletionDrag(source) || LossPreview && _lossTime >= .45f &&
                    (!Retained(source) || target.HasValue && !Retained(target.Value))) continue;
                if (ActiveDemoCue == DemoCue.EarlyDiscard && _frameTime >= .55f && source == Frame.Value) continue;
                bool highlight = ActiveDemoCue == DemoCue.Incoming && source == Frame.Source
                    || ActiveDemoCue == DemoCue.Suffix && SuffixStart >= 0 && i >= SuffixStart
                        && _frameTime >= (i - SuffixStart) * .15f;
                highlight |= ActiveDemoCue == DemoCue.Suffix && Frame.Motion == Gesture.DropLink && Frame.Source == source;
                DrawNext(source, i, target, painted > i + 1 || highlight);
            }
            if (!IsDeletion && ActiveDemoCue == DemoCue.Roles && shown.IndexOf(Frame.Value) >= 0)
            {
                if (_frameTime >= .35f) DrawDemoGuide(SourcePoint(Frame.Value), InputPoint(Frame.Successor, Frame.Value));
                if (_frameTime >= 1.25f) DrawDemoGuide(_headPoint, InputPoint(Frame.Value, HeadSource));
            }
            _links.SetVerticesDirty();
            RenderTool(moving);
        }

        private void DrawDemoGuide(Vector2 start, Vector2 end)
        {
            float length = Vector2.Distance(start, end);
            Vector2 axis = (end - start).normalized;
            for (float offset = 5; offset < length - 8; offset += 22)
                _links.Add(true, false, start + axis * offset, start + axis * Mathf.Min(length - 8, offset + 9));
        }

        private void DrawHead(bool green)
        {
            Vector2 target = DisplayHead.HasValue ? _drawn[DisplayHead.Value] : _nilPoint;
            if (!HasHeadSocket)
            {
                Vector2 to = DisplayHead.HasValue ? target + InputOffset : NullInput(target);
                DrawDirectLink(green, _headPoint, Trim(_headPoint, to, DisplayHead.HasValue ? 13 : 0));
                return;
            }

            Vector2 socket = target + HeadInputOffset;
            Vector2 exit = _portrait ? new Vector2(80, _headPoint.y) : _headPoint + new Vector2(36, 0);
            float y = _portrait ? socket.y - 35 : Mathf.Min(exit.y, socket.y) - 54;
            _links.Add(green, _headPoint, exit, new Vector2(exit.x, y), new Vector2(socket.x, y), socket - new Vector2(0, 13));
        }

        private void DrawNext(int source, int index, int? target, bool green)
        {
            Vector2 point = _drawn[source];
            Vector2 start = point + OutputOffset;
            Vector2 dest = target.HasValue ? _drawn[target.Value] : _nilPoint;
            Vector2 normal = target.HasValue ? dest + InputOffset : NullInput(dest);
            if (Bypasses(source, target, out int to) && !LossPreview)
            {
                var socket = dest + BypassOffset(source, to);
                DrawBypass(index, start, socket, 13, green);
            }
            else if (!target.HasValue && index < Shown.Slots.Count - 1 && !LossPreview)
            {
                var socket = _portrait ? dest + new Vector2(52, 8) : dest + new Vector2(18, 35);
                DrawBypass(index, start, socket, 0, green);
            }
            else
                DrawDirectLink(green, start, Trim(start, normal, target.HasValue ? 13 : 0));
        }

        private void DrawDirectLink(bool green, Vector2 start, Vector2 end)
        {
            var points = new Vector2[7];
            var slack = (_portrait ? Vector2.right : Vector2.up) * Mathf.Min(14, Vector2.Distance(start, end) * .075f);
            for (int i = 0; i < points.Length; i++)
            {
                float t = i / (float)(points.Length - 1);
                points[i] = Vector2.Lerp(start, end, t) + slack * Mathf.Sin(t * Mathf.PI);
            }
            _links.Add(green, points);
        }

        private void DrawBypass(int index, Vector2 start, Vector2 socket, float inset, bool green)
        {
            if (_portrait)
            {
                float lane = Mathf.Min(_boardWidth - 18, 292 + index * 10);
                var exit = start + new Vector2(0, 48);
                _links.Add(green, start, exit, new Vector2(lane, exit.y), new Vector2(lane, socket.y), socket + new Vector2(inset, 0));
            }
            else
            {
                float lane = Mathf.Min(_boardHeight - 10, Mathf.Max(292 + index * 18, start.y + 134));
                var exit = start + new Vector2(61, 0);
                _links.Add(green, start, exit, new Vector2(exit.x, lane), new Vector2(socket.x, lane), socket + new Vector2(0, inset));
            }
        }

        private Vector2 NullInput(Vector2 center) => center - (_portrait ? new Vector2(0, 35) : new Vector2(52, 0));
        private static Vector2 Trim(Vector2 start, Vector2 end, float inset) => end - (end - start).normalized * inset;

        private void RenderTool(int? moving)
        {
            bool demoNode = _demo && Frame.Motion == Gesture.DragNode;
            bool dragNode = _dragging && _pick == Pick.Node;
            bool previewDiscard = ActiveDemoCue == DemoCue.EarlyDiscard && _frameTime >= .55f && _frameTime < 1.25f;
            _ghost.Root.gameObject.SetActive(demoNode || dragNode || DiscardAnimating || previewDiscard);
            _hand.gameObject.SetActive(_demo && Frame.Motion is not (Gesture.Complete or Gesture.Explain));
            _heldWire.Clear();
            Vector2 hand = Vector2.zero;
            if (demoNode || dragNode)
            {
                float t = demoNode ? Mathf.SmoothStep(0, 1, _frameTime / Frame.Seconds) : 1;
                int value = demoNode ? Frame.Value : _selection;
                Vector2 origin = IsDeletion ? _drawn[value] : BankPoint(value);
                hand = demoNode ? Vector2.Lerp(origin, IsDeletion ? BinPoint : GapPoint(0), t) : _dragPoint;
                float cardSize = IsDeletion ? CardWidth * Mathf.Lerp(1, .28f, demoNode ? t : OverBin(hand) ? .65f : 0) : CardWidth;
                PaintCard(_ghost, value, hand, cardSize, _portrait, 0);
                PlaceOutputDot((RectTransform)_ghost.Root.Find("Chấm tím"), cardSize, _portrait);
            }
            else if (moving.HasValue)
            {
                Vector2 start = SourcePoint(moving.Value);
                Vector2 offset = _portrait ? new Vector2(56, 34) : new Vector2(44, 48);
                Vector2 to = _dragPoint;
                if (_demo)
                {
                    Vector2 from = Frame.Motion == Gesture.Detach ? start : start + offset;
                    Vector2 target = Frame.Motion == Gesture.Detach ? start + offset : InputPoint(Frame.Target, moving.Value);
                    to = Vector2.Lerp(from, target, Mathf.SmoothStep(0, 1, _frameTime / Frame.Seconds));
                }
                else if (FindLinkTarget(_dragPoint, out var hovered) && hovered != moving)
                    to = InputPoint(hovered, moving.Value);
                hand = to;
                DrawHeldWire(start, to);
            }
            else if (_hand.gameObject.activeSelf)
            {
                hand = Frame.Motion switch
                {
                    Gesture.PointNode or Gesture.GripNode => IsDeletion ? _drawn[Frame.Value] : BankPoint(Frame.Value),
                    Gesture.DropNode => IsDeletion ? BinPoint : _drawn[Frame.Value],
                    Gesture.DropLink => InputPoint(Frame.Target, Frame.Source),
                    _ => SourcePoint(Frame.Source)
                };
            }
            if (previewDiscard)
            {
                var center = Vector2.Lerp(_drawn[Frame.Value], BinPoint, PreviewFade);
                PaintCard(_ghost, Frame.Value, center, CardWidth * Mathf.Lerp(1, .28f, PreviewFade), _portrait, 2);
                PlaceOutputDot((RectTransform)_ghost.Root.Find("Chấm tím"), _ghost.Root.rect.width, _portrait);
            }
            if (DiscardAnimating && !dragNode)
            {
                float t = Mathf.SmoothStep(0, 1, _discardTime / DiscardDuration);
                Vector2 center = Vector2.Lerp((_discardStart - _boardOrigin) / _boardScale, BinPoint, t);
                float width = CardWidth * Mathf.Lerp(.55f, .08f, t);
                PaintCard(_ghost, _discardValue.Value, center, width, _portrait, 0);
                PlaceOutputDot((RectTransform)_ghost.Root.Find("Chấm tím"), width, _portrait);
            }
            if (IsDeletion)
            {
                bool overBin = dragNode && OverBin(_dragPoint) || DiscardAnimating;
                _binArt.color = overBin ? new Color32(255, 245, 202, 255) : Color.white;
                _binArt.rectTransform.localScale = Vector3.one * (overBin ? 1.07f : 1);
            }
            _heldWire.SetVerticesDirty();
            if (!_hand.gameObject.activeSelf) return;

            bool gripping = Frame.Motion is Gesture.GripNode or Gesture.GripLink or Gesture.DragNode or Gesture.DragLink or Gesture.Detach;
            _hand.sprite = gripping ? _closedHand : _openHand;
            float size = Mathf.Clamp(47 / _boardScale, 54, 96);
            Box(_hand.rectTransform, hand.x - size * .32f, hand.y - size * .12f, size, size);
        }

        private Vector2 SourcePoint(int source) => source == HeadSource ? _headPoint : _drawn[source] + OutputOffset;

        private Vector2 InputPoint(int? target, int source)
        {
            if (!target.HasValue) return NullInput(_nilPoint);
            if (source == HeadSource && target == HeadSocketTarget) return _drawn[target.Value] + HeadInputOffset;
            return _drawn[target.Value] + (BypassSocketTarget(source) == target ? BypassOffset(source, target.Value) : InputOffset);
        }

        private void DrawHeldWire(Vector2 start, Vector2 end)
        {
            Vector2 axis = _portrait ? new Vector2(0, 54) : new Vector2(54, 0);
            var path = new Vector2[9];
            for (int i = 0; i < path.Length; i++)
            {
                float t = i / (path.Length - 1f);
                float u = 1 - t;
                path[i] = u * u * u * start + 3 * t * u * u * (start + axis) +
                    3 * t * t * u * (end - axis) + t * t * t * end;
            }
            _heldWire.Add(false, path);
        }

        private static float Bounce(float elapsed, int index)
        {
            float t = (elapsed - index * WaveGap) / WavePulse;
            return t is > 0 and < 1 ? Mathf.Sin(Mathf.PI * t) : 0;
        }
    }
}
