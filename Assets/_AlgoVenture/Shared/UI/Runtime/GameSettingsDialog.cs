using System;
using System.Threading.Tasks;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using DeviceApplication = UnityEngine.Device.Application;
using DeviceScreen = UnityEngine.Device.Screen;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.UI
{
    [RequireComponent(typeof(RectTransform))]
    public sealed class GameSettingsDialog : MonoBehaviour
    {
        private const float PanelInset = 12;
        private static Sprite _mobilePlate;
        private ApplicationServices _services;
        private Canvas _rootCanvas;
        private Canvas _mobileModalRoot;
        private RectTransform _panelBounds;
        private ReferenceStage _panelStage;
        private Image _plate;
        private Sprite _desktopPlate;
        private TMP_Text _title, _quitTitle, _quitMessage, _logoutError;
        private Button _closeButton, _soundButton, _confirmQuitButton, _logoutButton;
        private SettingsVolumeSlider _volume;
        private SettingsLanguageButtons _language;
        private GameObject _muteSlash;
        private CanvasGroup _settingsContent;
        private GameObject _quitConfirmation;
        private Button _quitButton, _cancelQuitButton;
        private Rect _mobileBounds;
        private float _mobileScale;

        public RectTransform RectTransform => (RectTransform)transform;
        public bool IsOpen => gameObject.activeSelf;

        public static GameSettingsDialog Create(RectTransform parent, ApplicationServices services,
            TMP_FontAsset heading, TMP_FontAsset body, Action close = null, Func<Task> logOut = null)
        {
            var overlay = Rect(parent, "Game settings");
            Fill(overlay);
            overlay.gameObject.SetActive(false);
            overlay.gameObject.AddComponent<Image>().color = new Color32(33, 20, 50, 128);
            var dialog = overlay.gameObject.AddComponent<GameSettingsDialog>();
            dialog._services = services;
            dialog._rootCanvas = parent.GetComponentInParent<Canvas>()?.rootCanvas;
            dialog.Build(overlay, heading, body ? body : heading, close ?? dialog.Hide, logOut);
            return dialog;
        }

        public void Show()
        {
            _services.Audio.Play(AudioCue.UiOpen);
            gameObject.SetActive(true);
            RefreshLayout();
        }

        public void Hide()
        {
            _services.Audio.Play(AudioCue.UiClose);
            gameObject.SetActive(false);
        }

        private void Build(RectTransform overlay, TMP_FontAsset heading, TMP_FontAsset body, Action close, Func<Task> logOut)
        {
            _panelBounds = Rect(overlay, "Card bounds");
            Fill(_panelBounds, PanelInset);
            var stage = Rect(_panelBounds, "SettingsPanel");
            _panelStage = stage.gameObject.AddComponent<ReferenceStage>();
            _panelStage.landscapeSize = _panelStage.portraitSize = new Vector2(520, 348);
            _panelStage.maximumScale = 1;
            stage.sizeDelta = _panelStage.landscapeSize;
            var panel = Rect(stage, "SettingsContent");
            Fill(panel);
            _plate = panel.gameObject.AddComponent<Image>();
            _desktopPlate = Resources.Load<Sprite>("Settings/Map_Settings_Panel");
            _plate.raycastTarget = false;

            _title = Text(panel, heading, "Settings", 26);
            _closeButton = AddIcon(CreatePanelButton(panel, "Close", Pale, close), "Settings/Map_Icon_Settings_Close", 22, 2);
            _soundButton = AddIcon(CreatePanelButton(panel, "Sound", Gold, ToggleSound), "Settings/Map_Icon_Settings_SoundOn", 30, 2);
            var slash = Surface(_soundButton.transform, "Mute slash", Gold, radius: 3);
            Center(slash.rectTransform, 36, 7);
            slash.rectTransform.anchoredPosition = Vector2.up * 2;
            slash.rectTransform.localRotation = Quaternion.Euler(0, 0, -45);
            Fill(Surface(slash.transform, "Stroke", Ink, radius: 2).rectTransform, 2);
            _muteSlash = slash.gameObject;
            _volume = SettingsVolumeSlider.Add(panel, heading, body, _services.Audio);

            _language = SettingsLanguageButtons.Add(panel, heading);
#if !UNITY_WEBGL || UNITY_EDITOR
            _settingsContent = panel.gameObject.AddComponent<CanvasGroup>();
            _quitButton = LabelButton(panel, heading, "Quit game", "Quit game", new Color32(255, 226, 232, 255),
                OpenQuitConfirmation);
            BuildQuitConfirmation(stage, heading, body);
#endif
            if (logOut != null)
            {
                _logoutButton = LabelButton(panel, heading, "Log out", "Đăng xuất", Gold, () => _ = LogOutAsync(logOut));
                _logoutError = Text(panel, body, "Chưa đăng xuất được. Hãy thử lại.", 14);
                _logoutError.color = new Color32(143, 39, 61, 255);
                _logoutError.gameObject.SetActive(false);
            }
            LayoutDesktop();
        }

        private async Task LogOutAsync(Func<Task> logOut)
        {
            if (!_logoutButton.interactable || !_services.IsSignedIn) return;
            _logoutButton.interactable = false;
            _logoutError.gameObject.SetActive(false);
            try { await logOut(); }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                Debug.LogWarning("Settings logout failed (" + error.GetType().Name + ").");
                if (this) _logoutError.gameObject.SetActive(true);
            }
            finally
            {
                if (this)
                {
                    _logoutButton.interactable = true;
                    RefreshLogoutLayout();
                }
            }
        }

        private void BuildQuitConfirmation(RectTransform stage, TMP_FontAsset heading, TMP_FontAsset body)
        {
            var border = Outline(stage, "QuitConfirmation", Lilac, Ink, 3, radius: 20, highlight: 3);
            Depth(border, Ink, 5);
            var card = border.rectTransform;
            _quitConfirmation = card.gameObject;
            _quitTitle = Text(card, heading, "Quit game", 25);
            _quitMessage = Text(card, body, "Are you sure you want to quit AlgoVenture?", 18);
            _quitMessage.textWrappingMode = TextWrappingModes.Normal;

            _cancelQuitButton = LabelButton(card, heading, "Cancel", "Cancel", Pale, CancelQuit);
            _confirmQuitButton = LabelButton(card, heading, "ConfirmQuit", "Quit game", new Color32(194, 49, 72, 255),
                QuitGame);
            _confirmQuitButton.GetComponentInChildren<TMP_Text>().color = Color.white;
            _cancelQuitButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = _confirmQuitButton };
            _confirmQuitButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = _cancelQuitButton };
            _quitConfirmation.SetActive(false);
        }

        private void OpenQuitConfirmation()
        {
            _services.Audio.Play(AudioCue.UiOpen);
            SetQuitConfirmationVisible(true);
            _cancelQuitButton.Select();
        }

        private void CancelQuit()
        {
            _services.Audio.Play(AudioCue.UiClose);
            SetQuitConfirmationVisible(false);
            _quitButton.Select();
        }

        private void SetQuitConfirmationVisible(bool visible)
        {
            _quitConfirmation.SetActive(visible);
            _settingsContent.alpha = visible ? 0 : 1;
            _settingsContent.interactable = _settingsContent.blocksRaycasts = !visible;
        }

        private void OnEnable()
        {
            if (_services == null) return;
            transform.SetAsLastSibling();
            if (_logoutError) _logoutError.gameObject.SetActive(false);
            RefreshLogoutLayout();
            if (_quitConfirmation) SetQuitConfirmationVisible(false);
            EventSystem.current?.SetSelectedGameObject(null);
            _muteSlash.SetActive(!_services.Audio.Enabled);
            _volume.Slider.SetValueWithoutNotify(Mathf.RoundToInt(_services.Audio.Volume * 100));
            _volume.Percent.text = $"{_volume.Slider.value:0}%";
        }

        private void LateUpdate() => RefreshLayout();

        private void RefreshLogoutLayout()
        {
            if (_logoutButton)
            {
                _logoutButton.gameObject.SetActive(_services.IsSignedIn);
                _mobileBounds = default;
                if (_panelStage.enabled) LayoutDesktop();
            }
            RefreshLayout();
        }

        private void RefreshLayout()
        {
            if (!_rootCanvas) return;
            if (DeviceApplication.isMobilePlatform)
            {
                if (!_mobileModalRoot) _mobileModalRoot = AddMobileModalCanvas(RectTransform);
                if (LayoutMobile()) return;
            }
            if (!_panelStage.enabled)
            {
                LayoutDesktop();
                _panelStage.enabled = true;
            }
            MatchMapPanelScale();
        }

        private void LayoutDesktop()
        {
            _plate.sprite = _desktopPlate;
            _plate.type = Image.Type.Simple;
            _plate.pixelsPerUnitMultiplier = 1;
            _title.fontSize = 26;
            Box(_title.rectTransform, 80, 25, 360, 44);
            Box((RectTransform)_closeButton.transform, 448, 25, 42, 42);
            Box((RectTransform)_soundButton.transform, 30, 112, 56, 56);
            _volume.Layout(110, 112, 380, 56, false);
            _language.Layout(30, 199, 460, false);
            LayoutSessionActions(520, 267, 46, mobile: false);
        }

        private bool LayoutMobile()
        {
            var stage = (RectTransform)_panelStage.transform;
            // The overlay can belong to the map, a lesson, or a scaled nested stage.
            FitMobileModal(RectTransform, _mobileModalRoot);
            var camera = _rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _rootCanvas.worldCamera;
            Rect overlay = RectTransform.rect;
            Vector2 overlayMin = RectTransformUtility.WorldToScreenPoint(camera, RectTransform.TransformPoint(overlay.min));
            Vector2 overlayMax = RectTransformUtility.WorldToScreenPoint(camera, RectTransform.TransformPoint(overlay.max));
            Rect safe = DeviceScreen.safeArea;
            Vector2 min = Vector2.Max(overlayMin, safe.min);
            Vector2 max = Vector2.Min(overlayMax, safe.max);
            Vector2 overlayCenter = (overlayMin + overlayMax) / 2;
            Vector2 half = Vector2.Min(overlayCenter - min, max - overlayCenter);
            var bounds = new Rect(overlayCenter - half, 2 * half);
            if (bounds.width <= 0 || bounds.height <= 0 || overlay.width <= 0) return false;

            float density = DeviceScreen.dpi > 0 ? DeviceScreen.dpi / 160f : 1;
            float scale = density * overlay.width / (overlayMax.x - overlayMin.x);
            if (!float.IsFinite(scale) || scale <= 0) return false;
            if (!_panelStage.enabled && bounds == _mobileBounds && Mathf.Approximately(scale, _mobileScale)) return true;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_panelBounds, bounds.center, camera, out Vector2 center))
                return false;

            _mobileBounds = bounds;
            _mobileScale = scale;
            _panelStage.enabled = false;
            float availableWidth = bounds.width / density - 16;
            float availableHeight = bounds.height / density - 16;
            bool landscape = availableWidth >= 444 && bounds.width > bounds.height;
            float width = Mathf.Clamp(availableWidth, 280, landscape ? 540 : 420);
            // Keep the last button clear of the panel's fixed-depth 9-slice shadow.
            bool hasActions = _logoutButton && _logoutButton.gameObject.activeSelf;
            float height = landscape ? (hasActions ? 226 : 166) : (hasActions ? 310 : 246);
            if (_logoutError && _logoutError.gameObject.activeSelf) height += 24;
            float fit = Mathf.Min(1, availableWidth / width, availableHeight / height);
            Center(stage, width, height);
            stage.anchoredPosition = center - _panelBounds.rect.center;
            stage.localScale = Vector3.one * (scale * Mathf.Max(.01f, fit));
            ApplySlicedPlate();

            const float inset = 16, hit = 50, gap = 12;
            _title.fontSize = 24;
            Box(_title.rectTransform, inset + hit + gap, 12, width - 2 * (inset + hit + gap), hit);
            Box((RectTransform)_closeButton.transform, width - inset - hit, 12, hit, hit);

            float column = landscape ? (width - 2 * inset - 20) / 2 : width - 2 * inset;
            Box((RectTransform)_soundButton.transform, inset, 97, hit, hit);
            _volume.Layout(inset + hit + gap, 97, column - hit - gap, hit, true);
            _language.Layout(landscape ? width - inset - column : inset, landscape ? 72 : 156, column, true);
            LayoutSessionActions(width, landscape ? 158 : 238, hit, mobile: true);
            return true;
        }

        private void LayoutSessionActions(float width, float top, float height, bool mobile)
        {
            bool showLogout = _logoutButton && _logoutButton.gameObject.activeSelf;
            bool showQuit = _quitButton && !DeviceApplication.isMobilePlatform;
            if (_quitButton) _quitButton.gameObject.SetActive(showQuit);
            const float gap = 12;
            float buttonWidth = mobile ? width - 32 : Mathf.Min(204, (width - 32 - gap) / 2);
            float fontSize = mobile ? 18 : 17;
            float left = (width - buttonWidth) / 2;
            if (showLogout && showQuit) left -= (buttonWidth + gap) / 2;

            if (showLogout)
            {
                Box((RectTransform)_logoutButton.transform, left, top, buttonWidth, height);
                _logoutButton.GetComponentInChildren<TMP_Text>().fontSize = fontSize;
                left += buttonWidth + gap;
            }
            if (_logoutError) Box(_logoutError.rectTransform, 16, top + height + 2, width - 32, 22);
            if (showQuit)
            {
                Box((RectTransform)_quitButton.transform, left, top, buttonWidth, height);
                _quitButton.GetComponentInChildren<TMP_Text>().fontSize = fontSize;
                LayoutQuitConfirmation(Mathf.Min(width - 12, 424));
            }
        }

        private void ApplySlicedPlate()
        {
            if (!_desktopPlate) return;
            if (!_mobilePlate)
            {
                // The source artwork is 2x. Include the whole corner and its lower shadow in the slices.
                _mobilePlate = Sprite.Create(_desktopPlate.texture, _desktopPlate.rect, Vector2.one / 2,
                    _desktopPlate.pixelsPerUnit, 0, SpriteMeshType.FullRect, new Vector4(56, 72, 56, 56));
                _mobilePlate.name = "Settings panel (mobile)";
            }
            _plate.sprite = _mobilePlate;
            _plate.type = Image.Type.Sliced;
            _plate.pixelsPerUnitMultiplier = 2;
        }

        private void LayoutQuitConfirmation(float width)
        {
            var card = (RectTransform)_quitConfirmation.transform;
            Center(card, width, 196);
            const float inset = 24, gap = 12;
            float inner = width - 2 * inset;
            Box(_quitTitle.rectTransform, inset, 19, inner, 38);
            Box(_quitMessage.rectTransform, inset, 62, inner, 52);
            float buttonWidth = (inner - gap) / 2;
            const float height = 46;
            Box((RectTransform)_cancelQuitButton.transform, inset, 125, buttonWidth, height);
            Box((RectTransform)_confirmQuitButton.transform, inset + buttonWidth + gap, 125, buttonWidth, height);
        }

        private void MatchMapPanelScale()
        {
            if (!_rootCanvas) return;
            Vector2 viewport = _rootCanvas.pixelRect.size;
            // The map uses a 1536 × 864 CanvasScaler with an even width/height match.
            float mapScale = Mathf.Sqrt((viewport.x / 1536f) * (viewport.y / 864f));
            float hierarchyScale = transform.lossyScale.x / _rootCanvas.transform.lossyScale.x;
            float scale = mapScale / (_rootCanvas.scaleFactor * hierarchyScale);
            if (scale <= 0 || Mathf.Approximately(scale, _panelStage.maximumScale)) return;

            Fill(_panelBounds, PanelInset * scale);
            _panelStage.maximumScale = scale;
            _panelStage.Refresh(force: true);
        }

        private void ToggleSound()
        {
            try
            {
                _services.SetSoundEnabled(!_services.Audio.Enabled);
                _muteSlash.SetActive(!_services.Audio.Enabled);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        internal static void QuitGame()
        {
            PlayerPrefs.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public static Button SettingsButton(Transform parent, Action open) =>
            AddIcon(Action(parent, "Settings", Gold, open), "Bubble/icon-settings", 23, 0);

        public void AddCornerButton(RectTransform parent)
        {
            var button = (RectTransform)SettingsButton(parent, Show).transform;
            button.anchorMin = button.anchorMax = button.pivot = Vector2.one;
            button.sizeDelta = Vector2.one * 46;
            button.anchoredPosition = new Vector2(-16, -16);
        }

        private static Button LabelButton(RectTransform parent, TMP_FontAsset font, string name, string label,
            Color fill, Action click)
        {
            var button = CreatePanelButton(parent, name, fill, click);
            InsetButtonLabel(Text(button.transform, font, label, 17));
            return button;
        }

        internal static Button CreatePanelButton(Transform parent, string name, Color fill, Action click)
        {
            var rect = Rect(parent, name);
            var image = rect.gameObject.AddComponent<MobileUiImage>();
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => click());
            rect.gameObject.AddComponent<ButtonFeedback>();
            PaintPanelButton(button, fill);
            return button;
        }

        internal static void PaintPanelButton(Button button, Color fill)
        {
            bool gold = fill == (Color)Gold;
            ((MobileUiImage)button.targetGraphic).RaisedButton(fill, gold ? Ink : Plum,
                gold ? new Color32(174, 130, 39, 255) : new Color32(173, 141, 206, 255),
                Color.Lerp(fill, Color.white, .65f));
        }

        internal static void InsetButtonLabel(TMP_Text label)
        {
            Fill(label.rectTransform, 4);
            label.rectTransform.offsetMin = new Vector2(4, 8);
        }

        private static Button AddIcon(Button button, string iconPath, float size, float lift)
        {
            var image = MobileUiImage.Add(Rect(button.transform, "Icon").gameObject);
            image.sprite = Resources.Load<Sprite>(iconPath);
            image.preserveAspect = true;
            image.raycastTarget = false;
            Center(image.rectTransform, size, size);
            image.rectTransform.anchoredPosition = Vector2.up * lift;
            if (!button.GetComponent<ButtonFeedback>()) button.gameObject.AddComponent<ButtonFeedback>();
            return button;
        }

        private static void Center(RectTransform rect, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.sizeDelta = new Vector2(width, height);
        }

        internal static void Box(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}
