using System;
using AlgoVenture.UI;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static AlgoVenture.Features.WorldMap.MapBranchView;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class LeaderboardScreen : MonoBehaviour
    {
        private const int RowsPerPage = 7;
        private static readonly Color32 Background = new(145, 145, 255, 255);
        private static readonly Color32 Panel = new(203, 182, 234, 255);
        private static readonly Color32 PanelBorder = new(165, 139, 201, 255);
        private static readonly Color32 RowFill = new(242, 234, 255, 255);
        private static readonly Color32 RowBorder = new(182, 156, 205, 255);
        private static readonly Color32 Muted = new(118, 82, 143, 255);
        private static readonly Color32 Amber = new(154, 108, 29, 255);
        private static readonly Color32 Silver = new(209, 217, 231, 255);
        private static readonly Color32 Bronze = new(230, 175, 134, 255);

        private ApplicationServices _services;
        private TMP_FontAsset _heading, _body;
        private Action _back;
        private Func<Task> _openAccount;
        private RectTransform _host, _stage, _window, _periodBar, _podium, _listPanel, _viewport, _rows, _dock, _status;
        private CanvasGroup _controls;
        private GameSettingsDialog _gameSettings;
        private ScrollRect _scroll;
        private TMP_Text _title, _listTitle, _points, _message;
        private Button _backButton, _settings, _weekly, _allTime, _statusAction;
        private RawImage _star, _sparkles, _pointsStar;
        private Vector2 _size;
        private bool _compact, _short, _openingAccount;
        private bool _english => GameLanguage.IsEnglish;
        private float _rowWidth, _rowHeight, _podiumHeight;
        private LeaderboardPeriod _period;
        private int _page;
        private Button _previousPage, _nextPage;
        private LeaderboardResult _result;
        private CancellationTokenSource _request;
        private enum Status { Loading, Guest, Failed, Disabled, Ready }
        private Status _state;

        internal static LeaderboardScreen Create(Transform parent, ApplicationServices services, TMP_FontAsset heading,
            TMP_FontAsset body, Action back, Func<Task> openAccount)
        {
            var host = Rect(parent, "Leaderboard");
            Fill(host);
            var screen = host.gameObject.AddComponent<LeaderboardScreen>();
            screen._host = host;
            screen._services = services;
            screen._heading = heading;
            screen._body = body;
            screen._back = back;
            screen._openAccount = openAccount;
            screen.Build();
            screen.Layout();
            _ = screen.LoadAsync();
            return screen;
        }

        private string T(string vi, string en) => _english ? en : vi;
        private string Number(long value) => value.ToString("N0", GameLanguage.Culture);

        private void Build()
        {
            gameObject.AddComponent<Image>().color = Background;
            _stage = Rect(transform, "Leaderboard stage");
            _star = ArtIcon(_stage, "star-outline", new Color32(189, 177, 255, 255));
            _sparkles = ArtIcon(_stage, "sparkles", new Color32(189, 177, 255, 255));
            var window = Outline(_stage, "Leaderboard window", Lilac, Ink, 3, radius: 29, highlight: 4);
            Depth(window, Ink, 9);
            Depth(window, PanelBorder, 5);
            _window = window.rectTransform;
            _controls = _window.gameObject.AddComponent<CanvasGroup>();
            _backButton = LessonIconButton.Create(_window, "Back to map", "icon-back", Close);
            _gameSettings = GameSettingsDialog.Create(_host, _services, _heading, _body, CloseSettings);
            _settings = LessonIconButton.Create(_window, "Settings", "icon-settings", OpenSettings);
            _settings.gameObject.AddComponent<ButtonFeedback>();
            _title = Label(_window, "Title", "", 32);
            _title.enableAutoSizing = true;
            _title.fontSizeMin = 16;

            _periodBar = Outline(_window, "Ranking period", new Color32(199, 178, 231, 255), PanelBorder, 2, radius: 17).rectTransform;
            _weekly = ButtonWithLabel(_periodBar, "This week", "", Gold, () => SelectPeriod(LeaderboardPeriod.Weekly));
            _allTime = ButtonWithLabel(_periodBar, "All time", "", Gold, () => SelectPeriod(LeaderboardPeriod.AllTime));
            _podium = Rect(_window, "Top 3");
            _listPanel = Outline(_window, "Ranking list", Panel, PanelBorder, 2, radius: 18).rectTransform;
            _listTitle = Label(_listPanel, "Explorers", "", 13, TextAlignmentOptions.Left, Muted);
            _points = Label(_listPanel, "Points", "", 13, TextAlignmentOptions.Right, Muted);
            _pointsStar = ArtIcon(_listPanel, "star", Muted);
            _viewport = Rect(_listPanel, "Ranking viewport");
            _viewport.gameObject.AddComponent<RectMask2D>();
            var hitArea = _viewport.gameObject.AddComponent<Image>();
            hitArea.color = Color.clear;
            hitArea.canvasRenderer.cullTransparentMesh = false;
            _rows = Rect(_viewport, "Ranking rows");
            _scroll = _listPanel.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = _viewport;
            _scroll.content = _rows;
            _scroll.horizontal = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 32;
            _dock = Rect(_window, "Your ranking");
            _previousPage = LessonIconButton.Create(_window, "Previous page", "icon-previous", () => { _page--; Render(); });
            _nextPage = LessonIconButton.Create(_window, "Next page", "icon-next", () => { _page++; Render(); });

            _status = Rect(_window, "Leaderboard status");
            _message = Label(_status, "Status message", "", 17);
            _statusAction = ButtonWithLabel(_status, "Status action", "", Gold, StatusAction);
        }

        private void Update()
        {
            if (_host.rect.size != _size) Layout();
            if (Keyboard.current?.escapeKey.wasPressedThisFrame != true) return;
            if (_gameSettings.IsOpen) CloseSettings();
            else Close();
        }

        private void Layout()
        {
            _size = _host.rect.size;
            if (_size.x <= 0 || _size.y <= 0) return;
            _compact = _size.x / _size.y < .72f;
            var canvas = GetComponentInParent<Canvas>();
            float pixels = _size.x * (canvas ? canvas.rootCanvas.scaleFactor : 1);
            float referenceWidth = _compact ? 390 : Mathf.Clamp(pixels, 760, 1536);
            float scale = Mathf.Min(_size.x / referenceWidth, _size.y / (_compact ? 500 : 360));
            Vector2 view = _size / scale;
            _short = view.y < (_compact ? 740 : 600);
            Box(_stage, 0, 0, view.x, view.y);
            _stage.localScale = Vector3.one * scale;

            float w = Mathf.Min(1080, view.x - (_compact ? 20 : 40));
            float h = Mathf.Min(900, view.y - (_compact || _short ? 32 : 46));
            Box(_window, (view.x - w) / 2, (view.y - h) / 2 - 3, w, h);
            Box(_star.rectTransform, view.x * .06f, view.y * .13f, 86, 86);
            Box(_sparkles.rectTransform, view.x * .89f, view.y * .78f, 86, 86);
            _star.rectTransform.localRotation = Quaternion.Euler(0, 0, 15);
            _sparkles.rectTransform.localRotation = Quaternion.Euler(0, 0, -12);

            float inset = _compact ? 14 : _short ? 20 : 30;
            float inner = w - inset * 2;
            float headerY = _compact || _short ? 14 : 23;
            float buttonSize = UnityEngine.Device.Application.isMobilePlatform ? LessonIconButton.TouchSize :
                _compact || _short ? 44 : LessonIconButton.StandardSize;
            LessonIconButton.Place(_backButton, inset, headerY, buttonSize);
            LessonIconButton.Place(_settings, w - inset - buttonSize, headerY, buttonSize);
            Box(_title.rectTransform, inset + buttonSize + 6, headerY, inner - 2 * (buttonSize + 6), buttonSize);
            _title.fontSizeMax = _compact ? 23 : _short ? 25 : 33;

            bool sideTabs = !_compact && _short;
            float periodWidth = sideTabs ? 182 : 260;
            float periodY = headerY + buttonSize + 9;
            float periodHeight = sideTabs ? 34 : 41;
            Box(_periodBar, sideTabs ? inset : (w - periodWidth) / 2, periodY, periodWidth, periodHeight);
            float tabWidth = (periodWidth - 12) / 2;
            Box(RectOf(_weekly), 4, 4, tabWidth, periodHeight - 9);
            Box(RectOf(_allTime), 8 + tabWidth, 4, tabWidth, periodHeight - 9);

            float dockHeight = _compact ? 64 : _short ? 58 : 74;
            float dockY = h - (_compact ? 14 : 18) - dockHeight;
            const float pageSize = 44, dockGap = 6;
            float dockInset = pageSize + dockGap;
            float pageY = dockY + (dockHeight - pageSize) / 2;
            Box(_dock, inset + dockInset, dockY, inner - 2 * dockInset, dockHeight);
            LessonIconButton.Place(_previousPage, inset, pageY, pageSize);
            LessonIconButton.Place(_nextPage, w - inset - pageSize, pageY, pageSize);
            float bodyTop = sideTabs ? periodY : periodY + periodHeight + (_compact ? 4 : 14);
            float bodyBottom = dockY - (_compact || _short ? 10 : 15);
            float podiumWidth = _compact ? inner : Mathf.Min(220, inner * .24f);
            _podiumHeight = _compact ? (_short ? 145 : 248) : _short ? 118 : 235;
            float podiumY = _compact ? bodyTop : (bodyTop + bodyBottom - _podiumHeight) / 2 + (sideTabs ? 19 : 0);
            Box(_podium, inset, podiumY, podiumWidth, _podiumHeight);
            float listX = _compact ? inset : inset + podiumWidth + 18;
            float listY = _compact ? bodyTop + _podiumHeight : bodyTop;
            float listWidth = w - inset - listX;
            float listHeight = Mathf.Max(60, bodyBottom - listY);
            Box(_listPanel, listX, listY, listWidth, listHeight);
            float captionHeight = _compact || _short ? 30 : 43;
            Box(_listTitle.rectTransform, _compact ? 42 : 74, 1, listWidth / 2, captionHeight - 3);
            Box(_points.rectTransform, listWidth - 85, 1, 70, captionHeight - 3);
            _listTitle.fontSize = _points.fontSize = _compact ? 10 : 13;
            float listInset = _compact ? 9 : 15;
            _rowWidth = listWidth - 2 * listInset - 3;
            _rowHeight = _compact ? 59 : _short ? 54 : 68;
            Box(_viewport, listInset, captionHeight, listWidth - 2 * listInset, listHeight - captionHeight - 9);

            float statusY = Mathf.Max(periodY + periodHeight + 12, h * .44f);
            Box(_status, inset, statusY, inner, 124);
            Box(_message.rectTransform, 0, 0, inner, 53);
            Box(RectOf(_statusAction), (inner - 156) / 2, 62, 156, 43);
            Render(resetScroll: false);
        }

        private async Task LoadAsync()
        {
            _request?.Cancel();
            _result = null;
            var account = _services.Account;
            if (account?.IsSignedIn != true)
            {
                _state = Status.Guest;
                Render();
                return;
            }

            var request = _request = new CancellationTokenSource();
            _state = Status.Loading;
            Render();
            try
            {
                var result = await account.LoadLeaderboardAsync(_period, request.Token);
                if (this && ReferenceEquals(_request, request) && !request.IsCancellationRequested)
                {
                    _result = result;
                    _state = Status.Ready;
                    Render();
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (!this || !ReferenceEquals(_request, request) || request.IsCancellationRequested) return;
                _state = (error as GameServiceException)?.StatusCode switch
                {
                    401 or 403 => Status.Guest,
                    404 => Status.Disabled,
                    _ => Status.Failed
                };
                Render();
            }
            finally
            {
                if (ReferenceEquals(_request, request)) _request = null;
                request.Dispose();
            }
        }

        private void SelectPeriod(LeaderboardPeriod period)
        {
            if (period == _period) return;
            _period = period;
            _page = 0;
            _services.Audio.Play(AudioCue.IslandSelect);
            _ = LoadAsync();
        }

        private void Render(bool resetScroll = true)
        {
            if (_size.x <= 0 || _size.y <= 0) return;
            float scroll = resetScroll ? 1 : _scroll.verticalNormalizedPosition;
            _title.text = T("Xếp hạng học viên", "Learner leaderboard");
            _listTitle.text = T("HỌC VIÊN", "LEARNERS");
            bool showXp = _services.Account?.FeatureEnabled("xp") != false;
            _points.gameObject.SetActive(showXp);
            _pointsStar.gameObject.SetActive(showXp);
            _points.text = T("ĐIỂM", "POINTS");
            float pointsIconSize = _compact ? 10 : 12;
            var pointsRect = _points.rectTransform;
            Box(_pointsStar.rectTransform, _listPanel.rect.width - 19 - _points.preferredWidth - pointsIconSize,
                1 + (pointsRect.rect.height - pointsIconSize) / 2, pointsIconSize, pointsIconSize);
            SetTab(_weekly, T("Tuần này", "This week"), _period == LeaderboardPeriod.Weekly);
            SetTab(_allTime, T("Tất cả", "All time"), _period == LeaderboardPeriod.AllTime);
            _periodBar.gameObject.SetActive(_state != Status.Guest && _state != Status.Disabled);
            _status.gameObject.SetActive(_state != Status.Ready);
            _statusAction.gameObject.SetActive(_state is Status.Guest or Status.Failed);
            _statusAction.GetComponentInChildren<TMP_Text>(true).text = _state == Status.Guest
                ? T("Đăng nhập", "Sign in") : T("Thử lại", "Retry");
            _message.text = _state switch
            {
                Status.Guest => T("Đăng nhập để xem bảng xếp hạng.", "Sign in to view the leaderboard."),
                Status.Disabled => T("Bảng xếp hạng hiện chưa khả dụng.", "The leaderboard is currently unavailable."),
                Status.Failed => T("Chưa tải được bảng xếp hạng.", "Couldn't load the leaderboard."),
                Status.Loading => T("Đang tải bảng xếp hạng…", "Loading leaderboard…"),
                _ => ""
            };
            bool ready = _result != null;
            _podium.gameObject.SetActive(ready);
            _listPanel.gameObject.SetActive(ready);
            _dock.gameObject.SetActive(ready && _result.Player != null);
            Clear(_podium);
            Clear(_rows);
            Clear(_dock);
            _previousPage.gameObject.SetActive(ready);
            _nextPage.gameObject.SetActive(ready);
            if (!ready) return;

            DrawPodium();
            var rankings = _result.Entries;
            _page = Mathf.Clamp(_page, 0, Mathf.Max(0, (rankings.Length - 1) / RowsPerPage));
            _previousPage.interactable = _page > 0;
            _nextPage.interactable = (_page + 1) * RowsPerPage < rankings.Length;
            var entries = rankings.Skip(_page * RowsPerPage).Take(RowsPerPage).ToArray();
            float step = _rowHeight + 9;
            Box(_rows, 0, 0, _viewport.rect.width, Mathf.Max(_viewport.rect.height, entries.Length * step + 4));
            for (int i = 0; i < entries.Length; i++) DrawRow(_rows, entries[i], _rowWidth, _rowHeight, i * step + 2, false);
            if (entries.Length == 0)
                Box(Label(_rows, "Empty rankings", T("Chưa có thêm người chơi.", "No more players yet."), 15).rectTransform,
                    0, 4, _rowWidth, 42);
            if (_result.Player != null) DrawRow(_dock, _result.Player, _dock.rect.width, _dock.rect.height, 0, true);
            _scroll.StopMovement();
            _scroll.verticalNormalizedPosition = scroll;
        }

        private static Color? MedalColor(int rank) => rank switch
        {
            1 => (Color)Gold,
            2 => (Color)Silver,
            3 => (Color)Bronze,
            _ => null
        };

        private void DrawPodium()
        {
            int[] order = { 2, 1, 3 };
            float gap = _compact ? 8 : 7;
            float width = (_podium.rect.width - 4 * gap) / 3;
            for (int i = 0; i < order.Length; i++)
            {
                var entry = _result.Entries.FirstOrDefault(row => row.Rank == order[i]);
                if (entry == null) continue;
                bool first = entry.Rank == 1;
                Color color = MedalColor(entry.Rank) ?? RowFill;
                float pedestal = _short ? (first ? 48 : entry.Rank == 2 ? 36 : 30) : first ? 100 : entry.Rank == 2 ? 76 : 62;
                float avatar = Mathf.Min(width + (first ? 8 : -4), _short ? (first ? 48 : 40) : _compact ? (first ? 86 : 68) : (first ? 72 : 57));
                float x = gap + i * (width + gap);
                float top = _podiumHeight - pedestal;
                var pedestalClip = Rect(_podium, "Pedestal " + entry.Rank);
                pedestalClip.gameObject.AddComponent<RectMask2D>();
                Box(pedestalClip, x, top, width, pedestal);
                var stand = Outline(pedestalClip, "Pedestal surface", color, Ink, 2, radius: 15, highlight: 3);
                Box(stand.rectTransform, 0, 0, width, pedestal + 15);
                if (_services.Account?.FeatureEnabled("xp") != false) DrawScore(stand.transform, Number(entry.Score), width, _short ? 29 : 38, _short ? 11 : _compact ? 15 : 13, centered: true);
                if (!_short)
                {
                    float trophy = Mathf.Min(first ? 38 : 27, pedestal - 40);
                    Box(ArtIcon(stand.transform, "trophy", new Color32(54, 40, 77, first ? (byte)178 : (byte)112)).rectTransform,
                        (width - trophy) / 2, 37 + (pedestal - 37 - trophy) / 2, trophy, trophy);
                }
                float portraitY = top - avatar - (_short ? 23 : 33);
                float center = x + width / 2;
                DrawAvatar(_podium, entry, center - avatar / 2, portraitY, avatar, first);
                if (first)
                {
                    float crownSize = _short ? 23 : 34;
                    var crown = ArtIcon(_podium, "crown", Color.white);
                    Box(crown.rectTransform, center - crownSize / 2, portraitY - crownSize + 4, crownSize, crownSize);
                    crown.rectTransform.localRotation = Quaternion.Euler(0, 0, 9);
                }
                float medalSize = _short ? 19 : 24;
                var medal = Outline(_podium, "Medal " + entry.Rank, color, Ink, 2, circle: true);
                Box(medal.rectTransform, center - medalSize / 2, portraitY + avatar - medalSize * .64f, medalSize, medalSize);
                Fill(Label(medal.transform, "Rank", entry.Rank.ToString(), _short ? 11 : 14).rectTransform);
                Box(Label(_podium, "Winner name", entry.Name, _short ? 11 : _compact ? 14 : 12, localize: false).rectTransform,
                    x, top - (_short ? 19 : 23), width, _short ? 17 : 20);
            }
        }

        private void DrawRow(Transform parent, LeaderboardEntry entry, float width, float height, float y, bool dock)
        {
            bool player = dock || entry.IsPlayer || entry.Id == _result.Player?.Id;
            Color? medal = MedalColor(entry.Rank);
            Color fill = dock ? (Color)Gold : medal ?? (player ? new Color32(255, 240, 164, 255) : RowFill);
            Color border = dock || medal.HasValue ? Ink : player ? Amber : RowBorder;
            var card = Outline(parent, dock ? "Player card" : "Rank " + entry.Rank, fill, border, 2, radius: 15, highlight: 2);
            Color shadow = !dock && medal.HasValue ? Color.Lerp(fill, Ink, .4f)
                : player ? new Color32(173, 135, 52, 255) : new Color32(178, 154, 201, 255);
            Depth(card, shadow, 3);
            Box(card.rectTransform, 0, y, width, height);
            float rankWidth = _compact ? 30 : 38;
            float avatarSize = _compact || _short ? 38 : 46;
            float avatarX = rankWidth + (_compact ? 8 : 15);
            Box(Label(card.transform, "Rank", Number(entry.Rank), _compact ? 17 : 20, color: dock || medal.HasValue ? Ink : Muted).rectTransform,
                6, 0, rankWidth, height);
            DrawAvatar(card.transform, entry, avatarX, (height - avatarSize) / 2, avatarSize);

            float right = _compact ? 10 : 15;
            float scoreWidth = _compact ? (dock ? 92 : 65) : 110;
            float scoreX = width - right - scoreWidth;
            float climbWidth = dock ? 0 : _compact ? 25 : 41;
            float nameX = avatarX + avatarSize + (_compact ? 8 : 12);
            float nameWidth = Mathf.Max(22, scoreX - climbWidth - nameX - 6);
            float nameHeight = dock ? (_compact ? 22 : 27) : height;
            float nameY = dock ? (height - nameHeight - 15) / 2 : 0;
            var name = Label(card.transform, "Player name", entry.Name, _compact ? 14 : 18, TextAlignmentOptions.Left, localize: false);
            float badgeWidth = player ? (_compact ? 29 : 33) : 0;
            float nameSpace = Mathf.Min(name.preferredWidth + 4, nameWidth - badgeWidth - (player ? 5 : 0));
            Box(name.rectTransform, nameX, nameY, Mathf.Max(1, nameSpace), nameHeight);
            if (player)
            {
                var badge = Surface(card.transform, "You badge", Muted, radius: 5);
                Box(badge.rectTransform, nameX + Mathf.Max(1, nameSpace) + 4, nameY + (nameHeight - 16) / 2, badgeWidth, 16);
                Fill(Label(badge.transform, "You", T("Bạn", "You"), 10, color: Color.white).rectTransform);
            }
            if (dock)
            {
                var note = Text(card.transform, _body, T("Hạng của bạn", "Your rank") + " #" + Number(entry.Rank), 11, TextAlignmentOptions.Left);
                note.color = Amber;
                Box(note.rectTransform, nameX, nameY + nameHeight - 1, nameWidth, 15);
                var scoreArea = Rect(card.transform, "Your score");
                Box(scoreArea, scoreX, 0, scoreWidth, height);
                if (_services.Account?.FeatureEnabled("xp") != false) DrawScore(scoreArea, Number(entry.Score), scoreWidth, height, _compact ? 19 : 22, centered: false);
            }
            else
            {
                var changeColor = new Color32(35, 139, 97, 255);
                float changeX = scoreX - climbWidth;
                if (entry.Climb > 0)
                {
                    float icon = _compact ? 10 : 12;
                    Box(ArtIcon(card.transform, "chevron-up", changeColor).rectTransform, changeX + 2, (height - icon) / 2, icon, icon);
                    Box(Label(card.transform, "Rank change", Number(entry.Climb), _compact ? 10 : 12, TextAlignmentOptions.Left, changeColor).rectTransform,
                        changeX + icon + 2, 0, climbWidth - icon - 2, height);
                }
                else Box(Label(card.transform, "Rank change", "–", 12, color: PanelBorder).rectTransform, changeX, 0, climbWidth, height);
                Box(Label(card.transform, "Score", Number(entry.Score), _compact ? 15 : 21, TextAlignmentOptions.Right).rectTransform,
                    scoreX, 0, scoreWidth, height);
            }
        }

        private void DrawScore(Transform parent, string value, float width, float height, float font, bool centered)
        {
            var score = Label(parent, "Score", value, font, TextAlignmentOptions.Right);
            float starSize = font * .78f;
            float numberWidth = Mathf.Min(score.preferredWidth + 4, width - starSize - 5);
            score.enableAutoSizing = true;
            score.fontSizeMax = font;
            score.fontSizeMin = font * .7f;
            float left = centered ? (width - numberWidth - starSize - 4) / 2 : width - numberWidth - starSize - 4;
            Box(ArtIcon(parent, "star", centered ? Ink : Amber).rectTransform, left, (height - starSize) / 2, starSize, starSize);
            Box(score.rectTransform, left + starSize + 4, 0, numberWidth, height);
        }

        private void DrawAvatar(Transform parent, LeaderboardEntry entry, float x, float y, float size, bool first = false)
        {
            Color tint = ColorUtility.TryParseHtmlString(entry.Color, out var color) ? color : Lilac;
            if (first) tint = new Color32(255, 232, 152, 255);
            float radius = size * .26f, inset = first ? 3 : 2;
            var frame = Surface(parent, "Avatar frame", first ? Amber : Muted, radius: radius);
            Box(frame.rectTransform, x, y, size, size);
            var avatar = ProfileAvatarView.Create(frame.transform, _heading, size * .37f, tint, radius - inset);
            Fill((RectTransform)avatar.transform, inset);
            var profile = new PlayerProfile(entry.Name, entry.Avatar, entry.AvatarImage, null);
            avatar.Show(profile, Resources.Load<Texture2D>("Leaderboard/" + profile.Avatar));
        }

        private void OnEnable() => GameLanguage.Changed += RefreshLanguage;
        private void OnDisable() => GameLanguage.Changed -= RefreshLanguage;

        private void RefreshLanguage() => Render(resetScroll: false);

        private void OpenSettings()
        {
            _controls.interactable = _controls.blocksRaycasts = false;
            _gameSettings.Show();
        }

        private void CloseSettings()
        {
            _gameSettings.Hide();
            _controls.interactable = _controls.blocksRaycasts = true;
        }

        private async void StatusAction()
        {
            if (_state == Status.Failed)
            {
                _services.Audio.PlayTap();
                await LoadAsync();
            }
            else if (_state == Status.Guest && !_openingAccount)
            {
                _openingAccount = true;
                _services.Audio.PlayTap();
                try { await _openAccount(); }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    if (this) _message.text = T("Chưa mở được trang đăng nhập. Hãy thử lại.", "Couldn't open sign-in. Try again.");
                }
                finally { _openingAccount = false; }
            }
        }

        internal void RefreshFeatures() => Render(resetScroll: false);

        internal void Close()
        {
            _request?.Cancel();
            gameObject.SetActive(false);
            _back();
        }

        private void OnDestroy() => _request?.Cancel();

        private TMP_Text Label(Transform parent, string name, string value, float size,
            TextAlignmentOptions align = TextAlignmentOptions.Center, Color? color = null, bool localize = true)
        {
            var label = Text(parent, _heading, value, size, align, localize);
            label.name = name;
            label.color = color ?? Ink;
            label.richText = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        private Button ButtonWithLabel(Transform parent, string name, string value, Color fill, Action run)
        {
            var button = Action(parent, name, fill, run);
            Fill(Label(button.transform, "Label", value, 14).rectTransform, 4);
            return button;
        }

        private static void SetTab(Button tab, string label, bool selected)
        {
            tab.GetComponentInChildren<TMP_Text>(true).text = label;
            var image = (Image)tab.targetGraphic;
            image.color = selected ? Ink : Color.clear;
            for (int i = 0; i < tab.transform.childCount; i++)
            {
                var child = tab.transform.GetChild(i);
                if (child.GetComponent<Image>()) child.gameObject.SetActive(selected);
            }
            foreach (var shadow in tab.GetComponents<Shadow>()) shadow.enabled = selected;
        }

        private static RawImage ArtIcon(Transform parent, string asset, Color tint)
        {
            var image = Art(parent, asset, null);
            image.texture = Resources.Load<Texture2D>("Leaderboard/" + asset);
            image.color = tint;
            return image;
        }

        private static RectTransform RectOf(Button button) => (RectTransform)button.transform;

        private static void Clear(Transform parent)
        {
            foreach (Transform child in parent)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
        }
    }
}
