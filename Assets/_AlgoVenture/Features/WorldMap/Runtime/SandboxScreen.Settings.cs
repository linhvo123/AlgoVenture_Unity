using AlgoVenture.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static AlgoVenture.UI.ProfileUi;
using static AlgoVenture.Features.WorldMap.MapBranchView;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed partial class SandboxScreen
    {
        private RectTransform _modal, _window, _settingsContent;
        private ScrollRect _settingsScroll;
        private CanvasGroup _stageControls;
        private TMP_InputField _draftField;
        private TMP_Text _settingsError;
        private string _draftMode, _draftAlgorithm, _draftOther, _draftGroup;
        private Dictionary<string, string> _draftInputs;
        private string DraftInputKey => SandboxModel.Info(_draftAlgorithm).InputKey;
        private void OpenSettings()
        {
            if (_modal) return;
            Pause(); Refresh(false); _services.Audio.Play(AudioCue.UiOpen);
            _draftInputs = new Dictionary<string, string>(_inputs);
            _draftMode = _mode; _draftAlgorithm = _algorithm; _draftOther = _other; _draftGroup = SandboxModel.Info(_algorithm).Group;
            _modal = Rect(_stage, "Sandbox settings overlay"); Fill(_modal);
            _modal.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true;
            var scrim = _modal.gameObject.AddComponent<Image>(); scrim.color = new Color32(41, 34, 72, 140);
            if (!_stageControls) _stageControls = _stage.gameObject.AddComponent<CanvasGroup>();
            _stageControls.interactable = false; _stageControls.blocksRaycasts = false;
            EventSystem.current?.SetSelectedGameObject(null);
            LayoutSettings();
        }
        private void CancelSettings()
        {
            if (!_modal) return;
            _modal.gameObject.SetActive(false); Destroy(_modal.gameObject); _modal = _window = null;
            _draftField = null; _draftInputs = null; _stageControls.interactable = _stageControls.blocksRaycasts = true;
            _services.Audio.Play(AudioCue.UiClose);
        }
        private void ApplySettings()
        {
            try {
                string inputKey = DraftInputKey;
                string input = _draftMode == "challenge" ? _inputs[inputKey] : _draftInputs[inputKey];
                var frames = SandboxModel.Create(_draftAlgorithm, input);
                var other = _draftMode == "compare" ? SandboxModel.Create(_draftOther, input) : frames;
                bool challengeChanged = _draftAlgorithm != _algorithm || _inputs[inputKey] != input;
                // Applying settings always starts a fresh run for the selected algorithms.
                Pause();
                _inputs[inputKey] = input; _mode = _draftMode; _algorithm = _draftAlgorithm; _other = _draftOther;
                _frames = frames; _otherFrames = other; _cursor = 0;
                if (challengeChanged) { _question = 0; _answerText = _choice = _feedbackText = ""; if (_answer) _answer.SetTextWithoutNotify(""); _solved.Clear(); }
                CancelSettings(); Refresh(false);
            } catch (ArgumentException e) { _settingsError.text = e.Message; }
        }
        private void LayoutSettings(bool keepScroll = false)
        {
            float scroll = keepScroll && _settingsScroll ? _settingsScroll.verticalNormalizedPosition : 1;
            Clear(_modal); _draftField = null;
            float sw = _stage.rect.width, sh = _stage.rect.height;
            bool narrow = sw < 650;
            float w = Mathf.Min(1190, sw - (narrow ? 20 : 48)), h = sh - (narrow ? 24 : 48), pad = narrow ? 14 : 28;
            var window = SandboxShape.Outline(_modal, "Thiết lập Sandbox", new Color32(239, 237, 255, 255), Ink, 3, radius: 24);
            Depth(window, Ink, 6); _window = window.rectTransform; Box(_window, (sw - w) / 2, (sh - h) / 2, w, h);
            var title = Text(_window, _heading, "Thiết lập Sandbox", narrow ? 22 : 28, TextAlignmentOptions.Left); Box(title.rectTransform, pad, 14, w - 100, 50);
            float closeSize = _touchLayout ? TouchTarget : 46;
            var close = Icon(_window, "Hủy thiết lập", "close", CancelSettings); Box((RectTransform)close.transform, w - pad - closeSize, 15, closeSize, closeSize);
            var viewport = Rect(_window, "Settings scroll viewport"); Box(viewport, pad, 78, w - 2 * pad - 12, h - 182);
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            _settingsScroll = viewport.gameObject.AddComponent<ScrollRect>(); _settingsScroll.viewport = viewport;
            _settingsScroll.horizontal = false; _settingsScroll.movementType = ScrollRect.MovementType.Clamped; _settingsScroll.scrollSensitivity = 32;
            _settingsContent = Rect(viewport, "Settings form"); _settingsScroll.content = _settingsContent;
            float contentWidth = viewport.rect.width, y = 0;
            void Heading(string text) {
                var label = Text(_settingsContent, _heading, text, narrow ? 16 : 19, TextAlignmentOptions.Left); Box(label.rectTransform, 0, y, contentWidth, 30); y += 34;
            }
            Heading("Chế độ");
            string[] modes = { "explore", "compare", "challenge" }, names = { "Thử nghiệm", "So sánh", "Thử thách" };
            bool stackPickers = _touchLayout && contentWidth < 480;
            float modeW = stackPickers ? contentWidth : narrow ? (contentWidth - 16) / 3 : 180;
            for (int i = 0; i < modes.Length; i++) {
                string mode = modes[i]; var button = Button(_settingsContent, names[i], names[i], () => { _draftMode = mode; LayoutSettings(true); }, _draftMode == mode);
                Box((RectTransform)button.transform, stackPickers ? 0 : i * (modeW + 8), stackPickers ? y + i * 64 : y, modeW, narrow ? 56 : 54);
            }
            y += stackPickers ? 192 : 76; Heading("Cấu trúc dữ liệu");
            int columns = stackPickers ? 2 : narrow ? 3 : 6;
            float groupW = Mathf.Min(154, (contentWidth - 8 * (columns - 1)) / columns);
            float groupStride = _touchLayout ? 56 : 51;
            for (int i = 0; i < SandboxModel.Groups.Length; i++) {
                string group = SandboxModel.Groups[i]; string name = SandboxModel.GroupNames[i];
                var button = Button(_settingsContent, name, name, () => SelectGroup(group), _draftGroup == group);
                var icon = ProfileUi.Art(button.transform, "Topic icon", group); Box(icon.rectTransform, 7, 9, 23, 23);
                Label(button).rectTransform.offsetMin = new Vector2(31, 6);
                if (_touchLayout) Label(button).textWrappingMode = TextWrappingModes.Normal;
                Box((RectTransform)button.transform, i % columns * (groupW + 8), y + i / columns * groupStride, groupW, _touchLayout ? TouchTarget : 44);
            }
            y += _touchLayout ? Mathf.CeilToInt((float)SandboxModel.Groups.Length / columns) * groupStride + 12 : narrow ? 114 : 63;
            Heading("Thuật toán");
            var algorithms = SandboxModel.Algorithms.Where(a => a.Group == _draftGroup).ToArray();
            bool compare = _draftMode == "compare";
            bool stackComparison = compare && stackPickers;
            float pickerW = compare && !stackComparison ? (contentWidth - 14) / 2 : contentWidth;
            int algoCols = stackPickers ? 1 : narrow ? (compare ? 1 : 2) : compare ? 2 : Mathf.Min(4, algorithms.Length);
            float algoW = (pickerW - (algoCols - 1) * 8) / algoCols, row = _touchLayout ? 56 : 48;
            if (compare) y += 24;
            for (int p = 0; p < (compare ? 2 : 1); p++) {
                bool right = p == 1;
                var options = right ? algorithms.Where(a => a.InputKey == DraftInputKey).ToArray() : algorithms;
                float pickerX = stackComparison ? 0 : p * (pickerW + 14);
                float pickerY = stackComparison && right ? y + algorithms.Length * row + 32 : y;
                if (compare) {
                    var caption = Text(_settingsContent, _body, right ? "Thuật toán B" : "Thuật toán A", 14, TextAlignmentOptions.Left);
                    Box(caption.rectTransform, pickerX, pickerY - 26, pickerW, 23);
                }
                for (int i = 0; i < options.Length; i++) {
                    var algo = options[i]; string name = narrow ? algo.Name.Replace("Linked List ", "").Replace(" Sort", "") : algo.Name;
                    var button = Button(_settingsContent, algo.Name + (compare ? right ? " B" : " A" : ""), name,
                        () => SelectAlgorithm(algo, right), (right ? _draftOther : _draftAlgorithm) == algo.Id);
                    Label(button).fontSizeMax = narrow ? 15 : 16;
                    if (_touchLayout || algo.InputKey != algo.Group) Label(button).textWrappingMode = TextWrappingModes.Normal;
                    Box((RectTransform)button.transform, pickerX + i % algoCols * (algoW + 8), pickerY + i / algoCols * row, algoW, row - 5);
                }
                if (stackComparison && right) y = pickerY + options.Length * row + 12;
            }
            if (!stackComparison) y += Mathf.CeilToInt((float)algorithms.Length / algoCols) * row + 12;
            if (_draftMode != "challenge") {
                string inputKey = DraftInputKey;
                Heading(compare ? "Dữ liệu chung cho hai thuật toán" : "Dữ liệu đầu vào");
                _draftField = Input(_settingsContent, "Nhập dữ liệu", _draftInputs[inputKey], true);
                Box((RectTransform)_draftField.transform, 0, y, contentWidth, 85);
                _draftField.onValueChanged.AddListener(value => { _draftInputs[inputKey] = value; _settingsError.text = ""; });
                y += 88;
                var help = Text(_settingsContent, _body, SandboxModel.Help(inputKey), 14, TextAlignmentOptions.TopLeft); help.richText = false;
                float helpHeight = narrow ? 64 : 38; Box(help.rectTransform, 0, y + 4, contentWidth, helpHeight); y += helpHeight + 10;
                var presets = Presets(); int presetCols = narrow ? 2 : 4; float presetW = (contentWidth - 8 * (presetCols - 1)) / presetCols;
                for (int i = 0; i < presets.Length; i++) {
                    var preset = presets[i]; var button = Button(_settingsContent, preset.Name, preset.Name, () => _draftField.text = preset.Value(), false);
                    Box((RectTransform)button.transform, i % presetCols * (presetW + 8), y + i / presetCols * (_touchLayout ? 56 : 50), presetW, _touchLayout ? TouchTarget : 44);
                }
                y += _touchLayout ? Mathf.CeilToInt((float)presets.Length / presetCols) * 56 : narrow ? 100 : 50;
            }
            Box(_settingsContent, 0, 0, contentWidth, Mathf.Max(viewport.rect.height, y + 10));
            if (_settingsContent.rect.height > viewport.rect.height) {
                var track = SandboxShape.Surface(_window, "Settings scroll track", Lilac, radius: 4);
                Box(track.rectTransform, w - pad - 8, 78, 8, viewport.rect.height);
                var area = Rect(track.transform, "Sliding area"); Fill(area);
                var handle = SandboxShape.Surface(area, "Handle", Plum, radius: 4); Fill(handle.rectTransform);
                var scrollBar = track.gameObject.AddComponent<Scrollbar>(); track.raycastTarget = true;
                scrollBar.targetGraphic = handle; scrollBar.handleRect = handle.rectTransform; scrollBar.direction = Scrollbar.Direction.BottomToTop;
                _settingsScroll.verticalScrollbar = scrollBar;
            }
            _settingsError = Text(_window, _body, "", 14, TextAlignmentOptions.Left); _settingsError.color = new Color32(143, 35, 63, 255);
            Box(_settingsError.rectTransform, pad, h - 104, contentWidth, 36);
            var apply = Button(_window, "Áp dụng", "Áp dụng  ›", ApplySettings);
            Box((RectTransform)apply.transform, pad, h - 62, w - 2 * pad, 48);
            Canvas.ForceUpdateCanvases(); _settingsScroll.verticalNormalizedPosition = scroll;
        }
        private void SelectGroup(string group)
        {
            if (group == _draftGroup) return;
            _draftGroup = group;
            var available = SandboxModel.Algorithms.Where(a => a.Group == group).ToArray();
            _draftAlgorithm = available[0].Id; _draftOther = available[1].Id; LayoutSettings(true);
        }
        private void SelectAlgorithm(SandboxAlgorithm algorithm, bool right)
        {
            if (right) _draftOther = algorithm.Id;
            else
            {
                _draftAlgorithm = algorithm.Id;
                if (SandboxModel.Info(_draftOther).InputKey != algorithm.InputKey)
                    _draftOther = SandboxModel.Algorithms.First(a => a.InputKey == algorithm.InputKey && a.Id != algorithm.Id).Id;
            }
            LayoutSettings(true);
        }
        private (string Name, Func<string> Value)[] Presets()
        {
            string RandomValues() => string.Join(", ", Enumerable.Range(0, 5).Select(i => UnityEngine.Random.Range(1, 90)).Distinct().Concat(new[] { 91, 92 }).Take(5));
            if (DraftInputKey == "matrix") return new (string, Func<string>)[] {
                ("Mặc định", () => SandboxModel.DefaultInputs()["matrix"]), ("Ma trận vuông", () => "1,2,3; 4,5,6; 7,8,9"),
                ("Có số âm", () => "-5,0; 9,-2"), ("Một hàng", () => "9,6,3,1") };
            if (DraftInputKey == "matrix-grid") return new (string, Func<string>)[] {
                ("Mặc định", () => SandboxModel.DefaultInputs()["matrix-grid"]), ("Lưới trống", () => "...; ...; ..."),
                ("Hành lang", () => "....; ###.; ...."), ("Đích bị cô lập", () => ".#; #.") };
            if (_draftGroup == "array") return new (string, Func<string>)[] {
                ("Ngẫu nhiên", RandomValues), ("Đã sắp xếp", () => "1, 2, 3, 4, 5"), ("Đảo ngược", () => "5, 4, 3, 2, 1"), ("Có số trùng", () => "4, 2, 4, 1, 2") };
            if (_draftGroup == "graph") return new (string, Func<string>)[] {
                ("Mặc định", () => SandboxModel.DefaultInputs()["graph"]), ("Có hướng", () => "A>B:2, B>C:3, A>C:8; start=A; end=C"),
                ("Có chu trình", () => "A-B:1, B-C:2, C-A:3, C-D:1; start=A; end=D"), ("Không liên thông", () => "A-B:2; nodes=A,B,C; start=A; end=C") };
            return new (string, Func<string>)[] {
                ("Mặc định", () => SandboxModel.DefaultInputs()[_draftGroup]), ("Ngẫu nhiên", RandomValues),
                ("Số âm", () => _draftGroup == "tree" ? "-5, 0, 9, -2; value=7" : "-5, 0, 9, -2"), ("Đảo ngược", () => "9, 6, 3, 1") };
        }
    }
}
