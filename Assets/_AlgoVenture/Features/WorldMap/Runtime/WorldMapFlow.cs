using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DeviceApplication = UnityEngine.Device.Application;
using DeviceScreen = UnityEngine.Device.Screen;

namespace AlgoVenture.Features.WorldMap
{
    public sealed partial class WorldMapFlow : MonoBehaviour, ISceneEntryPoint
    {
        [SerializeField] private CurriculumCatalog catalog;
        [SerializeField] private Button home;
        [SerializeField] private TMP_Text profile;
        [SerializeField] private TMP_Text details;
        [SerializeField] private Button[] topicButtons;
        [SerializeField] private TMP_Text[] topicCounts;
        [SerializeField] private Image[] topicToggles;
        [SerializeField] private Sprite collapsedToggle;
        [SerializeField] private Sprite expandedToggle;
        [SerializeField] private GameObject[] topicBranches;
        [SerializeField] private Image progressFill;
        [SerializeField] private Button settingsButton;
        [SerializeField] private GameObject topicPopup;
        [SerializeField] private Button popupClose;
        [SerializeField] private Button[] headerActions;
        [SerializeField] private Button[] lessonButtons;
        [SerializeField] private GameObject startMarker;
        [SerializeField] private GameObject startLabel;
        [SerializeField] private GameObject startConnector;
        [SerializeField] private MapJourneyLayout journeyLayout;
        [SerializeField] private MapLessonPopup lessonPopup;
        private string _selectedLesson;
        private bool _openingLesson;
        private FoxLoadingScreen.LessonLoading _lessonLoading;
        private int _selectedTopic = -1;
        private ApplicationServices _services;
        private ProgressService _initialProgress;
        private ProfileAvatarView _mapAvatar;
        private PlayerProfileScreen _profileScreen;
        private SandboxScreen _sandbox;
        private ReferenceStage _mapStage;
        private GameObject _mapTitle;
        private LeaderboardScreen _leaderboard;
        private NextActionsScreen _nextActions;
        private ClassroomScreen _classroom;
        private GameSettingsDialog _mapSettings;
        private Button _leaderboardAction, _sandboxAction, _notificationAction, _classroomAction;
        private readonly List<Button> _accountActions = new();
        private Button[] _mapHeaderActions;
        private int _mapHeaderVisibility = -1;
        private bool _mobileMap;
        private Rect _mobileMapArea;
        private Vector2 _mobileMapParentSize;
        private float _mobileMapScale;
        private int _notificationCount;
        private GameNotification[] _gameNotifications = Array.Empty<GameNotification>();
        private NextPlaySuggestion _nextPlaySuggestion;
        private string _nextPlayResultKey;
        private string _gameNotificationOwner;
        private bool _gameNotificationsUnavailable;
        private int _gameNotificationRequest;
        private bool _syncWasPending;
        private float _nextNotificationRefresh;
        private int _notificationRevision;
        private bool _notificationStreaming;
        private bool _notificationPolling;

        public void Initialize(ApplicationServices services)
        {
            if (_services != null) return;
            _services = services;
            if (catalog)
            {
                services.FindNextCurriculumLesson = catalog.NextPlayableLesson;
                services.FindMapDemoForLesson = catalog.MapDemoForLesson;
                services.FindNextJourneyDemo = catalog.NextJourneyDemo;
                services.IsCurriculumComplete = catalog.IsComplete;
            }
            _initialProgress = services.Progress;
            _initialProgress.Changed += RefreshProgress;
            if (_services.Account != null)
            {
                _syncWasPending = !string.IsNullOrEmpty(_services.Account.SyncStatus);
                _services.Account.SyncChanged += OnAccountSyncChanged;
                _services.Account.ProfileChanged += RefreshAccountHeader;
            }
            BindProfile();
            home.onClick.AddListener(GoHome);
            if (lessonPopup) { lessonPopup.Requested += StartLesson; lessonPopup.Hide(); }
            if (settingsButton)
            {
                var gear = settingsButton.transform.Find("Gear")?.GetComponent<Image>();
                LessonIconButton.Apply(settingsButton, "icon-settings", gear);
                _mapSettings = GameSettingsDialog.Create((RectTransform)transform, _services, HeadingFont, profile.font,
                    logOut: OpenProfileAccount);
                settingsButton.onClick.AddListener(OpenMapSettings);
            }
            if (popupClose) popupClose.onClick.AddListener(() => { _services.Audio.Play(AudioCue.UiClose); topicPopup.SetActive(false); });
            AddCollectionRoutes();
            if (lessonButtons != null)
                foreach (Button button in lessonButtons)
                {
                    string id = button.name.Substring("Lesson_".Length);
                    button.onClick.AddListener(() =>
                    {
                        _services.Audio.PlayTap();
                        ShowLesson(id);
                    });
                }
            if (headerActions != null)
                foreach (Button action in headerActions)
                {
                    Button selected = action;
                    if (!selected) continue;
                    if (selected.name == "Nav1" || selected.name == "Sandbox")
                    {
                        _sandboxAction = selected;
                        StyleHeaderAction(selected);
                        selected.onClick.AddListener(OpenSandbox);
                        continue;
                    }
                    bool leaderboard = selected.name is "Nav2" or "Leaderboard";
                    bool needsAccount = leaderboard || selected.name is "Nav3" or "Classroom";
                    if (needsAccount) _accountActions.Add(selected);
                    if (leaderboard)
                    {
                        _leaderboardAction = selected;
                        StyleHeaderAction(selected);
                        selected.GetComponentInChildren<TMP_Text>(true).text = "Xếp hạng";
                        selected.onClick.AddListener(OpenLeaderboard);
                        continue;
                    }
                    if (selected.name is "Nav0" or "Extra practice" or "Notifications")
                    {
                        _notificationAction = selected;
                        StyleHeaderAction(selected);
                        var oldIcon = selected.transform.Find("Icon") as RectTransform;
                        if (oldIcon)
                        {
                            var graphic = oldIcon.GetComponent<Graphic>();
                            if (graphic) graphic.enabled = false;
                            ProfileUi.Fill(ClassroomGlyph.Add(oldIcon, ClassroomSymbol.Bell, ProfileUi.Ink));
                        }
                        selected.onClick.AddListener(OpenNotifications);
                        continue;
                    }
                    if (selected.name is "Nav3" or "Classroom")
                    {
                        _classroomAction = selected;
                        StyleHeaderAction(selected);
                        selected.onClick.AddListener(() => OpenClassroom());
                        continue;
                    }
                    selected.onClick.AddListener(() => {
                        if (needsAccount && _services.Account?.IsSignedIn != true) return;
                        _services.Audio.PlayTap();
                        if(lessonPopup)lessonPopup.ShowInformation(selected.GetComponentInChildren<TMP_Text>().text,"Tính năng đang được phát triển.",(RectTransform)selected.transform);
                    });
                }
            if (journeyLayout && journeyLayout.stage)
            {
                _mapStage = journeyLayout.stage.GetComponent<ReferenceStage>();
                _mapTitle = journeyLayout.stage.Find("Header/Title")?.gameObject;
            }
            BuildAiHeader();
            _mapHeaderActions = new[] { _notificationAction, _aiAction, _sandboxAction, _leaderboardAction, _classroomAction };
            if (_mapStage && _aiAction)
            {
                Array.Resize(ref _mapStage.placements, _mapStage.placements.Length + 1);
                _mapStage.placements[^1] = new ReferenceStage.Placement
                {
                    target = (RectTransform)_aiAction.transform,
                    preserveVisibility = true
                };
            }
            GameLanguage.Changed += RefreshNotificationLanguage;
            for (int i = 0; i < topicButtons.Length && i < catalog.topics.Length; i++)
            {
                int index = i;
                // The toggle overhangs the plate, so it needs its own raycast area.
                if (topicToggles != null && i < topicToggles.Length && topicToggles[i])
                    topicToggles[i].raycastTarget = true;
                topicButtons[i].onClick.AddListener(() => SelectTopic(index));
            }
            Refresh();
            if (journeyLayout) journeyLayout.SetExpanded(-1);
            if (!string.IsNullOrEmpty(services.MapNotice))
            {
                services.TakeClassroomReturn();
                if (services.IsSignedIn && lessonPopup && home)
                    lessonPopup.ShowInformation("Thông báo", services.MapNotice, (RectTransform)home.transform);
                services.MapNotice = null;
            }
            else if (services.HasClassroomReturn)
            {
                // Scene initialization runs before SceneNavigator clears its loading flag.
                OpenClassroom(returningFromLesson: true);
            }
            if (_services.Account?.IsSignedIn == true)
            {
                ScheduleNotifications(_services.Account as IAccountStream);
                _ = PollNotificationsAsync(refreshProgress: true);
            }
        }

