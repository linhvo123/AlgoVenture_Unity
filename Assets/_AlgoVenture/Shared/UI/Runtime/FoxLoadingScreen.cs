using System;
using TMPro;
using UnityEngine;

namespace AlgoVenture.UI
{
    public sealed class FoxLoadingScreen : MonoBehaviour
    {
        public const string LessonMessage = "Đang tải lượt chơi…";
        private const string ResourcePath = "Loading/FoxLoadingScreen";
        private const float FramesPerSecond = 13f;

        [SerializeField] private Sprite[] runFrames = Array.Empty<Sprite>();
        [SerializeField] private TMP_FontAsset heading;
        [SerializeField] private TMP_FontAsset body;

        private UnityEngine.UI.Image[] _roadMarks = new UnityEngine.UI.Image[6];
        private RectTransform _content, _artwork, _progress, _errorPanel;
        private UnityEngine.UI.Image _fox, _shadow, _progressFill;
        private TextMeshProUGUI _message;
        private UnityEngine.UI.Button _back, _retry;
        private Action _retryAction;
        private Canvas _canvas;
        private float _startedAt;
        private bool _running;

        public static FoxLoadingScreen Create(Transform parent, Action back = null, TMP_FontAsset bodyFont = null)
        {
            var prefab = Resources.Load<FoxLoadingScreen>(ResourcePath);
            var screen = prefab ? Instantiate(prefab, parent, false) :
                ProfileUi.Rect(parent, "Fox loading screen").gameObject.AddComponent<FoxLoadingScreen>();
            if (bodyFont) screen.body = bodyFont;
            screen.Build(back);
            screen.Hide();
            return screen;
        }

        public static FoxLoadingScreen CreateSceneOverlay(Transform owner)
        {
            var root = ProfileUi.Rect(owner, "Scene transition canvas");
            var canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 2000;
            root.gameObject.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            return Create(root);
        }

        private void Build(Action back)
        {
            var rect = (RectTransform)transform;
            ProfileUi.Fill(rect);
            var background = gameObject.AddComponent<UnityEngine.UI.Image>();
            background.color = new Color32(145, 145, 255, 255);
            background.raycastTarget = true;
            _canvas = GetComponentInParent<Canvas>()?.rootCanvas;

            _content = ProfileUi.Rect(rect, "Loading content");
            Place(_content, 0, 0, 448, 436);
            _artwork = ProfileUi.Rect(_content, "Running fox artwork");
            Place(_artwork, 0, 81, 340, 252);

            var halo = ProfileUi.Surface(_artwork, "Lavender halo", new Color32(185, 172, 255, 255), circle: true);
            Place(halo.rectTransform, 0, 17, 242, 242);
            var sun = ProfileUi.Outline(_artwork, "Golden disc", new Color32(255, 231, 120, 255),
                ProfileUi.Plum, 2, circle: true);
            Place(sun.rectTransform, 0, 17, 203, 203);

            var road = ProfileUi.Outline(_artwork, "Trail", new Color32(191, 174, 243, 255), ProfileUi.Plum, 1.5f, radius: 9);
            Place(road.rectTransform, 0, -96, 310, 18);
            for (int i = 0; i < _roadMarks.Length; i++)
            {
                _roadMarks[i] = ProfileUi.Surface(_artwork, "Trail marker", ProfileUi.Pale, radius: 2);
                Place(_roadMarks[i].rectTransform, 0, -96, 20, 3);
            }
            _shadow = ProfileUi.Surface(_artwork, "Fox shadow", new Color32(101, 69, 131, 94), circle: true);
            Place(_shadow.rectTransform, 0, -90, 125, 13);

            _fox = ProfileUi.Rect(_artwork, "Running fox").gameObject.AddComponent<UnityEngine.UI.Image>();
            _fox.raycastTarget = false;
            _fox.preserveAspect = true;
            _fox.enabled = runFrames.Length > 0;
            Place(_fox.rectTransform, 1, 11, 230, 230);

            var track = ProfileUi.Outline(_content, "Loading indicator", new Color32(118, 97, 195, 255), ProfileUi.Plum, 1.5f, radius: 6);
            _progress = track.rectTransform;
            Place(_progress, 0, -92, 118, 12);
            _progressFill = ProfileUi.Surface(_progress, "Progress highlight", ProfileUi.Gold, radius: 4);
            Place(_progressFill.rectTransform, 0, 0, 35, 7);

            _errorPanel = ProfileUi.Outline(_content, "Load error panel", ProfileUi.Pale, ProfileUi.Plum, 2, radius: 22).rectTransform;
            Place(_errorPanel, 0, 47, 422, 126);
            _message = ProfileUi.Text(_content, heading ? heading : TMP_Settings.defaultFontAsset, "", 26);
            _message.name = "Loading message";
            _message.richText = false;
            _message.overflowMode = TextOverflowModes.Ellipsis;
            if (back != null) _back = ActionButton("Về bản đồ", "icon-back", ProfileUi.Pale, back);
            _retry = ActionButton("Thử lại", "icon-replay", ProfileUi.Gold, () => _retryAction?.Invoke());
        }

