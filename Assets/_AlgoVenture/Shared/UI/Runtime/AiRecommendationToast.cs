using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.UI
{
    public sealed class AiRecommendationToast : MonoBehaviour
    {
        private const float HoldUntil = 3.1f, Duration = 3.4f;
        private RectTransform _card;
        private RectTransform _anchor;
        private CanvasGroup _group;
        private Canvas _canvas;
        private TMP_Text _detail;
        private float _age;
        private bool _aboveAnchor;

        public static AiRecommendationToast Show(RectTransform parent, TMP_FontAsset font, IAudioService audio,
            RectTransform anchor = null, string detail = null, System.Action open = null, bool aboveAnchor = false)
        {
            var previous = parent.Find("AI recommendation toast");
            if (previous && previous.TryGetComponent<AiRecommendationToast>(out var active)) active.Dismiss();

            var host = Rect(parent, "AI recommendation toast");
            host.SetAsLastSibling();
            host.anchorMin = host.anchorMax = new Vector2(.5f, 1);
            host.pivot = new Vector2(.5f, 1);
            var card = Outline(host, "Notification card", new Color32(255, 249, 222, 255), Ink, 2, radius: 15);
            Fill(card.rectTransform);
            ((MobileUiImage)card).EnableSmoothSurface();
            card.transform.GetChild(0).GetComponent<MobileUiImage>().EnableSmoothSurface();
            var icon = Surface(host, "AI badge", Gold, circle: true);
            icon.GetComponent<MobileUiImage>().EnableSmoothSurface();
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0, .5f);
            icon.rectTransform.anchoredPosition = new Vector2(28, 0);
            icon.rectTransform.sizeDelta = Vector2.one * 34;
            Fill(Text(icon.transform, font, "AI", 13, localize: false).rectTransform);
            var title = Text(host, font, "Có gợi ý mới từ AI", 18, TextAlignmentOptions.MidlineLeft);
            title.fontStyle = FontStyles.Bold;
            title.enableAutoSizing = true;
            title.fontSizeMin = 13;
            title.fontSizeMax = 18;
            title.rectTransform.anchorMin = Vector2.zero;
            title.rectTransform.anchorMax = Vector2.one;
            title.rectTransform.offsetMin = new Vector2(55, 4);
            title.rectTransform.offsetMax = new Vector2(-10, -4);

            var toast = host.gameObject.AddComponent<AiRecommendationToast>();
            toast._card = host;
            toast._anchor = anchor;
            toast._aboveAnchor = aboveAnchor;
            toast._group = host.gameObject.AddComponent<CanvasGroup>();
            toast._canvas = parent.GetComponentInParent<Canvas>()?.rootCanvas;
            toast._group.interactable = toast._group.blocksRaycasts = open != null;
            if (open != null)
            {
                card.raycastTarget = true;
                var button = host.gameObject.AddComponent<UnityEngine.UI.Button>();
                button.targetGraphic = card;
                button.onClick.AddListener(() => { toast.Dismiss(); open(); });

                title.rectTransform.offsetMin = new Vector2(55, 30);
                toast._detail = Text(host, font, detail, 15, TextAlignmentOptions.MidlineLeft);
                toast._detail.overflowMode = TextOverflowModes.Ellipsis;
                toast._detail.textWrappingMode = TextWrappingModes.NoWrap;
                Fill(toast._detail.rectTransform);
                toast._detail.rectTransform.offsetMin = new Vector2(55, 6);
                toast._detail.rectTransform.offsetMax = new Vector2(-10, -33);
            }
            toast.Pose(parent);
            if (audio.Enabled) audio.Play(anchor ? AudioCue.AiRecommendation : AudioCue.Notification);
            return toast;
        }

        public void SetDetail(string detail)
        {
            if (_detail) _detail.text = detail ?? "";
        }

        public void Dismiss()
        {
            if (_anchor) _anchor.localScale = Vector3.one;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private void LateUpdate()
        {
            _age += Time.unscaledDeltaTime;
            if (_age >= (_anchor ? 4 : Duration) || _anchor && !_anchor.gameObject.activeInHierarchy)
            {
                Dismiss();
                return;
            }
            Pose((RectTransform)transform.parent);
        }

        private void Pose(RectTransform parent)
        {
            float enter = Mathf.SmoothStep(0, 1, _age / .24f);
            float exit = Mathf.SmoothStep(0, 1, _anchor
                ? Mathf.InverseLerp(3.7f, 4, _age) : Mathf.InverseLerp(HoldUntil, Duration, _age));
            _group.alpha = enter * (1 - exit);
            var camera = _canvas && _canvas.renderMode != RenderMode.ScreenSpaceOverlay ? _canvas.worldCamera : null;
            Vector2 origin = RectTransformUtility.WorldToScreenPoint(camera, parent.position);
            Vector2 right = RectTransformUtility.WorldToScreenPoint(camera, parent.TransformPoint(Vector3.right));
            float pixelsPerUnit = Mathf.Max(.01f, Vector2.Distance(origin, right));
            float widthInPixels = parent.rect.width * pixelsPerUnit;
            float scale = Mathf.Clamp(widthInPixels / 1024, .85f, 1.2f);
            bool wide = _anchor || widthInPixels >= 720;
            _card.anchorMin = _card.anchorMax = _card.pivot = new Vector2(wide ? 1 : .5f, 1);
            _card.localScale = Vector3.one * (scale / pixelsPerUnit);
            _card.sizeDelta = new Vector2(Mathf.Clamp((widthInPixels - 24) / scale, 1, 310), _anchor ? 64 : 54);
            _card.anchoredPosition = new Vector2(wide ? -20 : 0, -64 + 20 * (1 - enter + exit)) * scale / pixelsPerUnit;
            if (_anchor)
            {
                float anchorEdge = _aboveAnchor ? _anchor.rect.yMax : _anchor.rect.yMin;
                Vector3 corner = parent.InverseTransformPoint(_anchor.TransformPoint(new Vector3(_anchor.rect.xMax, anchorEdge)));
                float inset = 10 / pixelsPerUnit;
                float rightEdge = Mathf.Clamp(corner.x, parent.rect.xMin + _card.rect.width * _card.localScale.x + inset,
                    parent.rect.xMax - inset);
                float gap = (8 - 12 * (1 - enter + exit)) / pixelsPerUnit;
                float top = _aboveAnchor ? corner.y + _card.rect.height * _card.localScale.y + gap : corner.y - gap;
                _card.anchoredPosition = new Vector2(rightEdge - parent.rect.xMax, top - parent.rect.yMax);
                _anchor.localScale = Vector3.one * (1 + .06f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(_age / .48f)));
            }
        }
    }
}