        private void BindProfile()
        {
            if (!journeyLayout || !journeyLayout.stage) return;
            var frame = journeyLayout.stage.Find("Header/AvatarFrame");
            if (!frame) return;
            var graphic = frame.GetComponent<Image>();
            graphic.enabled = false;
            var button = frame.GetComponent<Button>();
            if (!button) button = frame.gameObject.AddComponent<Button>();
            button.onClick.AddListener(OpenProfile);
            var inner = frame.Find("AvatarInner");
            if (inner) inner.gameObject.SetActive(false);
            var fox = frame.Find("FoxAvatar");
            if (fox) fox.gameObject.SetActive(false);
            _mapAvatar = ProfileAvatarView.Create(frame, HeadingFont, 24, fullBleed: true);
            ProfileUi.Fill((RectTransform)_mapAvatar.transform);
            button.targetGraphic = _mapAvatar.Face;
            button.targetGraphic.raycastTarget = true;
        }

        private TMP_FontAsset HeadingFont => topicButtons[0].GetComponentInChildren<TMP_Text>(true).font;

        private static void StyleHeaderAction(Button button)
        {
            LessonIconButton.Apply(button, null);
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (!label) return;
            ProfileUi.Fill(label.rectTransform);
            label.color = ProfileUi.Ink;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.enableAutoSizing = true;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.raycastTarget = false;
        }

        private void LayoutMapHeader()
        {
            if (_mobileMap || !_mapStage || _mapHeaderActions == null) return;
            int visibility = 0, count = 0;
            for (int i = 0; i < _mapHeaderActions.Length; i++)
            {
                var button = _mapHeaderActions[i];
                if (!button || !button.gameObject.activeSelf) continue;
                visibility |= 1 << i;
                count++;
            }
            if (_mapHeaderVisibility == visibility) return;
            _mapHeaderVisibility = visibility;

            const float landscapeWidth = 150, landscapeGap = 12, right = 1192;
            const float portraitWidth = 114, portraitGap = 10;
            float start = right - count * landscapeWidth - (count - 1) * landscapeGap;
            int slot = 0;
            foreach (var button in _mapHeaderActions)
            {
                if (!button || !button.gameObject.activeSelf) continue;
                int row = slot / 3, column = slot % 3;
                int inRow = Mathf.Min(3, count - row * 3);
                float rowWidth = inRow * portraitWidth + (inRow - 1) * portraitGap;
                for (int i = 0; i < _mapStage.placements.Length; i++)
                {
                    ref var placement = ref _mapStage.placements[i];
                    if (placement.target != button.transform) continue;
                    placement.landscape = new Rect(start + slot * (landscapeWidth + landscapeGap), 18, landscapeWidth, 54);
                    placement.portrait = new Rect((_mapStage.portraitSize.x - rowWidth) / 2 + column * (portraitWidth + portraitGap),
                        72 + row * 58, portraitWidth, 48);
                    break;
                }
                slot++;
            }
            _mapStage.Refresh(force: true);
        }

        private static void FitHeaderAction(Button button)
        {
            if (!button || !button.gameObject.activeSelf) return;
            var rect = (RectTransform)button.transform;
            LessonIconButton.FitArtwork(button, rect.rect.height);
            bool compact = rect.rect.width < 100;
            if (rect.Find("Icon") is RectTransform icon)
            {
                icon.anchorMin = icon.anchorMax = compact ? new Vector2(.5f, 1) : new Vector2(0, .5f);
                icon.pivot = Vector2.one * .5f;
                icon.sizeDelta = Vector2.one * (compact ? 16 : 22);
                icon.anchoredPosition = compact ? new Vector2(0, -15) : new Vector2(22, 2);
            }
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (!label) return;
            label.rectTransform.offsetMin = compact ? new Vector2(3, 9) : new Vector2(36, 7);
            label.rectTransform.offsetMax = compact ? new Vector2(-3, -21) : new Vector2(-8, -3);
            label.fontSizeMin = compact || rect.rect.width < 120 ? 9 : 11;
            label.fontSizeMax = compact ? 11 : 15;
            label.textWrappingMode = compact ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        }

