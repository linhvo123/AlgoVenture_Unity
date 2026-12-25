using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DeviceApplication = UnityEngine.Device.Application;
using DeviceScreen = UnityEngine.Device.Screen;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    public sealed partial class WorldMapFlow
    {
        private enum MapTab { Leaderboard, Classroom, Map, Sandbox, Settings, Notifications, Ai }

        private sealed class BottomTab
        {
            internal RectTransform Hit, Icon, Lock;
            internal Graphic IconGraphic;
        }

        private readonly BottomTab[] _bottomTabs = new BottomTab[(int)MapTab.Settings + 1];
        private RectTransform _bottomNav, _navigationPages, _bottomRail, _bottomSelection, _mobileAiButton, _bottomAiBadge;
        private Graphic _mobileAiFace, _mobileAiIcon;
        private Image _bottomNotice;
        private TMP_Text _bottomNoticeText;
        private Rect _bottomArea;
        private float _bottomScale, _bottomReservedPixels, _mapBottomReservedPixels, _bottomNoticeUntil;
        private float _bottomHostScale;
        private Rect _bottomHostRect;
        private float _selectionIndex = -1, _selectionStart, _selectionElapsed;
        private int _selectionTarget = -1;
        private CanvasGroup _incomingTab;
        private float _incomingElapsed;
        private const float TabTransitionDuration = .2f;
        private const float AiButtonSize = 44f;
        private const float AiButtonGap = 8f;
        private static readonly Color32 NavigationPurple = new(77, 47, 137, 255);

        private bool IsAiOpen => _aiPanel && _aiPanel.gameObject.activeSelf;
        private MapTab SelectedTab => _sandbox ? MapTab.Sandbox :
            _leaderboard ? MapTab.Leaderboard : _classroom ? MapTab.Classroom : MapTab.Map;

        private Transform NavigationPageParent()
        {
            if (!DeviceApplication.isMobilePlatform) return transform;
            UpdateBottomNavigation();
            return _navigationPages ? _navigationPages : transform;
        }

        private void BuildBottomNavigation()
        {
            _navigationPages = Rect(transform, "Mobile pages");
            Fill(_navigationPages);
            _bottomNav = Rect(transform, "Mobile bottom navigation");
            _bottomRail = Surface(_bottomNav, "Navigation background", NavigationPurple, radius: 15).rectTransform;
            _bottomRail.GetComponent<Image>().raycastTarget = true;
            var selected = Outline(_bottomNav, "Selected tab", Gold, Ink, 2, radius: 13, highlight: 2);
            Depth(selected, new Color32(76, 46, 110, 255), 3);
            _bottomSelection = selected.rectTransform;
            string[] titles = { "Xếp hạng", "Lớp học", "Bản đồ", "Sandbox", "Settings" };
            ClassroomSymbol[] symbols = { ClassroomSymbol.Trophy, ClassroomSymbol.School, ClassroomSymbol.Map,
                ClassroomSymbol.Flask, ClassroomSymbol.Settings };
            for (int i = 0; i < titles.Length; i++)
            {
                var tab = (MapTab)i;
                var hit = Surface(_bottomNav, titles[i], Color.clear);
                hit.raycastTarget = true;
                hit.canvasRenderer.cullTransparentMesh = false;
                var button = hit.gameObject.AddComponent<Button>();
                button.targetGraphic = hit;
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(() => SelectBottomTab(tab));

                var icon = ClassroomGlyph.Add(hit.transform, symbols[i], Gold);
                var lockIcon = ClassroomGlyph.Add(hit.transform, ClassroomSymbol.Lock, Lilac);
                _bottomTabs[i] = new BottomTab
                {
                    Hit = hit.rectTransform, Icon = icon, IconGraphic = icon.GetComponent<Graphic>(), Lock = lockIcon
                };
            }
            var aiButton = Outline(_bottomNav, "AI recommendations", NavigationPurple, Gold, 2, radius: 14);
            aiButton.raycastTarget = true;
            _mobileAiButton = aiButton.rectTransform;
            _mobileAiFace = aiButton.transform.Find("Fill").GetComponent<Graphic>();
            var robot = ClassroomGlyph.Add(_mobileAiButton, ClassroomSymbol.Robot, Gold);
            Fill(robot, 8);
            _mobileAiIcon = robot.GetComponent<Graphic>();
            var openAi = aiButton.gameObject.AddComponent<Button>();
            openAi.targetGraphic = aiButton;
            openAi.transition = Selectable.Transition.None;
            openAi.onClick.AddListener(() => SelectBottomTab(MapTab.Ai));
            _bottomAiBadge = Outline(_mobileAiButton, "New AI recommendation",
                ClassroomView.Berry, Gold, 1, circle: true).rectTransform;
            _bottomAiBadge.gameObject.SetActive(false);
            _bottomNotice = Outline(_bottomNav, "Tab availability", Pale, Ink, 2, radius: 10);
            _bottomNoticeText = Text(_bottomNotice.transform, HeadingFont, "", 13);
            Fill(_bottomNoticeText.rectTransform, 4);
        }

        private void UpdateBottomNavigation()
        {
            if (!DeviceApplication.isMobilePlatform || !_services.IsSignedIn)
            {
                _bottomReservedPixels = 0;
                _mapBottomReservedPixels = 0;
                if (_bottomNav)
                {
                    _bottomNav.gameObject.SetActive(false);
                    Fill(_navigationPages);
                    _bottomArea = default;
                }
                return;
            }

            var host = (RectTransform)transform;
            Vector2 hostMin = RectTransformUtility.WorldToScreenPoint(null, host.TransformPoint(host.rect.min));
            Vector2 hostMax = RectTransformUtility.WorldToScreenPoint(null, host.TransformPoint(host.rect.max));
            Rect safe = DeviceScreen.safeArea;
            Vector2 min = Vector2.Max(hostMin, safe.min), max = Vector2.Min(hostMax, safe.max);
            if (max.x <= min.x || max.y <= min.y) return;
            if (!_bottomNav) BuildBottomNavigation();

            bool mapVisible = journeyLayout.stage.gameObject.activeSelf;
            bool showAi = mapVisible && SelectedTab == MapTab.Map && !_nextActions &&
                _mapSettings?.IsOpen != true && CanOpenAiRecommendation;
            if (_mobileAiButton.gameObject.activeSelf != showAi)
            {
                _mobileAiButton.gameObject.SetActive(showAi);
                _bottomArea = default;
            }
            var area = new Rect(min, max - min);
            float scale = DeviceScreen.dpi > 0 ? DeviceScreen.dpi / 160f : 1;
            // CanvasScaler có thể ổn định muộn hơn một khung hình sau khi thiết bị hoặc vùng an toàn thay đổi.
            // Khi đó, cùng một vùng màn hình có thể có tọa độ cục bộ khác.
            float hostScale = Mathf.Abs(host.lossyScale.x);
            if (_bottomArea != area || _bottomScale != scale || _bottomHostScale != hostScale ||
                _bottomHostRect != host.rect)
            {
                _bottomArea = area;
                _bottomScale = scale;
                _bottomHostScale = hostScale;
                _bottomHostRect = host.rect;
                LayoutBottomNavigation(host, hostMin, hostMax, area, scale);
            }
            bool visible = mapVisible || SelectedTab != MapTab.Map;
            _bottomNav.gameObject.SetActive(visible);
            if (!visible) return;
            if (_bottomNav.GetSiblingIndex() != transform.childCount - 1) _bottomNav.SetAsLastSibling();

            UpdateBottomSelection();
            for (int i = 0; i < _bottomTabs.Length; i++)
            {
                var tab = _bottomTabs[i];
                bool locked = !CanOpenTab((MapTab)i);
                float selected = Mathf.InverseLerp(.52f, .16f, Mathf.Abs(_selectionIndex - i));
                var iconColor = locked ? Lilac : Gold;
                tab.IconGraphic.color = Color.Lerp(iconColor, Ink, selected);
                tab.Lock.gameObject.SetActive(locked);
            }
            _mobileAiFace.color = IsAiOpen ? Gold : NavigationPurple;
            _mobileAiIcon.color = IsAiOpen ? Ink : Gold;
            _bottomAiBadge.gameObject.SetActive(showAi && _aiId != null && _aiId != _aiRead);
            _bottomNotice.gameObject.SetActive(Time.unscaledTime < _bottomNoticeUntil);
        }

        private void LayoutBottomNavigation(RectTransform host, Vector2 hostMin, Vector2 hostMax, Rect area, float scale)
        {
            bool landscape = area.width > area.height;
            float width = Mathf.Min(area.width / scale, 760);
            float height = landscape ? 52 : 62;
            const float rise = 7;
            float aiSpace = _mobileAiButton.gameObject.activeSelf ? AiButtonSize + 2 * AiButtonGap : 0;
            _bottomReservedPixels = (height + rise + aiSpace) * scale;
            _mapBottomReservedPixels = (height + rise + 4) * scale;
            Vector2 span = hostMax - hostMin;
            _navigationPages.anchorMin = new Vector2((area.xMin - hostMin.x) / span.x,
                (area.yMin - hostMin.y + _bottomReservedPixels) / span.y);
            _navigationPages.anchorMax = new Vector2((area.xMax - hostMin.x) / span.x, (area.yMax - hostMin.y) / span.y);
            _navigationPages.offsetMin = _navigationPages.offsetMax = Vector2.zero;

            _bottomNav.anchorMin = _bottomNav.anchorMax = new Vector2(.5f, .5f);
            _bottomNav.pivot = new Vector2(.5f, 0);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(host, new Vector2(area.center.x, area.yMin), null, out Vector2 center);
            _bottomNav.anchoredPosition = center - host.rect.center;
            _bottomNav.localScale = Vector3.one * (scale / Mathf.Abs(host.lossyScale.x));
            _bottomNav.sizeDelta = new Vector2(width, height + rise);
            MapBranchView.Box(_bottomRail, 0, rise, width, height);
            float column = width / _bottomTabs.Length;
            float icon = landscape ? 25 : 28;
            float iconTop = (height + rise - icon) / 2;
            float iconLeft = (column - icon) / 2;
            for (int i = 0; i < _bottomTabs.Length; i++)
            {
                var tab = _bottomTabs[i];
                MapBranchView.Box(tab.Hit, i * column, 0, column, height + rise);
                MapBranchView.Box(tab.Icon, iconLeft, iconTop, icon, icon);
                MapBranchView.Box(tab.Lock, iconLeft + icon - 3, iconTop - 4, 12, 12);
            }
            MapBranchView.Box(_mobileAiButton, width - AiButtonSize - AiButtonGap,
                -AiButtonSize - AiButtonGap, AiButtonSize, AiButtonSize);
            MapBranchView.Box(_bottomAiBadge, AiButtonSize - 12, 2, 10, 10);
            MapBranchView.Box(_bottomNotice.rectTransform, 8, -48 - aiSpace, width - 16, 42);
        }

        private void UpdateBottomSelection()
        {
            int target = (int)(_mapSettings && _mapSettings.IsOpen ? MapTab.Settings : SelectedTab);
            if (_selectionTarget != target)
            {
                if (_selectionIndex < 0) _selectionIndex = target;
                _selectionStart = _selectionIndex;
                _selectionTarget = target;
                _selectionElapsed = 0;
            }
            _selectionElapsed += Time.unscaledDeltaTime;
            _selectionIndex = Mathf.SmoothStep(_selectionStart, target, _selectionElapsed / TabTransitionDuration);
            float column = _bottomNav.rect.width / _bottomTabs.Length;
            MapBranchView.Box(_bottomSelection, _selectionIndex * column + 2, 0, column - 4, _bottomNav.rect.height - 2);
        }

        private void FadeInTab(Component page)
        {
            if (!DeviceApplication.isMobilePlatform || !page) return;
            if (_incomingTab) _incomingTab.alpha = 1;
            // Unity có thể trả về tham chiếu đến component đã mất. Tham chiếu đó chỉ được xem là null qua toán tử của Unity.
            if (!page.TryGetComponent<CanvasGroup>(out var group) || !group)
                group = page.gameObject.AddComponent<CanvasGroup>();
            _incomingTab = group;
            _incomingElapsed = 0;
            if (_incomingTab) _incomingTab.alpha = .4f;
        }

        private void UpdateTabFade()
        {
            if (!_incomingTab) return;
            _incomingElapsed += Time.unscaledDeltaTime;
            _incomingTab.alpha = Mathf.SmoothStep(.4f, 1, _incomingElapsed / TabTransitionDuration);
            if (_incomingElapsed >= TabTransitionDuration) _incomingTab = null;
        }

        private bool CanOpenTab(MapTab tab)
        {
            var account = _services.Account;
            return tab switch
            {
                MapTab.Leaderboard => account?.IsSignedIn == true && account.LeaderboardEnabled,
                MapTab.Classroom => account?.IsSignedIn == true &&
                    (account.CanJoinClassrooms || account is IInstructorPreview { CanPreviewAssignments: true }),
                MapTab.Sandbox => _services.IsSignedIn && account.FeatureEnabled("sandbox") && !account.Settings.Maintenance,
                MapTab.Notifications => _services.IsSignedIn,
                MapTab.Ai => CanOpenAiRecommendation,
                _ => true
            };
        }

        private void RefreshHeaderActionVisibility()
        {
            bool mobile = DeviceApplication.isMobilePlatform;
            if (_mapTitle) _mapTitle.SetActive(!_mobileMap);
            if (settingsButton) settingsButton.gameObject.SetActive(!mobile || !_services.IsSignedIn);
            if (_notificationAction) _notificationAction.gameObject.SetActive(!mobile && CanOpenTab(MapTab.Notifications));
            if (_mobileBell) _mobileBell.gameObject.SetActive(mobile);
            if (_aiAction)
            {
                bool showAi = CanOpenAiRecommendation;
                _aiAction.gameObject.SetActive(!mobile && showAi);
                if (!showAi) CloseAiRecommendation();
            }
            if (_sandboxAction) _sandboxAction.gameObject.SetActive(!_mobileMap && CanOpenTab(MapTab.Sandbox));
            foreach (var action in _accountActions)
                action.gameObject.SetActive(!_mobileMap && CanOpenTab(action == _leaderboardAction ? MapTab.Leaderboard : MapTab.Classroom));
            LayoutMapHeader();
        }

        private void SelectBottomTab(MapTab tab)
        {
            if (_services.Navigation.IsLoading || _openingLesson) return;
            if (tab == MapTab.Settings)
            {
                OpenMapSettings();
                return;
            }
            if (tab == MapTab.Ai && IsAiOpen)
            {
                CloseAiRecommendation();
                return;
            }
            if (SelectedTab == tab && !_nextActions && !IsAiOpen) return;
            if (!CanOpenTab(tab))
            {
                _bottomNoticeText.text = _services.Account?.IsSignedIn != true && tab is MapTab.Classroom or MapTab.Leaderboard
                    ? "Hãy đăng nhập để mở mục này." : "Mục này hiện chưa khả dụng.";
                _bottomNoticeUntil = Time.unscaledTime + 3;
                return;
            }
            if (_classroom && !_classroom.CanLeaveBottomTab()) return;
            _bottomNoticeUntil = 0;
            CloseNotifications();
            CloseAiRecommendation();
            if (_sandbox) _sandbox.Close();
            if (_leaderboard) _leaderboard.Close();
            CloseClassroom();
            if (lessonPopup) lessonPopup.Hide();
            switch (tab)
            {
                case MapTab.Map:
                    journeyLayout.stage.gameObject.SetActive(true);
                    FadeInTab(journeyLayout.stage);
                    break;
                case MapTab.Leaderboard: OpenLeaderboard(); FadeInTab(_leaderboard); break;
                case MapTab.Classroom: OpenClassroom(); FadeInTab(_classroom); break;
                case MapTab.Sandbox: OpenSandbox(); FadeInTab(_sandbox); break;
                case MapTab.Ai:
                    journeyLayout.stage.gameObject.SetActive(true);
                    OpenAiRecommendation();
                    break;
            }
        }
    }
}
