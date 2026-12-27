using System.Linq;
using AlgoVenture.Core;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    public sealed partial class LinkedConstructionLesson
    {
        private static readonly Color32 ErrorTint = new Color32(255, 144, 155, 255);
        private const float AttachmentDuration = .2f;
        private struct TagMotion
        {
            public Vector2 Origin, Size, Target;
            public float Remaining;
        }
        private readonly TagMotion[] _tagMotions = new TagMotion[5];

        private static readonly Vector2[] DesktopScatter =
        {
            new(103, 24), new(308, 0), new(459, 110),
            new(326, 260), new(103, 281), new(0, 150)
        };
        private static readonly Vector2[] PortraitScatter =
        {
            new(136, 13), new(253, 0), new(292, 148),
            new(236, 311), new(124, 329), new(89, 182)
        };

        private void PositionBoard()
        {
            if (_width <= 0) return;
            int count = _round.Values.Count;
            bool scattered = _demo ? DemoStep == ConstructionDemoStep.Storage && (_portrait || _height > 550) : _round.Stage == 3;
            float top = _demo ? 153 : _round.Explore ? 186 : (_portrait ? 241 : 273);
            top = Mathf.Max(top, -_caption.rectTransform.anchoredPosition.y + _caption.rectTransform.rect.height + 4);
            float bottom = _demo ? _controls.Top - 6 : _height - 22;
            bool touch = UnityEngine.Device.Application.isMobilePlatform;
            float room = Mathf.Max(130, bottom - top);
            float gap = _portrait ? (!_demo && _round.Explore ? 30 : 22) : _width >= 1150 ? 48 : 26;
            float nullRoom = _round.Explore ? 66 : 55;
            float scatterScale = Mathf.Min(1, room / (_portrait ? 485 : 384));
            float scatterTop = top + (_portrait ? Mathf.Max(26, (room - 440 * scatterScale) / 2 + 14) : 0);
            Vector2 scatterOrigin = new Vector2(_portrait ? ((touch ? _width : 390) - 390 * scatterScale) / 2 : _width / 2 - 285 * scatterScale,
                scatterTop);
            if (scattered)
                _nodeWidth = (_portrait ? 60 : 102) * scatterScale;
            else if (_portrait)
                _nodeWidth = Mathf.Clamp((room - (count - 1) * gap - nullRoom) / (count * 1.1667f), 38, _round.Explore ? 74 : 62);
            else
                _nodeWidth = Mathf.Min(183, (_width - 182 - (count + 1) * gap) / count);
            _nodeHeight = _nodeWidth * (_portrait ? 112f / 96 : 112f / 184);
            Target focus = _demo ? DemoTarget() : _highlight;
            // Chia cả vùng nhận thao tác và vùng tô nổi bật tại khe hở của sprite.
            float dataFraction = _portrait ? .66f : .73f;
            for (int i = 0; i < _nodes.Length; i++)
            {
                var node = _nodes[i];
                node.Art.gameObject.SetActive(i < count);
                if (i >= count) continue;
                if (scattered)
                    node.Position = scatterOrigin + (_portrait ? PortraitScatter[i] : DesktopScatter[i]) * scatterScale;
                else if (_portrait)
                {
                    float total = count * _nodeHeight + (count - 1) * gap + nullRoom;
                    node.Position = new Vector2((_width - _nodeWidth) / 2 + 9, top + Mathf.Max(0, (room - total) / 2) + i * (_nodeHeight + gap));
                }
                else
                {
                    float total = 143 + count * _nodeWidth + (count + 1) * gap;
                    node.Position = new Vector2(Mathf.Max(14, _width * .465f - total / 2) + 68 + gap + i * (_nodeWidth + gap),
                        top + Mathf.Max(0, room / 2 - _nodeHeight / 2 - 16));
                }
                float removed = _demo && DemoStep == ConstructionDemoStep.Removed && i == 1 ? Ease(_beat / .6f) : 0;
                node.Visibility.alpha = 1 - removed;
                node.Position += (_portrait ? Vector2.left : Vector2.down) * (24 * removed);
                node.Art.sprite = _portrait ? _verticalPair : _pair;
                bool wholeNode = _demo && DemoStep == ConstructionDemoStep.Node && i == 0;
                node.Art.material = wholeNode ? _correctHighlight : null;
                Box(node.Art.rectTransform, node.Position.x, node.Position.y, _nodeWidth, _nodeHeight);
                RenderNodeHighlight(node, wholeNode ? null : focus, dataFraction);
                float split = (_portrait ? _nodeHeight : _nodeWidth) * dataFraction;
                Box(RectOf(node.Data.Button), 0, 0, _portrait ? _nodeWidth : split, _portrait ? split : _nodeHeight);
                Box(RectOf(node.Next.Button), _portrait ? 0 : split, _portrait ? split : 0,
                    _portrait ? _nodeWidth : _nodeWidth - split, _portrait ? _nodeHeight - split : _nodeHeight);
                float dot = Mathf.Clamp(_nodeWidth * (_portrait ? .25f : .15f), 13, 19);
                Center(node.Dot.rectTransform, 0, 2, dot, dot);
                node.Data.Label.text = _round.Values[i].ToString();
                node.Data.Label.fontSize = Mathf.Clamp(_nodeWidth * (_portrait ? .39f : .27f), 16, 45);
                node.Whole.Button.gameObject.SetActive(!_demo && _round.Explore);
                if (_portrait)
                    Box(RectOf(node.Whole.Button), _nodeWidth + 12, (split - 32) / 2, 64, 32);
                else
                    Box(RectOf(node.Whole.Button), 3, -30, 55, 28);
                node.Whole.Label.fontSizeMax = _portrait ? 14 : 15;
            }

            var first = _nodes[0].Position;
            var last = _nodes[count - 1].Position;
            float markerWidth = _portrait ? 56 : 66;
            float markerHeight = scattered ? 48 : 34;
            float nullWidth = scattered || _round.Explore ? (_portrait ? 74 : 86) : markerWidth;
            float nullHeight = scattered || _round.Explore ? (_portrait ? 49 : 53) : 38;
            _headPosition = first + new Vector2(-markerWidth - 22, _nodeHeight * (_portrait ? .32f : .46f) - markerHeight / 2);
            if (scattered)
                _headPosition = first + (_portrait ? new Vector2((_nodeWidth - markerWidth) / 2, -66) :
                    new Vector2(-markerWidth - 60, _nodeHeight * .46f - markerHeight / 2));
            _nullPosition = scattered
                ? scatterOrigin + (_portrait ? new Vector2(35, 30) : new Vector2(237, 107)) * scatterScale
                : last + (_portrait ? new Vector2((_nodeWidth - nullWidth) / 2, _nodeHeight + 17)
                    : new Vector2(_nodeWidth + gap, _nodeHeight * .46f - nullHeight / 2));
            Box(RectOf(_markers[0].Button), _headPosition.x, _headPosition.y, markerWidth, markerHeight);
            Vector2 tail = last + (_portrait || scattered ? new Vector2(-markerWidth - (scattered ? 22 : 7), _nodeHeight * .25f)
                : new Vector2((_nodeWidth - markerWidth) / 2, _nodeHeight + 12));
            Box(RectOf(_markers[1].Button), Mathf.Max(8, tail.x), tail.y, markerWidth, markerHeight);
            Box(RectOf(_markers[2].Button), _nullPosition.x, _nullPosition.y, nullWidth, nullHeight);
            foreach (var target in _targets)
            {
                bool focused = target == focus;
                var image = target.Button.image;
                target.Button.interactable = Interactive;
                bool isPart = target.Concept is LinkedConcept.Data or LinkedConcept.Next;
                bool unknown = !_round.Explore && target.Concept is LinkedConcept.Head or LinkedConcept.Tail;
                image.material = !isPart && focused && target != _wrong ? _correctHighlight : null;
                image.color = isPart ? Color.clear : target == _wrong ? ErrorTint :
                    !focused && unknown ? Color.clear : Color.white;
                if (target.Label && target.Concept is LinkedConcept.Head or LinkedConcept.Tail or LinkedConcept.Null)
                    target.Label.text = _round.Explore ? Names[(int)target.Concept] : "";
                if (!target.Placeholder) continue;
                target.Placeholder.gameObject.SetActive(unknown && _round.Placement(target.Concept) < 0);
                float size = scattered ? 50 : 29;
                Center(target.Placeholder.rectTransform, 0, 0, size, size);
            }
            for (int i = 0; i < _attachments.Length; i++)
            {
                var concept = (LinkedConcept)(i + 1);
                int index = _round.Placement(concept);
                var icon = _attachments[i];
                icon.gameObject.SetActive(index >= 0);
                if (index < 0) continue;
                var target = _targets.First(entry => entry.Concept == concept && entry.Index == index);
                Vector2 point = CenterOf(RectOf(target.Button));
                bool marker = concept is LinkedConcept.Head or LinkedConcept.Tail or LinkedConcept.Null;
                float offset = marker ? 0 : _portrait ? 28 : 13;
                _tagMotions[i].Target = point + new Vector2(offset, marker ? 0 : -19);
                PositionAttachment(i);
            }
            bool showHand = _demo && focus != null;
            _hand.gameObject.SetActive(showHand);
            if (showHand)
            {
                Vector2 point = CenterOf(RectOf(focus.Button));
                Vector2 hand = point + Vector2.Lerp(new Vector2(-55, 28), new Vector2(-16, 4), Ease(_beat / .48f));
                Box(_hand.rectTransform, hand.x, hand.y, 49, 57);
            }

            bool showDemoRemoval = _demo && DemoStep == ConstructionDemoStep.Removed;
            _demoRemovalLabel.gameObject.SetActive(showDemoRemoval);
            if (showDemoRemoval)
            {
                var hole = _nodes[1].Position + (_portrait ? Vector2.right : Vector2.up) * (24 * Ease(_beat / .6f));
                _demoRemovalLabel.fontSize = _portrait ? 13 : 15;
                _demoRemovalLabel.alpha = Ease(_beat / .6f);
                Box(_demoRemovalLabel.rectTransform, hole.x + _nodeWidth / 2 - 55, hole.y + _nodeHeight / 2 - 13, 110, 26);
            }
            DrawWires(scattered, focus);
        }

        private void StartAttachment(LinkedConcept tag)
        {
            int slot = (int)tag - 1;
            var source = _dragged == tag ? _dragBadge.rectTransform : RectOf(_tags[slot]);
            _tagMotions[slot] = new TagMotion
            {
                Origin = CenterOf(source), Size = source.rect.size, Remaining = AttachmentDuration
            };
        }

        private void AdvanceAttachments(float delta)
        {
            for (int i = 0; i < _tagMotions.Length; i++)
            {
                if (_tagMotions[i].Remaining <= 0) continue;
                _tagMotions[i].Remaining = Mathf.Max(0, _tagMotions[i].Remaining - delta);
                PositionAttachment(i);
            }
        }

        private void PositionAttachment(int slot)
        {
            var motion = _tagMotions[slot];
            float t = Ease(1 - motion.Remaining / AttachmentDuration);
            var center = Vector2.Lerp(motion.Origin, motion.Target, t);
            var size = Vector2.Lerp(motion.Size, new Vector2(34, 42), t);
            Box(_attachments[slot].rectTransform, center.x - size.x / 2, center.y - size.y / 2, size.x, size.y);
        }

        private void RenderNodeHighlight(Node node, Target focus, float dataFraction)
        {
            bool error = _wrong == node.Data || _wrong == node.Next;
            var target = error ? _wrong : focus;
            var highlight = node.Highlight;
            highlight.enabled = target == node.Data || target == node.Next;
            if (!highlight.enabled) return;

            // Chỉ tô phần hình của nút để các góc trong suốt vẫn trong suốt.
            bool data = target == node.Data;
            highlight.sprite = node.Art.sprite;
            highlight.material = error ? null : _correctHighlight;
            highlight.color = error ? ErrorTint : Color.white;
            highlight.fillMethod = _portrait ? Image.FillMethod.Vertical : Image.FillMethod.Horizontal;
            highlight.fillOrigin = _portrait
                ? (int)(data ? Image.OriginVertical.Top : Image.OriginVertical.Bottom)
                : (int)(data ? Image.OriginHorizontal.Left : Image.OriginHorizontal.Right);
            highlight.fillAmount = data ? dataFraction : 1 - dataFraction;
        }

        private Target DemoTarget() => DemoStep switch
        {
            ConstructionDemoStep.Node or ConstructionDemoStep.Data => _nodes[0].Data,
            ConstructionDemoStep.Next or ConstructionDemoStep.Bypass or ConstructionDemoStep.Inserted or
                ConstructionDemoStep.MemoryCost => _nodes[0].Next,
            ConstructionDemoStep.Head or ConstructionDemoStep.AccessHead => _markers[0],
            ConstructionDemoStep.Tail => _markers[1],
            ConstructionDemoStep.Null => _markers[2],
            ConstructionDemoStep.AccessNext or ConstructionDemoStep.BeforeRemoval => _nodes[1].Data,
            ConstructionDemoStep.AccessTarget => _nodes[2].Data,
            ConstructionDemoStep.PrepareInsert => _nodes[1].Next,
            _ => null
        };

        private Vector2 CenterOf(RectTransform target)
        {
            Vector3 local = _board.InverseTransformPoint(target.TransformPoint(target.rect.center));
            return new Vector2(local.x - _board.rect.xMin, _board.rect.yMax - local.y);
        }

        private void DrawWires(bool scattered, Target focus)
        {
            _wires.CableScale = Mathf.Clamp(_nodeWidth / (_portrait ? 112 : 132), .43f, 1f);
            _wires.Clear();
            int count = _round.Values.Count;
            var headRect = RectOf(_markers[0].Button).rect;
            Vector2 head = _headPosition + new Vector2(headRect.width, headRect.height / 2);
            Vector2 targetHead = _nodes[0].Position + new Vector2(0, _nodeHeight * (_portrait ? .32f : .46f));
            bool explainHead = focus == _markers[0];
            if (scattered && _portrait)
                _wires.Add(explainHead, head - new Vector2(RectOf(_markers[0].Button).rect.width, 0),
                    new Vector2(targetHead.x - 12, head.y), new Vector2(targetHead.x - 12, targetHead.y), targetHead);
            else _wires.Add(explainHead, head, targetHead);

            for (int i = 0; i < count; i++)
            {
                if (_demo && DemoStep == ConstructionDemoStep.Removed && i == 1) continue;
                var dot = _nodes[i].Dot.rectTransform;
                Vector2 from = CenterOf(dot) + (_portrait ? Vector2.up : Vector2.right) * (dot.rect.width / 2);
                bool final = i == count - 1;
                bool highlight = focus == _nodes[i].Next || final && focus == _markers[2];
                var nullRect = RectOf(_markers[2].Button).rect;
                int next = DemoBypassesSecond && i == 0 ? 2 : i + 1;
                Vector2 end = final ? _nullPosition + (_portrait ? new Vector2(nullRect.width / 2, 0) : new Vector2(0, nullRect.height / 2))
                    : _nodes[next].Position + (_portrait ? new Vector2(_nodeWidth / 2, 0) : new Vector2(0, _nodeHeight * .46f));
                if (DemoBypassesSecond && i == 0)
                {
                    // Đi ra khỏi cổng next theo hướng của cổng và chừa một đoạn thẳng cho đầu mũi tên.
                    var skipped = _nodes[1];
                    float sourceEdge = _portrait ? _nodes[0].Position.y + _nodeHeight : _nodes[0].Position.x + _nodeWidth;
                    float gap = (_portrait ? skipped.Position.y : skipped.Position.x) - sourceEdge;
                    float turn = sourceEdge + gap / 2;
                    float headRun = 40 * _wires.CableScale;
                    float clearRun = gap - 8 * _wires.CableScale;
                    float approach = Mathf.Lerp(headRun, Mathf.Min(headRun, clearRun), skipped.Visibility.alpha);
                    if (_portrait)
                    {
                        float lane = _nodes[0].Position.x + _nodeWidth + 26;
                        _wires.Add(true, from, new Vector2(from.x, turn), new Vector2(lane, turn),
                            new Vector2(lane, end.y - approach), new Vector2(end.x, end.y - approach), end);
                    }
                    else
                    {
                        float lane = _nodes[0].Position.y - 20;
                        _wires.Add(true, from, new Vector2(turn, from.y), new Vector2(turn, lane),
                            new Vector2(end.x - approach, lane), new Vector2(end.x - approach, end.y), end);
                    }
                }
                else if (scattered && _demo && final)
                {
                    Vector2 nullBottom = _nullPosition + new Vector2(nullRect.width / 2, nullRect.height);
                    var tailRect = RectOf(_markers[1].Button);
                    if (_portrait)
                    {
                        float lane = tailRect.anchoredPosition.x + tailRect.rect.width + 12;
                        _wires.Add(highlight, from, from + new Vector2(0, 26), new Vector2(lane, from.y + 26),
                            new Vector2(lane, nullBottom.y + 42), new Vector2(nullBottom.x, nullBottom.y + 42), nullBottom);
                    }
                    else
                    {
                        float right = _nodes.Take(count).Max(node => node.Position.x) + _nodeWidth + 24;
                        float bottom = -tailRect.anchoredPosition.y + tailRect.rect.height + 12;
                        float left = Mathf.Min(tailRect.anchoredPosition.x - 18, nullBottom.x);
                        _wires.Add(highlight, from, new Vector2(right, from.y), new Vector2(right, bottom),
                            new Vector2(left, bottom), new Vector2(left, nullBottom.y + 24),
                            new Vector2(nullBottom.x, nullBottom.y + 24), nullBottom);
                    }
                }
                else if (scattered) DrawScattered(i, from, end, highlight);
                else _wires.Add(highlight, from, end);
            }
            _wires.SetVerticesDirty();
        }

        private void DrawScattered(int index, Vector2 from, Vector2 to, bool highlight)
        {
            if (index == 5)
            {
                float x = _nullPosition.x + RectOf(_markers[2].Button).rect.width / 2;
                to = new Vector2(x, _nullPosition.y + RectOf(_markers[2].Button).rect.height);
                if (_portrait)
                {
                    float lane = _nodes[0].Position.x + _nodeWidth + 5;
                    _wires.Add(highlight, from, from + new Vector2(0, 26), new Vector2(lane, from.y + 26),
                        new Vector2(lane, to.y + 42), new Vector2(to.x, to.y + 42), to);
                }
                else _wires.Add(highlight, from, new Vector2(to.x, from.y), to);
                return;
            }
            Vector2 next = _nodes[index + 1].Position;
            if (index == 0)
            {
                to = next + new Vector2(0, _nodeHeight * .34f);
                float x = (from.x + to.x) / 2;
                if (_portrait)
                    _wires.Add(highlight, from, from + new Vector2(0, 32), new Vector2(x + 7, from.y + 32), new Vector2(x + 7, to.y), to);
                else _wires.Add(highlight, from, new Vector2(x - 18, from.y), new Vector2(x + 18, to.y), to);
                return;
            }
            to = next + new Vector2(_nodeWidth * .36f, 0);
            if (_portrait) to.x = next.x + _nodeWidth / 2;
            if (index == 1 && !_portrait)
            {
                _wires.Add(highlight, from, new Vector2(to.x, from.y), to);
                return;
            }
            if (index == 3)
            {
                if (_portrait)
                {
                    to = next + new Vector2(_nodeWidth, _nodeHeight * .33f);
                    float right = to.x + 16;
                    float bottom = Mathf.Min(_height - 10, next.y + _nodeHeight + 28);
                    _wires.Add(highlight, from, new Vector2(from.x, bottom), new Vector2(right, bottom),
                        new Vector2(right, to.y), to);
                    return;
                }
                to.y += _nodeHeight;
                float lane = Mathf.Min(_height - 10, Mathf.Max(from.y, to.y) + 29);
                float x = from.x + _nodeWidth * .25f;
                _wires.Add(highlight, from, new Vector2(x, from.y), new Vector2(x, lane), new Vector2(to.x, lane), to);
                return;
            }
            if (index == 4)
            {
                to.y += _nodeHeight;
                if (_portrait)
                {
                    to = next + new Vector2(0, _nodeHeight * .33f);
                    float left = Mathf.Max(16, next.x - 62);
                    float bottom = Mathf.Min(_height - 10, from.y + 27);
                    _wires.Add(highlight, from, new Vector2(from.x, bottom), new Vector2(left, bottom),
                        new Vector2(left, to.y), to);
                }
                else
                {
                    float right = from.x + _nodeWidth * .28f;
                    float lane = (from.y + to.y) / 2;
                    _wires.Add(highlight, from, new Vector2(right, from.y), new Vector2(right, lane), new Vector2(to.x, lane), to);
                }
                return;
            }
            float laneX = _portrait ? from.x : from.x + _nodeWidth * .25f;
            float laneY = _portrait ? (to.y + from.y) / 2 : to.y - 34;
            _wires.Add(highlight, from, new Vector2(laneX, from.y), new Vector2(laneX, laneY), new Vector2(to.x, laneY), to);
        }

        private static float Ease(float fraction)
        {
            float t = Mathf.Clamp01(fraction);
            return t * t * (3 - 2 * t);
        }
    }
}
