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
        private enum MapTab { Map, Leaderboard, Classroom, Sandbox, Notifications }

        private sealed class BottomTab
        {
            internal RectTransform Hit, Icon, Lock;
            internal Image Selected;
            internal Graphic IconGraphic;
            internal TMP_Text Label;
        }

        private readonly BottomTab[] _bottomTabs = new BottomTab[5];
        private RectTransform _bottomNav, _navigationPages, _bottomRail;
        private Image _notificationBadge, _bottomNotice;
        private TMP_Text _notificationBadgeText, _bottomNoticeText;
        private Rect _bottomArea;
        private float _bottomScale, _bottomReservedPixels, _bottomNoticeUntil;
        private float _bottomHostScale;
        private Rect _bottomHostRect;
        private int _shownNotificationCount = -1;
        private bool _bottomShowsNotifications;

        private MapTab SelectedTab => _nextActions ? MapTab.Notifications : _sandbox ? MapTab.Sandbox :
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
            _bottomRail = Surface(_bottomNav, "Navigation background", new Color32(77, 47, 137, 255), radius: 15).rectTransform;
            _bottomRail.GetComponent<Image>().raycastTarget = true;
            string[] titles = { "Bản đồ", "Xếp hạng", "Lớp học", "Sandbox", "Thông báo" };
            ClassroomSymbol[] symbols = { ClassroomSymbol.Map, ClassroomSymbol.Trophy, ClassroomSymbol.School,
                ClassroomSymbol.Flask, ClassroomSymbol.Bell };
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

                var selected = Outline(hit.transform, "Selected tab", Gold, Ink, 2, radius: 13, highlight: 2);
                Depth(selected, new Color32(76, 46, 110, 255), 3);
                var icon = ClassroomGlyph.Add(hit.transform, symbols[i], Gold);
                var label = Text(hit.transform, HeadingFont, titles[i], 14);
                label.enableAutoSizing = true;
                label.fontSizeMin = 9;
                label.fontSizeMax = 14;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                var lockIcon = ClassroomGlyph.Add(hit.transform, ClassroomSymbol.Lock, Lilac);
                _bottomTabs[i] = new BottomTab
                {
                    Hit = hit.rectTransform, Selected = selected, Icon = icon, IconGraphic = icon.GetComponent<Graphic>(),
                    Label = label, Lock = lockIcon
                };
            }
            _notificationBadge = Surface(_bottomTabs[(int)MapTab.Notifications].Hit, "Notification count", new Color32(191, 44, 94, 255), circle: true);
            _notificationBadgeText = Text(_notificationBadge.transform, HeadingFont, "", 10, localize: false);
            _notificationBadgeText.color = Color.white;
            Fill(_notificationBadgeText.rectTransform);
            _bottomNotice = Outline(_bottomNav, "Tab availability", Pale, Ink, 2, radius: 10);
            _bottomNoticeText = Text(_bottomNotice.transform, HeadingFont, "", 13);
            Fill(_bottomNoticeText.rectTransform, 4);
        }

        private void UpdateBottomNavigation()
        {
            if (!DeviceApplication.isMobilePlatform || !_services.IsSignedIn)
            {
                _bottomReservedPixels = 0;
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

            var area = new Rect(min, max - min);
            float scale = DeviceScreen.dpi > 0 ? DeviceScreen.dpi / 160f : 1;
            // CanvasScaler can settle a frame after the device/safe area changes.
            // The same screen bounds can then have different local coordinates.
            float hostScale = Mathf.Abs(host.lossyScale.x);
            bool showNotifications = CanOpenTab(MapTab.Notifications);
            if (_bottomArea != area || _bottomScale != scale || _bottomHostScale != hostScale ||
                _bottomHostRect != host.rect || _bottomShowsNotifications != showNotifications)
            {
                _bottomArea = area;
                _bottomScale = scale;
                _bottomHostScale = hostScale;
                _bottomHostRect = host.rect;
                _bottomShowsNotifications = showNotifications;
                LayoutBottomNavigation(host, hostMin, hostMax, area, scale);
            }
            bool visible = !_sandbox && (journeyLayout.stage.gameObject.activeSelf || SelectedTab != MapTab.Map) &&
                _mapSettings?.IsOpen != true;
            _bottomNav.gameObject.SetActive(visible);
            if (!visible) return;
            if (_bottomNav.GetSiblingIndex() != transform.childCount - 1) _bottomNav.SetAsLastSibling();

            for (int i = 0; i < _bottomTabs.Length; i++)
            {
                var tab = _bottomTabs[i];
                bool selected = (int)SelectedTab == i;
                bool locked = !CanOpenTab((MapTab)i);
                tab.Selected.gameObject.SetActive(selected);
                tab.IconGraphic.color = selected ? Ink : locked ? Lilac : Gold;
                tab.Label.color = selected ? Ink : locked ? Lilac : Color.white;
                tab.Lock.gameObject.SetActive(locked);
            }
            if (_shownNotificationCount != _notificationCount)
            {
                _shownNotificationCount = _notificationCount;
                _notificationBadge.gameObject.SetActive(_notificationCount > 0);
                if (_notificationCount > 0) _notificationBadgeText.text = _notificationCount.ToString();
            }
            _bottomNotice.gameObject.SetActive(Time.unscaledTime < _bottomNoticeUntil);
        }

        private void LayoutBottomNavigation(RectTransform host, Vector2 hostMin, Vector2 hostMax, Rect area, float scale)
        {
            bool landscape = area.width > area.height;
            float width = Mathf.Min(area.width / scale, 760);
            float height = landscape ? 52 : 62;
            const float rise = 7;
            _bottomReservedPixels = (height + rise) * scale;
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
            int visibleTabs = _bottomShowsNotifications ? _bottomTabs.Length : (int)MapTab.Notifications;
            _bottomTabs[(int)MapTab.Notifications].Hit.gameObject.SetActive(_bottomShowsNotifications);
            float column = width / visibleTabs;
            for (int i = 0; i < visibleTabs; i++)
            {
                var tab = _bottomTabs[i];
                MapBranchView.Box(tab.Hit, i * column, 0, column, height + rise);
                MapBranchView.Box(tab.Selected.rectTransform, 2, 0, column - 4, height + rise - 2);
                float icon = landscape ? 23 : 27;
                MapBranchView.Box(tab.Icon, (column - icon) / 2, landscape ? 10 : 13, icon, icon);
                MapBranchView.Box(tab.Label.rectTransform, 2, height - 18, column - 4, 20);
                MapBranchView.Box(tab.Lock, column - 16, 11, 12, 12);
            }
            MapBranchView.Box(_notificationBadge.rectTransform, column / 2 + 9, 5, 17, 17);
            MapBranchView.Box(_bottomNotice.rectTransform, 8, -48, width - 16, 42);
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
                _ => true
            };
        }

        private void RefreshHeaderActionVisibility()
        {
            if (_mapTitle) _mapTitle.SetActive(!_mobileMap);
            if (_notificationAction) _notificationAction.gameObject.SetActive(!_mobileMap && CanOpenTab(MapTab.Notifications));
            if (_sandboxAction) _sandboxAction.gameObject.SetActive(!_mobileMap && CanOpenTab(MapTab.Sandbox));
            foreach (var action in _accountActions)
                action.gameObject.SetActive(!_mobileMap && CanOpenTab(action == _leaderboardAction ? MapTab.Leaderboard : MapTab.Classroom));
        }

        private void SelectBottomTab(MapTab tab)
        {
            if (_services.Navigation.IsLoading || _openingLesson || SelectedTab == tab) return;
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
            if (_sandbox) _sandbox.Close();
            if (_leaderboard) _leaderboard.Close();
            CloseClassroom();
            if (lessonPopup) lessonPopup.Hide();
            switch (tab)
            {
                case MapTab.Map: journeyLayout.stage.gameObject.SetActive(true); break;
                case MapTab.Leaderboard: OpenLeaderboard(); break;
                case MapTab.Classroom: OpenClassroom(); break;
                case MapTab.Sandbox: OpenSandbox(); break;
                case MapTab.Notifications: OpenNotifications(); break;
            }
        }
    }
}
