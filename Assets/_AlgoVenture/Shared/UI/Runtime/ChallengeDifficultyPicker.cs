using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.UI
{
    public sealed class ChallengeDifficultyPicker : MonoBehaviour
    {
        // Match the face of the map's completed lesson diamond.
        private static readonly Color32 CompletedFill = new(137, 102, 197, 255);
        private static readonly Color32 GoldDepth = new(174, 130, 39, 255);
        private readonly TaskCompletionSource<int?> _choice = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Button[] _buttons = new Button[3];
        private readonly RawImage[] _locks = new RawImage[3];
        private readonly RawImage[] _checks = new RawImage[3];
        private Button _close;
        private TMP_Text _caption;
        private Canvas _canvas;
        private Canvas _mobileModalRoot;
        private ReferenceStage _layout;
        private GameObject _previousSelection;
        private ProgressService _progress;
        private string _lessonId;
        private bool _checking;

        public static Task<int?> ChooseAsync(Transform parent, ProgressService progress, string lessonId,
            TMP_FontAsset heading, TMP_FontAsset body, Func<CancellationToken, Task> prepare = null)
        {
            var root = Rect(parent, "Challenge difficulty");
            Fill(root);
            root.gameObject.AddComponent<Image>().color = new Color32(34, 23, 59, 166);
            var picker = root.gameObject.AddComponent<ChallengeDifficultyPicker>();
            picker._mobileModalRoot = AddMobileModalCanvas(root);
            picker._progress = progress;
            picker._lessonId = lessonId;
            picker._checking = prepare != null;
            picker._previousSelection = EventSystem.current?.currentSelectedGameObject;
            picker.Build(heading, body);
            progress.Changed += picker.Refresh;
            picker.Refresh();
            picker.FocusAvailableAction();
            if (prepare != null) _ = picker.PrepareAsync(prepare);
            return picker._choice.Task;
        }

        private async Task PrepareAsync(Func<CancellationToken, Task> prepare)
        {
            try
            {
                await prepare(destroyCancellationToken);
                if (!this || _choice.Task.IsCompleted) return;
                _checking = false;
                Refresh();
                FocusAvailableAction();
            }
            catch (OperationCanceledException) { if (this) Finish(null); }
            catch (Exception error)
            {
                if (this && _choice.TrySetException(error)) ClosePicker();
            }
        }

        private void FocusAvailableAction()
        {
            foreach (var button in _buttons)
                if (button.interactable) { button.Select(); return; }
            _close.Select();
        }

        private void Build(TMP_FontAsset heading, TMP_FontAsset body)
        {
            var stage = Rect(transform, "Difficulty panel");
            _canvas = GetComponentInParent<Canvas>().rootCanvas;
            _layout = stage.gameObject.AddComponent<ReferenceStage>();
            _layout.landscapeSize = _layout.portraitSize = new Vector2(362, 282);
            FitToDisplay();
            var card = Outline(stage, "Panel", Pale, Ink, 3, radius: 20, highlight: 3);
            Depth(card, Plum, 5);
            Fill(card.rectTransform, 8);

            _caption = Text(stage, heading, "Chọn độ khó", 25, TextAlignmentOptions.MidlineLeft);
            Place(_caption.rectTransform, 27, 16, 244, 49);
            _close = LessonIconButton.Create(stage, "Close difficulty", "icon-close", () => Finish(null));
            Place((RectTransform)_close.transform, 294, 18, 44, 44);
            LessonIconButton.FitArtwork(_close, 44);

            string[] names = { "Dễ", "Thường", "Khó" };
            var checkTexture = Resources.Load<Texture2D>("Search/check");
            for (int i = 0; i < names.Length; i++)
            {
                int level = i;
                var button = Action(stage, "Difficulty " + i, Gold, () =>
                {
                    if (!_checking && _progress.CanSelectDifficulty(_lessonId, level)) Finish(level);
                });
                Place((RectTransform)button.transform, 24, 72 + i * 65, 314, 53);
                var captionLevel = Text(button.transform, body, names[i], 23, TextAlignmentOptions.MidlineLeft);
                captionLevel.fontStyle = FontStyles.Bold;
                Place(captionLevel.rectTransform, 22, 0, 232, 53);
                _buttons[i] = button;
                _locks[i] = Art(button.transform, "Lock", "lock");
                Place(_locks[i].rectTransform, 266, 13, 27, 27);
                _checks[i] = Art(button.transform, "Check", null);
                _checks[i].texture = checkTexture;
                Place(_checks[i].rectTransform, 266, 13, 27, 27);
            }
        }

        private void Refresh()
        {
            _caption.text = _checking ? "Đang tải…" : "Chọn độ khó";
            // Wire keyboard/controller navigation only to actions available in this dialog.
            Button previous = _close;
            for (int i = 0; i < _buttons.Length; i++)
            {
                bool available = _progress.CanSelectDifficulty(_lessonId, i);
                bool completed = available && _progress.IsDifficultyCleared(_lessonId, i);
                var button = _buttons[i];
                button.interactable = !_checking && available;
                _locks[i].gameObject.SetActive(!available);
                _checks[i].gameObject.SetActive(completed);
                Color fill = completed ? CompletedFill : available ? Gold : Lilac;
                button.transform.Find("Fill").GetComponent<Image>().color = fill;
                button.transform.Find("Top highlight").GetComponent<Image>().color = Color.Lerp(fill, Color.white, .6f);
                button.GetComponent<Shadow>().effectColor = completed ? Plum : GoldDepth;
                button.GetComponentInChildren<TMP_Text>().color = completed ? Color.white : Ink;
                if (!button.interactable) continue;
                Link(previous, button);
                previous = button;
            }
            Link(previous, _close);
        }

        private static void Link(Button above, Button below)
        {
            var from = above.navigation;
            from.mode = Navigation.Mode.Explicit;
            from.selectOnDown = below;
            above.navigation = from;
            var to = below.navigation;
            to.mode = Navigation.Mode.Explicit;
            to.selectOnUp = above;
            below.navigation = to;
        }

        private static void Place(RectTransform rect, float left, float top, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(left, -top);
            rect.sizeDelta = new Vector2(width, height);
        }

        private void FitToDisplay()
        {
            float canvasScale = Mathf.Max(.01f, _canvas.scaleFactor);
            float density = UnityEngine.Device.Application.isMobilePlatform && UnityEngine.Device.Screen.dpi > 0
                ? UnityEngine.Device.Screen.dpi / 160f : Mathf.Max(1, canvasScale);
            float scale = density / canvasScale;
            if (_mobileModalRoot)
            {
                Vector2 safe = FitMobileModal((RectTransform)transform, _mobileModalRoot);
                Vector2 design = _layout.portraitSize;
                scale = Mathf.Min(scale, safe.x / design.x, safe.y / design.y);
            }
            if (Mathf.Approximately(_layout.maximumScale, scale)) return;
            _layout.maximumScale = scale;
            _layout.Refresh(true);
        }

        private void Update()
        {
            FitToDisplay();
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) Finish(null);
        }

        private void Finish(int? level)
        {
            if (!_choice.TrySetResult(level)) return;
            ClosePicker();
        }

        private void ClosePicker()
        {
            if (_previousSelection && _previousSelection.activeInHierarchy)
                EventSystem.current?.SetSelectedGameObject(_previousSelection);
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private void OnDisable()
        {
            if (_progress != null) _progress.Changed -= Refresh;
            _choice.TrySetResult(null);
        }
    }
}