        public void Show(string message)
        {
            _startedAt = Time.unscaledTime;
            _retryAction = null;
            _running = true;
            _artwork.gameObject.SetActive(true);
            _progress.gameObject.SetActive(true);
            _errorPanel.gameObject.SetActive(false);
            _retry.gameObject.SetActive(false);
            _message.enableAutoSizing = false;
            _message.fontSize = 26;
            _message.text = message;
            Place(_message.rectTransform, 0, -57, 414, 44);
            if (_back) Place((RectTransform)_back.transform, 0, -157, 158, 54);
            Animate(0);
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            FitContent();
        }

        public void ShowError(string message, Action retry)
        {
            _retryAction = retry;
            _running = false;
            _artwork.gameObject.SetActive(false);
            _progress.gameObject.SetActive(false);
            _errorPanel.gameObject.SetActive(true);
            _retry.gameObject.SetActive(retry != null);
            _message.enableAutoSizing = true;
            _message.fontSizeMin = 15;
            _message.fontSizeMax = 22;
            _message.text = message;
            Place(_message.rectTransform, 0, 47, 382, 99);
            Place((RectTransform)_retry.transform, _back ? 86 : 0, -54, 158, 54);
            if (_back) Place((RectTransform)_back.transform, retry == null ? 0 : -86, -54, 158, 54);
            FitContent();
        }

        public void Hide()
        {
            _running = false;
            _retryAction = null;
            gameObject.SetActive(false);
        }

        private void Update()
        {
            if (_running) Animate(Time.unscaledTime - _startedAt);
        }

        private void Animate(float elapsed)
        {
            if (_fox && runFrames.Length > 0)
            {
                int frame = Mathf.FloorToInt(elapsed * FramesPerSecond) % runFrames.Length;
                if (_fox.sprite != runFrames[frame]) _fox.sprite = runFrames[frame];
            }

            int roadMarkCount = _roadMarks?.Length ?? 0;
            for (int i = 0; i < roadMarkCount; i++)
            {
                var marker = _roadMarks[i];
                if (!marker) continue;
                float phase = Mathf.Repeat(elapsed * .9f + (float)i / roadMarkCount, 1);
                marker.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(138, -138, phase), -96);
                var color = (Color)ProfileUi.Pale;
                color.a = Mathf.SmoothStep(0, .9f, Mathf.Min(phase, 1 - phase) * 6);
                marker.color = color;
            }

            if (_shadow) _shadow.rectTransform.localScale = new Vector3(1 + .07f * Mathf.Cos(elapsed * 6.5f * Mathf.PI * 2), 1, 1);
            if (_progressFill) _progressFill.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-37, 37, Mathf.PingPong(elapsed * 1.65f, 1)), 0);
        }

        private void OnRectTransformDimensionsChange() => FitContent();

        private void FitContent()
        {
            if (!_content) return;
            var available = ((RectTransform)transform).rect.size;
            float canvasScale = _canvas ? _canvas.scaleFactor : 1;
            float comfortableScale = Mathf.Max(.8f, available.y * canvasScale / 720) / canvasScale;
            float fit = Mathf.Min(available.x / 480, available.y / (_back && _running ? 458 : 412));
            float scale = Mathf.Clamp(fit, .001f, comfortableScale);
            _content.localScale = Vector3.one * scale;
            _content.anchoredPosition = _running ? Vector2.down * (_back ? 18 : 60) * scale : Vector2.zero;
        }

        private UnityEngine.UI.Button ActionButton(string title, string iconName, Color fill, Action action)
        {
            var button = ProfileUi.Action(_content, title, fill, action);
            var text = ProfileUi.Text(button.transform, body ? body : TMP_Settings.defaultFontAsset, title, 18,
                TextAlignmentOptions.MidlineLeft);
            Place(text.rectTransform, 15, 1, 104, 36);
            var icon = ProfileUi.Rect(button.transform, "Icon").gameObject.AddComponent<UnityEngine.UI.Image>();
            icon.sprite = Resources.Load<Sprite>("Bubble/" + iconName);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            icon.enabled = icon.sprite;
            Place(icon.rectTransform, -49, 1, 20, 20);
            return button;
        }

        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = Vector2.one / 2;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}
