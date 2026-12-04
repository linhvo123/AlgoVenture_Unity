using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using static AlgoVenture.UI.ProfileUi;
using static AlgoVenture.Features.WorldMap.ClassroomView;
using static AlgoVenture.Features.WorldMap.WorldMapDialog;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class AdaptivePracticeScreen : MonoBehaviour
    {
        private ApplicationServices _services;
        private TMP_FontAsset _heading, _body;
        private Action _close;
        private Func<PracticeExercise, string, Task> _open;
        private Func<Task> _minigame;
        private RectTransform _host, _recommendationCard, _catalog, _exerciseCards;
        private WorldMapDialog _dialog;
        private TMP_Text _status, _knowledge, _recommendationTitle, _recommendationText;
        private UnityEngine.UI.Button _recommend, _refresh, _playRecommendation, _playMinigame;
        private readonly List<UnityEngine.UI.Button> _exerciseButtons = new();
        private PracticeExercise[] _renderedExercises;
        private PracticeExercise[] _exercises = Array.Empty<PracticeExercise>();
        private PracticeRecommendation _recommendation;
        private KnowledgeState _state;
        private CancellationTokenSource _request;
        private Guid _pendingRequestId;
        private string _owner;
        private bool _busy;
        private bool _knowledgeUnavailable;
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
            _dialog = new WorldMapDialog(_host, T("Bài luyện bổ trợ", "Extra practice"), ClassroomSymbol.Spark,
                _heading, "Close practice", _close, 760, 760);
            var content = _dialog.Content;

            var introduction = Plate(content, "AI practice", Paper, Edge, 18);
            Vertical(introduction, 10, 14);
            Label(introduction, _heading, "Bubble Sort", 23, bold: true);
            Label(introduction, _body, T(
                "AI tìm bài mà bạn có khoảng 70% cơ hội chọn đúng cặp số cần đổi chỗ đầu tiên.",
                "AI looks for an exercise where you have about a 70% chance of getting the first swap right."), 16).color = Muted;

            var actions = Rect(introduction, "Practice actions");
            Horizontal(actions, 8).childAlignment = TextAnchor.MiddleLeft;
            _recommend = TextButton(actions, _heading, "Request AI practice", T("Đề xuất cho tôi", "Recommend for me"),
                Gold, () => _ = RecommendAsync());
            Width(_recommend.transform, 208);
            _recommend.interactable = false;
            _refresh = LessonIconButton.Create(actions, "Refresh practice", "icon-replay", () => _ = LoadAsync());
            LessonIconButton.FitArtwork(_refresh, 44);
            Width(_refresh.transform, 44);
            Height(_refresh.transform, 44);
            _status = Label(introduction, _body, "", 15);
            _status.color = Muted;
            SetStatus("");

            _recommendationCard = Plate(content, "AI recommendation", Honey, Edge, 18);
            Vertical(_recommendationCard, 8, 14);
            var recommendationHeader = Rect(_recommendationCard, "Recommendation heading");
            Horizontal(recommendationHeader, 10).childAlignment = TextAnchor.MiddleLeft;
            Badge(recommendationHeader, ClassroomSymbol.Spark, Gold, Ink, 34);
            _recommendationTitle = Label(recommendationHeader, _heading, "", 21, bold: true);
            Flex(_recommendationTitle.transform);
            _recommendationText = Label(_recommendationCard, _body, "", 16);
            _playRecommendation = CardAction(_recommendationCard, "Play AI recommendation",
                T("Chơi bài AI chọn", "Play recommended exercise"), Gold,
                () => _ = OpenAsync(AdaptivePractice.Resolve(_recommendation, _exercises), _recommendation?.Id));
            _recommendationCard.gameObject.SetActive(false);

            var knowledgeCard = Plate(content, "Bubble progress", Paper, Edge, 18);
            Vertical(knowledgeCard, 8, 14);
            var knowledgeHeader = Rect(knowledgeCard, "Progress heading");
            Horizontal(knowledgeHeader, 10).childAlignment = TextAnchor.MiddleLeft;
            Badge(knowledgeHeader, ClassroomSymbol.Trophy, Leaf, Ink, 34);
            Flex(Label(knowledgeHeader, _heading, T("Tiến độ sắp xếp nổi bọt", "Bubble Sort progress"), 21, bold: true).transform);
            _knowledge = Label(knowledgeCard, _body, "", 16);
            _knowledge.color = Muted;
            _playMinigame = CardAction(knowledgeCard, "Play Bubble minigame", T("Chơi sắp xếp nổi bọt", "Play Bubble Sort"),
                Pale, () => _ = OpenMinigameAsync());

            _catalog = Rect(content, "Practice catalog");
            Vertical(_catalog, 10);
            Label(_catalog, _heading, T("Danh sách bài luyện", "Exercises"), 22, bold: true);
            _exerciseCards = Rect(_catalog, "Exercise cards");
            Vertical(_exerciseCards, 10);
            Render();
        }

        private UnityEngine.UI.Button CardAction(Transform parent, string name, string title, Color color, Action action)
        {
            var row = Rect(parent, name + " row");
            Horizontal(row, 0);
            var button = TextButton(row, _heading, name, title, color, action);
            Width(button.transform, 224);
            return button;
        }

        private void SetStatus(string message, bool reveal = false)
        {
            _status.text = message;
            _status.gameObject.SetActive(!string.IsNullOrEmpty(message));
            if (reveal) _dialog.ScrollToTop();
        }

        private void Update()
        {
            Layout();
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) _close();
            if (_owner != null && _services.Account?.AccountId != _owner)
            {
                _request?.Cancel(); _owner = null; _exercises = Array.Empty<PracticeExercise>();
                _recommendation = null; _state = null; _pendingRequestId = Guid.Empty;
                SetStatus(T("Phiên đăng nhập đã thay đổi. Hãy mở lại bài luyện.", "Your session changed. Reopen practice."));
                Render();
            }
        }

        private void Layout() => _dialog.Resize();

        private void Render()
        {
            var selected = AdaptivePractice.Resolve(_recommendation, _exercises);
            bool ready = selected != null;
            _recommendationCard.gameObject.SetActive(ready);
            _playRecommendation.gameObject.SetActive(ready);
            if (ready)
            {
                bool experimental = _recommendation.Experimental || !_recommendation.QualityValidated || _recommendation.ReasonCode == "experimental_target_correctness";
                _recommendationTitle.text = experimental ? T("AI thử nghiệm", "Experimental AI") : T("AI đề xuất", "AI recommendation");
                _recommendationText.text = T(
                    $"{selected.Title}\nXác suất đúng bước đổi chỗ đầu tiên: {Percent(_recommendation.PredictedCorrectness)}. Mục tiêu chọn bài: 70%.",
                    $"{selected.Title}\nChance of a correct first swap: {Percent(_recommendation.PredictedCorrectness)}. Selection target: 70%.");
                if (_recommendation.HistorySkipped > 0)
                    _recommendationText.text += T($"\nĐã dùng {_recommendation.HistoryUsed} lượt. Bỏ qua {_recommendation.HistorySkipped} lượt ngoài phạm vi mô hình.",
                        $"\nUsed {_recommendation.HistoryUsed} responses; skipped {_recommendation.HistorySkipped} outside model coverage.");
                if (!_recommendation.QualityValidated)
                    _recommendationText.text += T("\nChất lượng đề xuất đang được đánh giá; bạn có thể tự chọn bài khác.",
                        "\nRecommendation quality is still being evaluated; you can choose another exercise.");
            }

            bool signedIn = _owner != null && _services.Account?.AccountId == _owner && _services.Account.IsSignedIn;
            RenderKnowledge();
            RenderExercises();
            _recommend.interactable = !_busy && signedIn && _exerciseButtons.Count > 0 && _services.Account.FeatureEnabled("adaptive");
            _refresh.interactable = !_busy;
            _playRecommendation.interactable = !_busy && signedIn;
            _playMinigame.interactable = !_busy && signedIn;
            foreach (var button in _exerciseButtons) button.interactable = !_busy && signedIn;
        }

        private void RenderExercises()
        {
            if (_renderedExercises == _exercises) return;
            _renderedExercises = _exercises;
            RemoveChildren(_exerciseCards);
            _exerciseButtons.Clear();
            foreach (var exercise in _exercises.Where(AdaptivePractice.IsPlayable))
            {
                var card = Plate(_exerciseCards, "Practice card " + exercise.Id, Color.white, Edge, 16);
                Vertical(card, 8, 14);
                Label(card, _heading, exercise.Title, 19, bold: true);
                var sequence = Plate(card, "Starting sequence", Pale, Tint, 10);
                Vertical(sequence, 0, 8);
                Label(sequence, _body, string.Join(",  ", exercise.Input), 17).color = Plum;
                _exerciseButtons.Add(CardAction(card, "Play " + exercise.Id,
                    T("Tự luyện bài này", "Practice this exercise"), Pale, () => _ = OpenAsync(exercise, null)));
            }
            _catalog.gameObject.SetActive(_exerciseButtons.Count > 0);
        }

        private void RenderKnowledge()
        {
            var kc = _state?.KnowledgeComponents?.FirstOrDefault(row => row.KcId == "bubble.next_swap.v1");
            string observed = _knowledgeUnavailable || _state == null ? T("Chưa tải được thống kê học tập. Danh sách bài luyện vẫn sử dụng được.",
                "Learning statistics are unavailable. You can still use the exercise list.") : kc?.ObservationCount > 0 ? T(
                $"Thử thách và bài bổ trợ: {kc.CorrectCount}/{kc.ObservationCount} câu trả lời đầu tiên đúng ({Percent(kc.ObservedCorrectnessRate)}).",
                $"Minigame and extra practice: {kc.CorrectCount}/{kc.ObservationCount} first responses correct ({Percent(kc.ObservedCorrectnessRate)}).")
                : T("Chưa có lịch sử chơi phù hợp. Chơi bài sắp xếp nổi bọt rồi quay lại để nhận đề xuất.",
                    "No matching minigame history yet. Play the Bubble minigame, then return for a recommendation.");
            string predicted = kc?.PredictedCorrectnessMean.HasValue == true ? T(
                $"Ước lượng trên {kc.ReferenceExerciseCount} bài tham chiếu: {Percent(kc.PredictedCorrectnessMean)}. Đây là dự đoán thử nghiệm, chưa phải mức thành thạo.",
                $"Estimate over {kc.ReferenceExerciseCount} reference exercises: {Percent(kc.PredictedCorrectnessMean)}. This experimental estimate is not a mastery score.") : "";
            _knowledge.text = observed + (predicted.Length > 0 ? "\n" + predicted : "");
            if (_state != null && _state.ObservationCount > 0 && _state.ModelObservationCount == 0)
                _knowledge.text += T("\nAI cần lịch sử chơi thử thách sắp xếp nổi bọt. Kết quả bài bổ trợ được tính riêng.",
                    "\nAI needs Bubble minigame history; extra-practice results do not replace it.");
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
            { SetStatus(T("Hãy đăng nhập để luyện tập và nhận đề xuất cá nhân.", "Sign in for practice and personal recommendations."), reveal: true); return false; }
            if (!account.FeatureEnabled("practice") || account.Settings.Maintenance)
            { SetStatus(T("Bài luyện hiện chưa khả dụng.", "Practice is currently unavailable."), reveal: true); return false; }
            return true;
        }

        private async Task LoadAsync()
        {
            if (_busy || !Available()) return;
            var token = BeginRequest(); _owner = _services.Account.AccountId;
            SetStatus(T("Đang tải bài luyện…", "Loading exercises…")); Render();
            try
            {
                await _services.Account.RefreshLessonRulesAsync(_services.Progress, token);
                var exercises = await _services.Account.LoadPracticeExercisesAsync(null, token);
                if (!Current(token)) return;
                _exercises = exercises; _recommendation = null;
                SetStatus(_exercises.Any(AdaptivePractice.IsPlayable) ? "" : T("Chưa có bài luyện sắp xếp nổi bọt phù hợp.", "No eligible Bubble Sort exercises are available."));
                await LoadKnowledgeAsync(token);
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException error) { if (this) SetStatus(error.Message, reveal: true); }
            catch (Exception error) { Debug.LogException(error); if (this) SetStatus(T("Chưa tải được bài luyện. Hãy thử lại.", "Could not load exercises. Try again."), reveal: true); }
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
            SetStatus(T("Đang tìm bài phù hợp…", "Finding a suitable exercise…")); Render();
            try
            {
                var result = await _services.Account.RecommendPracticeAsync(_pendingRequestId, null, token);
                if (!Current(token)) return;
                _pendingRequestId = Guid.Empty;
                if (result.Status == "ready" && AdaptivePractice.Resolve(result, _exercises) == null)
                    throw new GameServiceException(T("Đề xuất không khớp danh sách bài hiện tại. Hãy tải lại.", "The recommendation does not match this catalog. Refresh the list."));
                _recommendation = result;
                if (result.Status == "ready" && _services.Notifications.ObserveAi(_services.Account.AccountId, result.Id))
                    AiRecommendationToast.Show((RectTransform)transform, _heading, _services.Audio);
                SetStatus(result.Status switch
                {
                    "ready" => "",
                    "insufficient_history" => T("Chưa đủ lịch sử chơi. Hãy chơi bài sắp xếp nổi bọt rồi thử lại.", "Not enough play history. Play Bubble Sort and try again."),
                    "model_not_ready" => T("Mô hình chưa hỗ trợ dữ liệu này. Bạn vẫn có thể tự luyện.", "The model is not ready for this data. Manual practice is available."),
                    _ => T("AI tạm thời chưa khả dụng. Hãy thử lại hoặc tự chọn bài.", "AI is temporarily unavailable. Retry or choose an exercise.")
                });
                await LoadKnowledgeAsync(token);
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException error) { if (this) SetStatus(error.Message, reveal: true); }
            catch (Exception error) { Debug.LogException(error); if (this) SetStatus(T("Chưa nhận được đề xuất. Hãy thử lại.", "Could not get a recommendation. Try again."), reveal: true); }
            finally
            {
                if (this)
                {
                    _busy = false;
                    Render();
                    if (Current(token)) _dialog.ScrollToTop();
                }
            }
        }

        private async Task OpenAsync(PracticeExercise exercise, string recommendationId)
        {
            if (_busy || !AdaptivePractice.IsPlayable(exercise) || !Available()) return;
            var token = BeginRequest(); SetStatus(T("Đang mở bài luyện…", "Opening exercise…")); Render();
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
            catch (GameServiceException error) { if (this) SetStatus(error.Message, reveal: true); }
            catch (Exception error) { Debug.LogException(error); if (this) SetStatus(T("Chưa mở được bài luyện. Hãy thử lại.", "Could not open the exercise. Try again."), reveal: true); }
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
            catch (GameServiceException error) { if (this) SetStatus(error.Message, reveal: true); }
            catch (Exception error) { Debug.LogException(error); if (this) SetStatus(T("Chưa mở được thử thách. Hãy thử lại.", "Could not open the challenge. Try again."), reveal: true); }
            finally { if (this) { _busy = false; Render(); } }
        }

        private void OnDestroy() { _request?.Cancel(); _request?.Dispose(); }
    }
}
