using System;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.UI
{
    [RequireComponent(typeof(RectTransform))]
    public sealed class GameSettingsDialog : MonoBehaviour
    {
        private const float PanelInset = 12;
        private ApplicationServices _services;
        private Canvas _rootCanvas;
        private RectTransform _panelBounds;
        private ReferenceStage _panelStage;
        private Slider _volume;
        private TMP_Text _percent;
        private GameObject _muteSlash;

        public RectTransform RectTransform => (RectTransform)transform;
        public bool IsOpen => gameObject.activeSelf;

        public static GameSettingsDialog Create(RectTransform parent, ApplicationServices services,
            TMP_FontAsset heading, TMP_FontAsset body, Action close = null)
        {
            var overlay = Rect(parent, "Game settings");
            Fill(overlay);
            overlay.gameObject.SetActive(false);
            overlay.gameObject.AddComponent<Image>().color = new Color32(33, 20, 50, 128);
            var dialog = overlay.gameObject.AddComponent<GameSettingsDialog>();
            dialog._services = services;
            dialog._rootCanvas = parent.GetComponentInParent<Canvas>()?.rootCanvas;
            dialog.Build(overlay, heading, body ? body : heading, close ?? dialog.Hide);
            return dialog;
        }

        public void Show()
        {
            _services.Audio.Play(AudioCue.UiOpen);
            gameObject.SetActive(true);
        }

        public void Hide()
        {
            _services.Audio.Play(AudioCue.UiClose);
            gameObject.SetActive(false);
        }

        private void Build(RectTransform overlay, TMP_FontAsset heading, TMP_FontAsset body, Action close)
        {
            _panelBounds = Rect(overlay, "Card bounds");
            Fill(_panelBounds, PanelInset);
            var panel = Rect(_panelBounds, "SettingsPanel");
            _panelStage = panel.gameObject.AddComponent<ReferenceStage>();
            _panelStage.landscapeSize = _panelStage.portraitSize = new Vector2(520, 348);
            _panelStage.maximumScale = 1;
            panel.sizeDelta = _panelStage.landscapeSize;
            var plate = panel.gameObject.AddComponent<Image>();
            plate.sprite = Resources.Load<Sprite>("Settings/Map_Settings_Panel");
            plate.raycastTarget = false;

            Box(Text(panel, heading, "Settings", 26).rectTransform, 80, 25, 360, 44);
            var exitPanel = IconButton(panel, "Close", Pale, "Settings/Map_Icon_Settings_Close", 22, close);
            Box((RectTransform)exitPanel.transform, 448, 25, 42, 42);

            var sound = IconButton(panel, "Sound", Gold, "Settings/Map_Icon_Settings_SoundOn", 30, ToggleSound);
            Box((RectTransform)sound.transform, 30, 112, 56, 56);
            var slash = Surface(sound.transform, "Mute slash", Gold, radius: 3);
            CenterIcon(slash.rectTransform, 36, 7);
            slash.rectTransform.localRotation = Quaternion.Euler(0, 0, -45);
            Fill(Surface(slash.transform, "Stroke", Ink, radius: 2).rectTransform, 2);
            _muteSlash = slash.gameObject;
            (_volume, _percent) = SettingsVolumeSlider.Add(panel, (RectTransform)sound.transform, heading, body, _services.Audio);

            SettingsLanguageButtons.Add(panel, heading);
#if !UNITY_WEBGL || UNITY_EDITOR
            var quit = Action(panel, "Quit game", new Color32(255, 226, 232, 255), QuitGame);
            Box((RectTransform)quit.transform, 158, 267, 204, 46);
            Fill(Text(quit.transform, heading, "Quit game", 17).rectTransform, 4);
            quit.gameObject.AddComponent<ButtonFeedback>();
#endif
        }

        private void OnEnable()
        {
            transform.SetAsLastSibling();
            MatchMapPanelScale();
            EventSystem.current?.SetSelectedGameObject(null);
            _muteSlash.SetActive(!_services.Audio.Enabled);
            _volume.SetValueWithoutNotify(Mathf.RoundToInt(_services.Audio.Volume * 100));
            _percent.text = $"{_volume.value:0}%";
        }

        private void LateUpdate() => MatchMapPanelScale();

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

        private static void QuitGame()
        {
            PlayerPrefs.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public static Button SettingsButton(Transform parent, Action open) =>
            IconButton(parent, "Settings", Gold, "Bubble/icon-settings", 23, open);

        public void AddCornerButton(RectTransform parent)
        {
            var button = (RectTransform)SettingsButton(parent, Show).transform;
            button.anchorMin = button.anchorMax = button.pivot = Vector2.one;
            button.sizeDelta = Vector2.one * 46;
            button.anchoredPosition = new Vector2(-16, -16);
        }

        private static Button IconButton(Transform parent, string name, Color fill, string iconPath, float size, Action click)
        {
            var button = Action(parent, name, fill, click);
            var image = Rect(button.transform, "Icon").gameObject.AddComponent<Image>();
            image.sprite = Resources.Load<Sprite>(iconPath);
            image.preserveAspect = true;
            image.raycastTarget = false;
            CenterIcon(image.rectTransform, size, size);
            button.gameObject.AddComponent<ButtonFeedback>();
            return button;
        }

        private static void CenterIcon(RectTransform rect, float width, float height)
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
