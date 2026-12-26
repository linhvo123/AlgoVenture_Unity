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
        // Các trường SerializeField giữ tham chiếu đến dữ liệu và thành phần giao diện được gán trong Unity.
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
        private float _nextNotificationRefresh, _nextPlayExpires;
        private int _notificationRevision, _nextPlayRevision;
        private int NotificationRevision => (_services.Account as IAccountRevisions)?.NotificationRevision ?? 0;
        private bool _notificationPolling;

        // Khởi tạo màn hình bản đồ bằng các dịch vụ dùng chung, gắn sự kiện cho nút và hiển thị trạng thái ban đầu.
        // AppBootstrap.OnSceneLoaded gọi hàm này khi scene được nạp vì WorldMapFlow triển khai ISceneEntryPoint.
        public void Initialize(ApplicationServices services)
        {
            // Mỗi đối tượng WorldMapFlow chỉ khởi tạo một lần để tránh đăng ký trùng sự kiện.
            if (_services != null) return;
            _services = services;

            // Cho các màn hình khác dùng chung cách tra bài tiếp theo, bản minh họa và trạng thái hoàn thành giáo trình.
            if (catalog)
            {
                services.FindNextCurriculumLesson = catalog.NextPlayableLesson;
                services.FindMapDemoForLesson = catalog.MapDemoForLesson;
                services.FindNextJourneyDemo = catalog.NextJourneyDemo;
                services.IsCurriculumComplete = catalog.IsComplete;
            }

            // Giữ tham chiếu đến đối tượng tiến độ ban đầu để OnDestroy gỡ sự kiện khỏi đúng đối tượng.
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

            // Bấm nút bài học sẽ mở hộp thông tin. Khi người chơi chọn chế độ trong hộp thông tin, Requested mới gọi StartLesson.
            if (lessonPopup)
            {
                lessonPopup.Requested += StartLesson;
                lessonPopup.Hide();
            }

            if (settingsButton)
            {
                var gear = settingsButton.transform.Find("Gear")?.GetComponent<Image>();
                LessonIconButton.Apply(settingsButton, "icon-settings", gear);
                _mapSettings = GameSettingsDialog.Create(
                    (RectTransform)transform,
                    _services,
                    HeadingFont,
                    profile.font,
                    logOut: OpenProfileAccount);
                settingsButton.onClick.AddListener(OpenMapSettings);
            }

            if (popupClose)
                popupClose.onClick.AddListener(() =>
                {
                    _services.Audio.Play(AudioCue.UiClose);
                    topicPopup.SetActive(false);
                });

            // Thêm các nút bài học được tạo lúc chạy trước khi gắn hàm xử lý thao tác bấm cho cả danh sách.
            AddCollectionRoutes();
            if (lessonButtons != null)
                foreach (Button button in lessonButtons)
                {
                    // Tên nút theo mẫu Lesson_<id>. Phần sau tiền tố là khóa để tra bài trong catalog.
                    string id = button.name.Substring("Lesson_".Length);
                    button.onClick.AddListener(() =>
                    {
                        _services.Audio.PlayTap();
                        ShowLesson(id);
                    });
                }

            // Nhận cả tên cũ trong scene (ví dụ Nav1) lẫn tên theo chức năng (ví dụ Sandbox).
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
                    if (needsAccount)
                        _accountActions.Add(selected);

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
                            if (graphic)
                                graphic.enabled = false;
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
                    selected.onClick.AddListener(() =>
                    {
                        if (needsAccount && _services.Account?.IsSignedIn != true) return;
                        _services.Audio.PlayTap();
                        if (lessonPopup)
                            lessonPopup.ShowInformation(
                                selected.GetComponentInChildren<TMP_Text>().text,
                                "Tính năng đang được phát triển.",
                                (RectTransform)selected.transform);
                    });
                }

            if (journeyLayout && journeyLayout.stage)
            {
                _mapStage = journeyLayout.stage.GetComponent<ReferenceStage>();
                _mapTitle = journeyLayout.stage.Find("Header/Title")?.gameObject;
            }
            // Nút Gợi ý AI được tạo lúc chạy và đưa vào danh sách xếp vị trí cùng các nút có sẵn trong scene.
            BuildAiHeader();
            _mapHeaderActions = new[]
            {
                _notificationAction,
                _aiAction,
                _sandboxAction,
                _leaderboardAction,
                _classroomAction
            };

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
                // Mỗi nút giữ một bản sao của chỉ số chủ đề để dùng khi người chơi bấm.
                int index = i;
                // Nút mở và thu gọn nhô ra ngoài nền, nên cần bật raycastTarget để phần nhô ra cũng nhận thao tác bấm.
                if (topicToggles != null && i < topicToggles.Length && topicToggles[i])
                    topicToggles[i].raycastTarget = true;

                topicButtons[i].onClick.AddListener(() => SelectTopic(index));
            }

            Refresh();
            if (journeyLayout)
                journeyLayout.SetExpanded(-1);

            // Nếu có thông báo đang chờ, xử lý thông báo và bỏ yêu cầu mở lại lớp học.
            if (!string.IsNullOrEmpty(services.MapNotice))
            {
                services.TakeClassroomReturn();
                if (services.IsSignedIn && lessonPopup && home)
                    lessonPopup.ShowInformation("Thông báo", services.MapNotice, (RectTransform)home.transform);
                services.MapNotice = null;
            }
            else if (services.HasClassroomReturn)
            {
                // Khi Initialize chạy, SceneNavigator vẫn giữ cờ báo đang tải scene.
                OpenClassroom(returningFromLesson: true);
            }
            if (_services.Account?.IsSignedIn == true)
            {
                _ = PollNotificationsAsync();
            }
        }

        // Dùng khung ảnh đại diện có sẵn làm nút mở hồ sơ và thay hình giữ chỗ bằng ảnh đại diện của người chơi.
        // Initialize gọi một lần khi vào bản đồ. Sau đó thao tác bấm ảnh đại diện mới gọi OpenProfile.
        private void BindProfile()
        {
            if (!journeyLayout || !journeyLayout.stage) return;
            var frame = journeyLayout.stage.Find("Header/AvatarFrame");
            if (!frame) return;
            var graphic = frame.GetComponent<Image>();
            graphic.enabled = false;
            var button = frame.GetComponent<Button>();
            if (!button)
                button = frame.gameObject.AddComponent<Button>();
            button.onClick.AddListener(OpenProfile);
            var inner = frame.Find("AvatarInner");
            if (inner)
                inner.gameObject.SetActive(false);
            var fox = frame.Find("FoxAvatar");
            if (fox)
                fox.gameObject.SetActive(false);
            _mapAvatar = ProfileAvatarView.Create(frame, HeadingFont, 24, fullBleed: true);
            ProfileUi.Fill((RectTransform)_mapAvatar.transform);
            button.targetGraphic = _mapAvatar.Face;
            button.targetGraphic.raycastTarget = true;
        }

        // Lấy phông chữ tiêu đề từ nút chủ đề đầu tiên để các cửa sổ trên bản đồ dùng cùng kiểu chữ.
        // Đây là thuộc tính chỉ đọc. BindProfile, OpenNotifications và các hàm tạo giao diện khác đọc thuộc tính này khi cần phông chữ tiêu đề.
        private TMP_FontAsset HeadingFont => topicButtons[0].GetComponentInChildren<TMP_Text>(true).font;

        // Áp dụng kiểu nút trên thanh đầu trang và chỉnh chữ để vừa với vùng hiển thị.
        // Initialize dùng cho các nút gắn sẵn trong scene. BuildAiHeader dùng cho nút Gợi ý AI được tạo lúc chạy.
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

        // Sắp vị trí các nút đang hiện trên thanh đầu trang theo bố cục ngang hoặc dọc trên máy tính.
        // RefreshHeaderActionVisibility gọi sau khi xác định nút nào cần hiện theo thiết bị và quyền tài khoản.
        private void LayoutMapHeader()
        {
            if (_mobileMap || !_mapStage || _mapHeaderActions == null) return;
            // Mỗi bit đánh dấu một nút đang hiện để chỉ tính lại vị trí khi nhóm nút thay đổi.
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

        // Căn lại biểu tượng và chữ theo kích thước thực tế của một nút, có cách trình bày riêng cho nút hẹp.
        // LateUpdate gọi cho từng nút trên thanh đầu trang ở nhánh bố cục dành cho máy tính.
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

        // Cập nhật bố cục, hiệu ứng chuyển thẻ và bảng Gợi ý AI. Đến kỳ thì gọi PollNotificationsAsync để lấy thông báo mới.
        // Unity tự gọi hàm này mỗi khung hình sau Update. Bố cục di động chỉ được tính lại khi kích thước hoặc tỉ lệ thay đổi.
        private void LateUpdate()
        {
            if (_services == null || !_mapStage) return;

            if (!_notificationPolling && _services.Account?.IsSignedIn == true && !_services.MaintenanceActive &&
                (_services.Account as IAccountRevisions)?.InForeground != false &&
                (_notificationRevision != NotificationRevision || Time.unscaledTime >= _nextNotificationRefresh))
                _ = PollNotificationsAsync();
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
                foreach (var button in _mapHeaderActions)
                    FitHeaderAction(button);
                RefreshNotificationLabel();
                if (settingsButton)
                    LessonIconButton.FitArtwork(settingsButton, settingsButton.image.rectTransform.rect.width);
                UpdateAiRecommendation();
                return;
            }
            if (!journeyLayout.stage.gameObject.activeInHierarchy) return;

            // Giới hạn bản đồ trên điện thoại trong phần giao giữa vùng của canvas và vùng an toàn của màn hình.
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

        // Đổi vùng hiển thị từ đơn vị pixel sang hệ tọa độ của Canvas, rồi đặt vị trí, kích thước và thanh đầu trang của bản đồ.
        // LateUpdate gọi trên thiết bị di động khi bố cục lần đầu được áp dụng hoặc vùng hiển thị thay đổi.
        private void LayoutMobileMap(RectTransform parent, Rect area, float pixelsPerUnit, Camera camera)
        {
            const float width = 390;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, area.center, camera, out Vector2 center))
                return;
            Vector2 origin = RectTransformUtility.WorldToScreenPoint(camera, parent.position);
            Vector2 right = RectTransformUtility.WorldToScreenPoint(camera, parent.TransformPoint(Vector3.right));
            float parentPixelsPerUnit = Mathf.Max(.01f, Vector2.Distance(origin, right));
            _mobileMap = true;
            _mobileMapArea = area;
            _mobileMapParentSize = parent.rect.size;
            _mobileMapScale = pixelsPerUnit;
            // Tạm tắt bố cục tham chiếu vì phần dưới tự tính kích thước và vị trí bản đồ trên điện thoại.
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
            if (settingsButton && settingsButton.gameObject.activeSelf)
                LessonIconButton.Place(
                    settingsButton,
                    headerWidth - margin - settingsSize,
                    margin + (touch - settingsSize) / 2,
                    settingsSize);
            RefreshNotificationLabel();
            journeyLayout.SetMobileHeader(headerHeight);
        }

        // Mở hộp thoại cài đặt. Trước khi mở, đóng bảng Gợi ý AI, ẩn hộp thông tin bài học và tạm dừng Sandbox nếu đang mở.
        // Nút cài đặt do Initialize gắn sự kiện và SelectBottomTab khi người dùng chọn thẻ Cài đặt đều có thể gọi hàm này.
        private void OpenMapSettings()
        {
            if (!_mapSettings || _mapSettings.IsOpen) return;
            CloseAiRecommendation();
            if (lessonPopup)
                lessonPopup.Hide();
            if (_sandbox)
                _sandbox.Pause();
            _mapSettings.Show();
        }

        // Kiểm tra quyền mở Sandbox, tạo màn hình Sandbox và ẩn phần bản đồ cho đến khi người dùng đóng nó.
        // Được gọi từ nút Sandbox do Initialize đăng ký hoặc từ SelectBottomTab trên thiết bị di động.
        private void OpenSandbox()
        {
            if (!CanOpenTab(MapTab.Sandbox) ||
                _services.Navigation.IsLoading ||
                !journeyLayout ||
                !journeyLayout.stage ||
                _sandbox && _sandbox.isActiveAndEnabled)
                return;

            CloseAiRecommendation();
            if (lessonPopup)
                lessonPopup.Hide();
            _services.Audio.Play(AudioCue.UiOpen);
            _sandbox = SandboxScreen.Create(NavigationPageParent(), _services, HeadingFont, profile.font, () =>
            {
                journeyLayout.stage.gameObject.SetActive(true);
                _services.Audio.Play(AudioCue.UiClose);
                if (_sandbox)
                    Destroy(_sandbox.gameObject);
                _sandbox = null;
            });
            journeyLayout.stage.gameObject.SetActive(false);
            _sandbox.Show();
        }

        // Tạo bảng thông báo, hiển thị dữ liệu hiện có rồi gọi ReloadGameNotificationsAsync để lấy dữ liệu mới.
        // Được gọi khi bấm nút chuông. Initialize gắn nút trên thanh đầu trang, còn BuildAiHeader gắn nút chuông di động.
        private void OpenNotifications()
        {
            if (!CanOpenTab(MapTab.Notifications) || _services.Navigation.IsLoading || _nextActions) return;
            CloseAiRecommendation();
            if (lessonPopup)
                lessonPopup.Hide();
            _services.Audio.Play(AudioCue.UiOpen);
            _nextActions = NextActionsScreen.Create(NavigationPageParent(), HeadingFont, profile.font, CloseNotifications,
                launch => _ = OpenNotificationLesson(launch), OpenNotificationAssignment);
            RefreshNotifications();
            _ = PollNotificationsAsync();
        }

        // Mở đúng lớp và bài tập ghi trong thông báo sau khi kiểm tra quyền vào lớp và tài khoản sở hữu dữ liệu.
        // OpenNotifications truyền hàm này cho NextActionsScreen.Create. Bảng thông báo gọi lại khi bấm Xem bài giao hoặc Xem lớp học.
        private void OpenNotificationAssignment(GameNotification item)
        {
            if (_services.Navigation.IsLoading || _classroom || !journeyLayout || !journeyLayout.stage ||
                !(_services.Account?.CanJoinClassrooms == true || _services.Account is IInstructorPreview { CanPreviewAssignments: true }) ||
                _services.Account.AccountId != _gameNotificationOwner)
                return;
            // Lưu lớp và bài tập cần mở để màn hình lớp học có thể đi thẳng đến nội dung từ thông báo.
            CloseNotifications();
            _services.SetClassroomReturn(item.ClassroomId, item.AssignmentId);
            OpenClassroom();
        }

        // Đồng bộ tài khoản, lấy thông báo và gợi ý lượt chơi nếu cần, rồi gọi RefreshNotifications để cập nhật giao diện.
        // Initialize, OpenNotifications và OpenAiRecommendation gọi khi mở màn hình tương ứng. PollNotificationsAsync gọi theo chu kỳ.
        // OnAccountSyncChanged gọi khi đồng bộ kết thúc, còn CloseClassroom gọi khi người chơi quay về bản đồ.
        private async Task ReloadGameNotificationsAsync(bool refreshProgress = false)
        {
            int revision = NotificationRevision;
            var account = _services.Account;
            if (account?.IsSignedIn != true) return;

            int request = ++_gameNotificationRequest;
            var owner = account.AccountId;
            var progress = _services.Progress;
            var notifications = Array.Empty<GameNotification>();
            bool unavailable = false;

            // Sau mỗi await, kiểm tra yêu cầu còn mới nhất và tiến độ vẫn thuộc phiên đang hiển thị.
            // Hàm cục bộ của ReloadGameNotificationsAsync. Kiểm tra bản đồ còn tồn tại và yêu cầu còn khớp tài khoản, tiến độ hiện tại.
            // ReloadGameNotificationsAsync gọi sau các bước await và khi xử lý lỗi tải.
            bool Current() => this &&
                request == _gameNotificationRequest &&
                account.IsSignedIn &&
                account.AccountId == owner &&
                ReferenceEquals(progress, _services.Progress);

            try
            {
                await account.SyncAsync(refresh: refreshProgress);
                if (!Current()) return;
                notifications = account is IChallengeFeedbackAccount feedback
                    ? await feedback.LoadGameNotificationsAsync(destroyCancellationToken) : Array.Empty<GameNotification>();
                if (!Current()) return;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (GameServiceException)
            {
                if (!Current()) return;
                unavailable = true;
            }

            // Dùng lại gợi ý lượt chơi nếu tài khoản và kết quả trên bản đồ vẫn giống lần tải trước.
            var latestMapResult = Array.Find(notifications, item => item.IsMap);
            string resultKey = latestMapResult == null ? null : NotificationInbox.Key(latestMapResult);
            bool sameResult = _gameNotificationOwner == owner && _nextPlayResultKey == resultKey;
            var nextPlay = sameResult ? _nextPlaySuggestion : null;
            if (!sameResult && !unavailable) _nextPlayExpires = 0;
            // A successful 204 is a cacheable answer too. A failed request can be tried again.
            bool cached = sameResult && _nextPlayRevision == revision && Time.unscaledTime < _nextPlayExpires;
            if (!unavailable && !cached && (_nextActions || _aiPanel?.gameObject.activeSelf == true || resultKey != null) &&
                account is INextPlayAccount nextPlayAccount)
            {
                try
                {
                    nextPlay = await nextPlayAccount.LoadNextPlayAsync(destroyCancellationToken);
                    if (!Current()) return;
                    _nextPlayRevision = revision;
                    _nextPlayExpires = Time.unscaledTime + 120f;
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (GameServiceException) { if (Current()) _nextPlayExpires = 0; }
                if (!Current()) return;
            }

            // Nếu tải lỗi, giữ danh sách đã tải trước đó và báo trạng thái qua cờ unavailable.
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

        // Bọc ReloadGameNotificationsAsync bằng cờ _notificationPolling để các lượt tải định kỳ không chạy chồng lên nhau.
        // LateUpdate bắt đầu lượt tải này khi đến kỳ. Khối finally đặt lại cờ ngay cả khi lượt tải gặp lỗi.
        private async Task PollNotificationsAsync()
        {
            if (_notificationPolling || _services.MaintenanceActive ||
                (_services.Account as IAccountRevisions)?.InForeground == false) return;
            _notificationPolling = true;
            int revision = NotificationRevision;
            try
            {
                await ReloadGameNotificationsAsync();
                if (!this) return;
                _notificationRevision = revision;
                // Classroom notices can expire without a database write. Map-only results do not.
                _nextNotificationRefresh = _gameNotificationsUnavailable ? Time.unscaledTime + 60f :
                    Array.Exists(_gameNotifications, item => item.AssignmentId != null) ? Time.unscaledTime + 300f :
                    float.PositiveInfinity;
            }
            finally { _notificationPolling = false; }
        }

        // Ẩn và hủy bảng thông báo đang mở, phát tiếng đóng rồi xóa tham chiếu để có thể tạo bảng mới ở lần mở tiếp theo.
        // OpenNotifications truyền hàm này cho nút đóng. OpenNotificationAssignment, RefreshNotifications,
        // SelectBottomTab và OpenAiRecommendation cũng gọi khi cần dọn bảng đang mở.
        private void CloseNotifications()
        {
            if (!_nextActions) return;
            _services.Audio.Play(AudioCue.UiClose);
            _nextActions.gameObject.SetActive(false);
            Destroy(_nextActions.gameObject);
            _nextActions = null;
        }

        // Tìm bài học từ dữ liệu gợi ý và chuyển tiếp chế độ, độ khó cùng dữ liệu lượt chơi sang OpenLesson.
        // OpenNotifications truyền hàm này cho các nút chơi trong bảng thông báo. BuildAiPanel dùng nó cho nút Luyện bài này.
        private async Task OpenNotificationLesson(LessonLaunch launch)
        {
            if (!_services.IsSignedIn) return;
            var lesson = FindLesson(launch.LessonId);
            if (lesson == null) return;
            try
            {
                await OpenLesson(lesson, launch.Mode, launch.BubbleLevel, launch);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                SetRecommendationMessage("Chưa mở được màn chơi. Bạn có thể thử lại.");
            }
        }

        // Dùng dữ liệu đã tải để cập nhật số chưa đọc, nội dung bảng thông báo và bảng Gợi ý AI cho tài khoản hiện tại.
        // Được gọi bởi OpenNotifications, ReloadGameNotificationsAsync, RefreshAccountHeader và RefreshNotificationLanguage.
        private void RefreshNotifications()
        {
            var account = _services.Account;
            string owner = _services.IsSignedIn ? account?.AccountId : null;
            var inbox = _services.Notifications;

            // Khi đổi tài khoản, nạp lại dấu đã đọc và đóng các bảng thông báo của tài khoản cũ.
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
                if (owner == null)
                    _gameNotificationsUnavailable = false;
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

            // Hiện đề luyện cá nhân hóa ở bảng AI, còn các bước tiếp theo khác ở hộp thông báo.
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
            else
                SetAiRecommendation(owner, null, null, null);

            // Dùng khóa của từng mục để đối chiếu với danh sách đã đọc và tính số thông báo chưa đọc.
            var visibleFeed = GameNotification.ForBell(_gameNotifications, advice);
            var keys = new List<string>(visibleFeed.Length + 1);
            foreach (var item in visibleFeed)
                keys.Add(NotificationInbox.Key(item));
            if (advice?.IsActionable == true)
                keys.Add(NotificationInbox.AttemptKey(advice.attemptId));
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
            if (playSound && !WillAnnounceAi && _services.Audio.Enabled)
                _services.Audio.Play(AudioCue.Notification);
            RefreshNotificationLabel();
            if (_nextActions)
                _nextActions.Show(continuation, advice, bubbleTitle, journeyComplete,
                    visibleFeed, id => progress.LessonName(id, FindLesson(id)?.title ?? id), NextLessonAfterNotice,
                    _gameNotificationsUnavailable);
        }

        // Chuyển gợi ý lượt chơi đã tải thành LessonLaunch nếu bài, cấp độ và tính năng cần dùng vẫn hợp lệ.
        // RefreshNotifications gọi để quyết định có thể hiện gợi ý chơi tiếp hay cần tìm một bước khác.
        private LessonLaunch NextPlayLaunch(ProgressService progress, GameNotification latestResult)
        {
            // Kiểm tra lại bài và cấp độ theo tiến độ hiện tại trước khi biến gợi ý đã tải thành lượt chơi.
            var suggestion = _nextPlaySuggestion;
            if (suggestion == null || FindLesson(suggestion.LessonId) is not { } lesson || !catalog.CanPlayLesson(progress, lesson))
                return null;
            string title = progress.LessonName(lesson.id, lesson.title);
            if (!string.IsNullOrEmpty(suggestion.ExerciseId))
            {
                if (!_services.Account.FeatureEnabled("practice") || !_services.Account.FeatureEnabled("adaptive"))
                    return null;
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
            if (suggestion.ReasonCode != "review_history" && progress.IsMapRoundCleared(lesson.id, level))
                return null;
            bool intro = suggestion.ReasonCode == "route" && latestResult?.IsCompleted == true &&
                NextLessonAfterNotice(latestResult) is { ProgressionDemo: true } next && next.LessonId == lesson.id;
            return new LessonLaunch(lesson.id, title, intro ? LearningMode.Demo : LearningMode.Challenge,
                bubbleLevel: level, progressionDemo: intro, nextPlayReasonCode: suggestion.ReasonCode);
        }

        // Tự chọn lượt chơi tiếp theo từ kết quả gần nhất hoặc từ tiến độ chung khi thiếu gợi ý lượt chơi hợp lệ.
        // RefreshNotifications gọi khi hành trình chưa hoàn thành và NextPlayLaunch không trả về lượt chơi.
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
            // Nếu kết quả gần nhất không cho ra bước tiếp theo, thử tiếp tục hành trình từ tiến độ hiện tại.
            return catalog.Resume(progress) ?? catalog.NextJourneyDemo(progress);
        }

        // Tìm bài có thể chơi sau kết quả trong thông báo. Ưu tiên bản minh họa của bài vừa được mở khóa nếu tìm được.
        // NextPlayLaunch và RecommendMapLesson gọi trực tiếp. RefreshNotifications cũng truyền hàm này cho NextActionsScreen.Show.
        private LessonLaunch NextLessonAfterNotice(GameNotification item)
        {
            // Ưu tiên bản minh họa của bài được mở khóa bởi chính lượt chơi trong thông báo.
            var progress = _services.Progress;
            if (Guid.TryParse(item.AttemptId, out var attempt) && progress.UnlockedLessonForAttempt(attempt) is { } unlocked)
                return catalog.MapDemoForLesson(progress, unlocked)?.Demo;
            return item.Level is int level && ChallengeProgression.CanOpenNextLesson(progress, item.LessonId, level)
                ? catalog.NextPlayableLesson(progress, item.LessonId) : null;
        }

        // Tạo hoặc mở màn hình hồ sơ rồi ẩn phần bản đồ. Từ hồ sơ, người chơi có thể tiếp tục một bài hoặc mở trang tài khoản.
        // BindProfile đăng ký hàm này để xử lý thao tác bấm khung ảnh đại diện.
        private void OpenProfile()
        {
            if (_services.Navigation.IsLoading) return;
            CloseAiRecommendation();
            if (lessonPopup)
                lessonPopup.Hide();
            _services.Audio.Play(AudioCue.UiOpen);
            if (!_profileScreen)
                _profileScreen = PlayerProfileScreen.Create(transform, _services, catalog, HeadingFont, profile.font,
                    lesson => OpenLesson(lesson, LearningMode.Challenge), OpenProfileAccount, CloseProfile);
            journeyLayout.stage.gameObject.SetActive(false);
            _profileScreen.Show();
        }

        // Mở bảng xếp hạng khi tài khoản có quyền, ẩn bản đồ và đăng ký hiện lại bản đồ khi đóng bảng.
        // Được gọi từ nút xếp hạng do Initialize gắn hoặc từ SelectBottomTab khi chọn thẻ Xếp hạng.
        private void OpenLeaderboard()
        {
            var account = _services.Account;
            if (_services.Navigation.IsLoading || !journeyLayout || !journeyLayout.stage || _leaderboard ||
                account?.IsSignedIn != true || !account.LeaderboardEnabled)
                return;
            CloseAiRecommendation();
            if (lessonPopup)
                lessonPopup.Hide();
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

        // Kiểm tra quyền vào lớp hoặc xem trước bài giao, tạo màn hình lớp học rồi ẩn bản đồ.
        // Được gọi từ nút lớp học, SelectBottomTab và OpenNotificationAssignment.
        // Initialize cũng gọi với returningFromLesson khi có thông tin quay về lớp sau một bài.
        private void OpenClassroom(bool returningFromLesson = false)
        {
            var account = _services.Account;
            bool preview = (account as IInstructorPreview)?.CanPreviewAssignments == true;
            // Khi quay về từ bài học, scene bản đồ có thể đã sẵn sàng dù bộ điều hướng vẫn đang báo tải.
            if (_classroom ||
                (!returningFromLesson && _services.Navigation.IsLoading) ||
                !journeyLayout ||
                !journeyLayout.stage ||
                account?.IsSignedIn != true ||
                (!account.CanJoinClassrooms && !preview))
                return;

            if (lessonPopup)
                lessonPopup.Hide();
            _services.Audio.Play(AudioCue.UiOpen);
            var parent = NavigationPageParent();
            _classroom = ClassroomScreen.Create(parent, _services, catalog, HeadingFont, profile.font, CloseClassroom,
                parent == _navigationPages);
            journeyLayout.stage.gameObject.SetActive(false);
        }

        // Đóng màn hình lớp, hiện lại bản đồ và tải lại thông báo để cập nhật nội dung liên quan đến lớp.
        // OpenClassroom truyền hàm này cho ClassroomScreen.Create để gọi khi quay về. SelectBottomTab cũng gọi khi đổi thẻ.
        private void CloseClassroom()
        {
            if (!_classroom) return;
            _classroom.gameObject.SetActive(false);
            journeyLayout.stage.gameObject.SetActive(true);
            _services.Audio.Play(AudioCue.UiClose);
            Destroy(_classroom.gameObject);
            _classroom = null;
            _ = PollNotificationsAsync();
        }

        // Hiện lại bản đồ và phát âm thanh khi người chơi quay về từ hồ sơ.
        // OpenProfile truyền hàm này cho PlayerProfileScreen.Create để màn hình hồ sơ gọi qua nút quay lại.
        private void CloseProfile()
        {
            journeyLayout.stage.gameObject.SetActive(true);
            _services.Audio.Play(AudioCue.UiClose);
        }

        // Đăng xuất nếu người chơi đang đăng nhập, sau đó mở màn hình đăng nhập.
        // Initialize truyền hàm này cho hộp thoại Cài đặt. OpenProfile và OpenLeaderboard truyền cho thao tác tài khoản trên màn hình của họ.
        private async Task OpenProfileAccount()
        {
            if (_services.Navigation.IsLoading) return;
            if (_services.IsSignedIn)
                await _services.SignOutAsync();
            await _services.OpenLoginAsync();
        }

        // Cập nhật ảnh đại diện, quyền hiển thị nút và thông báo. Đóng Sandbox hoặc bảng xếp hạng nếu quyền không còn phù hợp.
        // Refresh gọi khi làm mới bản đồ. Initialize còn đăng ký hàm này cho sự kiện ProfileChanged của tài khoản.
        private void RefreshAccountHeader()
        {
            if (_mapAvatar)
                _mapAvatar.Show(_services.Profile);
            var account = _services.Account;
            RefreshHeaderActionVisibility();
            if (_classroomAction)
            {
                var label = _classroomAction.GetComponentInChildren<TMP_Text>(true);
                if (label)
                    label.text = "Lớp học";
            }

            RefreshNotifications();
            if (_leaderboard)
                _leaderboard.RefreshFeatures();
            if (_sandbox && !CanOpenTab(MapTab.Sandbox))
                _sandbox.Close();
            if (_leaderboard && account?.FeatureEnabled("leaderboard") == false)
                _leaderboard.Close();
        }

        // Khi tiến độ đổi, cập nhật cả bản đồ lẫn hộp thông tin bài đang mở để trạng thái nút chơi khớp nhau.
        // Initialize đăng ký hàm này cho sự kiện Changed của dịch vụ tiến độ, nên nó chạy khi dữ liệu tiến độ thay đổi.
        private void RefreshProgress()
        {
            Refresh();
            if (!lessonPopup || !lessonPopup.IsShowingLesson) return;
            var lesson = FindLesson(_selectedLesson);
            if (lesson == null) return;
            var state = DescribeLesson(lesson);
            lessonPopup.RefreshLesson(state.Name, state.Status, state.CanStart);
        }

        // Cập nhật bản đồ theo trạng thái đồng bộ. Khi quá trình vừa kết thúc, tải thêm thông báo mới.
        // Initialize đăng ký hàm này cho sự kiện SyncChanged của tài khoản.
        private void OnAccountSyncChanged()
        {
            bool pending = !string.IsNullOrEmpty(_services.Account.SyncStatus);
            // Chỉ tải lại thông báo ở thời điểm đồng bộ vừa kết thúc.
            bool finished = _syncWasPending && !pending;
            _syncWasPending = pending;
            Refresh();
            if (finished)
                _ = PollNotificationsAsync();
        }

        // Cập nhật đầu trang, bộ đếm số bài, thanh tiến độ và trạng thái các nút bài học từ dữ liệu hiện tại.
        // Initialize gọi khi mở bản đồ. RefreshProgress, OnAccountSyncChanged và ShowLesson gọi khi cần cập nhật lại.
        private void Refresh()
        {
            RefreshAccountHeader();
            var configuration = _services.Account?.Settings;
            bool labelsChanged = false;
            var finishedTopics = new HashSet<string>(StringComparer.Ordinal);
            // Gộp số bài hoàn thành theo từng chủ đề để cập nhật nhãn, thanh tiến độ và thành tựu.
            int total = 0, finished = 0;
            for (int i = 0; i < catalog.topics.Length; i++)
            {
                var topic = catalog.topics[i];
                if (configuration != null && i < topicButtons.Length && topicButtons[i])
                    topicButtons[i].GetComponentInChildren<TMP_Text>(true).text = configuration.TopicName(topic.id, topic.title);
                int completed = 0;
                foreach (LessonDefinition lesson in catalog.topics[i].lessons)
                    if (_services.Progress.IsCompleted(lesson.id))
                        completed++;
                int count = catalog.topics[i].lessons.Length;
                total += count;
                finished += completed;
                if (count > 0 && completed == count)
                    finishedTopics.Add(topic.id);
                if (topicCounts != null && i < topicCounts.Length && topicCounts[i])
                    topicCounts[i].text = $"{completed}/{count}";
            }

            // Với người chơi chưa đăng nhập, tính thành tựu bản đồ từ tiến độ lưu trên thiết bị.
            if (!_services.IsSignedIn)
            {
                var guest = _services.GuestProgress;
                long eligible = AchievementCatalog.EligibleMap(finished, total, finishedTopics,
                    guest.GuestProfile.LongestStreak(), guest.IsCompleted);
                try
                {
                    _services.RecordLocalAchievements(eligible);
                }
                catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException)
                {
                    Debug.LogWarning("Could not save guest achievements (" + error.GetType().Name + ").");
                }
            }

            // Dòng chữ trên bản đồ ưu tiên trạng thái đồng bộ khi tài khoản có thông tin cần hiển thị.
            string syncStatus = _services.Account?.SyncStatus;
            profile.text = string.IsNullOrEmpty(syncStatus)
                ? $"<b>{_services.Progress.CompletedCount}</b> / {total} lessons"
                : syncStatus == "Đang đồng bộ…" ? syncStatus : "Chưa đồng bộ";
            if (progressFill)
                progressFill.fillAmount = total > 0 ? (float)_services.Progress.CompletedCount / total : 0;

            // Cập nhật tên và trạng thái bài học cả ở các nhánh đang thu gọn để chúng sẵn sàng khi mở.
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
                                view.SetState(
                                    accessible && _services.Progress.HasClearedAllLessonRounds(lesson.id),
                                    accessible && catalog.CanPlayLesson(_services.Progress, lesson),
                                    i + 1,
                                    _selectedLesson == lesson.id);
                            }
                }

            // Chỉ yêu cầu bố cục cập nhật nhãn khi tên hiển thị của ít nhất một bài thay đổi.
            if (labelsChanged && journeyLayout)
                journeyLayout.RefreshLabels();
        }

        // Mở hoặc thu gọn nhánh chủ đề và cập nhật phần mô tả trạng thái từng bài trong chủ đề đó.
        // Được gọi khi bấm nút chủ đề. Initialize gắn hàm xử lý giữ chỉ số chủ đề tương ứng cho từng nút.
        private void SelectTopic(int index)
        {
            if (index < 0 || index >= catalog.topics.Length) return;
            _services.Audio.PlayTap();

            // Bấm lại chủ đề đang mở thì thu gọn nhánh và đưa lựa chọn về -1.
            _selectedTopic = _selectedTopic == index ? -1 : index;
            if (topicPopup)
                topicPopup.SetActive(false);
            if (lessonPopup)
                lessonPopup.Hide();
            if (journeyLayout)
                journeyLayout.SetExpanded(_selectedTopic, animate: true);
            else if (topicBranches != null)
                for (int i = 0; i < topicBranches.Length; i++)
                {
                    if (topicBranches[i])
                        topicBranches[i].SetActive(i == _selectedTopic);
                    if (topicToggles != null && i < topicToggles.Length && topicToggles[i])
                    {
                        topicToggles[i].sprite = i == _selectedTopic ? expandedToggle : collapsedToggle;
                    }
                }

            TopicDefinition topic = catalog.topics[index];
            var text = new StringBuilder(_services.Account?.Settings.TopicName(topic.id, topic.title) ?? topic.title)
                .AppendLine()
                .AppendLine();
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

        // Tạo thêm nút và nhánh nối cho bài luyện tổng hợp của Stack hoặc Queue, rồi đưa nút mới vào danh sách bài.
        // Initialize gọi trước khi gắn sự kiện bấm nút. ProjectValidation.ValidateMapLessonNodes cũng gọi khi kiểm tra prefab bản đồ trong Editor.
        public void AddCollectionRoutes()
        {
            if (!catalog || lessonButtons == null) return;
            // Dùng nút thứ ba của nhánh Stack hoặc Queue làm mẫu cho bài luyện tổng hợp thứ tư.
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
                // Tạo sự kiện bấm mới cho nút sao chép để Initialize có thể gắn đúng hành vi của bài mới.
                button.onClick = new Button.ButtonClickedEvent();
                buttons.Add(button);
                Array.Resize(ref branch.lessons, 4);
                branch.lessons[3] = node;
            }
            lessonButtons = buttons.ToArray();
        }

        // Tra định nghĩa bài trong catalog theo ID. Trả về null nếu không tìm thấy.
        // Được gọi bởi RefreshNotifications, NextPlayLaunch, RecommendMapLesson và OpenNotificationLesson khi xử lý gợi ý.
        // RefreshProgress, AddCollectionRoutes và ShowLesson cũng dùng để tra dữ liệu cho giao diện bản đồ.
        private LessonDefinition FindLesson(string id)
        {
            foreach (TopicDefinition topic in catalog.topics)
                foreach (LessonDefinition lesson in topic.lessons)
                    if (lesson.id == id) return lesson;
            return null;
        }

        // Tạo bộ ba gồm tên bài, lời giải thích trạng thái và cờ cho biết người chơi có thể bắt đầu hay không.
        // ShowLesson gọi khi mở hộp thông tin. RefreshProgress gọi để cập nhật hộp thông tin đang mở khi tiến độ thay đổi.
        private (string Name, string Status, bool CanStart) DescribeLesson(LessonDefinition lesson)
        {
            var progress = _services.Progress;
            string name = progress.LessonName(lesson.id, lesson.title);
            // Lý do đầu tiên khớp sẽ xuất hiện trong hộp thông tin và quyết định trạng thái nút bắt đầu.
            if (!lesson.hasPlayableContent) return (name, "Bài học đang được phát triển.", false);
            if (!_services.CanAccessLesson(lesson.id)) return (name, "Đăng nhập để chơi bài này.", false);
            if (!progress.LessonPublished(lesson.id))
                return (name, "Bài học không còn được phát hành. Tiến độ trước đây của bạn vẫn được lưu.", false);
            if (!catalog.CanPlayLesson(progress, lesson))
                return (name, "Hoàn thành bài tiên quyết để mở khóa bài này.", false);
            return (name, "", true);
        }

        // Đánh dấu bài được chọn, cập nhật bản đồ rồi mở hộp thông tin cạnh nút bài học. Hộp thông tin có thể hiện lời mời đăng nhập hoặc lỗi.
        // Được gọi khi bấm nút bài học do Initialize gắn sự kiện. OpenLessonLogin, StartLesson và OpenLesson cũng gọi để mở lại hộp thông tin khi cần.
        private void ShowLesson(string id, string error = null)
        {
            var lesson = FindLesson(id);
            if (lesson == null) return;
            var state = DescribeLesson(lesson);
            _selectedLesson = id;
            Refresh();

            // Hộp thông tin bám theo vị trí nút của bài đang được xem trên bản đồ.
            var anchor = Array.Find(lessonButtons, button => button.name == "Lesson_" + id);
            if (!lessonPopup || !anchor) return;
            if (lesson.hasPlayableContent && !_services.CanAccessLesson(id))
                lessonPopup.ShowInformation(
                    state.Name,
                    error ?? state.Status,
                    (RectTransform)anchor.transform,
                    "Đăng nhập",
                    () => _ = OpenLessonLogin(id));
            else
                lessonPopup.ShowLesson(state.Name, error ?? state.Status, state.CanStart, (RectTransform)anchor.transform);
        }

        // Mở màn hình đăng nhập theo yêu cầu của một bài học. Nếu mở thất bại và bản đồ còn tồn tại, hiện lỗi trong hộp thông tin bài.
        // ShowLesson gắn hàm này vào nút Đăng nhập của hộp thông tin khi bài yêu cầu tài khoản.
        private async Task OpenLessonLogin(string id)
        {
            if (_services.IsSignedIn) return;
            try
            {
                await _services.OpenLoginAsync();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (this)
                    ShowLesson(id, "Chưa mở được trang đăng nhập. Hãy thử lại.");
            }
        }

        // Hộp thông tin chỉ gửi chế độ chơi. ID của bài đã được lưu trong _selectedLesson khi mở hộp thông tin.
        // Tìm bài được chọn rồi gọi OpenLesson với chế độ Demo hoặc Thử thách.
        // Initialize đăng ký hàm này cho sự kiện MapLessonPopup.Requested, được phát khi người chơi chọn chế độ trong hộp thông tin.
        private async void StartLesson(LearningMode mode)
        {
            if (_services == null || _services.Navigation.IsLoading) return;
            foreach (TopicDefinition topic in catalog.topics)
                foreach (LessonDefinition lesson in topic.lessons)
                    if (lesson.id == _selectedLesson)
                    {
                        try
                        {
                            await OpenLesson(lesson, mode);
                        }
                        catch (Exception exception)
                        {
                            Debug.LogException(exception);
                            if (this)
                                ShowLesson(lesson.id);
                        }
                        return;
                    }
        }

        // Điều phối việc bắt đầu lượt chơi, từ kiểm tra quyền và chọn độ khó đến chuẩn bị dữ liệu và chuyển sang scene Learning.
        // Được gọi từ StartLesson, OpenNotificationLesson hoặc khi người chơi chọn chơi bài trong hồ sơ do OpenProfile mở.
        // Khi lỗi xuất hiện trên màn hình tải, nút Thử lại gọi chính hàm này với dữ liệu của lượt chơi vừa chọn.
        private async Task OpenLesson(
            LessonDefinition lesson,
            LearningMode mode,
            int? bubbleLevel = null,
            LessonLaunch notification = null)
        {
            bool fromNotification = notification != null;
            var exercise = notification?.PracticeExercise;
            if (_openingLesson || _services.Navigation.IsLoading || !lesson.hasPlayableContent) return;
            if (!_services.CanAccessLesson(lesson.id))
            {
                ShowLesson(lesson.id);
                return;
            }

            // Giữ cờ này trong lúc mở bài để các lần bấm liên tiếp không khởi động thêm lượt chơi.
            _openingLesson = true;
            var progress = _services.Progress;
            var account = _services.Account;
            bool loading = false, keepError = false;
            // Hộp chọn độ khó chỉ dành cho lượt thử thách thông thường chưa có sẵn cấp độ.
            bool needsDifficulty = mode == LearningMode.Challenge && !fromNotification && !bubbleLevel.HasValue &&
                exercise == null && progress.OffersDifficultyChoice(lesson.id);

            // Tải lại quy tắc bài học trước khi kiểm tra bài còn chơi được và xử lý kết quả thắng đang chờ.
            // Hàm cục bộ của OpenLesson, được gọi sau StartLoading và trước khi ghi yêu cầu mở lượt chơi.
            async Task PrepareLesson(CancellationToken cancellation)
            {
                if (account != null)
                {
                    try
                    {
                        await account.RefreshLessonRulesAsync(progress, cancellation);
                    }
                    // Nếu có chế độ ngoại tuyến, lỗi kết nối ở bước này vẫn cho phép tiếp tục kiểm tra bằng dữ liệu hiện có.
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

            // Trong lúc chờ, bản đồ có thể đã bị đóng hoặc người chơi đã đổi hồ sơ.
            // Hủy việc chuẩn bị nếu màn hình đã bị hủy, quyền bị thu hồi, tiến độ đã đổi hoặc trò chơi đang chuyển scene.
            // PrepareLesson gọi hàm cục bộ này sau bước tải quy tắc và sau khi xử lý kết quả thắng đang chờ.
            void CheckContext()
            {
                if (!this || _services.AccessRevoked || !ReferenceEquals(progress, _services.Progress) || _services.Navigation.IsLoading)
                    throw new OperationCanceledException();
            }

            // Tạo màn hình tải nếu cần, hiển thị thông báo tải bài và ghi nhận rằng quá trình tải đã bắt đầu.
            // OpenLesson gọi hàm cục bộ này sau bước chọn độ khó nếu có, ngay trước PrepareLesson.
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
                    if (restorePopup)
                        lessonPopup.Hide();
                    bubbleLevel = await ChallengeDifficultyPicker.ChooseAsync(transform, progress, lesson.id, HeadingFont, profile.font);

                    // Nếu người chơi hủy chọn độ khó, mở lại hộp thông tin trước đó và đưa tiêu điểm về nút Thử thách.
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
                        !progress.CanSelectDifficulty(lesson.id, bubbleLevel.Value))
                        return;
                }

                // Truyền destroyCancellationToken để dừng khâu chuẩn bị nếu Unity hủy WorldMapFlow.
                StartLoading();
                await PrepareLesson(destroyCancellationToken);

                // Gợi ý có thể đã cũ sau khi đồng bộ, nên kiểm tra lại cấp độ trước khi chuyển màn hình.
                if (fromNotification && exercise == null && bubbleLevel is int plannedLevel &&
                    !progress.CanStartMapRound(lesson.id, plannedLevel))
                {
                    SetRecommendationMessage("Màn này chưa mở. Hãy làm mới gợi ý.");
                    return;
                }
                if (!fromNotification && bubbleLevel is int selectedLevel && !progress.CanSelectDifficulty(lesson.id, selectedLevel))
                    throw new GameServiceException("Màn này chưa mở. Hãy thử lại.");

                // Lưu yêu cầu mở bài trước khi chuyển màn hình để scene Learning biết cần nạp lượt chơi nào.
                if (exercise != null)
                {
                    if (account?.IsSignedIn != true || !account.FeatureEnabled("practice") || !account.FeatureEnabled("adaptive"))
                        throw new GameServiceException("Đề luyện AI hiện chưa khả dụng.");
                    _services.SelectPracticeLesson(exercise, notification.RecommendationId);
                }
                else if (notification?.ProgressionDemo == true || notification?.MapExerciseId != null)
                    _services.SelectMapLesson(notification);
                else
                    _services.SelectLesson(lesson.id, progress.LessonName(lesson.id, lesson.title), mode, bubbleLevel: bubbleLevel);
                await _services.Navigation.NavigateAsync(AppScene.Learning);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (!this) return;
                string message = error is GameServiceException ? error.Message : "Chưa tải được lượt chơi.";
                if (error is not GameServiceException)
                    Debug.LogException(error);
                if (loading)
                {
                    // Giữ màn hình tải ở trạng thái báo lỗi để người chơi có thể thử lại hoặc quay về.
                    keepError = true;
                    _lessonLoading.ShowError(message, () => _ = OpenLesson(lesson, mode, bubbleLevel, notification), () =>
                    {
                        _lessonLoading.Hide();
                        if (this && !fromNotification)
                            ShowLesson(lesson.id);
                    });
                }
                else if (fromNotification)
                         SetRecommendationMessage(message);
                else
                    ShowLesson(lesson.id, message);
            }
            finally
            {
                if (!keepError)
                    _lessonLoading?.Hide();
                _openingLesson = false;
            }
        }

        // Ẩn màn hình tải bài nếu có và gỡ các đăng ký sự kiện của component bản đồ.
        // Unity tự gọi khi hủy component, chẳng hạn khi scene bản đồ được dỡ khỏi trò chơi.
        private void OnDestroy()
        {
            _lessonLoading?.Hide();
            if (lessonPopup)
                lessonPopup.Requested -= StartLesson;
            if (_services == null) return;
            // Gỡ các sự kiện đã đăng ký trong Initialize khi Unity hủy component bản đồ.
            GameLanguage.Changed -= RefreshNotificationLanguage;
            _initialProgress.Changed -= RefreshProgress;
            if (_services.Account != null)
            {
                _services.Account.SyncChanged -= OnAccountSyncChanged;
                _services.Account.ProfileChanged -= RefreshAccountHeader;
            }
        }

        // Phát tiếng bấm và yêu cầu bộ điều hướng về scene Entry nếu trò chơi chưa chuyển màn hình.
        // Initialize gắn hàm này cho nút Trang chủ. Nút chuông di động trong BuildAiHeader cũng dùng khi không thể mở Thông báo.
        private async void GoHome()
        {
            if (_services.Navigation.IsLoading) return;
            _services.Audio.PlayTap();
            try
            {
                await _services.Navigation.NavigateAsync(AppScene.Entry);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (this)
                    details.text = "Chưa mở được trang chủ. Hãy thử lại.";
            }
        }
    }
}
