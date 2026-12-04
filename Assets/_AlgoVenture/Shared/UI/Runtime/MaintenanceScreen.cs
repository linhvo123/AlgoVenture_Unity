using System;
using System.Globalization;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace AlgoVenture.UI
{
    public sealed class MaintenanceScreen : MonoBehaviour
    {
        private RectTransform _safeArea, _panel, _illustration, _halo, _spotlight, _fox, _details, _info;
        private TextMeshProUGUI _title, _reasonLabel, _reason, _times, _status;
        private ScrollRect _reasonScroll;
        private RectTransform _exit;
        private MaintenanceState _state;
        private string _statusMessage;
        private Vector2 _lastSize;
        private bool _hasRendered, _layoutDirty = true;
        private GameObject _ownedInput;

        public static MaintenanceScreen Create(Transform owner, UiTheme theme, Action exit = null)
        {
            var root = ProfileUi.Rect(owner, "AlgoVenture maintenance screen");
            var canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;
            var scaler = root.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = .5f;
            root.gameObject.AddComponent<GraphicRaycaster>();
            var background = root.gameObject.AddComponent<Image>();
            background.color = theme ? theme.background : new Color32(145, 145, 255, 255);
            var screen = root.gameObject.AddComponent<MaintenanceScreen>();
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                var backdrop = new GameObject("Maintenance backdrop", typeof(Camera)).GetComponent<Camera>();
                backdrop.transform.SetParent(root, false);
                backdrop.clearFlags = CameraClearFlags.SolidColor;
                backdrop.backgroundColor = background.color;
                backdrop.cullingMask = 0;
                backdrop.depth = -100;
                backdrop.allowHDR = backdrop.allowMSAA = backdrop.useOcclusionCulling = false;
            }
            if (!EventSystem.current)
            {
                var events = new GameObject("Maintenance input", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(root, false);
                events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
                screen._ownedInput = events;
            }

            screen._safeArea = ProfileUi.Rect(root, "Maintenance safe area");
            ProfileUi.Fill(screen._safeArea);
            screen._safeArea.gameObject.AddComponent<SafeArea>();
            Color panelColor = Color.Lerp(theme ? theme.panel : ProfileUi.Lilac, Color.white, .28f);
            var panel = ProfileUi.Outline(screen._safeArea, "Maintenance panel", panelColor, ProfileUi.Ink, 3, radius: 26);
            ProfileUi.Depth(panel, new Color32(58, 40, 105, 100), 8);
            screen._panel = panel.rectTransform;

            screen._illustration = ProfileUi.Rect(screen._panel, "Maintenance illustration");
            screen._halo = ProfileUi.Surface(screen._illustration, "Illustration halo",
                new Color32(195, 176, 249, 255), circle: true).rectTransform;
            screen._spotlight = ProfileUi.Surface(screen._illustration, "Illustration spotlight",
                new Color32(255, 234, 183, 255), circle: true).rectTransform;
            screen._fox = ProfileUi.Rect(screen._illustration, "Maintenance engineer fox");
            var fox = screen._fox.gameObject.AddComponent<Image>();
            fox.sprite = Resources.Load<Sprite>("Maintenance/fox-engineer");
            fox.preserveAspect = true;
            fox.raycastTarget = false;

            TMP_FontAsset heading = theme && theme.headingFont ? theme.headingFont : TMP_Settings.defaultFontAsset;
            TMP_FontAsset body = theme && theme.bodyFont ? theme.bodyFont : TMP_Settings.defaultFontAsset;
            screen._details = ProfileUi.Rect(screen._panel, "Maintenance details");
            screen._title = ProfileUi.Text(screen._details, heading, "Hệ thống đang bảo trì", 44);
            screen._title.name = "Maintenance title";
            screen._title.enableAutoSizing = true;
            screen._title.fontSizeMin = 28;
            screen._title.fontSizeMax = 44;
            screen._info = ProfileUi.Surface(screen._details, "Maintenance information",
                new Color32(253, 249, 255, 255), radius: 16).rectTransform;
            screen._reasonLabel = ProfileUi.Text(screen._info, heading, "Lý do", 18, TextAlignmentOptions.MidlineLeft);
            screen._reasonLabel.name = "Maintenance reason label";

            var viewport = ProfileUi.Rect(screen._info, "Maintenance reason viewport");
            var hitArea = viewport.gameObject.AddComponent<Image>();
            hitArea.color = Color.clear;
            hitArea.canvasRenderer.cullTransparentMesh = false;
            viewport.gameObject.AddComponent<RectMask2D>();
            screen._reasonScroll = viewport.gameObject.AddComponent<ScrollRect>();
            screen._reasonScroll.horizontal = false;
            screen._reasonScroll.movementType = ScrollRect.MovementType.Clamped;
            screen._reasonScroll.scrollSensitivity = 24;
            screen._reasonScroll.viewport = viewport;
            screen._reason = ProfileUi.Text(viewport, body, "", 21, TextAlignmentOptions.TopLeft, localize: false);
            screen._reason.name = "Maintenance reason";
            screen._reason.richText = false;
            var reasonRect = screen._reason.rectTransform;
            reasonRect.anchorMin = new Vector2(0, 1);
            reasonRect.anchorMax = Vector2.one;
            reasonRect.pivot = new Vector2(.5f, 1);
            reasonRect.offsetMin = reasonRect.offsetMax = Vector2.zero;
            reasonRect.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            screen._reasonScroll.content = reasonRect;

            screen._times = ProfileUi.Text(screen._info, body, "", 18, TextAlignmentOptions.TopLeft, localize: false);
            screen._times.name = "Maintenance timeline";
            screen._times.color = ProfileUi.Plum;
            screen._status = ProfileUi.Text(screen._details, body, "", 17, localize: false);
            screen._status.color = ProfileUi.Plum;
            screen._status.gameObject.SetActive(false);
            var exitButton = ProfileUi.Action(screen._details, "Exit game", ProfileUi.Gold, exit ?? GameSettingsDialog.QuitGame);
            screen._exit = (RectTransform)exitButton.transform;
            var caption = ProfileUi.Text(screen._exit, heading, "Thoát game", 21);
            ProfileUi.Fill(caption.rectTransform, 8);
            return screen;
        }

        private void OnEnable()
        {
            Canvas.preWillRenderCanvases += RefreshLayout;
            GameLanguage.Changed += RefreshDetails;
            if (_reason) RefreshDetails();
        }

        private void OnDisable()
        {
            Canvas.preWillRenderCanvases -= RefreshLayout;
            GameLanguage.Changed -= RefreshDetails;
        }

        public void Show(MaintenanceState state)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            if (_ownedInput && !EventSystem.current) _ownedInput.SetActive(true);
            if (_hasRendered && ReferenceEquals(_state, state)) return;
            _hasRendered = true;
            _state = state;
            RefreshDetails();
        }

        private void RefreshDetails()
        {
            string reason = string.IsNullOrWhiteSpace(_state?.Reason)
                ? GameLanguage.Text("Chưa có thông tin bổ sung.") : _state.Reason;
            if (_reason.text != reason)
            {
                _reasonScroll.StopMovement();
                _reason.text = reason;
                _reason.rectTransform.anchoredPosition = Vector2.zero;
            }
            string start = _state?.StartedAt is DateTimeOffset began
                ? GameLanguage.Text("Bắt đầu:") + " " + At(began) + "\n" : "";
            string end = _state?.EstimatedEndAt is DateTimeOffset estimated
                ? At(estimated) : GameLanguage.Text("Chưa xác định");
            _times.text = start + GameLanguage.Text("Kết thúc dự kiến:") + " " + end;
            SetStatus(_statusMessage);
        }

        private void RefreshLayout()
        {
            if (!_safeArea) return;
            Vector2 size = _safeArea.rect.size;
            if (size.x <= 0 || size.y <= 0 || (!_layoutDirty && size == _lastSize)) return;
            _layoutDirty = false;
            _lastSize = size;
            Layout(size);
        }

        private void Layout(Vector2 size)
        {
            bool stacked = size.x < 760 && size.y > size.x;
            float margin = Mathf.Min(32, Mathf.Min(size.x, size.y) * .045f);
            float padding = stacked ? 24 : 30;
            float width = Mathf.Min(stacked ? 580 : 960, size.x - 2 * margin);
            float maxHeight = size.y - 2 * margin;
            float artWidth = stacked ? width - 2 * padding : (width - 2 * padding) * .43f;
            float detailsWidth = stacked ? artWidth : width - artWidth - 2 * padding - 24;
            float textWidth = detailsWidth - 36;
            const float titleHeight = 76, buttonHeight = 54;
            float timeHeight = _times.GetPreferredValues(_times.text, textWidth, 0).y + 2;
            float statusHeight = _status.gameObject.activeSelf
                ? _status.GetPreferredValues(_status.text, detailsWidth, 0).y + 8 : 0;
            float fixedHeight = titleHeight + buttonHeight + timeHeight + statusHeight + 82;
            float reasonLimit = Mathf.Max(26, Mathf.Min(120, maxHeight - 2 * padding - fixedHeight - (stacked ? 170 : 0)));
            float reasonHeight = Mathf.Clamp(_reason.GetPreferredValues(_reason.text, textWidth, 0).y + 2, 28, Mathf.Max(28, reasonLimit));
            float infoHeight = 58 + reasonHeight + timeHeight;
            float detailsHeight = fixedHeight + reasonHeight;
            float artHeight = stacked
                ? Mathf.Clamp(maxHeight - 2 * padding - detailsHeight - 12, 0, Mathf.Min(296, artWidth * .72f))
                : Mathf.Min(396, Mathf.Min(artWidth * 1.12f, maxHeight - 2 * padding));
            float height = 2 * padding + (stacked ? artHeight + 12 + detailsHeight : Mathf.Max(artHeight, detailsHeight));
            Place(_panel, (size.x - width) / 2, (size.y - height) / 2, width, height);
            Place(_illustration, padding, stacked ? padding : (height - artHeight) / 2, artWidth, artHeight);
            Place(_details, stacked ? padding : padding + artWidth + 24,
                stacked ? padding + artHeight + 12 : (height - detailsHeight) / 2, detailsWidth, detailsHeight);

            float circle = Mathf.Min(artWidth * .92f, artHeight * .84f);
            Place(_halo, (artWidth - circle) / 2, (artHeight - circle) / 2, circle, circle);
            float inset = Mathf.Min(10, circle * .05f);
            Place(_spotlight, (artWidth - circle) / 2 + inset, (artHeight - circle) / 2 + inset,
                circle - 2 * inset, circle - 2 * inset);
            ProfileUi.Fill(_fox);

            _title.alignment = stacked ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;
            Place(_title.rectTransform, 0, 0, detailsWidth, titleHeight);
            Place(_info, 0, titleHeight + 8, detailsWidth, infoHeight);
            Place(_reasonLabel.rectTransform, 18, 12, textWidth, 23);
            Place(_reasonScroll.viewport, 18, 37, textWidth, reasonHeight);
            Place(_times.rectTransform, 18, 45 + reasonHeight, textWidth, timeHeight);
            float footerTop = titleHeight + 8 + infoHeight + 16;
            Place(_status.rectTransform, 0, footerTop, detailsWidth, statusHeight);
            Place(_exit, 0, footerTop + statusHeight, detailsWidth, buttonHeight);
        }

        private static void Place(RectTransform rect, float left, float top, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(left, -top);
            rect.sizeDelta = new Vector2(width, height);
        }

        private static string At(DateTimeOffset value) =>
            VietnamTime.FromInstant(value).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) + " (UTC+7)";

        public void SuspendOwnedInput() { if (_ownedInput) _ownedInput.SetActive(false); }
        public void SetStatus(string message)
        {
            _statusMessage = message;
            _status.text = GameLanguage.Text(message ?? "");
            _status.gameObject.SetActive(!string.IsNullOrWhiteSpace(_status.text));
            _layoutDirty = true;
        }
        public void Hide() => gameObject.SetActive(false);
    }
}
