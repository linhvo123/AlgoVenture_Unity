using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.WorldMap.MapBranchView;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class PlayerProfileScreen : MonoBehaviour
    {
        private static readonly string[] TopicArt = { "array", "linked", "stack", "queue", "tree", "graph" };
        private ApplicationServices _services;
        private ProgressService _progress;
        private CurriculumCatalog _catalog;
        private TMP_FontAsset _heading, _bodyFont;
        private Func<LessonDefinition, Task> _continue;
        private Func<Task> _accountAction;
        private Action _backAction;
        private RectTransform _host, _window, _viewport, _content, _identity, _avatarFrame, _journey, _collection;
        private ScrollRect _scroll;
        private ProfileAvatarView _avatar;
        private Button _back, _settings, _account, _photo, _edit, _next;
        private EditProfileDialog _profileEditor;
        private CanvasGroup _profileControls;
        private TMP_Text _title, _name, _medalCount, _topicCount, _streak, _progressTitle, _progressCount, _nextTitle, _nextState, _badgeTitle, _badgeDetail, _notice;
        private RectTransform _track, _nextCard, _badgeDetailCard;
        private TMP_Text _earnedDetails;
        private Image _fill;
        private Button[] _topics;
        private Image[] _topicOutlines, _topicMarks, _topicSelections;
        private RawImage _nextTopicIcon, _logoutIcon;
        private Image _nextActionIcon;
        private Material _lockedMedalMaterial;
        private TMP_Text[] _topicNames, _topicCounts;
        private const int BadgeColumns = 4, BadgesPerPage = 8;
        private int _badgePage;
        private Button _previousBadges, _nextBadges;
        private TMP_Text _badgePageText;
        private readonly Button[] _badges = new Button[AchievementCatalog.Definitions.Count];
        private readonly RawImage[] _medals = new RawImage[AchievementCatalog.Definitions.Count], _badgeStates = new RawImage[AchievementCatalog.Definitions.Count];
        private readonly Image[] _badgeMarkers = new Image[AchievementCatalog.Definitions.Count];
        private readonly TMP_Text[] _badgeNames = new TMP_Text[AchievementCatalog.Definitions.Count];
        private LessonDefinition _nextLesson;
        private int _selectedTopic, _selectedBadge = -1;
        private Vector2 _lastSize;
        private Rect _lastSafeArea;
        private float _lastDpi;
        private bool _mobileProfile;
        private bool _busy;

        internal static PlayerProfileScreen Create(Transform parent, ApplicationServices services, CurriculumCatalog catalog,
            TMP_FontAsset heading, TMP_FontAsset bodyFont, Func<LessonDefinition, Task> next, Func<Task> accountAction, Action back)
        {
            var host = Rect(parent, "Player Profile");
            Fill(host);
            var screen = host.gameObject.AddComponent<PlayerProfileScreen>();
            screen._host = host;
            screen._services = services;
            screen._progress = services.Progress;
            screen._catalog = catalog;
            screen._heading = heading;
            screen._bodyFont = bodyFont;
            screen._continue = next;
            screen._accountAction = accountAction;
            screen._backAction = back;
            screen.Build();
            screen._progress.Changed += screen.Refresh;
            if (services.Account != null)
            {
                services.Account.ProfileChanged += screen.Refresh;
                services.Account.SyncChanged += screen.Refresh;
            }
            host.gameObject.SetActive(false);
            return screen;
        }

        internal void Show()
        {
            if (_busy) return;
            if (_profileEditor) _profileEditor.gameObject.SetActive(false);
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            _selectedTopic = Array.FindIndex(_catalog.topics, topic => NextLesson(topic, allowReplay: false) != null);
            _selectedTopic = Mathf.Max(0, _selectedTopic);
            _selectedBadge = -1;
            _badgePage = 0;
            _lastSize = Vector2.zero;
            Notice("");
            Layout();
            _scroll.verticalNormalizedPosition = 1;
            Refresh();
            if (_services.Account?.IsSignedIn == true) _ = _services.Account.SyncAsync(refresh: true);
        }

        private void Build()
        {
            var background = gameObject.AddComponent<Image>();
            background.color = new Color32(145, 145, 255, 255);
            var shadow = Surface(transform, "Window shadow", Ink, radius: 32);
            var window = Outline(shadow.transform, "Profile window", Lilac, Ink, 4, radius: 32, highlight: 4);
            Depth(window, new Color32(165, 139, 201, 255), 7);
            _window = window.rectTransform;
            _profileControls = window.gameObject.AddComponent<CanvasGroup>();
            Fill(_window);
            _window.anchoredPosition = Vector2.up * 11;

            _back = LessonIconButton.Create(_window, "Back to map", "icon-back", () =>
            {
                gameObject.SetActive(false);
                _backAction();
            });
            var settings = GameSettingsDialog.Create(_host, _services, _heading, _bodyFont);
            _settings = LessonIconButton.Create(_window, "Settings", "icon-settings", settings.Show);
            _settings.gameObject.AddComponent<ButtonFeedback>();
            _title = Text(_window, _heading, "Hồ sơ người chơi", 28);
            _title.enableAutoSizing = true;
            _title.fontSizeMin = 14;
            _account = LabelButton(_window, "Account", OpenAccount);
            _logoutIcon = Art(_account.transform, "Logout icon", "logout");
            _logoutIcon.rectTransform.anchorMin = _logoutIcon.rectTransform.anchorMax = new Vector2(0, .5f);
            _logoutIcon.rectTransform.anchoredPosition = new Vector2(18, 2);
            _logoutIcon.rectTransform.sizeDelta = Vector2.one * 17;
            _notice = Text(_window, _bodyFont, "", 14);

            _viewport = Rect(_window, "Profile viewport");
            _viewport.gameObject.AddComponent<RectMask2D>();
            var viewportTarget = _viewport.gameObject.AddComponent<Image>();
            viewportTarget.color = Color.clear;
            viewportTarget.canvasRenderer.cullTransparentMesh = false;
            _content = Rect(_viewport, "Profile content");
            _scroll = _viewport.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = _viewport;
            _scroll.content = _content;
            _scroll.horizontal = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 42;

            _identity = Surface(_content, "Identity", new Color32(237, 227, 255, 255), radius: 24).rectTransform;
            var ring = Outline(_identity, "Avatar frame", new Color32(215, 196, 244, 255),
                new Color32(118, 82, 143, 255), 3, circle: true);
            Depth(ring, new Color32(181, 154, 207, 255), 5);
            _avatarFrame = ring.rectTransform;
            _avatar = ProfileAvatarView.Create(_avatarFrame, _heading, 64);
            Fill((RectTransform)_avatar.transform, 5);
            _photo = IconButton(_identity, "Change avatar", "camera", PickAvatar, circle: true, raised: false);
            _name = Text(_identity, _heading, "", 28, localize: false);
            _name.richText = false;
            _name.enableAutoSizing = true;
            _name.fontSizeMin = 16;
            _name.fontSizeMax = 28;
            _edit = IconButton(_identity, "Edit profile", "edit", OpenProfileEditor,
                new Color32(216, 195, 242, 255), raised: false);
            _medalCount = Text(_identity, _heading, "", 13);
            _topicCount = Text(_identity, _heading, "", 13);
            _medalCount.color = _topicCount.color = Plum;
            _streak = Text(_identity, _heading, "", 14);
            _streak.color = new Color32(149, 80, 46, 255);

            _journey = Rect(_content, "Learning progress");
            _progressTitle = Text(_journey, _heading, "Tiến trình", 22, TextAlignmentOptions.MidlineLeft);
            _progressCount = Text(_journey, _heading, "", 16, TextAlignmentOptions.MidlineRight);
            _track = Outline(_journey, "Overall progress", new Color32(190, 167, 217, 255), Plum, 1.5f, radius: 8).rectTransform;
            _fill = Surface(_track, "Completed", Green, radius: 5);
            _fill.rectTransform.anchorMin = Vector2.zero;
            _fill.rectTransform.offsetMin = new Vector2(3, 3);
            BuildTopics();
            _nextCard = Rect(_journey, "Next lesson");
            var frame = _nextCard.gameObject.AddComponent<ProfileDashedFrame>();
            frame.color = new Color32(170, 138, 198, 255);
            frame.raycastTarget = false;
            _nextTopicIcon = Art(_nextCard, "Next topic", null);
            _nextState = Text(_nextCard, _heading, "", 11, TextAlignmentOptions.MidlineLeft);
            _nextState.color = Plum;
            _nextTitle = Text(_nextCard, _heading, "", 20, TextAlignmentOptions.MidlineLeft);
            _next = LabelButton(_nextCard, "Play next lesson", Continue);
            _next.GetComponentInChildren<TMP_Text>().rectTransform.offsetMax = new Vector2(-32, -4);
            _nextActionIcon = Rect(_next.transform, "Lesson action icon").gameObject.AddComponent<Image>();
            _nextActionIcon.preserveAspect = true;
            _nextActionIcon.raycastTarget = false;
            var arrow = _nextActionIcon.rectTransform;
            arrow.anchorMin = arrow.anchorMax = new Vector2(1, .5f);
            arrow.anchoredPosition = new Vector2(-18, 2);
            arrow.sizeDelta = Vector2.one * 20;

            _collection = Rect(_content, "Achievements");
            _badgeTitle = Text(_collection, _heading, "Thành tựu", 22, TextAlignmentOptions.MidlineLeft);
            BuildBadges();
            _badgeDetailCard = Surface(_collection, "Achievement details", Pale).rectTransform;
            _badgeDetail = Text(_badgeDetailCard, _bodyFont, "", 14);
            Fill(_badgeDetail.rectTransform, 6);
            _earnedDetails = Text(_collection, _bodyFont, "", 14, TextAlignmentOptions.TopLeft, localize: false);
            _earnedDetails.richText = false;
            _earnedDetails.textWrappingMode = TextWrappingModes.Normal;
        }

        private void BuildTopics()
        {
            int count = _catalog.topics.Length;
            _topics = new Button[count];
            _topicOutlines = new Image[count];
            _topicMarks = new Image[count];
            _topicSelections = new Image[count];
            _topicNames = new TMP_Text[count];
            _topicCounts = new TMP_Text[count];
            for (int i = 0; i < count; i++)
            {
                int index = i;
                var button = _topics[i] = Action(_journey, _catalog.topics[i].title, Color.clear, () =>
                {
                    _services.Audio.PlayTap();
                    _selectedTopic = index;
                    Refresh();
                }, visible: false);
                _topicSelections[i] = Outline(button.transform, "Selected topic", Lilac,
                    new Color32(105, 67, 159, 255), 2.5f, radius: 18);
                _topicOutlines[i] = Outline(button.transform, "Topic icon", new Color32(206, 183, 233, 255),
                    new Color32(159, 127, 188, 255), 1.5f, radius: 15, highlight: 2);
                Depth(_topicOutlines[i], new Color32(170, 139, 199, 255), 3);
                _topicMarks[i] = _topicOutlines[i].transform.Find("Fill").GetComponent<Image>();
                var icon = Art(_topicOutlines[i].transform, "Topic art", TopicArt[i % TopicArt.Length]);
                icon.rectTransform.anchorMin = Vector2.one * .17f;
                icon.rectTransform.anchorMax = Vector2.one * .83f;
                icon.rectTransform.offsetMin = icon.rectTransform.offsetMax = Vector2.zero;
                _topicNames[i] = Text(button.transform, _heading, _catalog.topics[i].title, 14);
                _topicCounts[i] = Text(button.transform, _heading, "", 14);
            }
        }

        private void BuildBadges()
        {
            _lockedMedalMaterial = new Material(Resources.Load<Shader>("Profile/MedalGrayscale"));
            _previousBadges = LessonIconButton.Create(_collection, "Previous achievements", "icon-previous", () => MoveBadgePage(-1));
            _nextBadges = LessonIconButton.Create(_collection, "Next achievements", "icon-next", () => MoveBadgePage(1));
            _badgePageText = Text(_collection, _heading, "", 13);
            for (int i = 0; i < _badges.Length; i++)
            {
                int index = i;
                var button = _badges[i] = Action(_collection, AchievementCatalog.Definitions[i].Name, Color.clear, () =>
                {
                    _services.Audio.PlayTap();
                    _selectedBadge = _selectedBadge == index ? -1 : index;
                    Refresh();
                }, visible: false);
                _medals[i] = Art(button.transform, "Medal", "medal-" + AchievementCatalog.Definitions[i].Id + "-v2");
                _badgeMarkers[i] = Outline(button.transform, "State badge", Lilac,
                    new Color32(128, 99, 147, 255), 1.5f, circle: true);
                _badgeStates[i] = Art(_badgeMarkers[i].transform, "Badge status", "lock");
                Fill(_badgeStates[i].rectTransform, 4);
                _badgeNames[i] = Text(button.transform, _heading, AchievementCatalog.Definitions[i].Name, 14);
            }
        }

        private Button IconButton(Transform parent, string name, string icon, Action run, Color? color = null,
            bool circle = false, bool raised = true)
        {
            var button = Action(parent, name, color ?? Pale, run, circle: circle, raised: raised);
            Fill(Art(button.transform, "Icon", icon).rectTransform, 10);
            return button;
        }

        private Button LabelButton(Transform parent, string name, Action run)
        {
            var button = LessonIconButton.Create(parent, name, null, run);
            var label = Text(button.transform, _heading, "", 15);
            label.raycastTarget = false;
            label.enableAutoSizing = true;
            label.fontSizeMin = 11;
            label.fontSizeMax = 15;
            Fill(label.rectTransform, 4);
            label.rectTransform.offsetMin = new Vector2(4, 8);
            return button;
        }

        private void Update()
        {
            bool mobile = UnityEngine.Device.Application.isMobilePlatform;
            if (_lastSize != _host.rect.size || mobile != _mobileProfile ||
                (mobile && (_lastSafeArea != UnityEngine.Device.Screen.safeArea || _lastDpi != UnityEngine.Device.Screen.dpi)))
                Layout();
        }

        private void Layout()
        {
            _lastSize = _host.rect.size;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            _mobileProfile = UnityEngine.Device.Application.isMobilePlatform;
            if (_mobileProfile && LayoutMobile()) return;
            bool compact = _lastSize.x / _lastSize.y < 1.05f;
            float width = compact ? 370 : 1010;
            float scale = compact ? Mathf.Min(1.2f, _lastSize.x / 390, _lastSize.y / 400)
                : Mathf.Min(1.2f, _lastSize.x / 1060, _lastSize.y / 650);
            float height = compact ? Mathf.Min(790, _lastSize.y / scale - 24) : 608;
            var shadow = (RectTransform)_window.parent;
            shadow.anchorMin = shadow.anchorMax = shadow.pivot = Vector2.one / 2;
            shadow.sizeDelta = new Vector2(width, height);
            shadow.anchoredPosition = Vector2.down * 5;
            shadow.localScale = Vector3.one * scale;

            float inset = compact ? 14 : 24;
            float inner = width - inset * 2;
            float bodyTop = compact ? 70 : 82;
            float bodyHeight = height - bodyTop - 48;
            LayoutHeader(width, inset, 14, LessonIconButton.StandardSize, compact ? 100 : 146,
                compact ? 18 : 28, compact ? 12 : 15);
            Box(_viewport, inset, bodyTop, inner, bodyHeight);
            Box(_notice.rectTransform, inset, height - 47, inner, 40);
            _notice.fontSize = compact ? 13 : 15;

            float column = compact ? inner : inner - 306;
            float achievementHeight = AchievementHeight(column);
            float collectionTop = compact ? 446 : 254;
            float badgeAreaHeight = BadgeAreaHeight(compact, column);
            float collectionHeight = badgeAreaHeight + achievementHeight;
            float contentHeight = collectionTop + (_collection.gameObject.activeSelf ? collectionHeight : 0);
            Box(_content, 0, 0, inner, contentHeight);
            _scroll.vertical = bodyHeight < contentHeight;
            LayoutIdentity(compact, inner);
            Box(_journey, compact ? 0 : 306, compact ? 185 : 0, column, 250);
            Box(_collection, compact ? 0 : 306, collectionTop, column, collectionHeight);
            Box(_earnedDetails.rectTransform, 0, badgeAreaHeight, column, achievementHeight);
            LayoutProgress(compact, column);
            LayoutBadges(compact, column);
        }

        private bool LayoutMobile()
        {
            _lastSafeArea = UnityEngine.Device.Screen.safeArea;
            _lastDpi = UnityEngine.Device.Screen.dpi;
            Vector2 min = RectTransformUtility.WorldToScreenPoint(null, _host.TransformPoint(_host.rect.min));
            Vector2 max = RectTransformUtility.WorldToScreenPoint(null, _host.TransformPoint(_host.rect.max));
            min = Vector2.Max(min, _lastSafeArea.min);
            max = Vector2.Min(max, _lastSafeArea.max);
            if (max.x <= min.x || max.y <= min.y) return false;

            float density = _lastDpi > 0 ? _lastDpi / 160f : 1;
            float width = Mathf.Min((max.x - min.x) / density - 16, 560);
            const float inset = 8, top = 10, hit = LessonIconButton.TouchSize;
            const float journeyTop = 153, journeyHeight = 250, collectionGap = 10;
            bool accountOnSecondRow = width < 340;
            float bodyTop = top + hit + (accountOnSecondRow ? 52 : 8);
            float inner = width - 2 * inset;
            float collectionTop = journeyTop + journeyHeight + collectionGap;
            float badgeAreaHeight = BadgeAreaHeight(true, inner);
            float achievementHeight = AchievementHeight(inner);
            float collectionHeight = badgeAreaHeight + achievementHeight;
            float contentHeight = _collection.gameObject.activeSelf ? collectionTop + collectionHeight : journeyTop + journeyHeight;
            float bottomInset = string.IsNullOrEmpty(_notice.text) ? 12 : 46;
            float height = Mathf.Min((max.y - min.y) / density - 18, bodyTop + contentHeight + bottomInset);
            var shadow = (RectTransform)_window.parent;
            shadow.anchorMin = shadow.anchorMax = shadow.pivot = Vector2.one / 2;
            shadow.sizeDelta = new Vector2(width, height);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_host, (min + max) / 2, null, out Vector2 center);
            shadow.anchoredPosition = center - _host.rect.center;
            shadow.localScale = Vector3.one * (density / Mathf.Abs(_host.lossyScale.x));

            float accountWidth = Mathf.Clamp(inner * .33f, 92, 154);
            LayoutHeader(width, inset, top, hit, accountWidth, 18, 14, accountOnSecondRow);

            float bodyHeight = Mathf.Max(24, height - bodyTop - bottomInset);
            Box(_viewport, inset, bodyTop, inner, bodyHeight);
            Box(_notice.rectTransform, inset, height - 44, inner, 36);
            _notice.fontSize = 13;

            float scrollPosition = _scroll.verticalNormalizedPosition;
            Box(_content, 0, 0, inner, contentHeight);
            _scroll.vertical = bodyHeight < contentHeight;
            LayoutIdentity(true, inner);
            Box(_journey, 0, journeyTop, inner, journeyHeight);
            Box(_collection, 0, collectionTop, inner, collectionHeight);
            Box(_earnedDetails.rectTransform, 0, badgeAreaHeight, inner, achievementHeight);
            LayoutProgress(true, inner);
            LayoutBadges(true, inner);
            if (!float.IsNaN(scrollPosition)) _scroll.verticalNormalizedPosition = Mathf.Clamp01(scrollPosition);
            return true;
        }

        private float AchievementHeight(float width) => string.IsNullOrEmpty(_earnedDetails.text) ? 0
            : _earnedDetails.GetPreferredValues(_earnedDetails.text, width, 0).y + 16;

        private void LayoutIdentity(bool compact, float inner)
        {
            float width = compact ? inner : 280;
            Box(_identity, 0, 0, width, _mobileProfile ? 143 : compact ? 171 : 474);
            float avatarSize = _mobileProfile ? 96 : compact ? 104 : 190;
            Box(_avatarFrame, compact ? 12 : 45, _mobileProfile ? 17 : compact ? 29 : 86, avatarSize, avatarSize);
            float photoSize = _mobileProfile ? 48 : 42;
            Box((RectTransform)_photo.transform, _mobileProfile ? 69 : compact ? 78 : 193,
                _mobileProfile ? 83 : compact ? 103 : 229, photoSize, photoSize);
            float x = compact ? 127 : 16;
            float available = width - x - 12;
            _name.fontSizeMax = compact ? 22 : 30;
            LayoutName();
            float metricY = _mobileProfile ? 52 : compact ? 66 : 366;
            Box(_medalCount.rectTransform, x, metricY, available / 2, 54);
            Box(_topicCount.rectTransform, x + available / 2, metricY, available / 2, 54);
            _medalCount.fontSize = _topicCount.fontSize = compact ? 10 : 12;
            Box(_streak.rectTransform, x, _mobileProfile ? 105 : compact ? 126 : 427, available, 30);
            _streak.fontSize = compact ? 12 : 15;
        }

        private void LayoutName()
        {
            float editSize = _mobileProfile ? 48 : 38;
            const float gap = 5;
            bool compact = _mobileProfile || _lastSize.x < _lastSize.y * 1.05f;
            float x = compact ? 127 : 16;
            float width = _identity.rect.width - x - 12;
            if (width <= editSize + gap) return;
            float nameWidth = Mathf.Min(width - editSize - gap, _name.GetPreferredValues(_name.text).x + 6);
            float left = x + (width - nameWidth - editSize - gap) / 2;
            float top = _mobileProfile ? 3 : compact ? 13 : 304;
            Box(_name.rectTransform, left, top, nameWidth, 54);
            Box((RectTransform)_edit.transform, left + nameWidth + gap, top + (54 - editSize) / 2, editSize, editSize);
        }

        private void LayoutProgress(bool compact, float width)
        {
            Box(_progressTitle.rectTransform, 0, 0, width / 2, 31);
            Box(_progressCount.rectTransform, width / 2, 0, width / 2, 31);
            Box(_track, 0, 38, width, 16);
            float cell = width / Mathf.Max(1, _topics.Length);
            for (int i = 0; i < _topics.Length; i++)
            {
                float mark = compact ? 39 : 54;
                Box((RectTransform)_topics[i].transform, cell * i, 65, cell, 102);
                Box(_topicSelections[i].rectTransform, (cell - mark - 10) / 2, -3, mark + 10, mark + 14);
                Box(_topicOutlines[i].rectTransform, (cell - mark) / 2, 2, mark, mark + 4);
                float captionTop = mark + 8;
                float captionHeight = compact ? 27 : 28;
                var caption = _topicNames[i];
                Box(caption.rectTransform, 1, captionTop, cell - 2, captionHeight);
                caption.textWrappingMode = TextWrappingModes.Normal;
                caption.enableAutoSizing = true;
                caption.fontSizeMin = compact ? 9 : 10;
                caption.fontSizeMax = compact ? 11 : 14;
                Box(_topicCounts[i].rectTransform, 0, captionTop + captionHeight, cell, 18);
            }
            Box(_nextCard, 0, 175, width, 72);
            float actionWidth = compact ? 105 : 130;
            float titleX = compact ? 12 : 62;
            _nextTopicIcon.gameObject.SetActive(!compact);
            Box(_nextTopicIcon.rectTransform, 16, 19, 34, 34);
            Box(_nextState.rectTransform, titleX, 8, width - actionWidth - titleX - 20, 21);
            Box(_nextTitle.rectTransform, titleX, 28, width - actionWidth - titleX - 20, 37);
            _nextTitle.fontSize = compact ? 17 : 20;
            float actionHeight = _mobileProfile ? 50 : 46;
            Box((RectTransform)_next.transform, width - actionWidth - 10, (72 - actionHeight) / 2, actionWidth, actionHeight);
            LessonIconButton.FitArtwork(_next, actionHeight);
        }

        private int BadgePageCount => (_badges.Length + BadgesPerPage - 1) / BadgesPerPage;

        private static float BadgeSize(bool compact, float width) => Mathf.Max(20, Mathf.Min(compact ? 58 : 74, width / BadgeColumns - 12));

        private float BadgeAreaHeight(bool compact, float width) =>
            48 + (BadgesPerPage / BadgeColumns) * (BadgeSize(compact, width) + 36) +
            (_badgeDetailCard.gameObject.activeSelf ? 64 : 8);

        private void MoveBadgePage(int direction)
        {
            _badgePage = Mathf.Clamp(_badgePage + direction, 0, BadgePageCount - 1);
            _selectedBadge = -1;
            Refresh();
            Layout();
        }

        private void LayoutHeader(float width, float inset, float top, float size, float accountWidth,
            float titleSize, float accountFontSize, bool accountOnSecondRow = false)
        {
            const float gap = 6;
            float settingsX = width - inset - size;
            float accountX = (accountOnSecondRow ? width - inset : settingsX - gap) - accountWidth;
            float titleX = inset + size + gap;
            float titleWidth = (accountOnSecondRow ? settingsX : accountX) - gap - titleX;
            LessonIconButton.Place(_back, inset, top, size);
            LessonIconButton.Place(_settings, settingsX, top, size);
            Box(_title.rectTransform, titleX, top, Mathf.Max(1, titleWidth), size);
            _title.text = titleWidth < 104 ? "Hồ sơ" : "Hồ sơ người chơi";
            _title.fontSizeMax = titleSize;
            float accountHeight = accountOnSecondRow ? 40 : size;
            Box((RectTransform)_account.transform, accountX, accountOnSecondRow ? top + size + gap : top,
                accountWidth, accountHeight);
            LessonIconButton.FitArtwork(_account, accountHeight);
            _account.GetComponentInChildren<TMP_Text>().fontSizeMax = accountFontSize;
        }

        private void LayoutBadges(bool compact, float width)
        {
            const float navWidth = 128, arrowWidth = 44;
            _badgeTitle.enableAutoSizing = true;
            _badgeTitle.fontSizeMin = 12;
            _badgeTitle.fontSizeMax = compact ? 17 : 22;
            Box(_badgeTitle.rectTransform, 0, 0, width - navWidth - 6, arrowWidth);
            LessonIconButton.Place(_previousBadges, width - navWidth, 0, arrowWidth);
            LessonIconButton.Place(_nextBadges, width - arrowWidth, 0, arrowWidth);
            Box(_badgePageText.rectTransform, width - navWidth + arrowWidth, 0, navWidth - 2 * arrowWidth, arrowWidth);
            _previousBadges.interactable = _badgePage > 0;
            _nextBadges.interactable = _badgePage + 1 < BadgePageCount;
            _badgePageText.text = $"{_badgePage + 1}/{BadgePageCount}";

            float cell = width / BadgeColumns, size = BadgeSize(compact, width);
            int start = _badgePage * BadgesPerPage;
            for (int i = 0; i < _badges.Length; i++)
            {
                int slot = i - start;
                bool visible = slot >= 0 && slot < BadgesPerPage;
                _badges[i].gameObject.SetActive(visible);
                if (!visible) continue;
                Box((RectTransform)_badges[i].transform, (slot % BadgeColumns) * cell + 2,
                    48 + (slot / BadgeColumns) * (size + 36), cell - 4, size + 32);
                Box(_medals[i].rectTransform, (cell - 4 - size) / 2, 0, size, size);
                Box(_badgeMarkers[i].rectTransform, (cell - 4 + size) / 2 - 21, size - 22, 22, 22);
                Box(_badgeNames[i].rectTransform, 1, size + 1, cell - 6, 30);
                _badgeNames[i].fontSize = compact ? 10 : 13;
                _badgeNames[i].textWrappingMode = TextWrappingModes.Normal;
            }
            Box(_badgeDetailCard, 0, BadgeAreaHeight(compact, width) - 60, width, 56);
            _badgeDetail.fontSize = compact ? 12 : 14;
        }


        private void Refresh()
        {
            if (!this || !_name) return;
            var profile = _services.Profile;
            _avatar.Show(profile);
            _name.text = profile.Name;
            LayoutName();
            bool signedIn = _services.Account?.IsSignedIn == true;
            _logoutIcon.gameObject.SetActive(signedIn);
            var accountLabel = _account.GetComponentInChildren<TMP_Text>();
            accountLabel.text = signedIn ? "Đăng xuất" : "Kết nối tài khoản";
            accountLabel.rectTransform.offsetMin = new Vector2(signedIn ? 30 : 4, 8);
            int finished = 0, total = 0, conquered = 0;
            for (int i = 0; i < _catalog.topics.Length; i++)
            {
                var lessons = _catalog.topics[i].lessons;
                int count = lessons.Count(lesson => _services.Progress.IsCompleted(lesson.id));
                bool complete = lessons.Length > 0 && count == lessons.Length;
                total += lessons.Length;
                finished += count;
                if (complete) conquered++;
                _topicCounts[i].text = $"{count}/{lessons.Length}";
                _topicSelections[i].gameObject.SetActive(i == _selectedTopic);
                _topicMarks[i].color = complete ? Green : new Color32(206, 183, 233, 255);
            }
            _progressCount.color = Plum;
            _progressCount.text = $"<size=145%>{finished}</size>/{total} bài đã vượt";
            float ratio = total == 0 ? 0 : finished / (float)total;
            _fill.rectTransform.anchorMax = new Vector2(ratio, 1);
            _fill.rectTransform.offsetMax = new Vector2(-3, -3);
            _fill.gameObject.SetActive(ratio > 0);

            var topic = _catalog.topics[_selectedTopic];
            _nextTopicIcon.texture = Texture(TopicArt[_selectedTopic % TopicArt.Length]);
            bool topicComplete = topic.lessons.Length > 0 && topic.lessons.All(lesson => _services.Progress.IsCompleted(lesson.id));
            _nextLesson = NextLesson(topic, allowReplay: true);
            _nextState.text = topicComplete ? "ĐÃ HOÀN THÀNH" : "BÀI TIẾP THEO";
            _nextTitle.text = _nextLesson == null ? "Chưa có bài để chơi" : _services.Progress.LessonName(_nextLesson.id, _nextLesson.title);
            _next.GetComponentInChildren<TMP_Text>().text = topicComplete ? "Chơi lại" : finished > 0 ? "Chơi tiếp" : "Bắt đầu";
            _nextActionIcon.sprite = Resources.Load<Sprite>(topicComplete ? "Bubble/icon-replay" : "Bubble/icon-play");

            bool showBadges = _services.Account?.FeatureEnabled("badges") != false;
            bool showBadgeDetail = _selectedBadge >= 0;
            bool relayout = _collection.gameObject.activeSelf != showBadges ||
                _badgeDetailCard.gameObject.activeSelf != showBadgeDetail;
            _collection.gameObject.SetActive(showBadges);
            _medalCount.gameObject.SetActive(showBadges);
            var accountResults = signedIn ? _services.Account as IAttemptResults : null;
            long localFlags = _services.Progress.LocalAchievementFlags;
            bool[] earned = AchievementCatalog.Definitions.Select((badge, i) => !signedIn || badge.Metric == AchievementMetric.Sandbox
                ? (localFlags & (1L << i)) != 0
                : accountResults?.Achievements.Any(item => item.Id == badge.Id) == true).ToArray();
            int medalCount = earned.Count(value => value);
            _medalCount.text = $"<size=210%>{medalCount}</size>\nHuy chương đã nhận";
            string achievementDetails = "";
            if (accountResults?.RecentResult?.AttemptScore is OfficialAttemptScore latest)
            {
                string lessonId = accountResults.RecentResult.LessonId;
                string lesson = _services.Progress.LessonName(lessonId, lessonId);
                string result = latest.Score is int points ? $"{points} điểm · {latest.Stars} sao" : $"{latest.Stars} sao";
                achievementDetails = $"{lesson}: {result}";
            }
            bool detailsChanged = _earnedDetails.text != achievementDetails;
            if (detailsChanged) _earnedDetails.text = achievementDetails;
            _topicCount.text = $"<size=210%>{conquered}</size>/{_topics.Length}\nChủ đề đã vượt";
            int streak = profile.CurrentStreak(DateTime.Today);
            _streak.text = streak > 0 ? $"{streak} ngày chơi liên tiếp" : "";
            for (int i = 0; i < _badges.Length; i++)
            {
                _badges[i].targetGraphic.color = i == _selectedBadge ? Pale : Color.clear;
                _medals[i].material = earned[i] ? null : _lockedMedalMaterial;
                _medals[i].color = earned[i] ? Color.white : new Color(1, 1, 1, .52f);
                _badgeMarkers[i].transform.Find("Fill").GetComponent<Image>().color = earned[i] ? Green : Lilac;
                _badgeStates[i].texture = Texture(earned[i] ? "check" : "lock");
            }
            _badgeDetailCard.gameObject.SetActive(showBadgeDetail);
            if (showBadgeDetail)
            {
                var badge = AchievementCatalog.Definitions[_selectedBadge];
                var availability = _services.Account?.Settings?.AchievementAvailability;
                bool disabled = availability != null && availability.TryGetValue(badge.Id, out bool enabled) && !enabled;
                bool needsAccount = !signedIn && badge.Metric is AchievementMetric.Account or AchievementMetric.Server;
                string status = earned[_selectedBadge] ? "Đã nhận" : disabled ? "Tạm ngưng trao"
                    : needsAccount ? "Đăng nhập để nhận" : "Chưa mở khóa";
                _badgeDetail.text = $"{badge.Description}  <b>{status}</b>";
            }
            if (isActiveAndEnabled && (detailsChanged || relayout)) Layout();
            RefreshControls();
        }

        private LessonDefinition NextLesson(TopicDefinition topic, bool allowReplay)
        {
            bool Available(LessonDefinition lesson) =>
                _services.CanAccessLesson(lesson.id) && _catalog.CanPlayLesson(_services.Progress, lesson);
            return topic.lessons.FirstOrDefault(lesson => Available(lesson) && !_services.Progress.IsCompleted(lesson.id))
                ?? (allowReplay ? topic.lessons.FirstOrDefault(Available) : null);
        }

        private void OpenProfileEditor()
        {
            if (_busy) return;
            if (!_profileEditor)
                _profileEditor = EditProfileDialog.Create(_host, _profileControls, _heading, _bodyFont,
                    _services, SaveProfileAsync, ReturnToLoginAfterPasswordChange, () =>
                    {
                        Refresh();
                        Notice("Đã lưu hồ sơ.");
                    });
            Notice("");
            _profileEditor.Show();
        }

        private async void PickAvatar()
        {
            if (_busy) return;
            await RunAsync("Đang chọn ảnh…", async () =>
            {
                string image = await ProfileImagePicker.PickAsync();
                if (!this) return;
                if (string.IsNullOrEmpty(image)) { Notice(""); return; }
                Notice("Đang lưu ảnh đại diện…");
                await SaveProfileAsync(_services.Profile.Name, image);
                if (this) Notice("Đã đổi ảnh đại diện.");
            });
        }

        private Task SaveProfileAsync(string name, string avatar)
        {
            var account = _services.Account;
            if (account?.IsSignedIn == true)
                return account.UpdateProfileAsync(name, avatar, destroyCancellationToken);
            _services.GuestProgress.SetGuestProfile(name, avatar);
            return Task.CompletedTask;
        }

        private async void OpenAccount() => await RunAsync("Đang mở tài khoản…", _accountAction);

        private Task ReturnToLoginAfterPasswordChange()
        {
            const string notice = "Đã đổi mật khẩu. Vui lòng đăng nhập lại bằng mật khẩu mới.";
            _services.RequestLogin(notice);
            return RunAsync(notice, _accountAction);
        }

        private async void Continue()
        {
            var next = _nextLesson;
            if (next != null) await RunAsync("Đang mở bài…", () => _continue(next));
        }

        private async Task RunAsync(string message, Func<Task> work)
        {
            if (_busy) return;
            _busy = true;
            RefreshControls();
            Notice(message);
            try { await work(); }
            catch (OperationCanceledException) { if (this) Notice(""); }
            catch (GameServiceException error) { if (this) Notice(error.Message, error: true); }
            catch (System.IO.InvalidDataException error) { if (this) Notice(error.Message, error: true); }
            catch (PlatformNotSupportedException error) { if (this) Notice(error.Message, error: true); }
            catch (Exception error)
            {
                Debug.LogWarning("Profile action failed (" + error.GetType().Name + ").");
                if (this) Notice("Chưa thực hiện được. Hãy thử lại.", error: true);
            }
            finally
            {
                if (this)
                {
                    _busy = false;
                    Refresh();
                }
            }
        }

        private void RefreshControls()
        {
            _back.interactable = _account.interactable = _photo.interactable = _edit.interactable = !_busy;
            _next.interactable = !_busy && _nextLesson != null;
        }

        private void Notice(string text, bool error = false)
        {
            bool visibilityChanged = string.IsNullOrEmpty(_notice.text) != string.IsNullOrEmpty(text);
            _notice.text = text;
            _notice.color = error ? new Color32(143, 39, 61, 255) : Ink;
            if (visibilityChanged && _mobileProfile && isActiveAndEnabled) Layout();
        }

        private void OnDestroy()
        {
            if (_lockedMedalMaterial) Destroy(_lockedMedalMaterial);
            if (_progress != null) _progress.Changed -= Refresh;
            if (_services?.Account != null)
            {
                _services.Account.ProfileChanged -= Refresh;
                _services.Account.SyncChanged -= Refresh;
            }
        }
    }
}
