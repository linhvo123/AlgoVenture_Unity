using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.UI
{
    public sealed class AchievementCelebration : MonoBehaviour, IPointerClickHandler
    {
        private const float DismissDuration = .24f;
        private RectTransform _safe, _stage, _labels, _seal;
        private CanvasGroup _opacity;
        private UnityEngine.UI.RawImage _medal;
        private TMP_Text _kicker, _title, _description, _hint;
        private AchievementBurst _burst;
        private float _elapsed, _dismissElapsed;

        public bool IsShowing => gameObject.activeSelf;

        public static AchievementCelebration Create(Transform owner, UiTheme theme)
        {
            var root = Rect(owner, "Achievement celebration");
            var canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1800;
            root.gameObject.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            var view = root.gameObject.AddComponent<AchievementCelebration>();
            view.Build(theme);
            view.Hide();
            return view;
        }

        private void Build(UiTheme theme)
        {
            var heading = theme && theme.headingFont ? theme.headingFont : TMP_Settings.defaultFontAsset;
            var body = theme && theme.bodyFont ? theme.bodyFont : TMP_Settings.defaultFontAsset;
            _opacity = gameObject.AddComponent<CanvasGroup>();
            var dim = Rect(transform, "Achievement backdrop").gameObject.AddComponent<UnityEngine.UI.Image>();
            dim.raycastTarget = true;
            dim.canvasRenderer.cullTransparentMesh = false;
            dim.color = new Color32(25, 18, 42, 194);
            Fill(dim.rectTransform);
            _safe = Rect(transform, "Achievement safe area");
            Fill(_safe);
            _safe.gameObject.AddComponent<SafeArea>();
            _stage = Rect(_safe, "Achievement stage");
            Place(_stage, 0, 0, 390, 360);

            var effects = Rect(_stage, "Achievement rays and confetti");
            Fill(effects);
            _burst = effects.gameObject.AddComponent<AchievementBurst>();
            _burst.raycastTarget = false;

            _labels = Rect(_stage, "Achievement text");
            Place(_labels, 0, -45, 368, 220);

            _kicker = Text(_labels, heading, "", 15, localize: false);
            _kicker.color = Gold;
            Place(_kicker.rectTransform, 0, 42, 340, 31);

            _title = Text(_labels, heading, "", 34, localize: false);
            _title.name = "Achievement name";
            _title.color = Color.white;
            _title.richText = false;
            _title.enableAutoSizing = true;
            _title.fontSizeMin = 23;
            _title.fontSizeMax = 36;
            Place(_title.rectTransform, 0, 0, 340, 53);
            _description = Text(_labels, body, "", 17, localize: false);
            _description.name = "Achievement description";
            _description.richText = false;
            _description.enableAutoSizing = true;
            _description.fontSizeMin = 14;
            _description.fontSizeMax = 17;
            _description.color = Color.white;
            Place(_description.rectTransform, 0, -52, 326, 49);

            _hint = Text(_labels, body, "", 15, localize: false);
            _hint.color = Lilac;
            Place(_hint.rectTransform, 0, -104, 326, 27);

            _seal = Rect(_stage, "Medallion");
            Place(_seal, 0, 91, 139, 139);
            var rim = Outline(_seal, "Golden rim", Gold, Ink, 3, circle: true);
            Depth(rim, new Color32(130, 86, 43, 255), 5);
            Fill(rim.rectTransform);
            var inset = Outline(_seal, "Medallion face", new Color32(255, 246, 197, 255),
                new Color32(204, 151, 61, 255), 1.5f, circle: true);
            Fill(inset.rectTransform, 10);
            _medal = Art(inset.transform, "Achievement medal artwork", null);
            Fill(_medal.rectTransform, 12);
        }

        public void Show(AchievementDefinition award)
        {
            _kicker.text = GameLanguage.IsEnglish ? "ACHIEVEMENT UNLOCKED" : "MỞ KHÓA THÀNH TỰU";
            _title.text = GameLanguage.Text(award.Name);
            _description.text = GameLanguage.Text(award.Description);
            _medal.texture = Texture("medal-" + award.Id + "-v2");
            bool touch = UnityEngine.Device.Application.isMobilePlatform;
            _hint.text = GameLanguage.IsEnglish
                ? (touch ? "Tap to continue" : "Click to continue")
                : (touch ? "Chạm để tiếp tục" : "Nhấp để tiếp tục");
            _elapsed = 0f;
            _dismissElapsed = -1f;
            gameObject.SetActive(true);
            EventSystem.current?.SetSelectedGameObject(null);
            Animate();
        }

        public void Hide() => gameObject.SetActive(false);

        public void OnPointerClick(PointerEventData eventData)
        {
            // The UI input module reports a touch as a primary click.
            if (eventData.button == PointerEventData.InputButton.Left && _dismissElapsed < 0)
                _dismissElapsed = 0;
        }

        private void Update()
        {
            float delta = Time.unscaledDeltaTime;
            _elapsed += delta;
            if (_dismissElapsed >= 0)
            {
                _dismissElapsed += delta;
                if (_dismissElapsed >= DismissDuration)
                {
                    Hide();
                    return;
                }
            }
            Animate();
        }

        private void Animate()
        {
            Vector2 available = _safe.rect.size;
            float density = Mathf.Clamp(Mathf.Min(available.x / 1000, available.y / 620), .9f, 1.45f);
            float scale = Mathf.Min(density, available.x / 395, available.y / 394);
            _stage.localScale = Vector3.one * scale;

            float enter = Mathf.Clamp01(_elapsed / .36f);
            float exit = Mathf.Clamp01(_dismissElapsed / DismissDuration);
            _opacity.alpha = Mathf.SmoothStep(0f, 1f, _elapsed / .16f) * (1 - Mathf.SmoothStep(0, 1, exit));
            _labels.anchoredPosition = Vector2.up * (Mathf.Lerp(-68, -45, EaseOut(enter)) + 12 * exit);
            _labels.localScale = Vector3.one * Mathf.Lerp(.85f, 1, EaseOut(enter));
            float reveal = Mathf.Clamp01((_elapsed - .07f) / .47f);
            float back = reveal - 1;
            float pop = 1 + 2.7f * back * back * back + 1.7f * back * back;
            float floatY = Mathf.Sin((_elapsed - .54f) * 4.5f) * 3.5f * Mathf.Clamp01((_elapsed - .54f) * 3f);
            _seal.anchoredPosition = Vector2.up * (Mathf.Lerp(37, 91, EaseOut(reveal)) + floatY + 12 * exit);
            _seal.localScale = Vector3.one * Mathf.LerpUnclamped(.37f, 1.02f, pop);
            _seal.localRotation = Quaternion.Euler(0, 0, -10 * (1 - EaseOut(reveal)));
            _burst.Draw(_elapsed, _seal.anchoredPosition);
        }

        private static float EaseOut(float t) => 1 - (1 - t) * (1 - t) * (1 - t);

        private static void Place(RectTransform element, float x, float y, float width, float height)
        {
            element.anchorMin = element.anchorMax = element.pivot = new Vector2(.5f, .5f);
            element.anchoredPosition = new Vector2(x, y);
            element.sizeDelta = new Vector2(width, height);
        }
    }
}