        private void LateUpdate()
        {
            if (_services == null || !_mapStage) return;
            var stream = _services.Account as IAccountStream;
            if (stream?.HasReactivationNotice == true && lessonPopup && home && !lessonPopup.gameObject.activeSelf)
            {
                lessonPopup.ShowInformation("Thông báo", "Tài khoản của bạn đã được kích hoạt lại. Bạn có thể tiếp tục học với tiến độ đã lưu.", (RectTransform)home.transform);
                stream.AcknowledgeReactivation();
            }
            if (_notificationStreaming && stream?.StreamHealthy != true) _nextNotificationRefresh = 0;
            bool changed = _notificationRevision != (stream?.DataRevision ?? 0);
            if (!_notificationPolling && (Time.unscaledTime >= _nextNotificationRefresh || changed) && _services.Account?.IsSignedIn == true)
            {
                ScheduleNotifications(stream);
                _ = PollNotificationsAsync();
            }
            UpdateBottomNavigation();
            UpdateTabFade();
            if (!DeviceApplication.isMobilePlatform)
            {
                if (_mobileMap)
                {
                    _mobileMap = false;
                    home.gameObject.SetActive(true);
                    journeyLayout.SetMobileHeader(0);
                    _mapStage.enabled = true;
                    RefreshHeaderActionVisibility();
                }
                foreach (var button in _mapHeaderActions) FitHeaderAction(button);
                RefreshNotificationLabel();
                if (settingsButton) LessonIconButton.FitArtwork(settingsButton, settingsButton.image.rectTransform.rect.width);
                UpdateAiRecommendation();
                return;
            }
            if (!journeyLayout.stage.gameObject.activeInHierarchy) return;

            var stage = journeyLayout.stage;
            if (!(stage.parent is RectTransform parent)) return;
            var canvas = parent.GetComponentInParent<Canvas>()?.rootCanvas;
            var camera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            Vector2 min = RectTransformUtility.WorldToScreenPoint(camera, parent.TransformPoint(parent.rect.min));
            Vector2 max = RectTransformUtility.WorldToScreenPoint(camera, parent.TransformPoint(parent.rect.max));
            min = Vector2.Max(min, DeviceScreen.safeArea.min);
            max = Vector2.Min(max, DeviceScreen.safeArea.max);
            min.y += _mapBottomReservedPixels;
            if (max.x <= min.x || max.y <= min.y || parent.rect.width <= 0) return;
            var area = new Rect(min, max - min);
            float density = DeviceScreen.dpi > 0 ? DeviceScreen.dpi / 160f : 1;
            float pixelsPerUnit = Mathf.Min(density, area.width / 390f);
            if (!_mobileMap || area != _mobileMapArea || parent.rect.size != _mobileMapParentSize ||
                pixelsPerUnit != _mobileMapScale)
                LayoutMobileMap(parent, area, pixelsPerUnit, camera);
            UpdateAiRecommendation();
        }

        private void LayoutMobileMap(RectTransform parent, Rect area, float pixelsPerUnit, Camera camera)
        {
            const float width = 390;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, area.center, camera, out Vector2 center)) return;
            Vector2 origin = RectTransformUtility.WorldToScreenPoint(camera, parent.position);
            Vector2 right = RectTransformUtility.WorldToScreenPoint(camera, parent.TransformPoint(Vector3.right));
            float parentPixelsPerUnit = Mathf.Max(.01f, Vector2.Distance(origin, right));
            _mobileMap = true;
            _mobileMapArea = area;
            _mobileMapParentSize = parent.rect.size;
            _mobileMapScale = pixelsPerUnit;
            _mapStage.enabled = false;
            RefreshHeaderActionVisibility();
            var stage = journeyLayout.stage;
            stage.anchorMin = stage.anchorMax = stage.pivot = Vector2.one * .5f;
            stage.anchoredPosition = center - parent.rect.center;
            stage.localScale = Vector3.one * (pixelsPerUnit / parentPixelsPerUnit);
            stage.sizeDelta = new Vector2(width, area.height / pixelsPerUnit);

