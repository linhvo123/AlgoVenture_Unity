using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DeviceApplication = UnityEngine.Device.Application;
using static AlgoVenture.Features.WorldMap.ClassroomView;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    public sealed partial class WorldMapFlow
    {
        private Button _aiAction, _aiPlay;
        private Button _mobileBell;
        private RectTransform _mobileBellIcon, _mobileBackIcon;
        private RectTransform _aiPanel, _aiBadge;
        private TMP_Text _aiTitle, _aiReason, _aiMessage, _compactBellCount, _mobileBellCount;
        private AiRecommendationToast _aiBanner;
        private LessonLaunch _aiRecommendation;
        private BubbleReplay _aiReplay;
        private string _aiOwner, _aiId, _aiRead, _aiAnnounced;

        private bool CanOpenAiRecommendation => _services.IsSignedIn &&
            _services.Account.FeatureEnabled("adaptive") && _services.Account.FeatureEnabled("practice");

        private string AiPreference(string name) => "AlgoVenture.AiRecommendation." + name + "." + _aiOwner;

        private bool WillAnnounceAi => _aiId != null && _aiId != _aiRead && _aiId != _aiAnnounced &&
            _gameNotificationOwner == _aiOwner && !_gameNotificationsUnavailable;

        private void BuildAiHeader()
        {
            if (!_notificationAction) return;
            _compactBellCount = HeaderBadge(_notificationAction, "Unread notifications", "");
            _compactBellCount.transform.parent.gameObject.SetActive(false);
            _aiAction = LessonIconButton.Create(_notificationAction.transform.parent, "Gợi ý AI", null, ToggleAiRecommendation);
            ClassroomGlyph.Add(_aiAction.transform, ClassroomSymbol.Spark, Ink).name = "Icon";
            Text(_aiAction.transform, HeadingFont, "Gợi ý AI", 15);
            StyleHeaderAction(_aiAction);

            _aiBadge = (RectTransform)HeaderBadge(_aiAction, "New AI recommendation", "Mới").transform.parent;
            _aiBadge.gameObject.SetActive(false);

            var face = Outline(home.transform.parent, "Mobile notifications", new Color32(77, 47, 137, 255),
                Gold, 2, circle: true);
            face.raycastTarget = true;
            _mobileBell = face.gameObject.AddComponent<Button>();
            _mobileBell.targetGraphic = face;
            _mobileBell.onClick.AddListener(() =>
            {
                if (CanOpenTab(MapTab.Notifications)) OpenNotifications();
                else GoHome();
            });
            _mobileBellIcon = ClassroomGlyph.Add(face.transform, ClassroomSymbol.Bell, Gold);
            _mobileBackIcon = ClassroomGlyph.Add(face.transform, ClassroomSymbol.Back, Gold);
            Fill(_mobileBellIcon, 12);
            Fill(_mobileBackIcon, 12);
            _mobileBellCount = HeaderBadge(_mobileBell, "Mobile unread count", "");
            var badge = (RectTransform)_mobileBellCount.transform.parent;
            badge.sizeDelta = new Vector2(25, 18);
            badge.anchoredPosition = new Vector2(4, 5);
            badge.gameObject.SetActive(false);
            face.gameObject.SetActive(false);
        }

        private TMP_Text HeaderBadge(Button button, string name, string caption)
        {
            var badge = Outline(button.transform, name, Berry, Color.white, 1, radius: 7).rectTransform;
            badge.anchorMin = badge.anchorMax = badge.pivot = Vector2.one;
            badge.anchoredPosition = new Vector2(2, 7);
            badge.sizeDelta = new Vector2(34, 17);
            var label = Text(badge, HeadingFont, caption, 11);
            label.color = Color.white;
            Fill(label.rectTransform);
            return label;
        }

        private void RefreshNotificationLabel()
        {
            if (!_notificationAction) return;
            if (_mobileBell)
            {
                bool signedIn = CanOpenTab(MapTab.Notifications);
                _mobileBellIcon.gameObject.SetActive(signedIn);
                _mobileBackIcon.gameObject.SetActive(!signedIn);
                _mobileBellCount.transform.parent.gameObject.SetActive(signedIn && _notificationCount > 0);
                if (signedIn && _notificationCount > 0)
                    _mobileBellCount.SetText(_notificationCount > 99 ? "99+" : "{0}", _notificationCount);
            }
            bool compact = _compactBellCount && ((RectTransform)_notificationAction.transform).rect.width < 100;
            var label = _notificationAction.GetComponentInChildren<TMP_Text>(true);
            if (label)
            {
                string caption = compact || _notificationCount == 0 ? "Thông báo" : $"Thông báo ({_notificationCount})";
                if (label.text != caption) label.text = caption;
            }
            if (_compactBellCount)
            {
                _compactBellCount.transform.parent.gameObject.SetActive(compact && _notificationCount > 0);
                if (compact && _notificationCount > 0)
                    _compactBellCount.SetText(_notificationCount > 99 ? "99+" : "{0}", _notificationCount);
            }
        }

        private void SetAiRecommendation(string owner, string id, LessonLaunch launch, BubbleReplay replay)
        {
            if (_aiOwner == owner && _aiId == id) return;
            if (_aiOwner != owner)
            {
                _aiOwner = owner;
                _aiRead = owner == null ? null : PlayerPrefs.GetString(AiPreference("Read"));
                _aiAnnounced = owner == null ? null : PlayerPrefs.GetString(AiPreference("Announced"));
            }
            _aiId = id;
            _aiRecommendation = launch;
            _aiReplay = replay;
            if (_aiBanner) _aiBanner.Dismiss();
            if (_aiBadge) _aiBadge.gameObject.SetActive(id != null && id != _aiRead);
            if (_aiPanel && _aiPanel.gameObject.activeSelf) RenderAiRecommendation();
        }

        private void RefreshNotificationLanguage()
        {
            RefreshNotifications();
            if (_aiPanel && _aiPanel.gameObject.activeSelf) RenderAiRecommendation();
            if (_aiBanner && _aiRecommendation != null) _aiBanner.SetDetail(GameLanguage.Text(_aiRecommendation.Title));
        }

        private void UpdateAiRecommendation()
        {
            bool mobile = DeviceApplication.isMobilePlatform;
            var anchor = mobile ? _mobileAiButton : _aiAction?.transform as RectTransform;
            if (!CanOpenAiRecommendation || !anchor || !anchor.gameObject.activeInHierarchy || _services.Navigation.IsLoading ||
                _openingLesson || _nextActions || _mapSettings?.IsOpen == true) return;
            if (_aiPanel && _aiPanel.gameObject.activeSelf) PositionAiPanel();
            if (!WillAnnounceAi || !_services.Notifications.ObserveAi(_aiOwner, "map:" + _aiId)) return;
            _aiAnnounced = _aiId;
            PlayerPrefs.SetString(AiPreference("Announced"), _aiId);
            PlayerPrefs.Save();
            _aiBanner = AiRecommendationToast.Show((RectTransform)transform, HeadingFont, _services.Audio,
                anchor, GameLanguage.Text(_aiRecommendation.Title), OpenAiRecommendation, aboveAnchor: mobile);
        }

        private void ToggleAiRecommendation()
        {
            if (_aiPanel && _aiPanel.gameObject.activeSelf) CloseAiRecommendation();
            else OpenAiRecommendation();
        }

        private void OpenAiRecommendation()
        {
            if (!CanOpenAiRecommendation || _services.Navigation.IsLoading || _openingLesson) return;
            CloseNotifications();
            if (_aiBanner) _aiBanner.Dismiss();
            if (lessonPopup) lessonPopup.Hide();
            _services.Audio.Play(AudioCue.UiOpen);
            if (!_aiPanel) BuildAiPanel();
            _aiPanel.gameObject.SetActive(true);
            _aiPanel.SetAsLastSibling();
            RenderAiRecommendation();
            FadeInTab(_aiPanel);
            if (_aiId != null && _aiRead != _aiId)
            {
                _aiRead = _aiId;
                PlayerPrefs.SetString(AiPreference("Read"), _aiId);
                PlayerPrefs.Save();
                if (_aiBadge) _aiBadge.gameObject.SetActive(false);
            }
            _ = ReloadGameNotificationsAsync();
        }

        private void CloseAiRecommendation()
        {
            if (_aiBanner) _aiBanner.Dismiss();
            if (!_aiPanel || !_aiPanel.gameObject.activeSelf) return;
            _aiPanel.gameObject.SetActive(false);
            _services.Audio.Play(AudioCue.UiClose);
        }

        private void BuildAiPanel()
        {
            _aiPanel = Plate(journeyLayout.stage, "AI recommendation panel", Paper, Ink, 16, raised: true);
            Vertical(_aiPanel, 8, 13);
            var header = Rect(_aiPanel, "Gợi ý AI");
            Horizontal(header, 8).childAlignment = TextAnchor.MiddleLeft;
            Badge(header, ClassroomSymbol.Spark, Gold, Ink, 32);
            var title = WorldMapDialog.Label(header, HeadingFont, "Gợi ý AI", 20, bold: true, localize: true);
            Flex(title.transform);
            var close = LessonIconButton.Create(header, "Đóng gợi ý AI", "icon-close", CloseAiRecommendation);
            Width(close.transform, 38);
            Height(close.transform, 38);
            LessonIconButton.FitArtwork(close, 38);

            _aiTitle = WorldMapDialog.Label(_aiPanel, HeadingFont, "", 19, bold: true);
            _aiReason = WorldMapDialog.Label(_aiPanel, profile.font, "", 16, localize: true);
            _aiReason.color = Muted;
            _aiMessage = WorldMapDialog.Label(_aiPanel, profile.font, "", 15, localize: true);
            _aiMessage.color = Berry;
            _aiPlay = Action(_aiPanel, "Luyện bài này", Gold, () => {
                if (_aiRecommendation != null) _ = OpenNotificationLesson(_aiRecommendation);
            });
            Fill(Text(_aiPlay.transform, HeadingFont, "Luyện bài này", 16).rectTransform, 6);
            Height(_aiPlay.transform, 44);
            _aiPanel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        private void RenderAiRecommendation()
        {
            int? level = _aiRecommendation?.DifficultyLevel ?? (_aiReplay?.difficulty switch
            {
                "easy" => 0,
                "medium" => 1,
                "hard" => 2,
                _ => (int?)null
            });
            _aiTitle.text = _aiRecommendation == null
                ? GameLanguage.Text("Chưa có gợi ý AI.")
                : NextActionsScreen.DescribeRound(_aiRecommendation.LessonId, _aiRecommendation.Title, level);
            _aiReason.text = _aiRecommendation?.NextPlayReasonCode switch
            {
                "review_dequeue" => "Gần đây bạn hay sai khi lấy phần tử đầu hàng đợi.",
                "queue_ready" => "Bạn đã làm tốt các lượt Queue gần đây.",
                "review_history" or "review_ai" => "Bạn gặp khó ở một số thao tác trong các lượt gần đây.",
                _ => _aiReplay?.FocusExplanation(GameLanguage.IsEnglish) ?? "AI đã chọn bài luyện theo tiến độ của bạn."
            };
            _aiReason.gameObject.SetActive(_aiRecommendation != null);
            _aiPlay.gameObject.SetActive(_aiRecommendation != null);
            _aiMessage.gameObject.SetActive(false);
            PositionAiPanel();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_aiPanel);
            if (DeviceApplication.isMobilePlatform) PositionAiPanel();
        }

        private void PositionAiPanel()
        {
            var stage = journeyLayout.stage;
            if (DeviceApplication.isMobilePlatform)
            {
                float panelWidth = Mathf.Min(336, Mathf.Max(1, stage.rect.width - 16));
                float bottom = 10;
                if (_mobileAiButton && _mobileAiButton.gameObject.activeSelf)
                {
                    var robotTop = _mobileAiButton.TransformPoint(new Vector3(0, _mobileAiButton.rect.yMax));
                    bottom += Mathf.Max(0, stage.InverseTransformPoint(robotTop).y - stage.rect.yMin);
                }
                MapBranchView.Box(_aiPanel, Mathf.Max(0, stage.rect.width - panelWidth - 8),
                    Mathf.Max(8, stage.rect.height - _aiPanel.rect.height - bottom), panelWidth, _aiPanel.sizeDelta.y);
                return;
            }
            var button = (RectTransform)_aiAction.transform;
            Vector3 corner = stage.InverseTransformPoint(button.TransformPoint(new Vector3(button.rect.xMax, button.rect.yMin)));
            float width = Mathf.Min(336, stage.rect.width - 16);
            float left = Mathf.Clamp(corner.x - stage.rect.xMin - width, 8, stage.rect.width - width - 8);
            MapBranchView.Box(_aiPanel, left, stage.rect.yMax - corner.y + 9, width, _aiPanel.sizeDelta.y);
        }

        private void SetRecommendationMessage(string message)
        {
            if (_nextActions) _nextActions.SetMessage(message);
            else if (_aiPanel && _aiPanel.gameObject.activeSelf)
            {
                _aiMessage.text = message;
                _aiMessage.gameObject.SetActive(true);
            }
        }
    }
}
