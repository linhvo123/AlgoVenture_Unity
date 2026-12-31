using System;
using System.Collections.Generic;
using AlgoVenture.Core;
using AlgoVenture.UI;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Learning
{
    public sealed class LearningSceneEntry : MonoBehaviour, ISceneEntryPoint
    {
        [SerializeField] private Button backToMap;
        [SerializeField] private TMPro.TMP_Text lessonTitle;
        [SerializeField] private TMPro.TMP_Text lessonMessage;
        [SerializeField] private TMPro.TMP_FontAsset bubbleHeading;
        [SerializeField] private TMPro.TMP_FontAsset bubbleBody;
        [SerializeField] private Sprite bubbleFoxHappy;
        [SerializeField] private Sprite bubbleFoxEncouraging;
        private ApplicationServices _services;
        private ProgressService _progress;
        private RectTransform _lessonContent;
        private LessonResultView _result;
        private FoxLoadingScreen.LessonLoading _lessonLoading;
        private GameObject _clockBanner;
        private float _clockWait;
        private bool _openingNext, _choosingDifficulty;
        private string _unlockLessonId, _unlockAccountId;
        private HashSet<string> _lessonsOpenAtStart, _topicsOpenAtStart;
        public async void Initialize(ApplicationServices services)
        {
            if (_services != null) return;
            _services = services;
            if (services.AccessRevoked) return;
            using var transition = FoxLoadingScreen.JoinLessonTransition();
            _progress = services.Progress;
            _progress.Changed += RefreshResult;
            var request = services.PendingLesson;
            if (request != null)
            {
                try
                {
                    if (!services.CanAccessLesson(request))
                        throw new GameServiceException("Hãy đăng nhập để mở bài này.");
                    if (request.Preview != null)
                    {
                        var previewApi = services.Account as IInstructorPreview;
                        if (previewApi?.CanPreviewAssignments != true)
                            throw new GameServiceException("Chỉ giảng viên được xem thử bài giao.");
                        if (services.Account.Settings.Maintenance)
                            throw new GameServiceException("Game đang bảo trì. Vui lòng quay lại sau.");
                        ShowLessonLoading();
                        var preview = await previewApi.LoadStagePreviewAsync(request.Preview.Assignment.Id,
                            request.LessonId, request.AssignmentStage, destroyCancellationToken);
                        if (!this) return;
                        var isolated = preview.CreateLessonServices(services, request.LessonId, request.Title, request.AssignmentStage);
                        _lessonContent = OpenLesson(isolated, isolated.PendingLesson);
                        CreateBanner("Preview", "XEM THỬ · Không lưu tiến độ hoặc kết quả");
                        return;
                    }
                    if (!services.Progress.LessonPublished(request.LessonId))
                        throw new GameServiceException(LessonRule.MaintenanceNotice);
                    if (request.IsMapLesson && services.Progress.HasServerMapProgress && !services.Progress.HasMapLessonAccess(request.LessonId))
                        throw new GameServiceException("Bài học hiện chưa được mở.");
                    if (request.AssignmentId != null)
                    {
                        var account = services.Account ?? throw new GameServiceException("Hãy đăng nhập để mở bài giao.");
                        ShowLessonLoading();
                        await account.CheckAssignmentLessonAccessAsync(request, destroyCancellationToken);
                        if (!this) return;
                    }
                }
                catch (OperationCanceledException) { return; }
                catch (GameServiceException error)
                {
                    if (this)
                    {
                        if (lessonTitle) lessonTitle.text = request.Title;
                        if (lessonMessage) lessonMessage.text = error.Message;
                        backToMap.onClick.AddListener(Back);
                    }
                    return;
                }
                finally { _lessonLoading?.Hide(); }
            }
            OpenInitialLesson(services, request);
        }

        private void OpenInitialLesson(ApplicationServices services, LessonLaunch request)
        {
            try
            {
                _lessonContent = OpenLesson(services, request);
                _lessonLoading?.Hide();
            }
            catch (Exception error)
            {
                if (error is not GameServiceException) Debug.LogException(error);
                _lessonLoading ??= new FoxLoadingScreen.LessonLoading(transform, Back);
                _lessonLoading.Show(FoxLoadingScreen.LessonMessage);
                _lessonLoading.ShowError(error is GameServiceException ? error.Message : "Chưa tải được lượt chơi.",
                    () => OpenInitialLesson(services, request), Back);
            }
        }

        private void Update()
        {
            // Avoid a flash on quick polls. Only the input-blocking clock checks
            // need an explanation to the learner, not routine access refreshes.
            if (_services?.PendingLesson?.AssignmentRound is not { NeedsTimeCheck: true, Ended: false })
            {
                if (_clockBanner && _clockBanner.activeSelf) _clockBanner.SetActive(false);
                _clockWait = 0;
                return;
            }
            _clockWait += Time.unscaledDeltaTime;
            if (_clockWait < .3f) return;
            if (!_clockBanner) _clockBanner = CreateBanner("Board clock", "Đang kiểm tra thời gian lượt chơi…");
            else if (!_clockBanner.activeSelf) _clockBanner.SetActive(true);
        }

        private GameObject CreateBanner(string title, string message)
        {
            var banner = new GameObject(title + " notice", typeof(RectTransform), typeof(Image));
            banner.transform.SetParent(transform, false);
            var rect = (RectTransform)banner.transform;
            rect.anchorMin = new Vector2(0, 1); rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(.5f, 1); rect.sizeDelta = new Vector2(0, 28);
            banner.GetComponent<Image>().color = new Color(.18f, .12f, .28f, .95f);
            banner.GetComponent<Image>().raycastTarget = false;
            var text = new GameObject(title + " label", typeof(RectTransform), typeof(TMPro.TextMeshProUGUI))
                .GetComponent<TMPro.TextMeshProUGUI>();
            text.transform.SetParent(banner.transform, false);
            text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
            text.font = bubbleBody; text.fontSize = 16; text.alignment = TMPro.TextAlignmentOptions.Center;
            text.text = message;
            LocalizedText.Bind(text);
            text.raycastTarget = false;
            return banner;
        }

        private void ShowLessonLoading()
        {
            _lessonLoading ??= new FoxLoadingScreen.LessonLoading(transform);
            _lessonLoading.Show(FoxLoadingScreen.LessonMessage);
        }

        internal bool IsAssignedChallenge => _services?.PendingLesson?.AssignmentId != null;

        internal void TrackResult(LessonResultView result) => _result = result;

        internal static async void StartDemoChallenge(MonoBehaviour lesson, int defaultLevel, Action<int> start)
        {
            var entry = lesson.GetComponentInParent<LearningSceneEntry>();
            if (entry && entry.StartProgressionChallenge()) return;
            if (!entry || entry._services?.CurrentMapLesson is not { Mode: LearningMode.Demo, DifficultyLevel: null } request)
            {
                start(defaultLevel);
                return;
            }
            if (entry._choosingDifficulty) return;
            entry._choosingDifficulty = true;
            try
            {
                var progress = entry._services.Progress;
                int? level = await ChallengeDifficultyPicker.ChooseAsync(entry.transform, progress, request.LessonId,
                    entry.bubbleHeading, entry.bubbleBody);
                if (!level.HasValue || !lesson || !entry || !ReferenceEquals(entry._services?.CurrentMapLesson, request) ||
                    !ReferenceEquals(progress, entry._services.Progress) || !progress.LessonPublished(request.LessonId) ||
                    !progress.CanSelectDifficulty(request.LessonId, level.Value)) return;
                entry._services.SelectLesson(request.LessonId, request.Title, LearningMode.Challenge, bubbleLevel: level);
                start(level.Value);
            }
            finally { if (entry) entry._choosingDifficulty = false; }
        }

        internal string ProgressionPlayLabel(string fallback)
        {
            var request = _services?.CurrentMapLesson;
            if (request?.ProgressionDemo != true) return fallback;
            return $"Chơi {request.Title} · {ProgressionLevelLabel(request)}";
        }

        internal static string ProgressionLevelLabel(LessonLaunch launch) =>
            ChallengeProgression.ForLesson(launch.LessonId) == ChallengeProgression.Kind.SequentialStages
                ? $"Chặng {launch.DifficultyLevel.GetValueOrDefault() + 1}"
                : BubbleNextAction.DifficultyName(BubbleNextAction.DifficultyKey(launch.DifficultyLevel.GetValueOrDefault()));

        internal static bool StartProgressionChallenge(MonoBehaviour lesson) =>
            lesson.GetComponentInParent<LearningSceneEntry>()?.StartProgressionChallenge() == true;

        private bool StartProgressionChallenge()
        {
            var current = _services?.CurrentMapLesson;
            if (current?.ProgressionDemo != true) return false;
            if (_openingNext || _services.Navigation.IsLoading || !_services.IsSignedIn ||
                _services.Account.Settings?.Maintenance == true || !ReferenceEquals(_progress, _services.Progress) ||
                !_progress.LessonPublished(current.LessonId) || !_progress.HasMapLessonAccess(current.LessonId) ||
                current.DifficultyLevel is not int level || !_progress.CanStartMapRound(current.LessonId, level)) return true;
            ReplaceMapLesson(current, new LessonLaunch(current.LessonId, current.Title, LearningMode.Challenge,
                bubbleLevel: level));
            return true;
        }

        internal int? SuggestedDifficulty(int playedLevel, bool canContinueStage) =>
            _services?.SuggestedDifficulty(playedLevel, canContinueStage);

        internal LessonLaunch FindNextAlgorithm(int playedLevel) => _services?.NextMapLesson(playedLevel);

        internal bool IsSelectableMapChallenge =>
            _services?.CurrentMapLesson is { Mode: LearningMode.Challenge } current &&
            ChallengeProgression.ForLesson(current.LessonId) == ChallengeProgression.Kind.SelectableDifficulties;

        private void CaptureTopicUnlock(ApplicationServices services, LessonLaunch request)
        {
            _unlockLessonId = request?.LessonId;
            _unlockAccountId = services.Account?.AccountId;
            _lessonsOpenAtStart = null;
            _topicsOpenAtStart = null;
            if (!ReferenceEquals(services, _services) || !services.IsSignedIn || services.AccessRevoked ||
                request?.IsMapLesson != true || !services.Progress.HasServerMapProgress) return;
            _lessonsOpenAtStart = new HashSet<string>(services.Progress.UnlockedMapLessons, StringComparer.Ordinal);
            _topicsOpenAtStart = new HashSet<string>(services.Progress.UnlockedMapTopics, StringComparer.Ordinal);
        }

        internal void FinishTopicUnlockResult(LessonResultView result)
        {
            // Giao diện cũng gọi Hide() khi được dựng. Chỉ khi đóng phần kết quả đang hiển thị mới đặt lại mốc tính.
            if (ReferenceEquals(result, _result)) CaptureTopicUnlock(_services, _services.CurrentMapLesson);
        }

        internal (string TopicTitle, LessonLaunch Demo, bool NewTopic)? FindNewTopicDemo(Guid logId, Guid officialId)
        {
            var current = _services?.CurrentMapLesson;
            if (_lessonsOpenAtStart == null || current == null || current.LessonId != _unlockLessonId || !_services.IsSignedIn ||
                _services.Account.AccountId != _unlockAccountId || _services.Account.Settings?.Maintenance == true ||
                !ReferenceEquals(_progress, _services.Progress)) return null;
            var receipt = _progress.UnlockedLessonForAttempt(logId) != null ? logId : officialId;
            var unlocked = _progress.UnlockedLessonForAttempt(receipt);
            string newTopic = _progress.UnlockedTopicForAttempt(receipt);
            if (unlocked == null || unlocked == current.LessonId ||
                (newTopic == null ? _lessonsOpenAtStart.Contains(unlocked) : _topicsOpenAtStart.Contains(newTopic))) return null;
            var topic = _services.FindMapDemoForLesson?.Invoke(_progress, unlocked);
            if (topic?.Demo == null || !_services.CanAccessLesson(topic.Value.Demo)) return null;
            var (id, title, demo) = topic.Value;
            return (_services.Account.Settings?.TopicName(id, title) ?? title, demo, newTopic == id);
        }

        private bool HasMapResultContext =>
            _services?.CurrentMapLesson is { Mode: LearningMode.Challenge } current &&
            current.LessonId == _unlockLessonId && _services.IsSignedIn && _services.Account.AccountId == _unlockAccountId &&
            _services.Account.Settings?.Maintenance != true && ReferenceEquals(_progress, _services.Progress);

        internal bool IsMapJourneyComplete => HasMapResultContext &&
            _services.IsCurriculumComplete?.Invoke(_progress) == true;

        internal LessonLaunch FindNextJourneyDemo(int playedLevel)
        {
            if (!HasMapResultContext) return null;
            var demo = _services.FindNextJourneyDemo?.Invoke(_progress);
            return demo != null && (demo.LessonId != _unlockLessonId || demo.DifficultyLevel != playedLevel) &&
                _services.CanAccessLesson(demo) ? demo : null;
        }

        private void RefreshResult() => _result?.Layout();

        internal void OpenNextAlgorithm(LessonResultView result) => OpenMapLessonFromResult(result, false);

        internal void OpenResultDemo(LessonResultView result) => OpenMapLessonFromResult(result, true);

        private async void OpenMapLessonFromResult(LessonResultView result, bool openDemo)
        {
            LessonLaunch Destination() => openDemo ? result.MapDemo?.Demo : result.NextAlgorithm;
            if (_openingNext || _services.Navigation.IsLoading || !ReferenceEquals(_result, result) || !result.IsOpen) return;
            var initial = Destination();
            if (initial == null) return;
            var current = _services.PendingLesson;
            var progress = _services.Progress;
            var account = _services.Account;
            _openingNext = true;
            try
            {
                _services.Audio.PlayTap();
                if (account != null)
                {
                    ShowLessonLoading();
                    try { await account.RefreshLessonRulesAsync(progress, destroyCancellationToken); }
                    catch (GameServiceException error) when (error.StatusCode == 0 && account.FeatureEnabled("offline")) { }
                }
                if (!this || _services.Navigation.IsLoading || !ReferenceEquals(_services.Progress, progress) ||
                    !ReferenceEquals(current, _services.PendingLesson) || !ReferenceEquals(_result, result) || !result.IsOpen) return;
                if (account?.Settings.Maintenance == true)
                    throw new GameServiceException("Game đang bảo trì. Vui lòng quay lại sau.");
                var next = Destination();
                if (next == null || openDemo && (next.LessonId != initial.LessonId || next.DifficultyLevel != initial.DifficultyLevel))
                    throw new GameServiceException("Bài học hiện chưa được mở.");
                if (next.Mode == LearningMode.Challenge && account is IMapLessonResume resume && resume.HasPendingMapWin(next.LessonId))
                {
                    _lessonLoading.Show("Đang xác nhận nấc đã vượt…");
                    await resume.ResolvePendingMapWinsAsync(next.LessonId, destroyCancellationToken);
                    if (!this || _services.Navigation.IsLoading || !ReferenceEquals(_services.Progress, progress) ||
                        !ReferenceEquals(current, _services.PendingLesson) || !ReferenceEquals(_result, result) || !result.IsOpen) return;
                    if (Destination()?.LessonId != next.LessonId)
                        throw new GameServiceException("Bài học hiện chưa được mở.");
                }

                ReplaceMapLesson(current, next);
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException error) { if (this && result.IsOpen) result.Note = error.Message; }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (this && result.IsOpen) result.Note = "Chưa mở được bài tiếp theo. Hãy thử lại.";
            }
            finally
            {
                _lessonLoading?.Hide();
                _openingNext = false;
            }
        }

        private void ReplaceMapLesson(LessonLaunch current, LessonLaunch next)
        {
            var previousContent = _lessonContent;
            _services.SelectMapLesson(next);
            try { _lessonContent = OpenLesson(_services, next); }
            catch { _services.SelectMapLesson(current); throw; }
            _result = null;
            previousContent.gameObject.SetActive(false);
            Destroy(previousContent.gameObject);
        }

        private RectTransform OpenLesson(ApplicationServices services, LessonLaunch request)
        {
            var content = BubbleLessonView.Rect(transform, "Lesson content");
            BubbleLessonView.Stretch(content);
            try
            {
                BuildLesson(services, request, content);
                CaptureTopicUnlock(services, request);
                return content;
            }
            catch
            {
                Destroy(content.gameObject);
                throw;
            }
        }

        private delegate void LessonOpener(ApplicationServices services, LessonLaunch request,
            TMPro.TMP_FontAsset heading, TMPro.TMP_FontAsset body, Sprite happy, Sprite encouraging, Action back);

        private void BuildLesson(ApplicationServices services, LessonLaunch request, RectTransform content)
        {
            T Screen<T>(string name) where T : MonoBehaviour
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(content, name);
                BubbleLessonView.Stretch(screen);
                return screen.gameObject.AddComponent<T>();
            }

            string id = request?.LessonId;
            LessonOpener open = id switch
            {
                _ when MatrixExercise.TryGetAlgorithm(id, out _) => Screen<MatrixLesson>("Matrix").Open,
                "linked-list" => Screen<LinkedConstructionLesson>("Linked List Construction").Open,
                LinkedTraversal.LessonId or LinkedTraversal.SearchLessonId =>
                    Screen<LinkedTraversalLesson>(LinkedTraversalLesson.TitleFor(id)).Open,
                LinkedInsertion.LessonId or LinkedInsertion.DeletionLessonId or LinkedReversal.LessonId =>
                    Screen<LinkedInsertionLesson>(LinkedInsertionLesson.TitleFor(id)).Open,
                "linear" or "binary" => Screen<SearchLesson>(request.Title).Open,
                "bubble" => Screen<BubbleLesson>("Bubble Sort").Open,
                "selection" => Screen<SelectionLesson>("Selection Sort").Open,
                "insertion" => Screen<InsertionLesson>("Insertion Sort").Open,
                "merge" => Screen<MergeLesson>("Merge Sort").Open,
                "quick" => Screen<QuickLesson>("Quick Sort").Open,
                _ when CollectionMixedExercise.Supports(id) => Screen<CollectionMixedLesson>(id).Open,
                _ => null
            };
            if (open != null)
            {
                open(services, request, bubbleHeading, bubbleBody, bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (CollectionExercise.OperationFor(id) is CollectionOperation collection)
            {
                string topic = CollectionExercise.IsQueue(collection) ? "Queue" : "Stack";
                Screen<CollectionLesson>(topic + " " + request.Title).Open(services, collection, request.Mode,
                    bubbleHeading, bubbleBody, bubbleFoxHappy, bubbleFoxEncouraging, Back, request.AssignmentId, request.Title);
                return;
            }
            if (TreeLessonRound.TryGetLesson(id, out TreeLessonKind tree))
            {
                Screen<TreeLesson>(request.Title).Open(services, tree, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (GraphLessonData.TryGetLesson(id, out GraphLessonKind graph))
            {
                Screen<GraphLesson>(request.Title).Open(services, graph, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request != null)
            {
                if (lessonTitle) lessonTitle.text = request.Title;
                if (lessonMessage) lessonMessage.text = (request.Mode == LearningMode.Demo ? "Demo" : "Challenge") + "\nNội dung bài học đang được chuẩn bị.";
            }
            backToMap.onClick.AddListener(Back);
            var settings = GameSettingsDialog.Create((RectTransform)transform, services, bubbleHeading, bubbleBody);
            settings.AddCornerButton((RectTransform)transform);
        }
        private async void Back()
        {
            if (_services.Navigation.IsLoading) return;
            try { await _services.Navigation.NavigateAsync(AppScene.WorldMap); }
            catch (Exception exception) { Debug.LogException(exception); }
        }

        private void OnDestroy()
        {
            _lessonLoading?.Hide();
            if (_progress != null) _progress.Changed -= RefreshResult;
        }
    }
}
