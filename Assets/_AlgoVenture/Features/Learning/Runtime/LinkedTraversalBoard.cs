using AlgoVenture.Core;
using UnityEngine;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    public sealed partial class LinkedTraversalLesson
    {
        private Vector2 Point(float index) => _portrait ? new Vector2(190, 110 + index * 154) : new Vector2(140 + index * 210, 170);

        private bool ShowingSkippedNode => _demo && Frame.Phase == TraversalPhase.SkipPreview;
        private float DemoCursor => Frame.Phase switch
        {
            TraversalPhase.Intro => 0,
            TraversalPhase.SkipPreview => 1.75f * Mathf.SmoothStep(0, 1,
                Mathf.Min(Mathf.InverseLerp(.25f, .95f, _frameTime), 1 - Mathf.InverseLerp(1.25f, 2.15f, _frameTime))),
            TraversalPhase.Next => Frame.Cursor + Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.32f, .95f, _frameTime)),
            TraversalPhase.Null => _round.Values.Count,
            TraversalPhase.Move => Mathf.SmoothStep(_cursorFrom, Frame.Cursor, _frameTime / .55f),
            _ => Frame.Cursor
        };

        private float DemoFloat(float delay = 0)
        {
            float phase = Mathf.Max(0, _frameTime - delay) / 1.2f;
            return 7 * (.5f - .5f * Mathf.Cos(phase * 2 * Mathf.PI));
        }

        private float NodeFloat(int index)
        {
            if (!_demo || DemoDone) return 0;
            if (Frame.Phase == TraversalPhase.Intro && index == 0) return DemoFloat(.3f);
            if (ShowingSkippedNode && index == 1) return DemoFloat(.35f);
            if (Frame.Phase == TraversalPhase.Next && index == Frame.Cursor + 1) return DemoFloat(.95f);
            return index == Frame.Cursor && Frame.Phase is TraversalPhase.Move or TraversalPhase.Reveal
                or TraversalPhase.Press or TraversalPhase.Compare or TraversalPhase.Found ? DemoFloat() : 0;
        }

        private Vector2 LiftedPoint(int index) => Point(index) + Vector2.down * (NodeFloat(index) + WaveAt(index) * 14);

        private void LayoutBoard()
        {
            int count = _round.Values.Count;
            float scale = _portrait ? 1.2f : 4f / 3f;
            for (int i = 0; i < _nodes.Length; i++)
            {
                var node = _nodes[i];
                node.Root.gameObject.SetActive(i < count);
                if (i >= count) continue;
                Vector2 point = Point(i);
                Box(node.Root, point.x - 60 * scale, point.y - (_portrait ? 60 : 64), 120, 104);
                node.Root.localScale = Vector3.one * scale;
                if (node.Group)
                {
                    node.Group.alpha = 1;
                    node.Group.blocksRaycasts = true;
                    node.Motion.localRotation = Quaternion.identity;
                }
                Center(node.Face.rectTransform, 0, 4, 120, 96);
                Box(node.Value.rectTransform, _portrait ? 18 : 1, _portrait ? 9 : 18, 84, 54);
            }

            PlaceEndLabel(_head, Point(0));
            PlaceEndLabel(_tail, Point(count - 1));
            Vector2 end = Point(count);
            Box(_nullLabel.rectTransform, end.x - 50, end.y - 21, 100, 42);
        }

        private void RenderBoard()
        {
            int count = _round.Values.Count;
            int shown = _demo ? Frame.Revealed : _round.Visited;
            if (!_demo && _wrong < 0 && _turning >= 0 && _turnTime < RevealTime) shown--;
            if (_timedOut && _round.Finished && _turnTime < RevealTime) shown--;
            int lit = _demo ? Mathf.Max(0, Frame.Cursor + (Frame.Phase == TraversalPhase.Next || Frame.Phase == TraversalPhase.Null ? 1 : 0))
                : IsSearch ? 0 : shown;
            float cardScale = _portrait ? 1.2f : 4f / 3f;

            _links.Clear();
            if (ShowingSkippedNode) lit = 1;
            _links.HighlightColor = ShowingSkippedNode ? new Color32(232, 88, 112, 255) : new Color32(79, 206, 147, 255);
            bool pulsing = false;
            for (int i = 0; i < count; i++)
            {
                var node = _nodes[i];
                bool visited = i < shown;
                bool wrong = i == _wrong && _turnTime < HideWrongAt + RevealTime;
                bool showNumber = visited || wrong && _turnTime >= RevealTime;
                bool trail = visited && (_demo || !IsSearch);
                bool confirmed = IsSearch && _round.Finished && i == _round.Endpoint;
                int tone = wrong || ShowingSkippedNode && i == 1 ? 2 : trail || confirmed ? 1 : 0;
                node.Base.sprite = _bases[tone];
                node.Face.sprite = _faces[_portrait ? 1 : 0, tone];
                node.Ring.gameObject.SetActive(trail && !wrong);
                node.Button.interactable = CanVisit;
                string label = showNumber ? _round.Values[i].ToString() : "?";
                if (node.Value.text != label) node.Value.text = label;
                Vector2 point = Point(i);
                float bounce = WaveAt(i);
                float lift = NodeFloat(i);
                node.Motion.anchoredPosition = new Vector2(0, (bounce * 14 + lift) / cardScale);
                node.Motion.localScale = Vector3.one * (1 + bounce * .07f + .03f * lift / 7);

                float flipTime = -1;
                if (_demo && i == Frame.Cursor && Frame.Phase is TraversalPhase.Reveal or TraversalPhase.Press or TraversalPhase.Found)
                    flipTime = _frameTime;
                if (!_demo && i == _turning) flipTime = _turnTime >= HideWrongAt ? _turnTime - HideWrongAt : _turnTime;
                float rock = flipTime is >= 0 and < FlipDuration ? Mathf.Sin(flipTime / FlipDuration * Mathf.PI * 2) : 0;
                node.Face.rectTransform.anchoredPosition = new Vector2(0, 4 - rock * 4);
                node.Face.rectTransform.localScale = new Vector3(1 - rock * .04f, 1 - rock * .065f, 1);
                node.Face.rectTransform.localRotation = Quaternion.Euler(0, rock * -9, rock * 1.5f);

                bool last = i == count - 1;
                Vector2 lifted = LiftedPoint(i);
                Vector2 next = last ? EndPoint : LiftedPoint(i + 1);
                Vector2 from = _portrait ? lifted + new Vector2(0, 40.8f) : lifted + new Vector2(54.6667f, 0);
                Vector2 to = _portrait ? next - new Vector2(0, last ? 33 : 58) : next - new Vector2(last ? 49 : 77, 2);
                if (IntroActive)
                {
                    PlaceIntroNode(node, i, point, cardScale);
                    DrawIntroLink(node, i, from, to);
                }
                else pulsing |= DrawLink(node, i, lit, shown, from, to);
            }
            _links.SetVerticesDirty();
            _pulse.gameObject.SetActive(pulsing);

            Vector2 end = EndPoint;
            bool litEnd = !IsSearch && (_demo ? Frame.Phase == TraversalPhase.Null ||
                Frame.Phase == TraversalPhase.Next && Frame.Cursor == count - 1 && _frameTime >= .95f : shown == count);
            _null.sprite = litEnd ? _nullLit : _nullIdle;
            Box(_null.rectTransform, end.x - (litEnd ? 58 : 54), end.y - (litEnd ? 44 : 38),
                litEnd ? 116 : 108, litEnd ? 89 : 76);
            Box(_nullLabel.rectTransform, end.x - 50, end.y - 21, 100, 42);
            var head = LiftedPoint(0);
            if (_demo && Frame.Phase == TraversalPhase.Intro) head = Point(0) + Vector2.down * DemoFloat();
            PlaceEndLabel(_head, head);
            PlaceEndLabel(_tail, LiftedPoint(count - 1));

            if (IsSearch)
            {
                RenderSearchIntro();
                RenderDemoTarget();
            }
            RenderDemoTool();
        }

        private void RenderDemoTarget()
        {
            _demoTarget.gameObject.SetActive(_demo && !DemoDone);
            if (!_demoTarget.gameObject.activeSelf) return;
            bool comparing = Frame.Phase == TraversalPhase.Compare;
            int target = LinkedTraversal.SearchTarget;
            string label = comparing ? $"{_round.Values[Frame.Cursor]} {(Frame.Cursor == _round.Endpoint ? "=" : "≠")} {target}" : $"Tìm {target}";
            if (_demoTarget.text != label) _demoTarget.text = label;
            float lift = comparing || Frame.Phase == TraversalPhase.Intro ? DemoFloat() * .55f : 0;
            Box(_demoTarget.rectTransform, (_width - 190) / 2, _demoTargetTop - lift, 190, 27);
        }

        private Vector2 EndPoint => Point(_round.Values.Count) + Vector2.down *
            (_demo && (Frame.Phase == TraversalPhase.Null || IsSearch && DemoDone) ? DemoFloat() : 0);

        private void RenderDemoTool()
        {
            _cursor.gameObject.SetActive(_demo && (!IsSearch || !DemoDone));
            Vector2 cursor = Vector2.zero;
            if (_demo)
            {
                float index = DemoCursor;
                int left = Mathf.FloorToInt(index);
                int right = Mathf.Min(left + 1, _round.Values.Count);
                var start = left == _round.Values.Count ? EndPoint : LiftedPoint(left);
                var end = right == _round.Values.Count ? EndPoint : LiftedPoint(right);
                cursor = Vector2.Lerp(start, end, index - left);
                if (ShowingSkippedNode)
                    cursor += (_portrait ? Vector2.right * 65 : Vector2.up * 42) * Mathf.Sin(Mathf.PI * index / 2);
            }
            if (_demo) Box(_cursor, cursor.x - 70, cursor.y - (_portrait ? 110 : 125), 140, 49);
            if (IsSearch)
            {
                RenderMagnifier(cursor);
                return;
            }

            bool showHand = _demo && Frame.Cursor >= 0 && Frame.Phase != TraversalPhase.Null && !DemoDone;
            _hand.gameObject.SetActive(showHand);
            _ripple.gameObject.SetActive(false);
            if (!showHand) return;

            bool pressing = Frame.Phase == TraversalPhase.Reveal && _frameTime < .43f;
            float tap = pressing ? Mathf.Sin(Mathf.Clamp01(_frameTime / .43f) * Mathf.PI) : 0;
            Box(_hand.rectTransform, cursor.x - 18 + 3 * tap, cursor.y - 9 + 3 * tap,
                (_portrait ? 68 : 76) * (1 - tap * .10f), (_portrait ? 79 : 89) * (1 - tap * .10f));
            if (pressing)
            {
                float progress = Mathf.Clamp01(_frameTime / .43f);
                float diameter = Mathf.Lerp(24, 74, progress);
                _ripple.gameObject.SetActive(true);
                _ripple.color = new Color(1, 1, 1, 1 - progress);
                Box(_ripple.rectTransform, cursor.x - diameter / 2, cursor.y - diameter / 2, diameter, diameter);
            }
        }

        private void RenderMagnifier(Vector2 cursor)
        {
            _magnifier.gameObject.SetActive(_demo && !DemoDone);
            bool pressing = _demo && !DemoDone && Frame.Phase is TraversalPhase.Press or TraversalPhase.Found;
            bool ring = pressing && _frameTime < .55f;
            bool rays = pressing && _frameTime < .45f;
            _clickRing.gameObject.SetActive(ring);
            _clickRays.gameObject.SetActive(rays);
            if (!_demo) return;

            float tap = pressing ? Mathf.Sin(Mathf.Clamp01(_frameTime / .43f) * Mathf.PI) : 0;
            float scale = 1 - tap * .06f;
            Box(_magnifier.rectTransform, cursor.x + 40 - 32 * scale, cursor.y - 32 - 32 * scale + 12 * tap, 86 * scale, 86 * scale);
            if (!ring) return;

            Vector2 node = LiftedPoint(Frame.Cursor);
            float progress = Mathf.Clamp01(_frameTime / .55f);
            float radius = Mathf.Lerp(34, 92, progress);
            _clickRing.color = new Color(1, 1, 1, 1 - progress);
            Box(_clickRing.rectTransform, node.x - radius, node.y - radius, radius * 2, radius * 2);
            if (rays)
            {
                _clickRays.color = new Color(1, 1, 1, Mathf.Sin(Mathf.PI * _frameTime / .45f));
                Box(_clickRays.rectTransform, node.x - 109, node.y - 109, 218, 218);
            }
        }

        private bool DrawLink(Node node, int index, int lit, int shown, Vector2 from, Vector2 to)
        {
            node.Link[0] = from;
            node.Link[1] = to;
            if (index >= lit)
            {
                _links.Add(false, node.Link);
                return false;
            }
            float grow = index == lit - 1
                ? _demo && Frame.Phase == TraversalPhase.Next ? _frameTime / .42f
                : !_demo && _wrong < 0 && index == _round.Visited - 1 ? (_turnTime - RevealTime) / .42f : 1
                : 1;
            grow = Mathf.Clamp01(grow);
            if (grow < 1) _links.Add(false, node.Link);
            node.LitLink[0] = from;
            node.LitLink[1] = Vector2.Lerp(from, to, 1 - (1 - grow) * (1 - grow));
            _links.Add(true, grow >= 1, node.LitLink);
            if (index != shown - 1 || grow <= 0 || _demo && Frame.Phase != TraversalPhase.Next) return false;
            float progress = _demo ? Mathf.Clamp01(_frameTime / .95f) : Mathf.Repeat(_pulseTime / .85f, 1);
            if (_demo && progress >= 1) return false;
            Vector2 pulse = Vector2.Lerp(from, node.LitLink[1], _demo ? Mathf.Min(1, progress / grow) : progress);
            Box(_pulse.rectTransform, pulse.x - 8, pulse.y - 8, 16, 16);
            return true;
        }

        private float WaveAt(int index)
        {
            if (index > _round.Endpoint) return 0;
            float t = (_waveTime - index * WaveGap) / WavePulse;
            return t is > 0 and < 1 ? Mathf.Sin(Mathf.PI * t) : 0;
        }

        private void PlaceEndLabel(TMPro.TextMeshProUGUI label, Vector2 point)
        {
            label.alignment = _portrait ? TMPro.TextAlignmentOptions.MidlineLeft : TMPro.TextAlignmentOptions.Center;
            label.fontSize = _portrait ? 17 : 18;
            Box(label.rectTransform, _portrait ? point.x + 110 : point.x - 50,
                _portrait ? point.y - 17 : point.y + 78, 100, 32);
        }
    }
}
