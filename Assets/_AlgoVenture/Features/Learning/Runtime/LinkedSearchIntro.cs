using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    public sealed partial class LinkedTraversalLesson
    {
        private const float LiftEnd = .46f, OpenEnd = .88f, CoverStart = 2.22f, CoverEnd = 2.64f;
        private const float GatherStart = 2.74f, GatherEnd = 3.30f, ShuffleEnd = 3.82f;
        private const float SpreadDuration = .37f, SpreadStagger = .053f, LinkStart = 4.52f;
        private const float LinkDuration = .24f, LinkStagger = .05f, IntroDuration = 5.07f;

        private float _introTime;
        private RectTransform _introPreview;
        private CanvasGroup _introPreviewGroup;
        private Image _introFace, _introBadge;
        private TextMeshProUGUI _introValue;
        private AudioClip _introTap, _introSlide, _introShuffle;

        private bool IntroActive => IsSearch && !_demo && _introTime < IntroDuration;

        // Board coordinates from the top left, shared by the preview and all of the covered nodes.
        private Vector2 IntroStack => new Vector2(_portrait ? 190 : _board.rect.width / 2, _board.rect.height / 2);

        private void BuildSearchIntro()
        {
            _introPreview = Rect(_ui.Stage, "Nút mẫu");
            _introPreviewGroup = _introPreview.gameObject.AddComponent<CanvasGroup>();
            _introPreviewGroup.blocksRaycasts = false;
            Stretch(ImageAt(_introPreview, "Đế nút mẫu", _bases[0]).rectTransform);
            _introFace = ImageAt(_introPreview, "Mặt nút mẫu", _faces[0, 0]);
            Center(_introFace.rectTransform, 0, 4, 120, 96);
            _introValue = Text(_introFace.transform, "Giá trị nút mẫu", "?", 40, true);
            _introValue.fontStyle = FontStyles.Bold;

            _introBadge = ImageAt(_ui.Stage, "Ghi nhớ nút này", Resources.Load<Sprite>("Search/remember-pill"));
            _introBadge.type = Image.Type.Sliced;
            var badge = Text(_introBadge.transform, "Lời nhắc", "Ghi nhớ nút này", 16, true);
            Stretch(badge.rectTransform);
            badge.rectTransform.offsetMin = new Vector2(0, 3);

            _introTap = Resources.Load<AudioClip>("Search/card-place-1");
            _introSlide = Resources.Load<AudioClip>("Search/card-slide-2");
            _introShuffle = Resources.Load<AudioClip>("LinkedSearch/card-shuffle-short");
        }

        private void AdvanceSearchIntro(float dt)
        {
            float previous = _introTime;
            _introTime = Mathf.Min(IntroDuration, _introTime + dt);
            if (Crossed(previous, OpenEnd) || Crossed(previous, LinkStart))
                Sound(_introTap, .22f);
            if (Crossed(previous, GatherStart) || Crossed(previous, ShuffleEnd))
                Sound(_introSlide, .18f);
            if (Crossed(previous, GatherEnd) && _introShuffle && _introTime + _introShuffle.length <= ShuffleEnd)
                Sound(_introShuffle, .24f);
            if (IntroActive)
            {
                RenderBoard();
                return;
            }

            LayoutBoard();
            Render();
        }

        private bool Crossed(float previous, float mark) => previous < mark && _introTime >= mark;
        private float IntroProgress(float start, float end) => Mathf.InverseLerp(start, end, _introTime);
        private float IntroEase(float start, float end) => Mathf.SmoothStep(0, 1, IntroProgress(start, end));

        private void PlaceIntroNode(Node node, int index, Vector2 home, float cardScale)
        {
            float middle = (_round.Values.Count - 1) / 2f;
            float depth = index - middle;
            float gather = IntroEase(GatherStart, GatherEnd);
            float releaseAt = ShuffleEnd + index * SpreadStagger;
            float spread = IntroEase(releaseAt, releaseAt + SpreadDuration);
            float shuffle = Mathf.Sin(Mathf.PI * IntroProgress(GatherEnd, ShuffleEnd));
            float side = index % 2 == 0 ? -1 : 1;
            Vector2 stack = IntroStack + new Vector2(depth * 3 + side * 20 * shuffle, -depth * 2 + side * 6 * shuffle);
            Vector2 point = Vector2.Lerp(Vector2.Lerp(home, stack, gather), home, spread);

            node.Group.alpha = IntroEase(CoverEnd, CoverEnd + .23f);
            node.Group.blocksRaycasts = false;
            node.Root.anchoredPosition = new Vector2(point.x - 60 * cardScale, -point.y + (_portrait ? 60 : 64));
            node.Motion.localRotation = Quaternion.Euler(0, 0, (depth + side * 4 * shuffle) * gather * (1 - spread));
        }

        private void DrawIntroLink(Node node, int index, Vector2 from, Vector2 to)
        {
            float start = LinkStart + index * LinkStagger;
            float amount = IntroEase(start, start + LinkDuration);
            if (amount <= 0) return;
            node.Link[0] = from;
            node.Link[1] = Vector2.Lerp(from, to, amount);
            _links.Add(false, amount >= .99f, node.Link);
        }

        private void RenderSearchIntro()
        {
            bool preview = IntroActive && _introTime < GatherEnd;
            _introPreview.gameObject.SetActive(preview);
            bool head = !IntroActive || _introTime >= LinkStart;
            bool tail = !IntroActive || _introTime >= LinkStart + (_round.Values.Count - 2) * LinkStagger;
            bool end = !IntroActive || _introTime >= LinkStart + (_round.Values.Count - 1) * LinkStagger;
            _head.gameObject.SetActive(head);
            _tail.gameObject.SetActive(tail);
            _null.gameObject.SetActive(end);
            _nullLabel.gameObject.SetActive(end);

            bool remember = preview && _introTime >= OpenEnd && _introTime < CoverStart;
            _introBadge.gameObject.SetActive(remember);
            if (!preview) return;

            float boardScale = _board.localScale.x;
            Vector2 stack = new Vector2(_board.anchoredPosition.x, -_board.anchoredPosition.y) + IntroStack * boardScale;
            float rise = IntroEase(0, LiftEnd);
            float merge = IntroEase(CoverEnd, GatherEnd);
            float lift = Mathf.Min(_portrait ? 84 : 112, _height * .17f);
            Vector2 center = stack - new Vector2(0, lift * rise * (1 - merge));
            float width = Mathf.Min(_portrait ? 168 : 208, Mathf.Min(_width * .48f, _height * .41f));
            float scale = Mathf.Lerp(width / 120 * Mathf.Lerp(.70f, 1, rise),
                boardScale * (_portrait ? 1.2f : 4f / 3f), merge);
            Center(_introPreview, center.x - _width / 2, _height / 2 - center.y, 120, 104);
            _introPreview.localScale = Vector3.one * scale;
            _introPreviewGroup.alpha = IntroEase(0, .18f) * (1 - IntroEase(GatherEnd - .16f, GatherEnd));

            float open = IntroProgress(LiftEnd, OpenEnd);
            float cover = IntroProgress(CoverStart, CoverEnd);
            // Swap faces at edge-on, with the artwork and the number turning as one object.
            float yaw = Mathf.Sin(Mathf.PI * open) * 90 - Mathf.Sin(Mathf.PI * cover) * 90;
            _introPreview.localRotation = Quaternion.Euler(0, yaw, 0);
            _introFace.sprite = _faces[_portrait ? 1 : 0, 0];
            Box(_introValue.rectTransform, _portrait ? 18 : 1, _portrait ? 9 : 18, 84, 54);
            _introValue.text = open >= .5f && cover < .5f ? LinkedTraversal.SearchTarget.ToString() : "?";

            if (!remember) return;
            float badgeWidth = _portrait ? 150 : 180;
            float badgeHeight = _portrait ? 35 : 42;
            _introBadge.pixelsPerUnitMultiplier = _introBadge.sprite.rect.height / (badgeHeight * _introBadge.pixelsPerUnit);
            Box(_introBadge.rectTransform, center.x - badgeWidth / 2, center.y + 52 * scale + 10, badgeWidth, badgeHeight);
        }
    }
}
