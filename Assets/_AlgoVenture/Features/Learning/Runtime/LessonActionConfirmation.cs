using System;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.Learning
{
    [RequireComponent(typeof(RectTransform))]
    internal sealed class LessonActionConfirmation : MonoBehaviour
    {
        private Canvas _canvas;
        private IAudioService _audio;
        private RectTransform _backdrop, _card;
        private TMP_Text _title, _confirmLabel;
        private Button _cancel, _confirm;
        private Action _action;
        private GameObject _previousSelection;
        private Vector2 _layoutViewport;
        private float _layoutUnit;

        internal bool IsOpen => gameObject.activeSelf;

        internal static LessonActionConfirmation Create(RectTransform parent, TMP_FontAsset heading, IAudioService audio)
        {
            var root = ProfileUi.Rect(parent, "Lesson action confirmation");
            Fill(root);
            root.gameObject.SetActive(false);
            var dialog = root.gameObject.AddComponent<LessonActionConfirmation>();
            dialog._canvas = parent.GetComponentInParent<Canvas>()?.rootCanvas;
            dialog._audio = audio;
            dialog._backdrop = ProfileUi.Rect(root, "Confirmation backdrop");
            Fill(dialog._backdrop);
            dialog._backdrop.gameObject.AddComponent<UnityEngine.UI.Image>().color = new Color32(33, 20, 50, 128);
            dialog.Build(root, heading);
            return dialog;
        }

        private void Build(RectTransform root, TMP_FontAsset heading)
        {
            var plate = Outline(root, "Confirmation card", Lilac, Ink, 3, radius: 20, highlight: 3);
            Depth(plate, Ink, 5);
            _card = plate.rectTransform;
            _title = Text(_card, heading, "", 30);
            _cancel = BuildButton("Cancel lesson action", "Hủy", "Sandbox/button-secondary", heading, Cancel);
            _confirm = BuildButton("Confirm lesson action", "", "Bubble/button", heading, Confirm);
            _confirmLabel = _confirm.GetComponentInChildren<TMP_Text>(true);
            _cancel.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = _confirm };
            _confirm.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = _cancel };
        }

        private Button BuildButton(string name, string label, string sprite, TMP_FontAsset font, Action click)
        {
            var image = MobileUiImage.Add(ProfileUi.Rect(_card, name).gameObject);
            image.sprite = Resources.Load<Sprite>(sprite);
            image.type = Image.Type.Sliced;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => click());
            var text = Text(button.transform, font, label, 19);
            Fill(text.rectTransform, 8);
            text.enableAutoSizing = true;
            text.fontSizeMin = 14;
            text.fontSizeMax = 19;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            return button;
        }

        internal void Show(bool restart, Action action)
        {
            if (IsOpen || action == null) return;
            _audio.PlayTap();
            _action = action;
            _title.text = restart ? "Chơi lại lượt này?" : "Rời bài học?";
            _confirmLabel.text = restart ? "Chơi lại" : "Rời bài";
            _previousSelection = EventSystem.current?.currentSelectedGameObject;
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            Layout();
            _cancel.Select();
        }

        private void Cancel() => Close();

        private void Confirm()
        {
            var action = _action;
            Close();
            action?.Invoke();
        }

        private void Close()
        {
            if (!IsOpen) return;
            _audio.PlayTap();
            _action = null;
            gameObject.SetActive(false);
            EventSystem.current?.SetSelectedGameObject(_previousSelection && _previousSelection.activeInHierarchy ? _previousSelection : null);
            _previousSelection = null;
        }

        private void LateUpdate()
        {
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) Cancel();
            else Layout();
        }

        private void Layout()
        {
            if (!_canvas) return;
            BubbleLessonView.StretchBackdrop(_backdrop, (RectTransform)_canvas.transform);
            Vector2 viewport = ((RectTransform)transform).rect.size;
            float hierarchyScale = transform.lossyScale.x / _canvas.transform.lossyScale.x;
            float dpi = UnityEngine.Device.Screen.dpi;
            float density = UnityEngine.Device.Application.isMobilePlatform && dpi > 0 ? dpi / 160f : 1;
            float unit = density / (_canvas.scaleFactor * hierarchyScale);
            if (viewport.x <= 0 || viewport.y <= 0 || !float.IsFinite(unit) || unit <= 0 ||
                (viewport == _layoutViewport && Mathf.Approximately(unit, _layoutUnit))) return;
            _layoutViewport = viewport;
            _layoutUnit = unit;

            // Dùng cùng tỉ lệ với Cài đặt trên máy tính và giữ kích thước tối thiểu đủ đọc trên màn hình ngang nhỏ.
            Vector2 size = viewport / unit;
            bool portrait = size.x < .95f * size.y;
            float preferredScale = portrait ? 1 : Mathf.Max(.9f, Mathf.Sqrt((size.x / 1536f) * (size.y / 864f)));
            const float height = 172, inset = 26, gap = 14, buttonTop = 88, buttonHeight = 56;
            float width = portrait ? 400 : 480;
            float margin = Mathf.Min(16, .05f * Mathf.Min(size.x, size.y));
            float fit = Mathf.Min((size.x - 2 * margin) / width, (size.y - 2 * margin) / height);
            BubbleLessonView.Center(_card, 0, 0, width, height);
            _card.localScale = Vector3.one * (unit * Mathf.Min(preferredScale, fit));
            float inner = width - 2 * inset;
            BubbleLessonView.Box(_title.rectTransform, inset, 22, inner, 46);
            float buttonWidth = (inner - gap) / 2;
            BubbleLessonView.Box((RectTransform)_cancel.transform, inset, buttonTop, buttonWidth, buttonHeight);
            BubbleLessonView.Box((RectTransform)_confirm.transform, inset + buttonWidth + gap, buttonTop, buttonWidth, buttonHeight);
        }
    }
}
