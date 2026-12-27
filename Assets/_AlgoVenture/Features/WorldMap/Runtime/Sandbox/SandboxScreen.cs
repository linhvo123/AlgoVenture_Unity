using AlgoVenture.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using DeviceScreen = UnityEngine.Device.Screen;
using DeviceApplication = UnityEngine.Device.Application;
using static AlgoVenture.UI.ProfileUi;
using static AlgoVenture.Features.WorldMap.MapBranchView;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed partial class SandboxScreen : MonoBehaviour
    {
        private ApplicationServices _services;
        private TMP_FontAsset _heading, _body;
        private Action _backAction;
        private RectTransform _host, _stage, _boards, _footer, _challenge;
        private Image _playIcon, _divider;
        private RectTransform _settingsIcon;
        private Button _back, _settings, _gameSettingsButton, _reset, _previous, _play, _next, _speedButton;
        private GameSettingsDialog _gameSettings;
        private TMP_Text _title, _position;
        private Slider _timeline;
        private SandboxBoard _left, _right;
        private AudioSource _audio;
        private readonly Dictionary<string, SandboxInput> _inputs = SandboxModel.DefaultInputs();
        private IReadOnlyList<SandboxFrame> _frames, _otherFrames;
        private string _algorithm = "bubble", _other = "insertion", _mode = "explore";
        private int _cursor;
        private float _speed = 1, _elapsed;
        private bool _playing;
        private Vector2 _size;
        private Rect _safeArea;
        private float _canvasScale, _dpi;
        private bool _touchLayout;
        private ScrollRect _boardScroll;
        private RectMask2D _boardMask;
        private const float TouchTarget = 48;
        private int Length => _mode == "compare" ? Math.Max(_frames.Count, _otherFrames.Count) : _frames.Count;

        internal static SandboxScreen Create(Transform parent, ApplicationServices services, TMP_FontAsset heading,
            TMP_FontAsset body, Action back)
        {
            var host = Rect(parent, "Sandbox"); Fill(host);
            var screen = host.gameObject.AddComponent<SandboxScreen>();
            screen._host = host; screen._services = services; screen._heading = heading; screen._body = body ? body : heading; screen._backAction = back;
            screen.Build(); screen.RebuildTimelines(); host.gameObject.SetActive(false); return screen;
        }
        internal void Show()
        {
            transform.SetAsLastSibling(); gameObject.SetActive(true); _size = Vector2.zero; Layout(); Refresh(false);
        }
        private void Build()
        {
            gameObject.AddComponent<Image>().color = new Color32(145, 145, 255, 255);
            _audio = gameObject.AddComponent<AudioSource>(); _audio.playOnAwake = false;
            _stage = Rect(transform, "Sandbox stage");
            _back = Icon(_stage, "Về bản đồ", "back", NavigateBack);
            _gameSettings = GameSettingsDialog.Create(_host, _services, _heading, _body);
            _gameSettingsButton = Icon(_stage, "Settings", "settings", () =>
            {
                Pause();
                Refresh(false);
                _gameSettings.Show();
            });
            _gameSettingsButton.gameObject.AddComponent<ButtonFeedback>();
            _title = Text(_stage, _heading, "Sandbox", 32);
            _title.textWrappingMode = TextWrappingModes.NoWrap;
            _title.enableAutoSizing = true;
            _title.fontSizeMin = 16;
            _settings = Button(_stage, "Thiết lập Sandbox", "Thiết lập Sandbox", OpenSettings);
            _settingsIcon = ClassroomGlyph.Add(_settings.transform, ClassroomSymbol.Sliders, Ink);
            _settings.GetComponentInChildren<TMP_Text>().rectTransform.offsetMin = new Vector2(39, 5);
            var boardViewport = Rect(_stage, "Visualization viewport");
            boardViewport.gameObject.AddComponent<Image>().color = Color.clear;
            _boardMask = boardViewport.gameObject.AddComponent<RectMask2D>();
            _boardScroll = boardViewport.gameObject.AddComponent<ScrollRect>();
            _boardScroll.viewport = boardViewport;
            _boardScroll.horizontal = false;
            _boardScroll.movementType = ScrollRect.MovementType.Clamped;
            _boards = Rect(boardViewport, "Visualizations");
            _boardScroll.content = _boards;
            _left = new SandboxBoard(_boards, _heading, _body); _right = new SandboxBoard(_boards, _heading, _body);
            _divider = SandboxShape.Surface(_boards, "Comparison divider", new Color32(75, 58, 128, 115), radius: 2);
            _footer = Rect(_stage, "Playback");
            _reset = Icon(_footer, "Đặt lại mô phỏng", "replay", () => Seek(0));
            _previous = Icon(_footer, "Bước trước", "previous", () => Seek(_cursor - 1));
            _play = Button(_footer, "Chạy mô phỏng", "Chạy", TogglePlayback);
            _playIcon = Art(_play.transform, "Playback icon", "play");
            _next = Icon(_footer, "Bước tiếp", "next", () => Seek(_cursor + 1));
            _speedButton = Button(_footer, "Tốc độ", "1×", () => { _speed = _speed == .5f ? 1 : _speed == 1 ? 2 : _speed == 2 ? 4 : .5f; Label(_speedButton).text = _speed + "×"; }, false);
            _position = Text(_footer, _body, "", 13, TextAlignmentOptions.Left);
            _timeline = MakeSlider(_footer);
            _timeline.onValueChanged.AddListener(value => Seek(Mathf.RoundToInt(value)));
            _challenge = Rect(_stage, "Sandbox challenge");
        }
        private static TMP_Text Label(Button button) => button.GetComponentInChildren<TMP_Text>(true);
        private Image Art(Transform parent, string name, string asset)
        {
            var image = MobileUiImage.Add(Rect(parent, name).gameObject); image.sprite = Resources.Load<Sprite>("Bubble/icon-" + asset);
            image.preserveAspect = true; image.raycastTarget = false; return image;
        }
        private Button Button(Transform parent, string name, string label, Action action, bool primary = true, bool localize = true)
        {
            var image = MobileUiImage.Add(Rect(parent, name).gameObject);
            image.sprite = Resources.Load<Sprite>(primary ? "Bubble/button" : "Sandbox/button-secondary"); image.type = Image.Type.Sliced;
            var button = image.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            var text = Text(button.transform, _heading, label, 17, localize: localize); Fill(text.rectTransform, 5);
            text.enableAutoSizing = true; text.fontSizeMin = 11; text.fontSizeMax = 17; text.textWrappingMode = TextWrappingModes.NoWrap;
            button.onClick.AddListener(() => { _services.Audio.PlayTap(); action(); }); return button;
        }
        private Button Icon(Transform parent, string name, string asset, Action action) =>
            LessonIconButton.Create(parent, name, "icon-" + asset, () => { _services.Audio.PlayTap(); action(); });
        private Slider MakeSlider(Transform parent)
        {
            var root = Rect(parent, "Bước mô phỏng"); var hit = root.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            const float trackBorder = 2, trackRadius = 7;
            var track = SandboxShape.Outline(root, "Track", Pale, Ink, trackBorder, radius: trackRadius);
            Fill(track.rectTransform);
            track.rectTransform.offsetMin = new Vector2(0, 12);
            track.rectTransform.offsetMax = new Vector2(0, -12);
            var fillArea = Rect(track.transform, "Fill area");
            Fill(fillArea, trackBorder);
            var fill = SandboxShape.Surface(fillArea, "Progress", Green, radius: trackRadius - trackBorder);
            Fill(fill.rectTransform);
            var handleArea = Rect(root, "Handle area"); Fill(handleArea, 5);
            var handle = SandboxShape.Outline(handleArea, "Handle", Gold, Ink, 2, radius: 8); handle.rectTransform.sizeDelta = new Vector2(18, 0);
            var slider = root.gameObject.AddComponent<Slider>(); slider.fillRect = fill.rectTransform; slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle; slider.wholeNumbers = true; slider.navigation = new Navigation { mode = Navigation.Mode.None }; return slider;
        }
        private void RebuildTimelines()
        {
            var input = _inputs[SandboxModel.Info(_algorithm).InputKey];
            _frames = _otherFrames = SandboxModel.Create(_algorithm, input);
        }
        private void Update()
        {
            if (_host.rect.size != _size || DeviceApplication.isMobilePlatform != _touchLayout ||
                (_touchLayout && (DeviceScreen.safeArea != _safeArea || DeviceScreen.dpi != _dpi)) ||
                GetComponentInParent<Canvas>().rootCanvas.scaleFactor != _canvasScale)
            {
                Layout();
                Refresh(false);
            }
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if (_gameSettings.IsOpen) _gameSettings.Hide();
                else if (_modal) CancelSettings();
                else Close();
                return;
            }
            if (!_playing || _modal || _gameSettings.IsOpen) return;
            _elapsed += Time.unscaledDeltaTime;
            if (_elapsed < .9f / _speed) return;
            _elapsed = 0; Move(Math.Min(_cursor + 1, Length - 1), true);
            if (_cursor == Length - 1) { _playing = false; UpdateControls(); }
        }
        private void OnApplicationFocus(bool focus) { if (!focus) Pause(); }
        private void OnApplicationPause(bool paused) { if (paused) Pause(); }
        internal void Pause()
        {
            _playing = false;
            _elapsed = 0;
            if (_audio) _audio.Stop();
            if (_play && _frames != null && (_mode != "compare" || _otherFrames != null)) UpdateControls();
        }
        private void OnEnable() => GameLanguage.Changed += RefreshLanguage;
        private void OnDisable()
        {
            GameLanguage.Changed -= RefreshLanguage;
            Pause();
        }

        private void RefreshLanguage()
        {
            if (_frames != null) Refresh(false);
            if (_modal) LayoutSettings(true);
        }
        private void NavigateBack()
        {
            if (_mode == "challenge") OpenSettings();
            else Close();
        }

        internal void Close()
        {
            Pause();
            CancelSettings();
            gameObject.SetActive(false);
            _backAction();
        }
        private void TogglePlayback()
        {
            if (_cursor == Length - 1) Move(0, false);
            _playing = !_playing; _elapsed = 0; UpdateControls();
        }
        private void Seek(int cursor) { Pause(); Move(Mathf.Clamp(cursor, 0, Length - 1), true); }
        private void Move(int cursor, bool animate)
        {
            int old = _cursor;
            _cursor = cursor;
            Refresh(animate && Math.Abs(cursor - old) == 1);
            if (cursor == old + 1) {
                var a = _frames[Math.Min(old, _frames.Count - 1)]; var b = _frames[Math.Min(cursor, _frames.Count - 1)];
                if (_cursor == Length - 1) Cue("finish");
                else if (b.Operations > a.Operations) Cue("bubble-swap");
                else if (b.Comparisons > a.Comparisons || b.DataAccesses > a.DataAccesses) Cue("scan");
            }
        }
        private void Cue(string cue)
        {
            if (!_services.Audio.Enabled) return;
            var clip = Resources.Load<AudioClip>("Bubble/sfx-" + cue); if (clip) _audio.PlayOneShot(clip, .45f);
        }
        private void Layout()
        {
            _size = _host.rect.size;
            _canvasScale = GetComponentInParent<Canvas>().rootCanvas.scaleFactor;
            _touchLayout = DeviceApplication.isMobilePlatform;
            if (_touchLayout)
            {
                LayoutTouch();
                if (_modal) LayoutSettings(true);
                return;
            }
            float canvasScale = _canvasScale;
            bool narrow = _size.x / _size.y < .9f;
            float referenceWidth = narrow ? 390 : Mathf.Clamp(_size.x * canvasScale, 840, 1440);
            float scale = Mathf.Min(_size.x / referenceWidth, _size.y / (narrow ? 560 : 410));
            _stage.anchorMin = _stage.anchorMax = _stage.pivot = Vector2.one * .5f;
            _stage.anchoredPosition = Vector2.zero; _stage.sizeDelta = _size / scale; _stage.localScale = Vector3.one * scale;
            float w = _stage.rect.width, h = _stage.rect.height, margin = narrow ? 14 : 28, top = h < 550 ? 8 : 16;
            const float size = LessonIconButton.StandardSize, gap = 8;
            float gearX = w - margin - size, setupWidth = narrow ? size : 230, setupX = gearX - gap - setupWidth;
            LessonIconButton.Place(_back, margin, top, size);
            LessonIconButton.Place(_gameSettingsButton, gearX, top, size);
            float titleLeft = Mathf.Max(margin + size + gap, w / 2 - 90);
            float titleRight = Mathf.Min(setupX - gap, w / 2 + 90);
            Box(_title.rectTransform, titleLeft, top, Mathf.Max(1, titleRight - titleLeft), size);
            _title.fontSizeMax = narrow ? 25 : 32;
            Box((RectTransform)_settings.transform, setupX, top, setupWidth, size);
            if (narrow) Box(_settingsIcon, 11.5f, 9.5f, 27, 27);
            else Box(_settingsIcon, 14, 14, 22, 22);
            Label(_settings).gameObject.SetActive(!narrow);
            bool shortLandscape = !narrow && h < 520;
            float footerTop = h - (shortLandscape ? 70 : 134);
            Box(_boardScroll.viewport, margin, top + 68, w - 2 * margin, footerTop - top - 82);
            float fw = Mathf.Min(shortLandscape ? 760 : 560, w - 2 * margin), buttonsW = shortLandscape ? fw * .53f : fw;
            Box(_footer, (w - fw) / 2, footerTop, fw, shortLandscape ? 54 : 114);
            LessonIconButton.Place(_reset, 0, 0, LessonIconButton.StandardSize);
            LessonIconButton.Place(_previous, 60, 0, LessonIconButton.StandardSize);
            LessonIconButton.Place(_next, buttonsW - 50, 0, LessonIconButton.StandardSize);
            Box((RectTransform)_play.transform, 120, 0, buttonsW - 180, 50);
            _playIcon.rectTransform.anchorMin = _playIcon.rectTransform.anchorMax = _playIcon.rectTransform.pivot = Vector2.one * .5f;
            _playIcon.rectTransform.sizeDelta = Vector2.one * 21; _playIcon.rectTransform.anchoredPosition = new Vector2(-33, 2);
            Label(_play).rectTransform.offsetMin = new Vector2(27, 5);
            float progressX = shortLandscape ? buttonsW + 18 : 0, progressY = shortLandscape ? 6 : 67;
            Box(_position.rectTransform, progressX, progressY, 55, 32); Box((RectTransform)_timeline.transform, progressX + 54, progressY, fw - progressX - 114, 36);
            Box((RectTransform)_speedButton.transform, fw - 49, progressY - 3, 49, 40);
            Box(_challenge, margin, top + 70, w - 2 * margin, h - top - 92);
            if (_modal) LayoutSettings(true);
        }

        private void LayoutTouch()
        {
            _safeArea = DeviceScreen.safeArea;
            _dpi = DeviceScreen.dpi;
            // Dàn các nút điều khiển theo đơn vị độc lập với mật độ điểm ảnh và với CanvasScaler của bản đồ.
            float pixelsPerUnit = _dpi > 0 ? _dpi / 160f : 1;
            float scale = pixelsPerUnit / _canvasScale;
            Vector2 bottomLeft = RectTransformUtility.WorldToScreenPoint(null, _host.TransformPoint(_host.rect.min));
            Vector2 topRight = RectTransformUtility.WorldToScreenPoint(null, _host.TransformPoint(_host.rect.max));
            Vector2 min = Vector2.Max(bottomLeft, _safeArea.min);
            Vector2 max = Vector2.Min(topRight, _safeArea.max);
            if (max.x <= min.x || max.y <= min.y) { min = bottomLeft; max = topRight; }
            Vector2 center = (min + max) / 2;
            _stage.anchorMin = _stage.anchorMax = _stage.pivot = Vector2.one * .5f;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_host, center, null, out Vector2 localCenter);
            _stage.anchoredPosition = localCenter - _host.rect.center;
            _stage.sizeDelta = (max - min) / pixelsPerUnit;
            _stage.localScale = Vector3.one * scale;

            float w = _stage.rect.width, h = _stage.rect.height;
            const float margin = 8, gap = 8, headerButton = LessonIconButton.TouchSize;
            float titleX = margin + headerButton + gap;
            float settingsX = w - margin - headerButton;
            LessonIconButton.Place(_back, margin, margin, headerButton);
            Box(_title.rectTransform, titleX, margin, settingsX - gap - titleX, headerButton);
            _title.fontSizeMax = 25;
            Box((RectTransform)_settings.transform, settingsX, margin, headerButton, headerButton);
            Box(_settingsIcon, 13, 11, 30, 30);
            Label(_settings).gameObject.SetActive(false);

            const float boardTop = margin + headerButton + gap;
            float fw = Mathf.Min(w - 2 * margin, 760);
            bool inline = fw >= 460 && h < 480;
            float footerHeight = inline ? TouchTarget : 2 * TouchTarget + gap;
            float footerTop = h - margin - footerHeight;
            Box(_boardScroll.viewport, margin, boardTop, w - 2 * margin, Mathf.Max(0, footerTop - boardTop - gap));
            Box(_footer, (w - fw) / 2, footerTop, fw, footerHeight);

            float buttonRowWidth = inline ? 248 : fw;
            LessonIconButton.Place(_reset, 0, 0, TouchTarget);
            LessonIconButton.Place(_previous, TouchTarget + gap, 0, TouchTarget);
            Box((RectTransform)_play.transform, 2 * (TouchTarget + gap), 0, buttonRowWidth - 3 * (TouchTarget + gap), TouchTarget);
            LessonIconButton.Place(_next, buttonRowWidth - TouchTarget, 0, TouchTarget);
            _playIcon.rectTransform.anchorMin = _playIcon.rectTransform.anchorMax = _playIcon.rectTransform.pivot = Vector2.one * .5f;
            _playIcon.rectTransform.sizeDelta = new Vector2(21, 21);
            _playIcon.rectTransform.anchoredPosition = new Vector2(-23, 0);
            Label(_play).rectTransform.offsetMin = new Vector2(29, 5);
            float progressX = inline ? buttonRowWidth + gap : 0, progressY = inline ? 0 : TouchTarget + gap;
            Box(_position.rectTransform, progressX, progressY, 48, TouchTarget);
            Box((RectTransform)_timeline.transform, progressX + 48 + gap, progressY, fw - progressX - 2 * (48 + gap), TouchTarget);
            Box((RectTransform)_speedButton.transform, fw - TouchTarget, progressY, TouchTarget, TouchTarget);
            Box(_challenge, margin, boardTop, w - 2 * margin, Mathf.Max(0, h - boardTop - margin));
        }
        private void Refresh(bool animate)
        {
            bool challenge = _mode == "challenge";
            _settings.gameObject.SetActive(!challenge);
            _gameSettingsButton.gameObject.SetActive(!_touchLayout);
            _back.gameObject.SetActive(!_touchLayout || challenge);
            _back.name = challenge ? "Về thiết lập Sandbox" : "Về bản đồ";
            _boardScroll.gameObject.SetActive(!challenge); _footer.gameObject.SetActive(!challenge); _challenge.gameObject.SetActive(challenge);
            if (challenge) { BuildChallenge(); return; }
            bool compare = _mode == "compare";
            bool merge = _frames[0].Sort?.Merge != null || (compare && _otherFrames[0].Sort?.Merge != null);
            bool narrow = _touchLayout ? _stage.rect.width < _stage.rect.height : _stage.rect.width < 600;
            bool vertical = compare && (narrow || (merge && _stage.rect.width < 600));
            Rect viewport = _boardScroll.viewport.rect;
            bool graph = _frames[0].Kind == "graph";
            bool matrix = _frames[0].Matrix != null;
            bool sort = _frames[0].Sort != null;
            float minHeight = graph ? (vertical ? 800 : 390)
                : matrix ? (vertical ? 500 : 242) : vertical ? (merge ? 460 : sort ? 410 : 440)
                : merge ? (compare ? 220 : 248) : 235;
            if (_frames[0].Matrix?.GridLinks != null)
                minHeight += SandboxBoard.GridPriorityHeight * (vertical ? 2 : 1);
            float contentHeight = _touchLayout || graph || matrix || vertical || merge
                ? Mathf.Max(minHeight, viewport.height) : viewport.height;
            bool needsScroll = contentHeight > viewport.height;
            if (_boards.rect.size != new Vector2(viewport.width, contentHeight) || needsScroll != _boardScroll.enabled)
            {
                _boardScroll.StopMovement();
                Box(_boards, 0, 0, viewport.width, contentHeight);
                _boardScroll.enabled = needsScroll;
            }
            _boardMask.enabled = _touchLayout || needsScroll;
            _boardScroll.GetComponent<Image>().raycastTarget = needsScroll;
            float w = _boards.rect.width, h = _boards.rect.height;
            _right.Root.gameObject.SetActive(compare);
            _divider.gameObject.SetActive(compare);
            if (compare) Box(_divider.rectTransform, vertical ? w * .12f : w / 2 - 1, vertical ? h / 2 : h * .16f, vertical ? w * .76f : 2, vertical ? 2 : h * .68f);
            float slotHeight = vertical ? (h - 20) / 2 : h;
            float panelHeight = matrix ? slotHeight : Mathf.Min(slotHeight, compare ? 410 : 485);
            float panelWidth = compare && !vertical ? (w - 36) / 2 : w, offset = (slotHeight - panelHeight) / 2;
            Box(_left.Root, 0, offset, panelWidth, panelHeight);
            if (compare) Box(_right.Root, vertical ? 0 : (w + 36) / 2, (vertical ? (h + 20) / 2 : 0) + offset, panelWidth, panelHeight);
            var input = _frames[0].Values;
            int min = input.Length == 0 ? 0 : input.Min(), max = input.Length == 0 ? 0 : input.Max();
            _left.Render(_frames[Math.Min(_cursor, _frames.Count - 1)], SandboxModel.Info(_algorithm), min, max, compare, animate, _speed);
            if (compare) _right.Render(_otherFrames[Math.Min(_cursor, _otherFrames.Count - 1)], SandboxModel.Info(_other), min, max, true, animate, _speed);
            UpdateControls();
        }
        private void UpdateControls()
        {
            Label(_play).text = _playing ? "Dừng" : "Chạy";
            _playIcon.sprite = Resources.Load<Sprite>(_playing ? "Bubble/icon-pause" : "Bubble/icon-play");
            _previous.interactable = _cursor > 0; _next.interactable = _cursor < Length - 1;
            _position.text = $"{_cursor + 1}/{Length}";
            if (_timeline.maxValue != Length - 1) { _timeline.SetValueWithoutNotify(0); _timeline.maxValue = Length - 1; }
            _timeline.SetValueWithoutNotify(_cursor);
        }
        private void Clear(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--) { var child = parent.GetChild(i); child.gameObject.SetActive(false); Destroy(child.gameObject); }
        }
        private TMP_InputField Input(Transform parent, string name, string value, bool multiline)
        {
            var image = SandboxShape.Outline(parent, name, new Color32(248, 244, 255, 255), Plum, 2, radius: 14); image.raycastTarget = true;
            var viewport = Rect(image.transform, "Text viewport"); Fill(viewport, 12); viewport.gameObject.AddComponent<RectMask2D>();
            var text = Text(viewport, _body, "", 18, TextAlignmentOptions.TopLeft, localize: false); Fill(text.rectTransform); text.richText = false;
            var field = image.gameObject.AddComponent<TMP_InputField>(); field.textViewport = viewport; field.textComponent = text; field.targetGraphic = image;
            field.lineType = multiline ? TMP_InputField.LineType.MultiLineNewline : TMP_InputField.LineType.SingleLine;
            field.characterLimit = 1200; field.text = value; return field;
        }
    }
}