            profile.gameObject.SetActive(false);
            progressFill.transform.parent.gameObject.SetActive(false);
            float headerWidth = Mathf.Min(area.width / pixelsPerUnit, 760);
            var header = (RectTransform)stage.Find("Header");
            bool landscape = area.width > area.height;
            const float margin = 8, gap = 8;
            float touch = landscape ? 52 : 60;
            float headerHeight = margin + touch + gap;
            MapBranchView.Box(header, (width - headerWidth) / 2, 0, headerWidth, headerHeight);
            home.gameObject.SetActive(false);
            if (_mobileBell)
                MapBranchView.Box((RectTransform)_mobileBell.transform, margin + (touch - 48) / 2,
                    margin + (touch - 48) / 2, 48, 48);
            float avatarInset = margin + (settingsButton && settingsButton.gameObject.activeSelf ? touch + gap : 0);
            MapBranchView.Box((RectTransform)_mapAvatar.transform.parent, headerWidth - avatarInset - touch, margin, touch, touch);
            float settingsSize = LessonIconButton.TouchSize;
            if (settingsButton && settingsButton.gameObject.activeSelf) LessonIconButton.Place(settingsButton, headerWidth - margin - settingsSize,
                margin + (touch - settingsSize) / 2, settingsSize);
            RefreshNotificationLabel();
            journeyLayout.SetMobileHeader(headerHeight);
        }

        private void OpenMapSettings()
        {
            if (!_mapSettings || _mapSettings.IsOpen) return;
            CloseAiRecommendation();
            if (lessonPopup) lessonPopup.Hide();
            if (_sandbox) _sandbox.Pause();
            _mapSettings.Show();
        }

        private void OpenSandbox()
        {
            if (!CanOpenTab(MapTab.Sandbox) ||
                _services.Navigation.IsLoading || !journeyLayout || !journeyLayout.stage || _sandbox && _sandbox.isActiveAndEnabled) return;
            CloseAiRecommendation();
            if (lessonPopup) lessonPopup.Hide();
            _services.Audio.Play(AudioCue.UiOpen);
            _sandbox = SandboxScreen.Create(NavigationPageParent(), _services, HeadingFont, profile.font, () => {
                journeyLayout.stage.gameObject.SetActive(true);
                _services.Audio.Play(AudioCue.UiClose);
                if (_sandbox) Destroy(_sandbox.gameObject);
                _sandbox = null;
            });
            journeyLayout.stage.gameObject.SetActive(false);
            _sandbox.Show();
        }

        private void OpenNotifications()
        {
            if (!CanOpenTab(MapTab.Notifications) || _services.Navigation.IsLoading || _nextActions) return;
            CloseAiRecommendation();
            if (lessonPopup) lessonPopup.Hide();
            _services.Audio.Play(AudioCue.UiOpen);
            _nextActions = NextActionsScreen.Create(NavigationPageParent(), HeadingFont, profile.font, CloseNotifications,
                launch => _ = OpenNotificationLesson(launch), OpenNotificationAssignment);
            RefreshNotifications();
            _ = ReloadGameNotificationsAsync();
        }

        private void OpenNotificationAssignment(GameNotification item)
        {
            if (_services.Navigation.IsLoading || _classroom || !journeyLayout || !journeyLayout.stage ||
                !(_services.Account?.CanJoinClassrooms == true || _services.Account is IInstructorPreview { CanPreviewAssignments: true }) ||
                _services.Account.AccountId != _gameNotificationOwner)
                return;
            CloseNotifications();
            _services.SetClassroomReturn(item.ClassroomId, item.AssignmentId);
            OpenClassroom();
        }

        private async Task ReloadGameNotificationsAsync(bool refreshProgress = false)
        {
            var account = _services.Account;
            if (account?.IsSignedIn != true) return;
            int request = ++_gameNotificationRequest;
            var owner = account.AccountId;
            var progress = _services.Progress;
            var notifications = Array.Empty<GameNotification>();
            bool unavailable = false;
            bool Current() => this && request == _gameNotificationRequest && account.IsSignedIn &&
                account.AccountId == owner && ReferenceEquals(progress, _services.Progress);
            try
            {
                await account.SyncAsync(refresh: refreshProgress);
                if (!Current()) return;
                notifications = account is IChallengeFeedbackAccount feedback
                    ? await feedback.LoadGameNotificationsAsync(destroyCancellationToken) : Array.Empty<GameNotification>();
                if (!Current()) return;
            }
            catch (OperationCanceledException) { return; }
            catch (GameServiceException)
            {
                if (!Current()) return;
                unavailable = true;
            }
            var latestMapResult = Array.Find(notifications, item => item.IsMap);
            string resultKey = latestMapResult == null ? null : NotificationInbox.Key(latestMapResult);
            var nextPlay = _gameNotificationOwner == owner && _nextPlayResultKey == resultKey ? _nextPlaySuggestion : null;
            if (!unavailable && (_nextActions || _aiPanel?.gameObject.activeSelf == true || resultKey != null && nextPlay == null) &&
                account is INextPlayAccount nextPlayAccount)
            {
                try { nextPlay = await nextPlayAccount.LoadNextPlayAsync(destroyCancellationToken); }
                catch (OperationCanceledException) { return; }
                catch (GameServiceException) { }
                if (!Current()) return;
            }
            if (!unavailable)
            {
                _gameNotificationOwner = owner;
                _gameNotifications = notifications;
                _nextPlaySuggestion = nextPlay;
                _nextPlayResultKey = resultKey;
            }
            _gameNotificationsUnavailable = unavailable;
            RefreshNotifications();
        }

        private void ScheduleNotifications(IAccountStream stream)
        {
            _notificationRevision = stream?.DataRevision ?? 0;
            _notificationStreaming = stream?.StreamHealthy == true;
            _nextNotificationRefresh = Time.unscaledTime + (_notificationStreaming
                ? AccountRefreshPolicy.ReconcileSeconds : AccountRefreshPolicy.FallbackSeconds);
        }

        private async Task PollNotificationsAsync(bool refreshProgress = false)
        {
            _notificationPolling = true;
            try
            {
                await ReloadGameNotificationsAsync(refreshProgress);
                if (_gameNotificationsUnavailable)
                    _nextNotificationRefresh = Time.unscaledTime + AccountRefreshPolicy.FallbackSeconds;
            }
            finally { _notificationPolling = false; }
        }

        private void CloseNotifications()
        {
            if (!_nextActions) return;
            _services.Audio.Play(AudioCue.UiClose);
            _nextActions.gameObject.SetActive(false);
            Destroy(_nextActions.gameObject);
            _nextActions = null;
        }

        private async Task OpenNotificationLesson(LessonLaunch launch)
        {
            if (!_services.IsSignedIn) return;
            var lesson = FindLesson(launch.LessonId);
            if (lesson == null) return;
            try { await OpenLesson(lesson, launch.Mode, launch.BubbleLevel, launch); }
            catch (Exception error)
            {
                Debug.LogException(error);
                SetRecommendationMessage("Chưa mở được màn chơi. Bạn có thể thử lại.");
            }
        }

        private void RefreshNotifications()
        {
            var account = _services.Account;
            string owner = _services.IsSignedIn ? account?.AccountId : null;
            var inbox = _services.Notifications;
            if (inbox.Owner != owner)
            {
                var seen = owner == null ? null : PlayerPrefs.GetString("AlgoVenture.Notifications.Seen." + owner)
                    .Split('\n', StringSplitOptions.RemoveEmptyEntries);
                inbox.SetOwner(owner, seen);
                SetAiRecommendation(null, null, null, null);
                CloseAiRecommendation();
                CloseNotifications();
            }
            if (_gameNotificationOwner != owner || owner == null)
            {
                _gameNotifications = Array.Empty<GameNotification>();
                _nextPlaySuggestion = null;
                _gameNotificationOwner = null;
                if (owner == null) _gameNotificationsUnavailable = false;
            }
            if (owner == null)
            {
                _notificationCount = 0;
                CloseNotifications();
                return;
            }
            var progress = _services.Progress;
            var bubble = FindLesson("bubble");
            var latestResult = Array.Find(_gameNotifications, item => item.IsMap);
            var nextPlay = NextPlayLaunch(progress, latestResult);
            bool journeyComplete = nextPlay == null && catalog.IsComplete(progress);
            var advice = nextPlay == null && !journeyComplete && bubble != null && catalog.CanPlayLesson(progress, bubble) &&
                (latestResult == null || (latestResult.LessonId == "bubble" && string.Equals(latestResult.AttemptId,
                    progress.BubbleNextAction?.attemptId, StringComparison.OrdinalIgnoreCase)))
                ? progress.BubbleNextAction : null;
            if (advice?.replay?.IsPlayable == true &&
                (account?.FeatureEnabled("adaptive") != true || account.FeatureEnabled("practice") != true))
                advice = null;
            var continuation = journeyComplete ? null : nextPlay ?? RecommendMapLesson(progress, latestResult);
            string bubbleTitle = progress.LessonName("bubble", "Bubble Sort");
            var suggestion = _nextPlaySuggestion;
            if (nextPlay != null && !string.IsNullOrEmpty(suggestion?.ModelVersion) && !string.IsNullOrEmpty(suggestion.ExerciseId))
            {
                SetAiRecommendation(owner, nextPlay.RecommendationId ?? $"{suggestion.LessonId}:{suggestion.ExerciseId}:{_nextPlayResultKey}",
                    nextPlay, suggestion.BubbleReplay);
                continuation = null;
            }
            else if (advice?.replay is { IsPlayable: true } replay)
            {
                SetAiRecommendation(owner, replay.recommendationId, replay.ToLaunch(bubbleTitle), replay);
                advice = null;
                continuation = null;
            }
            else SetAiRecommendation(owner, null, null, null);
            var visibleFeed = GameNotification.ForBell(_gameNotifications, advice);
            var keys = new List<string>(visibleFeed.Length + 1);
            foreach (var item in visibleFeed) keys.Add(NotificationInbox.Key(item));
            if (advice?.IsActionable == true) keys.Add(NotificationInbox.AttemptKey(advice.attemptId));
            else if (continuation != null && latestResult == null &&
                (progress.IsCompleted("bubble") || progress.HasPassedMapEasy("bubble")))
                keys.Add(NotificationInbox.JourneyKey(continuation));
            var (count, playSound, seenChanged) = inbox.Update(keys, _nextActions,
                !account.CanJoinClassrooms || _gameNotificationOwner == owner);
            if (seenChanged)
            {
                PlayerPrefs.SetString("AlgoVenture.Notifications.Seen." + owner, string.Join("\n", inbox.Seen));
                PlayerPrefs.Save();
            }
            _notificationCount = count;
            if (playSound && !WillAnnounceAi && _services.Audio.Enabled) _services.Audio.Play(AudioCue.Notification);
            RefreshNotificationLabel();
            if (_nextActions)
                _nextActions.Show(continuation, advice, bubbleTitle, journeyComplete,
                    visibleFeed, id => progress.LessonName(id, FindLesson(id)?.title ?? id), NextLessonAfterNotice,
                    _gameNotificationsUnavailable);
        }

        private LessonLaunch NextPlayLaunch(ProgressService progress, GameNotification latestResult)
        {
            var suggestion = _nextPlaySuggestion;
            if (suggestion == null || FindLesson(suggestion.LessonId) is not { } lesson || !catalog.CanPlayLesson(progress, lesson))
                return null;
            string title = progress.LessonName(lesson.id, lesson.title);
            if (!string.IsNullOrEmpty(suggestion.ExerciseId))
            {
                if (!_services.Account.FeatureEnabled("practice") || !_services.Account.FeatureEnabled("adaptive")) return null;
                if (lesson.id == "bubble" && suggestion.BubbleReplay is { IsPlayable: true } replay &&
                    replay.exerciseId == suggestion.ExerciseId)
                {
                    var launch = replay.ToLaunch(title);
                    return new LessonLaunch(lesson.id, title, LearningMode.Challenge, practiceExercise: launch.PracticeExercise,
                        recommendationId: launch.RecommendationId, nextPlayReasonCode: suggestion.ReasonCode);
                }
                return lesson.id != "bubble" && progress.CanStartMapRound(lesson.id, suggestion.Level)
                    ? new LessonLaunch(lesson.id, title, LearningMode.Challenge, bubbleLevel: suggestion.Level,
                        mapExerciseId: suggestion.ExerciseId, nextPlayReasonCode: suggestion.ReasonCode)
                    : null;
            }
            int level = suggestion.Level;
            if (!progress.CanStartMapRound(lesson.id, level)) return null;
            if (suggestion.ReasonCode is not ("review_history" or "route" or "queue_ready" or "continue_stage" or "increase_difficulty"))
                return null;
            if (suggestion.ReasonCode != "review_history" && progress.IsMapRoundCleared(lesson.id, level)) return null;
            bool intro = suggestion.ReasonCode == "route" && latestResult?.IsCompleted == true &&
                NextLessonAfterNotice(latestResult) is { ProgressionDemo: true } next && next.LessonId == lesson.id;
            return new LessonLaunch(lesson.id, title, intro ? LearningMode.Demo : LearningMode.Challenge,
                bubbleLevel: level, progressionDemo: intro, nextPlayReasonCode: suggestion.ReasonCode);
        }

        private LessonLaunch RecommendMapLesson(ProgressService progress, GameNotification latestResult)
        {
            if (latestResult != null && FindLesson(latestResult.LessonId) is { } lesson && catalog.CanPlayLesson(progress, lesson))
            {
                if (latestResult.IsCompleted && NextLessonAfterNotice(latestResult) is { } next &&
                    !progress.IsCompleted(next.LessonId) && !progress.HasPassedMapEasy(next.LessonId))
                    return next;

                if (latestResult.Level is int played)
                {
                    int target = latestResult.IsCompleted ? played + 1 : played;
                    if (progress.CanStartMapRound(lesson.id, target) && !progress.IsMapRoundCleared(lesson.id, target))
                        return new LessonLaunch(lesson.id, progress.LessonName(lesson.id, lesson.title),
                            LearningMode.Challenge, bubbleLevel: target);
                }
            }
            return catalog.Resume(progress) ?? catalog.NextJourneyDemo(progress);
        }

        private LessonLaunch NextLessonAfterNotice(GameNotification item)
        {
            var progress = _services.Progress;
            if (Guid.TryParse(item.AttemptId, out var attempt) && progress.UnlockedLessonForAttempt(attempt) is { } unlocked)
                return catalog.MapDemoForLesson(progress, unlocked)?.Demo;
            return item.Level is int level && ChallengeProgression.CanOpenNextLesson(progress, item.LessonId, level)
                ? catalog.NextPlayableLesson(progress, item.LessonId) : null;
        }

        private void OpenProfile()
        {
            if (_services.Navigation.IsLoading) return;
            CloseAiRecommendation();
            if (lessonPopup) lessonPopup.Hide();
            _services.Audio.Play(AudioCue.UiOpen);
            if (!_profileScreen)
                _profileScreen = PlayerProfileScreen.Create(transform, _services, catalog, HeadingFont, profile.font,
                    lesson => OpenLesson(lesson, LearningMode.Challenge), OpenProfileAccount, CloseProfile);
            journeyLayout.stage.gameObject.SetActive(false);
            _profileScreen.Show();
        }

        private void OpenLeaderboard()
        {
            var account = _services.Account;
            if (_services.Navigation.IsLoading || !journeyLayout || !journeyLayout.stage || _leaderboard ||
                account?.IsSignedIn != true || !account.LeaderboardEnabled) return;
            CloseAiRecommendation();
            if (lessonPopup) lessonPopup.Hide();
            _services.Audio.Play(AudioCue.UiOpen);
            _leaderboard = LeaderboardScreen.Create(NavigationPageParent(), _services, HeadingFont, () =>
            {
                journeyLayout.stage.gameObject.SetActive(true);
                _services.Audio.Play(AudioCue.UiClose);
                Destroy(_leaderboard.gameObject);
                _leaderboard = null;
            }, OpenProfileAccount);
            journeyLayout.stage.gameObject.SetActive(false);
        }

        private void OpenClassroom(bool returningFromLesson = false)
        {
            var account = _services.Account;
            bool preview = (account as IInstructorPreview)?.CanPreviewAssignments == true;
            if (_classroom || (!returningFromLesson && _services.Navigation.IsLoading) || !journeyLayout || !journeyLayout.stage ||
                account?.IsSignedIn != true || (!account.CanJoinClassrooms && !preview)) return;
            if (lessonPopup) lessonPopup.Hide();
            _services.Audio.Play(AudioCue.UiOpen);
            var parent = NavigationPageParent();
            _classroom = ClassroomScreen.Create(parent, _services, catalog, HeadingFont, profile.font, CloseClassroom,
                parent == _navigationPages);
            journeyLayout.stage.gameObject.SetActive(false);
        }

        private void CloseClassroom()
        {
            if (!_classroom) return;
            _classroom.gameObject.SetActive(false);
            journeyLayout.stage.gameObject.SetActive(true);
            _services.Audio.Play(AudioCue.UiClose);
            Destroy(_classroom.gameObject);
            _classroom = null;
            _ = ReloadGameNotificationsAsync();
        }

        private void CloseProfile()
        {
            journeyLayout.stage.gameObject.SetActive(true);
            _services.Audio.Play(AudioCue.UiClose);
        }

        private async Task OpenProfileAccount()
        {
            if (_services.Navigation.IsLoading) return;
            if (_services.IsSignedIn) await _services.SignOutAsync();
            await _services.OpenLoginAsync();
        }

        private void RefreshAccountHeader()
        {
            if (_mapAvatar) _mapAvatar.Show(_services.Profile);
            var account = _services.Account;
            RefreshHeaderActionVisibility();
            if (_classroomAction)
            {
                var label = _classroomAction.GetComponentInChildren<TMP_Text>(true);
                if (label) label.text = "Lớp học";
            }

            RefreshNotifications();
            if (_leaderboard) _leaderboard.RefreshFeatures();
            if (_sandbox && !CanOpenTab(MapTab.Sandbox)) _sandbox.Close();
            if (_leaderboard && account?.FeatureEnabled("leaderboard") == false) _leaderboard.Close();
        }

        private void RefreshProgress()
        {
            Refresh();
            if (!lessonPopup || !lessonPopup.IsShowingLesson) return;
            var lesson = FindLesson(_selectedLesson);
            if (lesson == null) return;
            var state = DescribeLesson(lesson);
            lessonPopup.RefreshLesson(state.Name, state.Status, state.CanStart);
        }

        private void OnAccountSyncChanged()
        {
            bool pending = !string.IsNullOrEmpty(_services.Account.SyncStatus);
            bool finished = _syncWasPending && !pending;
            _syncWasPending = pending;
            Refresh();
            if (finished) _ = ReloadGameNotificationsAsync();
        }

        private void Refresh()
        {
            RefreshAccountHeader();
            var configuration = _services.Account?.Settings;
            bool labelsChanged = false;
            var finishedTopics = new HashSet<string>(StringComparer.Ordinal);
            int total = 0, finished = 0;
            for (int i = 0; i < catalog.topics.Length; i++)
            {
                var topic = catalog.topics[i];
                if (configuration != null && i < topicButtons.Length && topicButtons[i])
                    topicButtons[i].GetComponentInChildren<TMP_Text>(true).text = configuration.TopicName(topic.id, topic.title);
                int completed = 0;
                foreach (LessonDefinition lesson in catalog.topics[i].lessons)
                    if (_services.Progress.IsCompleted(lesson.id)) completed++;
                int count = catalog.topics[i].lessons.Length;
                total += count;
                finished += completed;
                if (count > 0 && completed == count) finishedTopics.Add(topic.id);
                if (topicCounts != null && i < topicCounts.Length && topicCounts[i]) topicCounts[i].text = $"{completed}/{count}";
            }
            if (!_services.IsSignedIn)
            {
                var guest = _services.GuestProgress;
                long eligible = AchievementCatalog.EligibleMap(finished, total, finishedTopics,
                    guest.GuestProfile.LongestStreak(), guest.IsCompleted);
                try { _services.RecordLocalAchievements(eligible); }
                catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException)
                {
                    Debug.LogWarning("Could not save guest achievements (" + error.GetType().Name + ").");
                }
            }
            string syncStatus = _services.Account?.SyncStatus;
            profile.text = string.IsNullOrEmpty(syncStatus)
                ? $"<b>{_services.Progress.CompletedCount}</b> / {total} lessons"
                : syncStatus == "Đang đồng bộ…" ? syncStatus : "Chưa đồng bộ";
            if (progressFill) progressFill.fillAmount = total > 0 ? (float)_services.Progress.CompletedCount / total : 0;
            foreach (MapBranchView branch in GetComponentsInChildren<MapBranchView>(true))
                for (int i = 0; i < branch.lessons.Length; i++)
                {
                    MapLessonView view = branch.lessons[i];
                    foreach (TopicDefinition topic in catalog.topics)
                        foreach (LessonDefinition lesson in topic.lessons)
                            if (lesson.id == view.lessonId)
                            {
                                string name = _services.Progress.LessonName(lesson.id, lesson.title);
                                const string queuePrefix = "Queue · ";
                                if (topic.id == "queue" && name.StartsWith(queuePrefix, StringComparison.Ordinal))
                                    name = name.Substring(queuePrefix.Length);
                                if (view.label.text != name)
                                {
                                    view.label.text = name;
                                    labelsChanged = true;
                                }
                                view.label.richText = false;
                                bool accessible = _services.CanAccessLesson(lesson.id);
                                view.SetState(accessible && _services.Progress.HasClearedAllLessonRounds(lesson.id),
                                    accessible && catalog.CanPlayLesson(_services.Progress, lesson), i + 1, _selectedLesson == lesson.id);
                            }
                }
            if (labelsChanged && journeyLayout) journeyLayout.RefreshLabels();
        }

        private void SelectTopic(int index)
        {
            if (index < 0 || index >= catalog.topics.Length) return;
            _services.Audio.PlayTap();
            _selectedTopic = _selectedTopic == index ? -1 : index;
            if (topicPopup) topicPopup.SetActive(false);
            if (lessonPopup) lessonPopup.Hide();
            if (journeyLayout) journeyLayout.SetExpanded(_selectedTopic, animate: true);
            else if (topicBranches != null)
                for (int i = 0; i < topicBranches.Length; i++)
                {
                    if (topicBranches[i]) topicBranches[i].SetActive(i == _selectedTopic);
                    if (topicToggles != null && i < topicToggles.Length && topicToggles[i])
                    {
                        topicToggles[i].sprite = i == _selectedTopic ? expandedToggle : collapsedToggle;
                    }
                }
            TopicDefinition topic = catalog.topics[index];
            var text = new StringBuilder(_services.Account?.Settings.TopicName(topic.id, topic.title) ?? topic.title).AppendLine().AppendLine();
            foreach (LessonDefinition lesson in topic.lessons)
            {
                string state = !lesson.hasPlayableContent ? "Sắp ra mắt"
                    : !_services.CanAccessLesson(lesson.id) ? "Cần đăng nhập"
                    : _services.Progress.IsCompleted(lesson.id) ? "Đã hoàn thành"
                    : catalog.CanPlayLesson(_services.Progress, lesson) ? "Có thể chơi" : "Chưa mở khóa";
                text.Append(_services.Progress.LessonName(lesson.id, lesson.title)).Append("  ·  ").AppendLine(state);
            }
            details.text = text.ToString();
        }

        public void AddCollectionRoutes()
        {
            if (!catalog || lessonButtons == null) return;
            var buttons = new List<Button>(lessonButtons);
            foreach (var branch in GetComponentsInChildren<MapBranchView>(true))
            {
                if (branch.lessons is not { Length: 3 }) continue;
                var template = branch.lessons[2];
                if (!template || !template.fork) continue;
                string id = template.lessonId switch
                {
                    "stack-peek" => "stack-mixed",
                    "queue-peek" => "queue-mixed",
                    _ => null
                };
                var lesson = id == null ? null : FindLesson(id);
                if (lesson == null) continue;
                var node = Instantiate(template, branch.transform, false);
                node.name = "Lesson_" + id;
                node.lessonId = id;
                node.label.text = lesson.title;
                node.fork = Instantiate(template.fork, branch.transform, false);
                node.fork.name = "Fork_" + id;
                node.fork.transform.SetAsFirstSibling();
                var button = node.GetComponent<Button>();
                button.onClick = new Button.ButtonClickedEvent();
                buttons.Add(button);
                Array.Resize(ref branch.lessons, 4);
                branch.lessons[3] = node;
            }
            lessonButtons = buttons.ToArray();
        }

        private LessonDefinition FindLesson(string id)
        {
            foreach (TopicDefinition topic in catalog.topics)
                foreach (LessonDefinition lesson in topic.lessons)
                    if (lesson.id == id) return lesson;
            return null;
        }

        private (string Name, string Status, bool CanStart) DescribeLesson(LessonDefinition lesson)
        {
            var progress = _services.Progress;
            string name = progress.LessonName(lesson.id, lesson.title);
            if (!lesson.hasPlayableContent) return (name, "Bài học đang được phát triển.", false);
            if (!_services.CanAccessLesson(lesson.id)) return (name, "Đăng nhập để chơi bài này.", false);
            if (!progress.LessonPublished(lesson.id)) return (name, "Bài học không còn được phát hành. Tiến độ trước đây của bạn vẫn được lưu.", false);
            if (!catalog.CanPlayLesson(progress, lesson))
                return (name, "Hoàn thành bài tiên quyết để mở khóa bài này.", false);
            return (name, "", true);
        }

        private void ShowLesson(string id, string error = null)
        {
            var lesson = FindLesson(id);
            if (lesson == null) return;
            var state = DescribeLesson(lesson);
            _selectedLesson = id;
            Refresh();
            var anchor = Array.Find(lessonButtons, button => button.name == "Lesson_" + id);
            if (!lessonPopup || !anchor) return;
            if (lesson.hasPlayableContent && !_services.CanAccessLesson(id))
                lessonPopup.ShowInformation(state.Name, error ?? state.Status, (RectTransform)anchor.transform,
                    "Đăng nhập", () => _ = OpenLessonLogin(id));
            else
                lessonPopup.ShowLesson(state.Name, error ?? state.Status, state.CanStart, (RectTransform)anchor.transform);
        }

        private async Task OpenLessonLogin(string id)
        {
            if (_services.IsSignedIn) return;
            try { await _services.OpenLoginAsync(); }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (this) ShowLesson(id, "Chưa mở được trang đăng nhập. Hãy thử lại.");
            }
        }

        private async void StartLesson(LearningMode mode)
        {
            if(_services==null||_services.Navigation.IsLoading)return;
            foreach(TopicDefinition topic in catalog.topics)
                foreach(LessonDefinition lesson in topic.lessons)
                    if(lesson.id==_selectedLesson)
                    {
                        try{await OpenLesson(lesson, mode);}
                        catch(Exception exception){Debug.LogException(exception);if(this)ShowLesson(lesson.id);}
                        return;
                    }
        }

        private async Task OpenLesson(LessonDefinition lesson, LearningMode mode, int? bubbleLevel = null, LessonLaunch notification = null)
        {
            bool fromNotification = notification != null;
            var exercise = notification?.PracticeExercise;
            if (_openingLesson || _services.Navigation.IsLoading || !lesson.hasPlayableContent) return;
            if (!_services.CanAccessLesson(lesson.id))
            {
                ShowLesson(lesson.id);
                return;
            }
            _openingLesson = true;
            var progress = _services.Progress;
            var account = _services.Account;
            bool loading = false, keepError = false;
            bool needsDifficulty = mode == LearningMode.Challenge && !fromNotification && !bubbleLevel.HasValue &&
                exercise == null && progress.OffersDifficultyChoice(lesson.id);

            async Task PrepareLesson(CancellationToken cancellation)
            {
                if (account != null)
                {
                    try { await account.RefreshLessonRulesAsync(progress, cancellation); }
                    catch (GameServiceException error) when (error.StatusCode == 0 && account.FeatureEnabled("offline")) { }
                }
                cancellation.ThrowIfCancellationRequested();
                CheckContext();
                if (account?.Settings.Maintenance == true)
                    throw new GameServiceException("Game đang bảo trì. Vui lòng quay lại sau.");
                if (!catalog.CanPlayLesson(progress, lesson))
                    throw new GameServiceException("Bài học không còn được phát hành. Tiến độ trước đây của bạn vẫn được lưu.");
                if (mode == LearningMode.Challenge && (needsDifficulty || !bubbleLevel.HasValue) && exercise == null &&
                    account is IMapLessonResume resume && resume.HasPendingMapWin(lesson.id))
                {
                    await resume.ResolvePendingMapWinsAsync(lesson.id, cancellation);
                    cancellation.ThrowIfCancellationRequested();
                    CheckContext();
                }
            }

            void CheckContext()
            {
                if (!this || _services.AccessRevoked || !ReferenceEquals(progress, _services.Progress) || _services.Navigation.IsLoading)
                    throw new OperationCanceledException();
            }

            void StartLoading()
            {
                _lessonLoading ??= new FoxLoadingScreen.LessonLoading(transform, startTransition: true);
                _lessonLoading.Show(FoxLoadingScreen.LessonMessage, showBack: false);
                loading = true;
            }

            try
            {
                _services.Audio.PlayTap();
                if (needsDifficulty)
                {
                    bool restorePopup = lessonPopup && lessonPopup.IsShowingLesson;
                    if (restorePopup) lessonPopup.Hide();
                    bubbleLevel = await ChallengeDifficultyPicker.ChooseAsync(transform, progress, lesson.id, HeadingFont, profile.font);
                    if (!bubbleLevel.HasValue)
                    {
                        if (this && restorePopup && !_services.AccessRevoked && ReferenceEquals(progress, _services.Progress))
                        {
                            ShowLesson(lesson.id);
                            if (lessonPopup.challenge.isActiveAndEnabled && lessonPopup.challenge.interactable)
                                lessonPopup.challenge.Select();
                        }
                        return;
                    }
                    if (!this || _services.AccessRevoked || !ReferenceEquals(progress, _services.Progress) ||
                        _services.Navigation.IsLoading || !_services.CanAccessLesson(lesson.id) || !catalog.CanPlayLesson(progress, lesson) ||
                        !progress.CanSelectDifficulty(lesson.id, bubbleLevel.Value)) return;
                }
                StartLoading();
                await PrepareLesson(destroyCancellationToken);
                if (fromNotification && exercise == null && bubbleLevel is int plannedLevel &&
                    !progress.CanStartMapRound(lesson.id, plannedLevel))
                {
                    SetRecommendationMessage("Màn này chưa mở. Hãy làm mới gợi ý.");
                    return;
                }
                if (!fromNotification && bubbleLevel is int selectedLevel && !progress.CanSelectDifficulty(lesson.id, selectedLevel))
                    throw new GameServiceException("Màn này chưa mở. Hãy thử lại.");
                if (exercise != null)
                {
                    if (account?.IsSignedIn != true || !account.FeatureEnabled("practice") || !account.FeatureEnabled("adaptive"))
                        throw new GameServiceException("Đề luyện AI hiện chưa khả dụng.");
                    _services.SelectPracticeLesson(exercise, notification.RecommendationId);
                }
                else if (notification?.ProgressionDemo == true || notification?.MapExerciseId != null)
                    _services.SelectMapLesson(notification);
                else _services.SelectLesson(lesson.id, progress.LessonName(lesson.id, lesson.title), mode, bubbleLevel: bubbleLevel);
                await _services.Navigation.NavigateAsync(AppScene.Learning);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (!this) return;
                string message = error is GameServiceException ? error.Message : "Chưa tải được lượt chơi.";
                if (error is not GameServiceException) Debug.LogException(error);
                if (loading)
                {
                    keepError = true;
                    _lessonLoading.ShowError(message, () => _ = OpenLesson(lesson, mode, bubbleLevel, notification), () =>
                    {
                        _lessonLoading.Hide();
                        if (this && !fromNotification) ShowLesson(lesson.id);
                    });
                }
                else if (fromNotification) SetRecommendationMessage(message);
                else ShowLesson(lesson.id, message);
            }
            finally
            {
                if (!keepError) _lessonLoading?.Hide();
                _openingLesson = false;
            }
        }

        private void OnDestroy()
        {
            _lessonLoading?.Hide();
            if (lessonPopup) lessonPopup.Requested -= StartLesson;
            if (_services == null) return;
            GameLanguage.Changed -= RefreshNotificationLanguage;
            _initialProgress.Changed -= RefreshProgress;
            if (_services.Account != null)
            {
                _services.Account.SyncChanged -= OnAccountSyncChanged;
                _services.Account.ProfileChanged -= RefreshAccountHeader;
            }
        }

        private async void GoHome()
        {
            if (_services.Navigation.IsLoading) return;
            _services.Audio.PlayTap();
            try { await _services.Navigation.NavigateAsync(AppScene.Entry); }
            catch (Exception exception) { Debug.LogException(exception); if (this) details.text = "Chưa mở được trang chủ. Hãy thử lại."; }
        }
    }
}
