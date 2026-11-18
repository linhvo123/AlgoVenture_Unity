using System;
using System.Collections.Generic;
using System.Text;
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
        private FoxLoadingScreen _lessonLoading;
        private int _selectedTopic = -1;
        private ApplicationServices _services;
        private ProgressService _initialProgress;
        private ProfileAvatarView _mapAvatar;
        private PlayerProfileScreen _profileScreen;
        private SandboxScreen _sandbox;
        private ReferenceStage _sandboxStage;
        private (int Index, ReferenceStage.Placement SignedIn, ReferenceStage.Placement Guest) _sandboxLayout;
        private (int Index, ReferenceStage.Placement SignedIn, ReferenceStage.Placement Guest) _notificationLayout;
        private bool _guestHeaderPositioned;
        private LeaderboardScreen _leaderboard;
        private NextActionsScreen _nextActions;
        private AdaptivePracticeScreen _practiceScreen;
        private ClassroomScreen _classroom;
        private GameSettingsDialog _mapSettings;
        private Button _leaderboardAction, _sandboxAction, _notificationAction, _classroomAction;
        private readonly List<Button> _accountActions = new();
        private bool _mobileMap;
        private Rect _mobileMapArea;
        private Vector2 _mobileMapParentSize;
        private float _mobileMapScale;
        private Image _mapSettingsGear;
        private Sprite _desktopSettingsGearSprite;
        private Vector2 _desktopSettingsGearPosition;
        private int _notificationCount;

        public void Initialize(ApplicationServices services)
        {
            if (_services != null) return;
            _services = services;
            if (catalog)
            {
                services.FindNextCurriculumLesson = catalog.NextPlayableLesson;
                services.ResumeCurriculum = catalog.Resume;
                services.IsCurriculumComplete = catalog.IsComplete;
            }
            _initialProgress = services.Progress;
            _initialProgress.Changed += RefreshProgress;
            if (_services.Account != null)
            {
                _services.Account.SyncChanged += Refresh;
                _services.Account.ProfileChanged += RefreshAccountHeader;
            }
            BindProfile();
            home.onClick.AddListener(GoHome);
            if (lessonPopup) { lessonPopup.Requested += StartLesson; lessonPopup.Hide(); }
            if (settingsButton)
            {
                _mapSettingsGear = settingsButton.transform.Find("Gear")?.GetComponent<Image>();
                if (_mapSettingsGear)
                {
                    _desktopSettingsGearSprite = _mapSettingsGear.sprite;
                    _desktopSettingsGearPosition = _mapSettingsGear.rectTransform.anchoredPosition;
                }
                _mapSettings = GameSettingsDialog.Create((RectTransform)transform, _services, HeadingFont, profile.font);
                settingsButton.onClick.AddListener(() => { if (lessonPopup) lessonPopup.Hide(); _mapSettings.Show(); });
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
                        selected.onClick.AddListener(OpenSandbox);
                        continue;
                    }
                    bool leaderboard = selected.name is "Nav2" or "Leaderboard";
                    bool needsAccount = leaderboard || selected.name is "Nav3" or "Classroom";
                    if (needsAccount) _accountActions.Add(selected);
                    if (leaderboard)
                    {
                        _leaderboardAction = selected;
                        selected.GetComponentInChildren<TMP_Text>(true).text = "Xếp hạng";
                        selected.onClick.AddListener(OpenLeaderboard);
                        continue;
                    }
                    if (selected.name is "Nav0" or "Extra practice" or "Notifications")
                    {
                        _notificationAction = selected;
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
                        selected.onClick.AddListener(() => OpenClassroom());
                        continue;
                    }
                    selected.onClick.AddListener(() => {
                        if (needsAccount && _services.Account?.IsSignedIn != true) return;
                        _services.Audio.PlayTap();
                        if(lessonPopup)lessonPopup.ShowInformation(selected.GetComponentInChildren<TMP_Text>().text,"Tính năng đang được phát triển.",(RectTransform)selected.transform);
                    });
                }
            BindGuestHeaderPlacements();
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
            if (!string.IsNullOrEmpty(services.MapNotice) && lessonPopup && home)
            {
                services.TakeClassroomReturn();
                lessonPopup.ShowInformation("Thông báo", services.MapNotice, (RectTransform)home.transform);
                services.MapNotice = null;
            }
            else if (services.HasClassroomReturn)
            {
                // Scene initialization runs before SceneNavigator clears its loading flag.
                OpenClassroom(returningFromLesson: true);
            }
            if (_services.Account?.IsSignedIn == true) _ = _services.Account.SyncAsync(refresh: true);
        }

        private void BindProfile()
        {
            if (!journeyLayout || !journeyLayout.stage) return;
            var frame = journeyLayout.stage.Find("Header/AvatarFrame");
            if (!frame) return;
            var graphic = frame.GetComponent<Image>();
            graphic.raycastTarget = true;
            var button = frame.GetComponent<Button>();
            if (!button) button = frame.gameObject.AddComponent<Button>();
            button.targetGraphic = graphic;
            button.onClick.AddListener(OpenProfile);
            var fox = frame.Find("FoxAvatar");
            if (fox) fox.gameObject.SetActive(false);
            _mapAvatar = ProfileAvatarView.Create(frame, HeadingFont, 24);
            var rect = (RectTransform)_mapAvatar.transform;
            rect.anchorMin = Vector2.one * .13f;
            rect.anchorMax = Vector2.one * .87f;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private TMP_FontAsset HeadingFont => topicButtons[0].GetComponentInChildren<TMP_Text>(true).font;

        private void LateUpdate()
        {
            if (_services == null || !_sandboxStage) return;
            UpdateBottomNavigation();
            if (!DeviceApplication.isMobilePlatform)
            {
                if (_mobileMap)
                {
                    _mobileMap = false;
                    if (_mapSettingsGear)
                    {
                        _mapSettingsGear.sprite = _desktopSettingsGearSprite;
                        _mapSettingsGear.rectTransform.anchoredPosition = _desktopSettingsGearPosition;
                    }
                    journeyLayout.SetMobileHeader(0);
                    _sandboxStage.enabled = true;
                    RefreshHeaderActionVisibility();
                }
                return;
            }
            if (!journeyLayout.stage.gameObject.activeInHierarchy) return;

            var stage = journeyLayout.stage;
            if (!(stage.parent is RectTransform parent)) return;
            Vector2 min = RectTransformUtility.WorldToScreenPoint(null, parent.TransformPoint(parent.rect.min));
            Vector2 max = RectTransformUtility.WorldToScreenPoint(null, parent.TransformPoint(parent.rect.max));
            min = Vector2.Max(min, DeviceScreen.safeArea.min);
            max = Vector2.Min(max, DeviceScreen.safeArea.max);
            min.y += _bottomReservedPixels;
            if (max.x <= min.x || max.y <= min.y || parent.rect.width <= 0) return;
            var area = new Rect(min, max - min);
            const float width = 390;
            float density = DeviceScreen.dpi > 0 ? DeviceScreen.dpi / 160f : 1;
            float pixelsPerUnit = Mathf.Min(density, area.width / width);
            if (_mobileMap && area == _mobileMapArea && parent.rect.size == _mobileMapParentSize &&
                pixelsPerUnit == _mobileMapScale) return;

            if (!_mobileMap && _mapSettingsGear)
            {
                var mobileGear = Resources.Load<Sprite>("map-settings-gear-mobile");
                if (mobileGear) _mapSettingsGear.sprite = mobileGear;
            }
            _mobileMap = true;
            _mobileMapArea = area;
            _mobileMapParentSize = parent.rect.size;
            _mobileMapScale = pixelsPerUnit;
            _sandboxStage.enabled = false;
            RefreshHeaderActionVisibility();
            stage.anchorMin = stage.anchorMax = stage.pivot = Vector2.one * .5f;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, area.center, null, out Vector2 center);
            stage.anchoredPosition = center - parent.rect.center;
            stage.localScale = Vector3.one * (pixelsPerUnit / Mathf.Abs(parent.lossyScale.x));
            stage.sizeDelta = new Vector2(width, area.height / pixelsPerUnit);

            profile.gameObject.SetActive(false);
            progressFill.transform.parent.gameObject.SetActive(false);
            float headerWidth = Mathf.Min(area.width / pixelsPerUnit, 760);
            var header = (RectTransform)stage.Find("Header");
            bool landscape = area.width > area.height;
            const float margin = 8, gap = 8;
            float touch = landscape ? 52 : 60;
            float titleRight = headerWidth - margin - 2 * (touch + gap);
            float headerHeight = margin + touch + gap;
            MapBranchView.Box(header, (width - headerWidth) / 2, 0, headerWidth, headerHeight);
            MapBranchView.Box((RectTransform)home.transform, margin, margin, touch, touch);
            MapBranchView.Box((RectTransform)_mapAvatar.transform.parent, headerWidth - margin - 2 * touch - gap, margin, touch, touch);
            MapBranchView.Box((RectTransform)settingsButton.transform, headerWidth - margin - touch, margin, touch, touch);
            if (_mapSettingsGear)
            {
                RectTransform gear = _mapSettingsGear.rectTransform;
                Vector2 inset = (Vector2.one * touch - gear.rect.size) / 2;
                gear.anchoredPosition = new Vector2(inset.x, -inset.y);
            }
            float titleX = margin + touch + gap;
            MapBranchView.Box((RectTransform)header.Find("Title"), titleX, margin, titleRight - titleX, touch);
            journeyLayout.SetMobileHeader(headerHeight);
        }

        private void BindGuestHeaderPlacements()
        {
            if (!journeyLayout || !journeyLayout.stage || !_mapAvatar || !_sandboxAction || !_notificationAction) return;
            var stage = journeyLayout.stage.GetComponent<ReferenceStage>();
            if (!stage) return;

            var avatarFrame = _mapAvatar.transform.parent;
            int sandboxIndex = System.Array.FindIndex(stage.placements, placement => placement.target == _sandboxAction.transform);
            int notificationIndex = System.Array.FindIndex(stage.placements, placement => placement.target == _notificationAction.transform);
            int avatarIndex = System.Array.FindIndex(stage.placements, placement => placement.target == avatarFrame);
            if (sandboxIndex < 0 || notificationIndex < 0 || avatarIndex < 0) return;

            var sandbox = stage.placements[sandboxIndex];
            var notifications = stage.placements[notificationIndex];
            var avatar = stage.placements[avatarIndex].landscape;
            var guestSandbox = sandbox;
            var guestNotifications = notifications;
            guestSandbox.landscape.position = new Vector2(avatar.xMin - 12 - sandbox.landscape.width,
                avatar.center.y - sandbox.landscape.height / 2);
            float gap = sandbox.landscape.xMin - notifications.landscape.xMax;
            guestNotifications.landscape.x = guestSandbox.landscape.xMin - gap - notifications.landscape.width;
            guestNotifications.landscape.y = guestSandbox.landscape.y;
            _sandboxStage = stage;
            _sandboxLayout = (sandboxIndex, sandbox, guestSandbox);
            _notificationLayout = (notificationIndex, notifications, guestNotifications);
        }

        private void OpenSandbox()
        {
            if (_services.Account?.FeatureEnabled("sandbox") == false || _services.Account?.Settings.Maintenance == true ||
                _services.Navigation.IsLoading || !journeyLayout || !journeyLayout.stage || _sandbox && _sandbox.isActiveAndEnabled) return;
            if (lessonPopup) lessonPopup.Hide();
            _services.Audio.Play(AudioCue.UiOpen);
            _sandbox = SandboxScreen.Create(transform, _services, HeadingFont, profile.font, () => {
                journeyLayout.stage.gameObject.SetActive(true);
                _services.Audio.Play(AudioCue.UiClose);
                if (_sandbox) Destroy(_sandbox.gameObject);
                _sandbox = null;
            }, settingsButton ? settingsButton.image?.sprite : null);
            journeyLayout.stage.gameObject.SetActive(false);
            _sandbox.Show();
        }

        private void OpenNotifications()
        {
            if (_services.Navigation.IsLoading || _nextActions) return;
            if (lessonPopup) lessonPopup.Hide();
            _services.Audio.Play(AudioCue.UiOpen);
            _nextActions = NextActionsScreen.Create(NavigationPageParent(), HeadingFont, profile.font, CloseNotifications,
                launch => _ = OpenNotificationLesson(launch), OpenPractice);
            RefreshNotifications();
        }

        private void CloseNotifications()
        {
            ClosePractice();
            if (!_nextActions) return;
            _services.Audio.Play(AudioCue.UiClose);
            _nextActions.gameObject.SetActive(false);
            Destroy(_nextActions.gameObject);
            _nextActions = null;
        }

        private void OpenPractice()
        {
            if (_services.Navigation.IsLoading || _practiceScreen) return;
            CloseNotifications();
            _services.Audio.Play(AudioCue.UiOpen);
            _practiceScreen = AdaptivePracticeScreen.Create(NavigationPageParent(), _services, HeadingFont, profile.font,
                () => { ClosePractice(); OpenNotifications(); }, OpenPracticeLesson, OpenPracticeMinigame);
        }

        private void ClosePractice()
        {
            if (!_practiceScreen) return;
            _practiceScreen.gameObject.SetActive(false);
            Destroy(_practiceScreen.gameObject);
            _practiceScreen = null;
        }

        private async Task OpenPracticeLesson(PracticeExercise exercise, string recommendationId)
        {
            if (_openingLesson || _services.Navigation.IsLoading || !AdaptivePractice.IsPlayable(exercise)) return;
            var lesson = FindLesson(exercise.LessonId);
            if (lesson == null || !catalog.CanPlayLesson(_services.Progress, lesson))
                throw new GameServiceException("Bài học hiện chưa được mở.");
            _openingLesson = true;
            try
            {
                _services.SelectPracticeLesson(exercise, recommendationId);
                await _services.Navigation.NavigateAsync(AppScene.Learning);
            }
            finally { _openingLesson = false; }
        }

        private async Task OpenPracticeMinigame()
        {
            if (_openingLesson || _services.Navigation.IsLoading) return;
            var lesson = FindLesson("bubble");
            if (lesson == null || !catalog.CanPlayLesson(_services.Progress, lesson))
                throw new GameServiceException("Bài học hiện chưa được mở.");
            _openingLesson = true;
            try
            {
                _services.SelectAdaptiveBubbleWarmup(_services.Progress.LessonName(lesson.id, lesson.title));
                await _services.Navigation.NavigateAsync(AppScene.Learning);
            }
            finally { _openingLesson = false; }
        }

        private async Task OpenNotificationLesson(LessonLaunch launch)
        {
            var lesson = FindLesson(launch.LessonId);
            if (lesson == null) return;
            try { await OpenLesson(lesson, launch.Mode, launch.BubbleLevel, fromNotification: true, launch.PracticeExercise, launch.RecommendationId); }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (_nextActions) _nextActions.SetMessage("Chưa mở được màn chơi. Bạn có thể thử lại.");
            }
        }

        private void RefreshNotifications()
        {
            var progress = _services.Progress;
            bool journeyComplete = catalog.IsComplete(progress);
            var continuation = progress.IsCompleted("bubble") ? catalog.Resume(progress) : null;
            var bubble = FindLesson("bubble");
            var advice = !journeyComplete && bubble != null && catalog.CanPlayLesson(progress, bubble) ? progress.BubbleNextAction : null;
            int count = (continuation == null ? 0 : 1) + (advice?.IsActionable == true ? 1 : 0);
            _notificationCount = count;
            if (_notificationAction)
            {
                var label = _notificationAction.GetComponentInChildren<TMP_Text>(true);
                if (label) label.text = count == 0 ? "Thông báo" : $"Thông báo ({count})";
            }
            if (_nextActions)
                _nextActions.Show(continuation, advice, progress.LessonName("bubble", "Bubble Sort"), journeyComplete);
        }

        private void OpenProfile()
        {
            if (_services.Navigation.IsLoading) return;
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
            if (lessonPopup) lessonPopup.Hide();
            _services.Audio.Play(AudioCue.UiOpen);
            _leaderboard = LeaderboardScreen.Create(NavigationPageParent(), _services, HeadingFont, profile.font, () =>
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
            _classroom = ClassroomScreen.Create(NavigationPageParent(), _services, catalog, HeadingFont, profile.font, CloseClassroom);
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
        }

        private void CloseProfile()
        {
            journeyLayout.stage.gameObject.SetActive(true);
            _services.Audio.Play(AudioCue.UiClose);
        }

        private async Task OpenProfileAccount()
        {
            if (_services.Navigation.IsLoading) return;
            bool signedIn = _services.Account?.IsSignedIn == true;
            if (signedIn) await _services.SignOutAsync();
            _services.OpenLoginOnEntry = true;
            try { await _services.Navigation.NavigateAsync(AppScene.Entry); }
            catch { _services.OpenLoginOnEntry = false; throw; }
        }

        private void RefreshAccountHeader()
        {
            if (_mapAvatar) _mapAvatar.Show(_services.Profile);
            var account = _services.Account;
            bool signedIn = account?.IsSignedIn == true;
            bool preview = (account as IInstructorPreview)?.CanPreviewAssignments == true;
            RefreshHeaderActionVisibility();
            if (_classroomAction)
            {
                var label = _classroomAction.GetComponentInChildren<TMP_Text>(true);
                if (label) label.text = preview ? "Xem thử bài giao" : "Lớp học";
            }

            RefreshNotifications();
            if (_leaderboard) _leaderboard.RefreshFeatures();
            if (_sandbox && (account?.FeatureEnabled("sandbox") == false || account?.Settings.Maintenance == true)) _sandbox.Close();
            if (_leaderboard && account?.FeatureEnabled("leaderboard") == false) _leaderboard.Close();
            bool guest = !signedIn;
            if (_sandboxStage && _guestHeaderPositioned != guest)
            {
                _guestHeaderPositioned = guest;
                _sandboxStage.placements[_sandboxLayout.Index] = guest ? _sandboxLayout.Guest : _sandboxLayout.SignedIn;
                _sandboxStage.placements[_notificationLayout.Index] = guest ? _notificationLayout.Guest : _notificationLayout.SignedIn;
                _sandboxStage.Refresh(force: true);
            }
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

        private void Refresh()
        {
            RefreshAccountHeader();
            var configuration = _services.Account?.Settings;
            bool labelsChanged = false;
            int total = 0;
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
                if (topicCounts != null && i < topicCounts.Length && topicCounts[i]) topicCounts[i].text = $"{completed}/{count}";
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
                                if (view.label.text != name)
                                {
                                    view.label.text = name;
                                    labelsChanged = true;
                                }
                                view.label.richText = false;
                                view.SetState(_services.Progress.IsCompleted(lesson.id), catalog.CanPlayLesson(_services.Progress, lesson), i + 1, _selectedLesson == lesson.id);
                            }
                }
            if (labelsChanged && journeyLayout) journeyLayout.RefreshLabels();
            if (lessonPopup && home && !lessonPopup.IsOpen && !_services.HasClassroomReturn &&
                string.IsNullOrEmpty(_services.MapNotice) && (!_profileScreen || !_profileScreen.gameObject.activeSelf) &&
                _services.Account?.FeatureEnabled("badges") == true &&
                _services.Account is IAttemptResults results && results.TakeAchievementNotice() is string notice)
            {
                lessonPopup.ShowInformation("Thành tựu mới", notice.Replace("<", "‹"), (RectTransform)home.transform);
            }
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
                string state = _services.Progress.IsCompleted(lesson.id) ? "Đã hoàn thành"
                    : !lesson.hasPlayableContent ? "Sắp ra mắt"
                    : catalog.CanPlayLesson(_services.Progress, lesson) ? "Có thể chơi" : "Chưa mở khóa";
                text.Append(_services.Progress.LessonName(lesson.id, lesson.title)).Append("  ·  ").AppendLine(state);
            }
            details.text = text.ToString();
        }

        private void AddCollectionRoutes()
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
            if (!progress.LessonPublished(lesson.id)) return (name, "Bài học hiện chưa được mở.", false);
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
            if (lessonPopup && anchor)
                lessonPopup.ShowLesson(state.Name, error ?? state.Status, state.CanStart, (RectTransform)anchor.transform);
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

        private async Task OpenLesson(LessonDefinition lesson, LearningMode mode, int? bubbleLevel = null, bool fromNotification = false,
            PracticeExercise exercise = null, string recommendationId = null)
        {
            if (_openingLesson || _services.Navigation.IsLoading || !lesson.hasPlayableContent) return;
            _openingLesson = true;
            var progress = _services.Progress;
            var account = _services.Account;
            try
            {
                if (account != null)
                {
                    if (!_lessonLoading) _lessonLoading = FoxLoadingScreen.Create(transform);
                    _lessonLoading.Show(FoxLoadingScreen.LessonMessage);
                    try { await account.RefreshLessonRulesAsync(progress, destroyCancellationToken); }
                    catch (GameServiceException error) when (error.StatusCode == 0 && account.FeatureEnabled("offline")) { }
                }
                if (!this || _services.AccessRevoked || !ReferenceEquals(progress, _services.Progress) || _services.Navigation.IsLoading) return;
                if (account?.Settings.Maintenance == true) throw new GameServiceException("Game đang bảo trì. Vui lòng quay lại sau.");
                if (!catalog.CanPlayLesson(progress, lesson))
                {
                    if (fromNotification && _nextActions) _nextActions.SetMessage("Bài học hiện chưa được mở.");
                    else ShowLesson(lesson.id);
                    return;
                }
                _services.Audio.PlayTap();
                if (exercise != null)
                {
                    if (account?.IsSignedIn != true || !account.FeatureEnabled("practice") || !account.FeatureEnabled("adaptive"))
                        throw new GameServiceException("Đề luyện AI hiện chưa khả dụng.");
                    _services.SelectPracticeLesson(exercise, recommendationId);
                }
                else _services.SelectLesson(lesson.id, progress.LessonName(lesson.id, lesson.title), mode, bubbleLevel: bubbleLevel);
                if (lessonPopup) lessonPopup.Hide();
                await _services.Navigation.NavigateAsync(AppScene.Learning);
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException error)
            {
                if (fromNotification && _nextActions) _nextActions.SetMessage(error.Message);
                else if (this) ShowLesson(lesson.id, error.Message);
            }
            finally
            {
                if (_lessonLoading) _lessonLoading.Hide();
                _openingLesson = false;
            }
        }

        private void OnDestroy()
        {
            if (lessonPopup) lessonPopup.Requested -= StartLesson;
            if (_services == null) return;
            _initialProgress.Changed -= RefreshProgress;
            if (_services.Account != null)
            {
                _services.Account.SyncChanged -= Refresh;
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
