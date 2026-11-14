using System;
using System.Linq;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class ExtraPracticeScreen : MonoBehaviour
    {
        private ApplicationServices _services;
        private TMP_FontAsset _heading, _body;
        private Action _back;
        private Func<PracticeExercise, string, Task> _start;
        private RectTransform _panel, _content;
        private TMP_Text _status;
        private Button _recommend;
        private PracticeExercise[] _exercises = Array.Empty<PracticeExercise>();
        private string _recommendedId, _recommendationId;
        private Guid _requestId;
        private bool _busy;

        internal static ExtraPracticeScreen Create(Transform parent, ApplicationServices services,
            TMP_FontAsset heading, TMP_FontAsset body, Action back,
            Func<PracticeExercise, string, Task> start)
        {
            var host = Rect(parent, "Extra practice");
            Fill(host);
            var screen = host.gameObject.AddComponent<ExtraPracticeScreen>();
            screen._services = services;
            screen._heading = heading;
            screen._body = body;
            screen._back = back;
            screen._start = start;
            screen.Build();
            _ = screen.LoadAsync();
            return screen;
        }

        private void Build()
        {
            gameObject.AddComponent<Image>().color = new Color32(145, 145, 255, 255);
            _panel = Outline(transform, "Practice panel", Lilac, Ink, 3, radius: 28).rectTransform;
            _panel.anchorMin = new Vector2(.06f, .06f);
            _panel.anchorMax = new Vector2(.94f, .94f);
            _panel.offsetMin = _panel.offsetMax = Vector2.zero;

            var title = Text(_panel, _heading, "Bài luyện bổ trợ", 32);
            Place(title.rectTransform, .06f, .86f, .88f, .10f);
            var back = Action(_panel, "Back to map", Pale, Close);
            Place((RectTransform)back.transform, .05f, .77f, .22f, .08f);
            var backText = Text(back.transform, _body, "Về bản đồ", 18);
            Fill(backText.rectTransform);
            _recommend = Action(_panel, "Get recommendation", Gold, Recommend);
            Place((RectTransform)_recommend.transform, .32f, .77f, .63f, .08f);
            var recommendText = Text(_recommend.transform, _body, "Xem đề xuất cho tôi", 18);
            Fill(recommendText.rectTransform);
            _status = Text(_panel, _body, "Đang tải bài luyện…", 17);
            Place(_status.rectTransform, .05f, .67f, .90f, .08f);

            var viewport = Rect(_panel, "Exercise list");
            Place(viewport, .05f, .05f, .90f, .60f);
            viewport.gameObject.AddComponent<RectMask2D>();
            var image = viewport.gameObject.AddComponent<Image>();
            image.color = Color.clear;
            image.raycastTarget = true;
            _content = Rect(viewport, "Exercises");
            _content.anchorMin = new Vector2(0, 1);
            _content.anchorMax = Vector2.one;
            _content.pivot = new Vector2(.5f, 1);
            _content.offsetMin = _content.offsetMax = Vector2.zero;
            var layout = _content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 10;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            _content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.content = _content;
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
        }

        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = new Vector2(x, y);
            rect.anchorMax = new Vector2(x + width, y + height);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private async Task LoadAsync()
        {
            try
            {
                _recommend.gameObject.SetActive(_services.Account.FeatureEnabled("adaptive"));
                _exercises = await _services.Account.LoadPracticeExercisesAsync(null, destroyCancellationToken);
                if (!this) return;
                RenderExercises();
                _status.text = _exercises.Length == 0 ? "Chưa có bài luyện được mở." :
                    "Chọn một bài hoặc xem đề xuất dựa trên lịch sử đã lưu.";
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (this) _status.text = error is GameServiceException service ? service.Message :
                    "Chưa tải được bài luyện. Hãy mở lại màn này để thử lại.";
            }
        }

        private void RenderExercises()
        {
            foreach (Transform child in _content) Destroy(child.gameObject);
            foreach (var exercise in _exercises)
            {
                var item = exercise;
                bool supported = item.LessonId == "bubble" && item.Input is { Length: >= 2 and <= 8 };
                var button = Action(_content, "Exercise " + item.Id, Pale, () => StartExercise(item));
                button.interactable = supported;
                button.gameObject.AddComponent<LayoutElement>().preferredHeight = 86;
                string label = item.Title + "  ·  " + item.Difficulty + "\n" + item.Description;
                if (_recommendedId == item.Id) label = "★ Đề xuất: " + label;
                if (!supported) label += "\nBài này chưa hỗ trợ trên Unity.";
                var text = Text(button.transform, _body, label, 16, TextAlignmentOptions.Left, localize: false);
                Fill(text.rectTransform, 12);
            }
        }

        private async void Recommend()
        {
            if (_busy || _services.Account?.IsSignedIn != true || !_services.Account.FeatureEnabled("adaptive")) return;
            _busy = true;
            _recommend.interactable = false;
            _status.text = "Đang đồng bộ nhật ký và lấy đề xuất…";
            if (_requestId == Guid.Empty) _requestId = Guid.NewGuid();
            try
            {
                var result = await _services.Account.RecommendPracticeAsync(_requestId, null, destroyCancellationToken);
                if (!this) return;
                _requestId = Guid.Empty;
                _recommendedId = result.Status == "ready" ? result.ExerciseId : null;
                if (_recommendedId != null && !_exercises.Any(exercise => exercise.Id == _recommendedId))
                    throw new GameServiceException("Bài được đề xuất không còn trong danh sách luyện tập.");
                _recommendationId = _recommendedId == null ? null : result.Id;
                _status.text = _recommendedId == null ? "AI chưa sẵn sàng. Bạn có thể tự chọn bài bên dưới." :
                    result.ReasonCode == "experimental_target_correctness"
                        ? "AI thử nghiệm đã chọn bài. Độ phù hợp chưa được đánh giá."
                        : "Đã chọn bài luyện từ lịch sử của bạn.";
                RenderExercises();
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (this) _status.text = error is GameServiceException service ? service.Message :
                    "Chưa lấy được đề xuất. Hãy thử lại.";
            }
            finally
            {
                if (this) { _busy = false; _recommend.interactable = true; }
            }
        }

        private async void StartExercise(PracticeExercise exercise)
        {
            if (_busy || exercise.LessonId != "bubble") return;
            _busy = true;
            try { await _start(exercise, exercise.Id == _recommendedId ? _recommendationId : null); }
            catch (Exception error)
            {
                if (this) _status.text = error is GameServiceException service ? service.Message :
                    "Chưa mở được bài luyện. Hãy thử lại.";
            }
            finally { if (this) _busy = false; }
        }

        private void Close() => _back();
    }
}
