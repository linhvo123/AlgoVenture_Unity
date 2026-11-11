using System;
using System.Text;
using System.Threading.Tasks;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.WorldMap
{
    public sealed class WorldMapFlow : MonoBehaviour, ISceneEntryPoint
    {
        [SerializeField] private CurriculumCatalog catalog;
        [SerializeField] private Button home;
        [SerializeField] private Button sound;
        [SerializeField] private TMP_Text soundLabel;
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
        [SerializeField] private Button settingsClose;
        [SerializeField] private GameObject settingsOverlay;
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
        private int _selectedTopic = -1;
        private ApplicationServices _services;
        private ProgressService _initialProgress;
        private ProfileAvatarView _mapAvatar;
        private PlayerProfileScreen _profileScreen;
        private SandboxScreen _sandbox;

        public void Initialize(ApplicationServices services)
        {
            if (_services != null) return;
            _services = services;
            _initialProgress = services.Progress;
            _initialProgress.Changed += Refresh;
            if (_services.Account != null)
            {
                _services.Account.SyncChanged += Refresh;
                _services.Account.ProfileChanged += RefreshAvatar;
            }
            BindProfile();
            home.onClick.AddListener(GoHome);
            sound.onClick.AddListener(ToggleSound);
            if (lessonPopup) { lessonPopup.Requested += StartLesson; lessonPopup.Hide(); }
            if (settingsButton) settingsButton.onClick.AddListener(() => { if(lessonPopup)lessonPopup.Hide(); _services.Audio.Play(AudioCue.UiOpen); settingsOverlay.SetActive(true); });
            if (settingsClose) settingsClose.onClick.AddListener(() => { _services.Audio.Play(AudioCue.UiClose); settingsOverlay.SetActive(false); });
            if (popupClose) popupClose.onClick.AddListener(() => { _services.Audio.Play(AudioCue.UiClose); topicPopup.SetActive(false); });
            if (lessonButtons != null)
                foreach (Button button in lessonButtons)
                {
                    string id = button.name.Substring("Lesson_".Length);
                    button.onClick.AddListener(() => ShowLesson(id));
                }
            if (headerActions != null)
                foreach (Button action in headerActions)
                {
                    Button selected = action;
                    if (selected.name == "Nav1" || selected.name == "Sandbox")
                    {
                        selected.onClick.AddListener(OpenSandbox);
                        continue;
                    }
                    selected.onClick.AddListener(() => {
                        _services.Audio.PlayTap();
                        if(lessonPopup)lessonPopup.ShowInformation(selected.GetComponentInChildren<TMP_Text>().text,"Tính năng đang được phát triển.",(RectTransform)selected.transform);
                    });
                }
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

        private void OpenSandbox()
        {
            if (_services.Navigation.IsLoading || !journeyLayout || !journeyLayout.stage || _sandbox && _sandbox.isActiveAndEnabled) return;
            if (lessonPopup) lessonPopup.Hide();
            _services.Audio.Play(AudioCue.UiOpen);
            _sandbox = SandboxScreen.Create(transform, _services, HeadingFont, profile.font, () => {
                journeyLayout.stage.gameObject.SetActive(true);
                _services.Audio.Play(AudioCue.UiClose);
                if (_sandbox) Destroy(_sandbox.gameObject);
                _sandbox = null;
            });
            journeyLayout.stage.gameObject.SetActive(false);
            _sandbox.Show();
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

        private void RefreshAvatar()
        {
            if (_mapAvatar) _mapAvatar.Show(_services.Profile);
        }

        private void Refresh()
        {
            RefreshAvatar();
            int total = 0;
            for (int i = 0; i < catalog.topics.Length; i++)
            {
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
            soundLabel.text = _services.Progress.SoundEnabled ? "Sound: On" : "Sound: Off";
            foreach (MapBranchView branch in GetComponentsInChildren<MapBranchView>(true))
                for (int i = 0; i < branch.lessons.Length; i++)
                {
                    MapLessonView view = branch.lessons[i];
                    foreach (TopicDefinition topic in catalog.topics)
                        foreach (LessonDefinition lesson in topic.lessons)
                            if (lesson.id == view.lessonId)
                                view.SetState(_services.Progress.IsCompleted(lesson.id), lesson.hasPlayableContent && _services.Progress.CanPlayLesson(lesson.id, lesson.prerequisites), i + 1, _selectedLesson == lesson.id);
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
            var text = new StringBuilder(topic.title).AppendLine().AppendLine();
            foreach (LessonDefinition lesson in topic.lessons)
            {
                string state = _services.Progress.IsCompleted(lesson.id) ? "Đã hoàn thành"
                    : !lesson.hasPlayableContent ? "Sắp ra mắt"
                    : _services.Progress.CanPlayLesson(lesson.id, lesson.prerequisites) ? "Có thể chơi" : "Chưa mở khóa";
                text.Append(lesson.title).Append("  ·  ").AppendLine(state);
            }
            details.text = text.ToString();
        }

        private void ShowLesson(string id)
        {
            foreach (TopicDefinition topic in catalog.topics)
                foreach (LessonDefinition lesson in topic.lessons)
                    if (lesson.id == id)
                    {
                        bool playable = lesson.hasPlayableContent && _services.Progress.CanPlayLesson(lesson.id, lesson.prerequisites);
                        _services.Audio.Play(playable ? AudioCue.IslandSelect : AudioCue.Locked);
                        _selectedLesson = id;
                        Refresh();
                        string status = !lesson.hasPlayableContent ? "Bài học đang được phát triển."
                            : !_services.Progress.LessonPublished(lesson.id) ? "Bài học hiện chưa được mở."
                            : !_services.Progress.CanPlayLesson(lesson.id, lesson.prerequisites) ? "Hoàn thành bài tiên quyết để mở khóa bài này." : "";
                        var anchor=Array.Find(lessonButtons,b=>b.name=="Lesson_"+id);
                        if(lessonPopup&&anchor)lessonPopup.ShowLesson(lesson.title,status,playable,(RectTransform)anchor.transform);
                        return;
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

        private async Task OpenLesson(LessonDefinition lesson, LearningMode mode)
        {
            if (_services.Navigation.IsLoading || !lesson.hasPlayableContent || !_services.Progress.CanPlayLesson(lesson.id, lesson.prerequisites)) return;
            _services.Audio.PlayTap();
            _services.SelectLesson(lesson.id, lesson.title, mode);
            if (lessonPopup) lessonPopup.Hide();
            await _services.Navigation.NavigateAsync(AppScene.Learning);
        }

        private void OnDestroy()
        {
            if (lessonPopup) lessonPopup.Requested -= StartLesson;
            if (_services == null) return;
            _initialProgress.Changed -= Refresh;
            if (_services.Account != null)
            {
                _services.Account.SyncChanged -= Refresh;
                _services.Account.ProfileChanged -= RefreshAvatar;
            }
        }

        private void ToggleSound()
        {
            try
            {
                _services.Progress.SetSoundEnabled(!_services.Progress.SoundEnabled);
                _services.Audio.Enabled = _services.Progress.SoundEnabled;
                if (_services.Progress.SoundEnabled) _services.Audio.Play(AudioCue.SoundOn);
                Refresh();
            }
            catch (Exception exception) { Debug.LogException(exception); details.text = "Chưa lưu được cài đặt. Hãy thử lại."; }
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
