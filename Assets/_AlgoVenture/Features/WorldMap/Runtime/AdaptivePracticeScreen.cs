using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static AlgoVenture.UI.ProfileUi;
using static AlgoVenture.Features.WorldMap.MapBranchView;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class AdaptivePracticeScreen : MonoBehaviour
    {
        private ApplicationServices _services;
        private TMP_FontAsset _heading, _body;
        private Action _close;
        private Func<PracticeExercise, string, Task> _open;
        private Func<Task> _minigame;
        private RectTransform _host, _stage, _panel, _viewport, _content, _scrollTrack;
        private TMP_Text _status, _intro, _knowledge, _recommendationText;
        private Button _recommend, _refresh, _playRecommendation, _playMinigame;
        private ScrollRect _scroll;
        private PracticeExercise[] _exercises = Array.Empty<PracticeExercise>();
        private PracticeRecommendation _recommendation;
        private KnowledgeState _state;
        private CancellationTokenSource _request;
        private Guid _pendingRequestId;
        private string _owner;
        private bool _busy;
        private bool _knowledgeUnavailable;
        private Vector2 _size;
        private float _contentWidth;
        private bool English => GameLanguage.IsEnglish;
        private string T(string vi, string en) => English ? en : vi;
        private static string Percent(double? value) => value.HasValue ? $"{value.Value * 100:0}%" : "—";

        internal static AdaptivePracticeScreen Create(Transform parent, ApplicationServices services,
            TMP_FontAsset heading, TMP_FontAsset body, Action close, Func<PracticeExercise, string, Task> open, Func<Task> minigame)
        {
            var host = Rect(parent, "Adaptive practice");
            Fill(host);
            var view = host.gameObject.AddComponent<AdaptivePracticeScreen>();
            view._host = host; view._services = services; view._heading = heading; view._body = body;
            view._close = close; view._open = open; view._minigame = minigame;
            view.Build();
            view.Layout();
            _ = view.LoadAsync();
            return view;
        }

        private void Build()
        {
            gameObject.AddComponent<Image>().color = new Color32(34, 23, 59, 220);
            _stage = Rect(transform, "Practice stage");
            _panel = Outline(_stage, "Practice panel", Lilac, Ink, 3, radius: 24).rectTransform;
            var title = Label(_panel, "Practice title", T("Bài luyện bổ trợ", "Extra practice"), 27);
            title.fontStyle = FontStyles.Bold;
            var close = Button(_panel, "Close practice", T("Đóng", "Close"), Pale, () => _close());
            _intro = Label(_panel, "Practice purpose", T(
                "Bubble Sort · AI chọn bài có khả năng trả lời đúng gần 70% ở bước đổi chỗ đầu tiên.",
                "Bubble Sort · AI targets a 70% chance of answering the first swap correctly."), 16);
            _status = Label(_panel, "Practice status", "", 15);
            _refresh = Button(_panel, "Refresh practice", T("Tải lại", "Refresh"), Pale, () => _ = LoadAsync());
            _recommend = Button(_panel, "Request AI practice", T("Đề xuất cho tôi", "Recommend for me"), Gold, () => _ = RecommendAsync());
            _viewport = Rect(_panel, "Practice viewport");
            _viewport.gameObject.AddComponent<RectMask2D>();
            _viewport.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0);
            _content = Rect(_viewport, "Practice content");
            _scroll = _viewport.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = _viewport; _scroll.content = _content; _scroll.horizontal = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped; _scroll.scrollSensitivity = 30;
            var track = Surface(_panel, "Practice scrollbar", new Color32(193, 173, 216, 255), radius: 4);
            _scrollTrack = track.rectTransform; track.raycastTarget = true;
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            var handle = Surface(track.transform, "Scroll handle", Plum, radius: 4);
            handle.raycastTarget = true; Fill(handle.rectTransform);
            scrollbar.handleRect = handle.rectTransform; scrollbar.targetGraphic = handle;
            _scroll.verticalScrollbar = scrollbar; _scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            _knowledge = Label(_content, "Knowledge summary", "", 15);
            _playMinigame = Button(_content, "Play Bubble minigame", T("Chơi minigame Bubble", "Play Bubble minigame"), Pale,
                () => _ = OpenMinigameAsync());
            _recommendationText = Label(_content, "AI recommendation", "", 17);
            _playRecommendation = Button(_content, "Play AI recommendation", T("Chơi bài AI chọn", "Play recommended exercise"), Gold,
                () => _ = OpenAsync(AdaptivePractice.Resolve(_recommendation, _exercises), _recommendation?.Id));
            // Header placement is refreshed with the same responsive coordinate system as the cards.
            title.gameObject.name = "Practice title"; close.gameObject.name = "Close practice";
        }

        private TMP_Text Label(Transform parent, string name, string text, float size)
        {
            var label = Text(parent, _body, text, size, TextAlignmentOptions.MidlineLeft, localize: false);
            label.name = name; label.richText = false; label.enableAutoSizing = false;
            label.overflowMode = TextOverflowModes.Overflow;
            return label;
        }

        private Button Button(Transform parent, string name, string title, Color color, Action action)
        {
            var button = ProfileUi.Action(parent, name, color, action);
            var text = Text(button.transform, _heading, title, 16, localize: false);
            text.enableAutoSizing = true; text.fontSizeMin = 12; text.fontSizeMax = 16;
            Fill(text.rectTransform, 4);
            return button;
        }

        private void Update()
        {
            if (_host.rect.size != _size) Layout();
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) _close();
            if (_owner != null && _services.Account?.AccountId != _owner)
            {
                _request?.Cancel(); _owner = null; _exercises = Array.Empty<PracticeExercise>();
                _recommendation = null; _state = null; _pendingRequestId = Guid.Empty;
                _status.text = T("Phiên đăng nhập đã thay đổi. Hãy mở lại bài luyện.", "Your session changed. Reopen practice.");
                Render();
            }
        }

        private void Layout()
        {
            _size = _host.rect.size;
            if (_size.x <= 0 || _size.y <= 0) return;
            bool compact = _size.x / _size.y < .85f;
            float scale = Mathf.Min(_size.x / (compact ? 390 : 900), _size.y / 420);
            var view = _size / scale;
            Box(_stage, 0, 0, view.x, view.y); _stage.localScale = Vector3.one * scale;
            float width = Mathf.Min(920, view.x - 20), height = view.y - 20;
            Box(_panel, (view.x - width) / 2, 10, width, height);
            Box((RectTransform)_panel.Find("Practice title"), 16, 12, width - 104, 40);
            Box((RectTransform)_panel.Find("Close practice"), width - 82, 14, 66, 36);
            float introHeight = compact ? 68 : 44;
            Box(_intro.rectTransform, 16, 56, width - 32, introHeight);
            float actionsY = 62 + introHeight;
            Box((RectTransform)_recommend.transform, 16, actionsY, width - 128, 42);
            Box((RectTransform)_refresh.transform, width - 100, actionsY, 84, 42);
            Box(_status.rectTransform, 16, actionsY + 48, width - 32, 58);
            float listY = actionsY + 111;
            Box(_viewport, 12, listY, width - 36, Mathf.Max(90, height - listY - 12));
            Box(_scrollTrack, width - 19, listY, 7, Mathf.Max(90, height - listY - 12));
            _contentWidth = width - 42;
            Render();
        }

        private void Render()
        {
            if (_contentWidth <= 0) return;
            foreach (Transform child in _content)
                if (child.name.StartsWith("Practice card", StringComparison.Ordinal))
                { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            float y = 0;
            var selected = AdaptivePractice.Resolve(_recommendation, _exercises);
            bool ready = selected != null;
            _recommendationText.gameObject.SetActive(ready);
            _playRecommendation.gameObject.SetActive(ready);
            if (ready)
            {
                bool experimental = _recommendation.Experimental || !_recommendation.QualityValidated || _recommendation.ReasonCode == "experimental_target_correctness";
                string title = experimental ? T("AI thử nghiệm", "Experimental AI") : T("AI đề xuất", "AI recommendation");
                _recommendationText.text = T(
                    $"{title}: {selected.Title}\nXác suất đúng bước đổi chỗ đầu tiên: {Percent(_recommendation.PredictedCorrectness)}. Mục tiêu chọn bài: 70%.",
                    $"{title}: {selected.Title}\nChance of a correct first swap: {Percent(_recommendation.PredictedCorrectness)}. Selection target: 70%.");
                if (_recommendation.HistorySkipped > 0)
                    _recommendationText.text += T($"\nĐã dùng {_recommendation.HistoryUsed} lượt; bỏ qua {_recommendation.HistorySkipped} lượt ngoài phạm vi model.",
                        $"\nUsed {_recommendation.HistoryUsed} responses; skipped {_recommendation.HistorySkipped} outside model coverage.");
                if (!_recommendation.QualityValidated)
                    _recommendationText.text += T("\nChất lượng đề xuất đang được đánh giá; bạn có thể tự chọn bài khác.",
                        "\nRecommendation quality is still being evaluated; you can choose another exercise.");
                float textHeight = _recommendationText.GetPreferredValues(_recommendationText.text, _contentWidth - 12, 0).y + 18;
                Box(_recommendationText.rectTransform, 6, y, _contentWidth - 12, textHeight); y += textHeight + 6;
                Box((RectTransform)_playRecommendation.transform, 6, y, _contentWidth - 12, 42); y += 60;
            }
            RenderKnowledge(ref y);
            foreach (var exercise in _exercises.Where(AdaptivePractice.IsPlayable))
            {
                var card = Outline(_content, "Practice card " + exercise.Id, Color.white, Plum, 2, radius: 16).rectTransform;
                string detail = exercise.Title + "\n" + string.Join(", ", exercise.Input);
                var label = Label(card, "Exercise", detail, 17);
                label.fontStyle = FontStyles.Normal;
                var play = Button(card, "Play " + exercise.Id, T("Tự luyện bài này", "Practice this exercise"), Pale,
                    () => _ = OpenAsync(exercise, null));
                play.interactable = !_busy;
                float textHeight = Mathf.Max(50, label.GetPreferredValues(detail, _contentWidth - 32, 0).y + 12);
                Box(card, 2, y, _contentWidth - 4, textHeight + 64);
                Box(label.rectTransform, 12, 6, _contentWidth - 32, textHeight);
                Box((RectTransform)play.transform, 12, textHeight + 10, _contentWidth - 32, 40);
                y += textHeight + 78;
            }
            Box(_content, 0, 0, _contentWidth, Mathf.Max(y + 8, _viewport.rect.height));
            _scrollTrack.gameObject.SetActive(y + 8 > _viewport.rect.height);
            bool signedIn = _owner != null && _services.Account?.AccountId == _owner && _services.Account.IsSignedIn;
            _recommend.interactable = !_busy && signedIn && _exercises.Any(AdaptivePractice.IsPlayable) && _services.Account.FeatureEnabled("adaptive");
            _refresh.interactable = !_busy;
            _playRecommendation.interactable = !_busy && signedIn;
        }

        private void RenderKnowledge(ref float y)
        {
            var kc = _state?.KnowledgeComponents?.FirstOrDefault(row => row.KcId == "bubble.next_swap.v1");
            string observed = _knowledgeUnavailable || _state == null ? T("Chưa tải được thống kê học tập. Danh sách bài luyện vẫn sử dụng được.",
                "Learning statistics are unavailable. You can still use the exercise list.") : kc?.ObservationCount > 0 ? T(
                $"Minigame và bài bổ trợ: {kc.CorrectCount}/{kc.ObservationCount} câu trả lời đầu tiên đúng ({Percent(kc.ObservedCorrectnessRate)}).",
                $"Minigame and extra practice: {kc.CorrectCount}/{kc.ObservationCount} first responses correct ({Percent(kc.ObservedCorrectnessRate)}).")
                : T("Chưa có lịch sử minigame phù hợp. Chơi minigame Bubble rồi quay lại để nhận đề xuất.",
                    "No matching minigame history yet. Play the Bubble minigame, then return for a recommendation.");
            string predicted = kc?.PredictedCorrectnessMean.HasValue == true ? T(
                $"Ước lượng trên {kc.ReferenceExerciseCount} bài tham chiếu: {Percent(kc.PredictedCorrectnessMean)}. Đây là dự đoán thử nghiệm, chưa phải mức thành thạo.",
                $"Estimate over {kc.ReferenceExerciseCount} reference exercises: {Percent(kc.PredictedCorrectnessMean)}. This experimental estimate is not a mastery score.") : "";
            _knowledge.text = observed + (predicted.Length > 0 ? "\n" + predicted : "");
            if (_state != null && _state.ObservationCount > 0 && _state.ModelObservationCount == 0)
                _knowledge.text += T("\nAI cần lịch sử minigame Bubble; kết quả bài bổ trợ không thay thế lịch sử này.",
                    "\nAI needs Bubble minigame history; extra-practice results do not replace it.");
            float knowledgeHeight = Mathf.Max(60, _knowledge.GetPreferredValues(_knowledge.text, _contentWidth - 12, 0).y + 18);
            Box(_knowledge.rectTransform, 6, y, _contentWidth - 12, knowledgeHeight); y += knowledgeHeight + 8;
            Box((RectTransform)_playMinigame.transform, 6, y, _contentWidth - 12, 42); y += 58;
            _playMinigame.interactable = !_busy && _owner != null && _services.Account?.AccountId == _owner && _services.Account.IsSignedIn;
        }

        private CancellationToken BeginRequest()
        {
            _request?.Cancel(); _request?.Dispose();
            _request = new CancellationTokenSource(); _busy = true;
            return _request.Token;
        }

        private bool Current(CancellationToken token) => this && !token.IsCancellationRequested &&
            _services.Account?.IsSignedIn == true && _services.Account.AccountId == _owner && !_services.AccessRevoked;

        private bool Available()
        {
            var account = _services.Account;
            if (account?.IsSignedIn != true)
            { _status.text = T("Hãy đăng nhập để luyện tập và nhận đề xuất cá nhân.", "Sign in for practice and personal recommendations."); return false; }
            if (!account.FeatureEnabled("practice") || account.Settings.Maintenance)
            { _status.text = T("Bài luyện hiện chưa khả dụng.", "Practice is currently unavailable."); return false; }
            return true;
        }

        private async Task LoadAsync()
        {
            if (_busy || !Available()) return;
            var token = BeginRequest(); _owner = _services.Account.AccountId;
            _status.text = T("Đang tải bài luyện…", "Loading exercises…"); Render();
            try
            {
                await _services.Account.RefreshLessonRulesAsync(_services.Progress, token);
                var exercises = await _services.Account.LoadPracticeExercisesAsync(null, token);
                if (!Current(token)) return;
                _exercises = exercises; _recommendation = null;
                _status.text = _exercises.Any(AdaptivePractice.IsPlayable)
                    ? T("Bạn có thể tự chọn bài hoặc nhận đề xuất AI.", "Choose an exercise or request an AI recommendation.")
                    : T("Chưa có bài luyện Bubble phù hợp đang mở.", "No eligible Bubble exercises are available.");
                await LoadKnowledgeAsync(token);
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException error) { if (this) _status.text = error.Message; }
            catch (Exception error) { Debug.LogException(error); if (this) _status.text = T("Chưa tải được bài luyện. Hãy thử lại.", "Could not load exercises. Try again."); }
            finally { if (this) { _busy = false; Render(); } }
        }

        private async Task LoadKnowledgeAsync(CancellationToken token)
        {
            if (_services.Account is not IKnowledgeState knowledge) return;
            try
            {
                var state = await knowledge.LoadKnowledgeStateAsync(token);
                if (Current(token)) { _state = state; _knowledgeUnavailable = false; }
            }
            catch (GameServiceException) { if (Current(token)) { _state = null; _knowledgeUnavailable = true; } }
        }

        private async Task RecommendAsync()
        {
            if (_busy || !Available() || !_services.Account.FeatureEnabled("adaptive")) return;
            var token = BeginRequest(); _recommendation = null;
            if (_pendingRequestId == Guid.Empty) _pendingRequestId = Guid.NewGuid();
            _status.text = T("Đang tìm bài phù hợp…", "Finding a suitable exercise…"); Render();
            try
            {
                var result = await _services.Account.RecommendPracticeAsync(_pendingRequestId, null, token);
                if (!Current(token)) return;
                _pendingRequestId = Guid.Empty;
                if (result.Status == "ready" && AdaptivePractice.Resolve(result, _exercises) == null)
                    throw new GameServiceException(T("Đề xuất không khớp danh sách bài hiện tại. Hãy tải lại.", "The recommendation does not match this catalog. Refresh the list."));
                _recommendation = result;
                _status.text = result.Status switch
                {
                    "ready" => T("Đã có bài đề xuất. Bạn vẫn có thể tự chọn bài khác.", "Recommendation ready. You can still choose another exercise."),
                    "insufficient_history" => T("Chưa đủ lịch sử minigame. Hãy chơi minigame Bubble rồi thử lại.", "Not enough minigame history. Play the Bubble minigame, then try again."),
                    "model_not_ready" => T("Model chưa hỗ trợ dữ liệu này. Bạn vẫn có thể tự luyện.", "The model is not ready for this data. Manual practice is available."),
                    _ => T("AI tạm thời chưa khả dụng. Hãy thử lại hoặc tự chọn bài.", "AI is temporarily unavailable. Retry or choose an exercise.")
                };
                await LoadKnowledgeAsync(token);
                _scroll.verticalNormalizedPosition = 1;
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException error) { if (this) _status.text = error.Message; }
            catch (Exception error) { Debug.LogException(error); if (this) _status.text = T("Chưa nhận được đề xuất. Hãy thử lại.", "Could not get a recommendation. Try again."); }
            finally { if (this) { _busy = false; Render(); } }
        }

        private async Task OpenAsync(PracticeExercise exercise, string recommendationId)
        {
            if (_busy || !AdaptivePractice.IsPlayable(exercise) || !Available()) return;
            var token = BeginRequest(); _status.text = T("Đang mở bài luyện…", "Opening exercise…"); Render();
            try
            {
                await _services.Account.RefreshLessonRulesAsync(_services.Progress, token);
                var current = await _services.Account.LoadPracticeExercisesAsync(null, token);
                if (!Current(token)) return;
                var fresh = current.SingleOrDefault(row => row.Id == exercise.Id);
                if (!AdaptivePractice.IsPlayable(fresh) || fresh.Version != exercise.Version || !fresh.Input.SequenceEqual(exercise.Input))
                    throw new GameServiceException(T("Bài luyện đã thay đổi. Hãy tải lại danh sách.", "The exercise changed. Refresh the list."));
                if (recommendationId != null && AdaptivePractice.Resolve(_recommendation, current)?.Id != fresh.Id)
                    throw new GameServiceException(T("Đề xuất không còn hợp lệ. Hãy nhận đề xuất mới.", "This recommendation is no longer valid. Request a new one."));
                _services.Audio.PlayTap();
                await _open(fresh, recommendationId);
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException error) { if (this) _status.text = error.Message; }
            catch (Exception error) { Debug.LogException(error); if (this) _status.text = T("Chưa mở được bài luyện. Hãy thử lại.", "Could not open the exercise. Try again."); }
            finally { if (this) { _busy = false; Render(); } }
        }

        private async Task OpenMinigameAsync()
        {
            if (_busy || !Available()) return;
            var token = BeginRequest(); Render();
            try
            {
                await _services.Account.RefreshLessonRulesAsync(_services.Progress, token);
                if (Current(token)) await _minigame();
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException error) { if (this) _status.text = error.Message; }
            catch (Exception error) { Debug.LogException(error); if (this) _status.text = T("Chưa mở được minigame. Hãy thử lại.", "Could not open the minigame. Try again."); }
            finally { if (this) { _busy = false; Render(); } }
        }

        private void OnDestroy() { _request?.Cancel(); _request?.Dispose(); }
    }
}
