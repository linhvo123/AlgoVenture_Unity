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
        // Dùng cùng hình dáng với ô hình thoi của bài đã hoàn thành trên bản đồ.
        private static readonly Color32 CompletedFill = new(137, 102, 197, 255);
        private static readonly Color32 GoldDepth = new(174, 130, 39, 255);
        private readonly TaskCompletionSource<int?> _choice = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Button[] _buttons;
        private RawImage[] _locks;
        private RawImage[] _checks;
        private LessonStars[] _stars;
        private Button _close;
        private Canvas _canvas;
        private Canvas _mobileModalRoot;
        private CanvasGroup _panelReveal;
        private float _openedAt;
        private ReferenceStage _layout;
        private GameObject _previousSelection;
        private ProgressService _progress;
        private string _lessonId;

        public static Task<int?> ChooseAsync(Transform parent, ProgressService progress, string lessonId,
            TMP_FontAsset heading, TMP_FontAsset body)
        {
            int count = progress.MapDifficultyCount(lessonId);
            if (count == 0) return Task.FromResult<int?>(null);
            var root = Rect(parent, "Challenge difficulty");
            Fill(root);
            root.gameObject.AddComponent<Image>().color = new Color32(34, 23, 59, 166);
            var picker = root.gameObject.AddComponent<ChallengeDifficultyPicker>();
            picker._mobileModalRoot = AddMobileModalCanvas(root);
            picker._progress = progress;
            picker._lessonId = lessonId;
            picker._previousSelection = EventSystem.current?.currentSelectedGameObject;
            picker.Build(heading, body, count);
            progress.Changed += picker.Refresh;
            picker.Refresh();
            picker.FocusAvailableAction();
            return picker._choice.Task;
        }

        private void FocusAvailableAction()
        {
            foreach (var button in _buttons)
                if (button.interactable) { button.Select(); return; }
            _close.Select();
        }

        private void Build(TMP_FontAsset heading, TMP_FontAsset body, int count)
        {
            _buttons = new Button[count];
            _locks = new RawImage[count];
            _checks = new RawImage[count];
            _stars = new LessonStars[count];
            var stage = Rect(transform, "Difficulty panel");
            _canvas = GetComponentInParent<Canvas>().rootCanvas;
            _layout = stage.gameObject.AddComponent<ReferenceStage>();
            _layout.landscapeSize = _layout.portraitSize = new Vector2(472, 202 + (count - 1) * 76);
            FitToDisplay();
            var content = Rect(stage, "Difficulty content");
            Fill(content);
            _panelReveal = content.gameObject.AddComponent<CanvasGroup>();
            _openedAt = Time.unscaledTime;
            AnimateOpening(0);
            var card = Outline(content, "Panel", Pale, Ink, 3, radius: 24, highlight: 3);
            Depth(card, Plum, 5);
            Fill(card.rectTransform, 8);

            var header = Outline(content, "Difficulty header", Lilac, Plum, 2, radius: 17, highlight: 3);
            Place(header.rectTransform, 24, 23, 424, 67);
            var caption = Text(content, heading, "Chọn độ khó", 29, TextAlignmentOptions.MidlineLeft);
            caption.enableAutoSizing = true;
            caption.fontSizeMin = 24;
            caption.fontSizeMax = 29;
            caption.textWrappingMode = TextWrappingModes.NoWrap;
            Place(caption.rectTransform, 44, 24, 232, 65);

            var fox = Rect(content, "Difficulty fox").gameObject.AddComponent<Image>();
            fox.sprite = Resources.Load<Sprite>("LessonResults/fox-three-stars");
            fox.preserveAspect = true;
            fox.raycastTarget = false;
            Place(fox.rectTransform, 281, 12, 78, 85);

            _close = LessonIconButton.Create(content, "Close difficulty", "icon-close", () => Finish(null));
            Place((RectTransform)_close.transform, 387, 32, 47, 47);
            LessonIconButton.FitArtwork(_close, 47);

            string[] names = { "Dễ", "Thường", "Khó" };
            var checkTexture = Resources.Load<Texture2D>("Search/check");
            for (int i = 0; i < count; i++)
            {
                int level = i;
                var button = Action(content, "Difficulty " + i, Gold, () =>
                {
                    if (_progress.CanSelectDifficulty(_lessonId, level)) Finish(level);
                });
                Place((RectTransform)button.transform, 24, 105 + i * 76, 424, 62);
                var captionLevel = Text(button.transform, body, names[i], 25, TextAlignmentOptions.MidlineLeft);
                captionLevel.fontStyle = FontStyles.Bold;
                Place(captionLevel.rectTransform, 20, 0, 202, 62);
                _buttons[i] = button;
                var ratingSurface = Surface(button.transform, "Rating background", new Color32(43, 28, 68, 42));
                ratingSurface.raycastTarget = false;
                Place(ratingSurface.rectTransform, 225, 11, 143, 39);
                _stars[i] = new LessonStars(button.transform, "Difficulty stars", 5);
                Place(_stars[i].Rect, 235, 15, 123, 31);
                _locks[i] = Art(button.transform, "Lock", "lock");
                Place(_locks[i].rectTransform, 380, 17, 28, 28);
                _checks[i] = Art(button.transform, "Check", null);
                _checks[i].texture = checkTexture;
                Place(_checks[i].rectTransform, 380, 17, 28, 28);
            }
        }

        private void Refresh()
        {
            // Chỉ gắn điều hướng bàn phím và tay cầm cho thao tác có trong hộp thoại này.
            Button previous = _close;
            for (int i = 0; i < _buttons.Length; i++)
            {
                bool available = _progress.CanSelectDifficulty(_lessonId, i);
                bool completed = available && _progress.IsDifficultyCleared(_lessonId, i);
                var button = _buttons[i];
                button.interactable = available;
                _locks[i].gameObject.SetActive(!available);
                _checks[i].gameObject.SetActive(completed);
                _stars[i].Set(available ? _progress.MapBestStars(_lessonId, i) : 0);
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
            if (_panelReveal.alpha < 1) AnimateOpening(Mathf.Clamp01((Time.unscaledTime - _openedAt) / .19f));
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) Finish(null);
        }

        private void AnimateOpening(float progress)
        {
            _panelReveal.alpha = Mathf.SmoothStep(0, 1, progress);
            _panelReveal.transform.localScale = Vector3.one * Mathf.Lerp(.94f, 1, _panelReveal.alpha);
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
