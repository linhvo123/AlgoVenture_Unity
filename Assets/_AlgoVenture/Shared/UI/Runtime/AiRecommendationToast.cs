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
        private CanvasGroup _group;
        private Canvas _canvas;
        private float _age;

        public static void Show(RectTransform parent, TMP_FontAsset font, IAudioService audio)
        {
            var previous = parent.Find("AI recommendation toast");
            if (previous) Destroy(previous.gameObject);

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
            toast._group = host.gameObject.AddComponent<CanvasGroup>();
            toast._canvas = parent.GetComponentInParent<Canvas>()?.rootCanvas;
            toast._group.interactable = toast._group.blocksRaycasts = false;
            toast.Pose(parent);
            if (audio.Enabled) audio.Play(AudioCue.Notification);
        }

        private void LateUpdate()
        {
            _age += Time.unscaledDeltaTime;
            if (_age >= Duration)
            {
                Destroy(gameObject);
                return;
            }
            Pose((RectTransform)transform.parent);
        }

        private void Pose(RectTransform parent)
        {
            float enter = Mathf.SmoothStep(0, 1, _age / .24f);
            float exit = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(HoldUntil, Duration, _age));
            _group.alpha = enter * (1 - exit);
            var camera = _canvas && _canvas.renderMode != RenderMode.ScreenSpaceOverlay ? _canvas.worldCamera : null;
            Vector2 origin = RectTransformUtility.WorldToScreenPoint(camera, parent.position);
            Vector2 right = RectTransformUtility.WorldToScreenPoint(camera, parent.TransformPoint(Vector3.right));
            float pixelsPerUnit = Mathf.Max(.01f, Vector2.Distance(origin, right));
            float widthInPixels = parent.rect.width * pixelsPerUnit;
            float scale = Mathf.Clamp(widthInPixels / 1024, .85f, 1.2f);
            bool wide = widthInPixels >= 720;
            _card.anchorMin = _card.anchorMax = _card.pivot = new Vector2(wide ? 1 : .5f, 1);
            _card.localScale = Vector3.one * (scale / pixelsPerUnit);
            _card.sizeDelta = new Vector2(Mathf.Clamp((widthInPixels - 24) / scale, 1, 310), 54);
            _card.anchoredPosition = new Vector2(wide ? -20 : 0, -64 + 20 * (1 - enter + exit)) * scale / pixelsPerUnit;
        }
    }
}
