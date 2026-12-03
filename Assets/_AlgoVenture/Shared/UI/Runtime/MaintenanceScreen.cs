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
        private TextMeshProUGUI _reason, _times, _status;
        private Button _retry;
        private MaintenanceState _state;
        private bool _hasRendered;
        private GameObject _ownedInput;

        public static MaintenanceScreen Create(Transform owner, UiTheme theme, Action retry)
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
            if (!EventSystem.current)
            {
                var events = new GameObject("Maintenance input", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(root, false);
                events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
                screen._ownedInput = events;
            }

            var panel = ProfileUi.Surface(root, "Maintenance panel", theme ? theme.panel : ProfileUi.Pale).rectTransform;
            panel.anchorMin = new Vector2(.08f, .04f);
            panel.anchorMax = new Vector2(.92f, .96f);
            panel.offsetMin = panel.offsetMax = Vector2.zero;
            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 20, 20);
            layout.spacing = 10;
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            TMP_FontAsset heading = theme && theme.headingFont ? theme.headingFont : TMP_Settings.defaultFontAsset;
            TMP_FontAsset body = theme && theme.bodyFont ? theme.bodyFont : TMP_Settings.defaultFontAsset;
            Label(panel, heading, "AlgoVenture", 25, 30);
            Label(panel, heading, "AlgoVenture đang bảo trì", 32, 58);

            var viewport = ProfileUi.Rect(panel, "Maintenance reason viewport");
            var area = viewport.gameObject.AddComponent<LayoutElement>();
            area.minHeight = 90;
            area.preferredHeight = 150;
            area.flexibleHeight = 1;
            viewport.gameObject.AddComponent<Image>().color = new Color32(255, 255, 255, 50);
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.viewport = viewport;
            screen._reason = ProfileUi.Text(viewport, body, "", 20, TextAlignmentOptions.TopLeft, localize: false);
            screen._reason.name = "Maintenance reason";
            screen._reason.richText = false;
            var reasonRect = screen._reason.rectTransform;
            reasonRect.anchorMin = new Vector2(0, 1);
            reasonRect.anchorMax = Vector2.one;
            reasonRect.pivot = new Vector2(.5f, 1);
            reasonRect.offsetMin = new Vector2(12, 0);
            reasonRect.offsetMax = new Vector2(-12, 0);
            reasonRect.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = reasonRect;

            screen._times = Label(panel, body, "", 17, 55, false);
            Label(panel, body, "Tiến độ đã lưu vẫn được giữ nguyên.", 20, 40);
            screen._status = Label(panel, body, "", 17, 38, false);
            screen._retry = ProfileUi.Action(panel, "Retry maintenance connection", ProfileUi.Gold, retry);
            screen._retry.gameObject.AddComponent<LayoutElement>().preferredHeight = 48;
            var caption = ProfileUi.Text(screen._retry.transform, heading, "Thử kết nối lại", 21);
            ProfileUi.Fill(caption.rectTransform);
            return screen;
        }

        private static TextMeshProUGUI Label(Transform parent, TMP_FontAsset font, string text, int size, int height, bool localize = true)
        {
            var label = ProfileUi.Text(parent, font, text, size, localize: localize);
            label.richText = false;
            label.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return label;
        }

        public void Show(MaintenanceState state)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            if (_ownedInput && !EventSystem.current) _ownedInput.SetActive(true);
            if (_hasRendered && ReferenceEquals(_state, state)) return;
            _hasRendered = true;
            _state = state;
            _reason.text = GameLanguage.Text("Lý do:") + "\n" + (state?.Reason ?? GameLanguage.Text("Hệ thống đang bảo trì. Vui lòng thử lại sau."));
            string start = state?.StartedAt is DateTimeOffset began
                ? GameLanguage.Text("Bắt đầu:") + " " + At(began) : "";
            string end = state?.EstimatedEndAt is DateTimeOffset estimated
                ? GameLanguage.Text("Kết thúc dự kiến:") + " " + At(estimated) : "";
            _times.text = start + (start.Length > 0 && end.Length > 0 ? "\n" : "") + end;
        }

        private static string At(DateTimeOffset value) =>
            VietnamTime.FromInstant(value).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) + " (UTC+7)";

        public void SetBusy(bool busy) => _retry.interactable = !busy;
        public void SuspendOwnedInput() { if (_ownedInput) _ownedInput.SetActive(false); }
        public void SetStatus(string message) => _status.text = GameLanguage.Text(message ?? "");
        public void Hide() => gameObject.SetActive(false);
    }
}
