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
        private Canvas _settingsModalRoot;
        private TMP_Text _settingsError;
        private string _draftMode, _draftAlgorithm, _draftOther, _draftGroup;
        private Dictionary<string, SandboxInput> _draftInputs;
        private string DraftInputKey => SandboxModel.Info(_draftAlgorithm).InputKey;
        private bool DraftCompare => _draftMode == "compare";
        private IEnumerable<SandboxAlgorithm> DraftAlgorithms =>
            SandboxModel.Algorithms.Where(a => !DraftCompare || a.ComparisonGroup != null);
        private void OpenSettings()
        {
            if (_modal) return;
            Pause(); Refresh(false); _services.Audio.Play(AudioCue.UiOpen);
            _draftInputs = new Dictionary<string, SandboxInput>(_inputs);
            _draftMode = _mode; _draftAlgorithm = _algorithm; _draftOther = _other; _draftGroup = SandboxModel.Info(_algorithm).Group;
            _modal = Rect(_stage, "Sandbox settings overlay"); Fill(_modal);
            _modal.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true;
            var scrim = _modal.gameObject.AddComponent<Image>(); scrim.color = new Color32(41, 34, 72, 140);
            _settingsModalRoot = AddMobileModalCanvas(_modal);
            if (!_stageControls) _stageControls = _stage.gameObject.AddComponent<CanvasGroup>();
            _stageControls.interactable = false; _stageControls.blocksRaycasts = false;
            EventSystem.current?.SetSelectedGameObject(null);
            LayoutSettings();
        }
        private void CancelSettings()
        {
            if (!_modal) return;
            _modal.gameObject.SetActive(false); Destroy(_modal.gameObject); _modal = _window = null;
            _settingsScroll = null; _settingsContent = null; _draftInputs = null;
            _stageControls.interactable = _stageControls.blocksRaycasts = true;
            _services.Audio.Play(AudioCue.UiClose);
        }
        private void ApplySettings()
        {
            try {
                if (_draftMode == "challenge")
                {
                    var run = GetChallengeRun(_draftAlgorithm);
                    if ((_mode != "challenge" || _algorithm != _draftAlgorithm) && run.Finished)
                        _challengeRuns[_draftAlgorithm] = run.NextRound();
                    Pause();
                    _mode = _draftMode;
                    _algorithm = _draftAlgorithm;
                    CancelSettings();
                    Refresh(false);
                    return;
                }
                string inputKey = DraftInputKey;
                var input = _draftInputs[inputKey];
                var (frames, other) = DraftCompare
                    ? SandboxModel.CreateComparison(_draftAlgorithm, _draftOther, input)
                    : (SandboxModel.Create(_draftAlgorithm, input), null);
                // Applying settings always starts a fresh run for the selected algorithms.
                Pause();
                _inputs[inputKey] = input; _mode = _draftMode; _algorithm = _draftAlgorithm; _other = _draftOther;
                _frames = frames; _otherFrames = other ?? frames; _cursor = 0;
                CancelSettings(); Refresh(false);
            } catch (ArgumentException e) { _settingsError.text = e.Message; }
        }
        private void LayoutSettings(bool keepScroll = false)
        {
            float scroll = keepScroll && _settingsContent ? _settingsContent.anchoredPosition.y : 0;
            Clear(_modal);
            Vector2 available = FitMobileModal(_modal, _settingsModalRoot);
            float sw = available.x, sh = available.y;
            bool narrow = sw < 650;
            float w = Mathf.Min(1190, sw - (narrow ? 20 : 48)), h = sh - (narrow || _touchLayout ? 24 : 48), pad = narrow ? 14 : 28;
            var window = SandboxShape.Outline(_modal, "Thiết lập Sandbox", new Color32(239, 237, 255, 255), Ink, 3, radius: 24);
            Depth(window, Ink, 6); _window = window.rectTransform;
            Box(_window, (_modal.rect.width - w) / 2, (_modal.rect.height - h) / 2, w, h);
            var title = Text(_window, _heading, "Thiết lập Sandbox", narrow ? 22 : 28, TextAlignmentOptions.Left); Box(title.rectTransform, pad, 14, w - 100, 50);
            float closeSize = _touchLayout ? TouchTarget : 46;
            var close = Icon(_window, "Hủy thiết lập", "close", CancelSettings);
            LessonIconButton.Place(close, w - pad - closeSize, 15, closeSize);
            float scrollTop = h < 420 ? 64 : 78, footerHeight = w < 480 ? 112 : 98;
            var viewport = Rect(_window, "Settings scroll viewport");
            Box(viewport, pad, scrollTop, w - 2 * pad - 12, Mathf.Max(1, h - scrollTop - footerHeight));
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
            bool small = contentWidth < 480;
            float modeW = Mathf.Min(180, (contentWidth - 16) / 3);
            for (int i = 0; i < modes.Length; i++) {
                string mode = modes[i]; var button = Button(_settingsContent, names[i], names[i], () => SelectMode(mode), _draftMode == mode);
                Box((RectTransform)button.transform, i * (modeW + 8), y, modeW, 50);
            }
            y += 62; Heading("Cấu trúc dữ liệu");
            var availableGroups = DraftAlgorithms.Select(a => a.Group).ToHashSet();
            int columns = Mathf.Min(availableGroups.Count, small ? 2 : contentWidth < 850 ? 4 : SandboxModel.Groups.Length);
            float groupW = Mathf.Min(154, (contentWidth - 8 * (columns - 1)) / columns);
            float groupStride = _touchLayout || small ? 56 : 51;
            int groupIndex = 0;
            for (int i = 0; i < SandboxModel.Groups.Length; i++) {
                string group = SandboxModel.Groups[i]; string name = SandboxModel.GroupNames[i];
                if (!availableGroups.Contains(group)) continue;
                var button = Button(_settingsContent, name, name, () => SelectGroup(group), _draftGroup == group);
                if (groupW >= 105)
                {
                    if (group == "matrix")
                    {
                        for (int cell = 0; cell < 4; cell++)
                        {
                            var tile = SandboxShape.Surface(button.transform, "Matrix icon cell", Plum, radius: 2);
                            Box(tile.rectTransform, 9 + cell % 2 * 9, (groupStride - 24) / 2 + cell / 2 * 9, 7, 7);
                        }
                    }
                    else
                    {
                        var icon = ProfileUi.Art(button.transform, "Topic icon", group);
                        Box(icon.rectTransform, 7, 9, 23, 23);
                    }
                    Label(button).rectTransform.offsetMin = new Vector2(31, 6);
                }
                Label(button).textWrappingMode = TextWrappingModes.Normal;
                Box((RectTransform)button.transform, groupIndex % columns * (groupW + 8), y + groupIndex / columns * groupStride, groupW, groupStride - 7);
                groupIndex++;
            }
            y += Mathf.CeilToInt((float)groupIndex / columns) * groupStride + 12;
            var algorithms = DraftAlgorithms.Where(a => a.Group == _draftGroup).ToArray();
            const float pickerGap = 18;
            bool stackComparison = DraftCompare && contentWidth < 580;
            float pickerW = DraftCompare && !stackComparison ? (contentWidth - pickerGap) / 2 : contentWidth;
            float inset = DraftCompare ? narrow ? 10 : 14 : 0;
            float innerW = pickerW - 2 * inset;
            float row = _touchLayout || small ? 56 : 48;
            float Picker(SandboxAlgorithm[] options, bool right, float x, float top)
            {
                string caption = DraftCompare ? (right ? "Thuật toán B" : "Thuật toán A") : "Thuật toán";
                int algoCols = innerW < 228 ? 1 : Mathf.Clamp(options.Length, 1, small || DraftCompare ? 2 : 4);
                float algoW = (innerW - (algoCols - 1) * 8) / algoCols;
                float height = 34 + Mathf.CeilToInt((float)options.Length / algoCols) * row;
                var parent = _settingsContent;
                float labelX = x, labelY = top;
                if (DraftCompare)
                {
                    var fill = right ? new Color32(244, 238, 253, 255) : new Color32(249, 246, 255, 255);
                    var panel = SandboxShape.Outline(_settingsContent, caption, fill, new Color32(173, 153, 209, 255), 2, radius: 16);
                    parent = panel.rectTransform;
                    height += 2 * inset;
                    Box(parent, x, top, pickerW, height);
                    labelX = labelY = inset;
                }
                var label = Text(parent, _heading, caption, narrow ? 16 : 19, TextAlignmentOptions.Left);
                Box(label.rectTransform, labelX, labelY, innerW, 30);
                for (int i = 0; i < options.Length; i++)
                {
                    var algo = options[i];
                    var button = Button(parent, algo.Name + (DraftCompare ? right ? " B" : " A" : ""), algo.Name,
                        () => SelectAlgorithm(algo, right), (right ? _draftOther : _draftAlgorithm) == algo.Id);
                    Label(button).fontSizeMax = narrow ? 15 : 16;
                    Label(button).textWrappingMode = TextWrappingModes.Normal;
                    Box((RectTransform)button.transform, labelX + i % algoCols * (algoW + 8),
                        labelY + 34 + i / algoCols * row, algoW, row - 5);
                }
                return top + height;
            }
            float leftEnd = Picker(algorithms, false, 0, y);
            if (DraftCompare)
            {
                var first = SandboxModel.Info(_draftAlgorithm);
                var partners = algorithms.Where(a => SandboxModel.CanCompare(first, a)).ToArray();
                float rightEnd = Picker(partners, true, stackComparison ? 0 : pickerW + pickerGap, stackComparison ? leftEnd + pickerGap : y);
                y = Mathf.Max(leftEnd, rightEnd);
            }
            else y = leftEnd;
            if (_draftMode != "challenge")
            {
                y += 12;
                Heading(DraftCompare ? "Dữ liệu chung cho hai thuật toán" : "Dữ liệu đầu vào");
                y = LayoutInputFields(contentWidth, y);
                var presets = Presets();
                int presetCols = small ? 2 : 4;
                float presetW = (contentWidth - 8 * (presetCols - 1)) / presetCols;
                float presetRow = _touchLayout || small ? 56 : 50;
                for (int i = 0; i < presets.Length; i++) {
                    var preset = presets[i];
                    var button = Button(_settingsContent, preset.Name, preset.Name, () =>
                    {
                        _draftInputs[DraftInputKey] = preset.Value();
                        LayoutSettings(true);
                    }, false);
                    Label(button).textWrappingMode = TextWrappingModes.Normal;
                    Box((RectTransform)button.transform, i % presetCols * (presetW + 8), y + i / presetCols * presetRow, presetW, presetRow - 6);
                }
                y += Mathf.CeilToInt((float)presets.Length / presetCols) * presetRow;
            }
            Box(_settingsContent, 0, 0, contentWidth, Mathf.Max(viewport.rect.height, y + 10));
            if (_settingsContent.rect.height > viewport.rect.height) {
                var track = SandboxShape.Surface(_window, "Settings scroll track", Lilac, radius: 4);
                Box(track.rectTransform, w - pad - 8, scrollTop, 8, viewport.rect.height);
                var area = Rect(track.transform, "Sliding area"); Fill(area);
                var handle = SandboxShape.Surface(area, "Handle", Plum, radius: 4); Fill(handle.rectTransform);
                var scrollBar = track.gameObject.AddComponent<Scrollbar>(); track.raycastTarget = true;
                scrollBar.targetGraphic = handle; scrollBar.handleRect = handle.rectTransform; scrollBar.direction = Scrollbar.Direction.BottomToTop;
                _settingsScroll.verticalScrollbar = scrollBar;
            }
            _settingsError = Text(_window, _body, "", 14, TextAlignmentOptions.Left); _settingsError.color = new Color32(143, 35, 63, 255);
            _settingsError.textWrappingMode = TextWrappingModes.Normal;
            Box(_settingsError.rectTransform, pad, h - footerHeight, contentWidth, footerHeight - 64);
            const float actionGap = 8;
            float actionY = h - 62;
            float actionWidth = (w - 2 * pad - actionGap) / 2;
            var backToMap = Button(_window, "Về bản đồ", "Về bản đồ", Close, primary: false);
            Box((RectTransform)backToMap.transform, pad, actionY, actionWidth, TouchTarget);
            var apply = Button(_window, "Áp dụng", "Áp dụng  ›", ApplySettings);
            Box((RectTransform)apply.transform, pad + actionWidth + actionGap, actionY, actionWidth, TouchTarget);
            Canvas.ForceUpdateCanvases();
            float overflow = _settingsContent.rect.height - viewport.rect.height;
            _settingsScroll.verticalNormalizedPosition = overflow > 0 ? 1 - Mathf.Clamp01(scroll / overflow) : 1;
        }
        private void SelectMode(string mode)
        {
            if (mode == _draftMode) return;
            _draftMode = mode;
            if (DraftCompare)
            {
                var first = SandboxModel.Info(_draftAlgorithm);
                if (first.ComparisonGroup == null)
                    first = DraftAlgorithms.FirstOrDefault(a => a.Group == _draftGroup) ?? DraftAlgorithms.First();
                _draftAlgorithm = first.Id;
                _draftGroup = first.Group;
                SelectPartner(first);
            }
            LayoutSettings(true);
        }

        private void SelectGroup(string group)
        {
            if (group == _draftGroup) return;
            _draftGroup = group;
            SelectAlgorithm(DraftAlgorithms.First(a => a.Group == group), false);
        }

        private void SelectAlgorithm(SandboxAlgorithm algorithm, bool right)
        {
            if (right) _draftOther = algorithm.Id;
            else
            {
                string previous = _draftAlgorithm;
                _draftAlgorithm = algorithm.Id;
                if (DraftCompare) SelectPartner(algorithm, previous);
            }
            LayoutSettings(true);
        }

        private void SelectPartner(SandboxAlgorithm first, string previous = null)
        {
            if (SandboxModel.CanCompare(first, SandboxModel.Info(_draftOther))) return;
            var compatible = DraftAlgorithms.Where(a => SandboxModel.CanCompare(first, a)).ToArray();
            _draftOther = (compatible.FirstOrDefault(a => a.Id == previous) ?? compatible[0]).Id;
        }
        private float LayoutInputFields(float width, float y)
        {
            string key = DraftInputKey;
            var initial = _draftInputs[key];
            void Field(string captionText, string option = null, bool multiline = false, bool numeric = false)
            {
                var caption = Text(_settingsContent, _heading, captionText, 15, TextAlignmentOptions.Left);
                Box(caption.rectTransform, 0, y, width, 23);
                string currentValue = option == null ? initial.Data : initial.Options.TryGetValue(option, out var saved) ? saved : "";
                var field = Input(_settingsContent, captionText, currentValue, multiline);
                if (numeric) field.keyboardType = TouchScreenKeyboardType.NumbersAndPunctuation;
                float height = multiline ? 80 : 48;
                Box((RectTransform)field.transform, 0, y + 25, width, height);
                field.onValueChanged.AddListener(value =>
                {
                    var current = _draftInputs[key];
                    if (option == null) _draftInputs[key] = new SandboxInput(value, current.Options);
                    else
                    {
                        var options = new Dictionary<string, string>(current.Options) { [option] = value };
                        _draftInputs[key] = new SandboxInput(current.Data, options);
                    }
                    _settingsError.text = "";
                });
                y += 25 + height + 10;
            }

            bool graph = _draftGroup == "graph";
            bool commands = key is "stack-commands" or "queue-commands";
            string label = key switch
            {
                "array" or "array-search" => "Mảng số",
                "matrix" => "Ma trận số",
                "matrix-grid" => "Lưới ô trống và ô chắn",
                "stack-commands" or "queue-commands" => "Chuỗi lệnh",
                "tree" => "Dãy giá trị theo tầng",
                "bst-target" or "bst-insert" => "Dãy giá trị theo thứ tự chèn",
                "graph" or "graph-path" => "Danh sách cạnh",
                _ => _draftAlgorithm is "stack-push" or "queue-enqueue" ? "Dãy giá trị cần thêm" : "Dãy giá trị ban đầu"
            };
            Field(label, multiline: graph || commands || key is "matrix" or "matrix-grid");
            if (key is "array-search" or "linked-target" or "bst-target")
                Field(_draftAlgorithm is "linked-deletion" or "bst-delete" ? "Giá trị cần xóa" : "Giá trị cần tìm", "target", numeric: true);
            if (key is "linked-insert" or "bst-insert") Field("Giá trị mới", "value", numeric: true);
            if (key == "linked-insert") Field("Vị trí chèn (từ 0)", "index", numeric: true);
            if (graph)
            {
                Field("Đỉnh bắt đầu", "start");
                if (key == "graph-path") Field("Đỉnh đích", "end");
                Field("Đỉnh bổ sung (tùy chọn)", "nodes");
            }

            string message = key switch
            {
                "array-search" when DraftCompare => "Nhập 2–8 số nguyên từ -99 đến 99 theo thứ tự tăng dần. Hai thuật toán dùng chung mảng và giá trị cần tìm.",
                "array-search" when _draftAlgorithm == "binary" => "Nhập 2–8 số nguyên từ -99 đến 99. Tìm kiếm nhị phân dùng chỉ số trên mảng đã xếp tăng.",
                "array" or "array-search" => "Nhập 2–8 số nguyên từ -99 đến 99, cách nhau bằng dấu phẩy.",
                "matrix" => "Tối đa 4 hàng và 4 cột. Các hàng phải cùng số cột. Nhập số nguyên từ -99 đến 99, ngăn hàng bằng dấu chấm phẩy hoặc xuống dòng.",
                "matrix-grid" => "Tối đa 4 × 4. Dùng . cho ô trống và # cho ô chắn. Ngăn hàng bằng dấu chấm phẩy hoặc xuống dòng. Đi từ góc trên trái đến góc dưới phải.",
                "stack-commands" => "Dùng PUSH số, POP, PEEK. Tối đa 16 lệnh và 8 phần tử cùng lúc.",
                "queue-commands" => "Dùng ENQUEUE số, DEQUEUE, FRONT. Tối đa 16 lệnh và 8 phần tử cùng lúc.",
                "linked-insert" => "Dùng tối đa 7 nút trước khi chèn.",
                "bst-insert" => "Dùng tối đa 7 giá trị khác nhau. Giá trị mới phải khác các giá trị trong cây.",
                "tree" or "bst-target" => "Nhập 1–8 số nguyên khác nhau từ -99 đến 99.",
                "graph" => "Dùng A-B cho cạnh vô hướng hoặc A>B cho cạnh có hướng. Cách nhau bằng dấu phẩy. Duyệt từ đỉnh bắt đầu.",
                "graph-path" => "Dùng A-B:4 cho cạnh vô hướng hoặc A>B:4 cho cạnh có hướng. Trọng số từ 0 đến 99.",
                _ => "Nhập 1–8 số nguyên từ -99 đến 99, cách nhau bằng dấu phẩy."
            };
            var help = Text(_settingsContent, _body, message, 14, TextAlignmentOptions.TopLeft);
            help.richText = false;
            help.textWrappingMode = TextWrappingModes.Normal;
            float helpHeight = Mathf.Ceil(help.GetPreferredValues(GameLanguage.Text(message), width, float.PositiveInfinity).y) + 6;
            Box(help.rectTransform, 0, y, width, helpHeight);
            return y + helpHeight + 8;
        }

        private (string Name, Func<SandboxInput> Value)[] Presets()
        {
            string key = DraftInputKey;
            var defaults = SandboxModel.DefaultInputs()[key];
            SandboxInput Sample(string data) => new SandboxInput(data, defaults.Options);
            SandboxInput RandomSample() => Sample(string.Join(", ", Enumerable.Range(1, 89)
                .Where(value => key != "bst-insert" || value != 25).OrderBy(_ => UnityEngine.Random.value).Take(5)));
            SandboxInput GraphSample(string edges, string end, string nodes = "")
            {
                var options = new Dictionary<string, string> { ["start"] = "A", ["nodes"] = nodes };
                if (key == "graph-path") options["end"] = end;
                return new SandboxInput(edges, options);
            }
            if (key == "matrix") return new (string, Func<SandboxInput>)[] {
                ("Mặc định", () => defaults), ("Ma trận vuông", () => Sample("1,2,3; 4,5,6; 7,8,9")),
                ("Có số âm", () => Sample("-5,0; 9,-2")), ("Một hàng", () => Sample("9,6,3,1")) };
            if (key == "matrix-grid") return new (string, Func<SandboxInput>)[] {
                ("Mặc định", () => defaults), ("Lưới trống", () => Sample("...; ...; ...")),
                ("Hành lang", () => Sample("....; ###.; ....")), ("Đích bị cô lập", () => Sample(".#; #.")) };
            if (key == "array-search") return new (string, Func<SandboxInput>)[] {
                ("Mặc định", () => defaults), ("Có số trùng", () => Sample("1, 2, 5, 5, 8")),
                ("Không có giá trị cần tìm", () => Sample("1, 2, 3, 4, 8")) };
            if (key == "array") return new (string, Func<SandboxInput>)[] {
                ("Ngẫu nhiên", RandomSample), ("Đã sắp xếp", () => Sample("1, 2, 3, 4, 5")),
                ("Đảo ngược", () => Sample("5, 4, 3, 2, 1")), ("Có số trùng", () => Sample("4, 2, 4, 1, 2")) };
            if (_draftGroup == "graph") return new (string, Func<SandboxInput>)[] {
                ("Mặc định", () => defaults), ("Có hướng", () => GraphSample("A>B:2, B>C:3, A>C:8", "C")),
                ("Có chu trình", () => GraphSample("A-B:1, B-C:2, C-A:3, C-D:1", "D")),
                ("Không liên thông", () => GraphSample("A-B:2", "C", "A,B,C")) };
            if (key == "stack-commands") return new (string, Func<SandboxInput>)[] {
                ("Mặc định", () => defaults), ("Xem và lấy phần tử", () => Sample("PUSH 10, PUSH 20, PEEK, POP")) };
            if (key == "queue-commands") return new (string, Func<SandboxInput>)[] {
                ("Mặc định", () => defaults), ("Xem và lấy phần tử", () => Sample("ENQUEUE 10, ENQUEUE 20, FRONT, DEQUEUE")) };
            return new (string, Func<SandboxInput>)[] {
                ("Mặc định", () => defaults), ("Ngẫu nhiên", RandomSample),
                ("Số âm", () => Sample("-5, 0, 9, -2")), ("Đảo ngược", () => Sample("9, 6, 3, 1")) };
        }
    }
}
