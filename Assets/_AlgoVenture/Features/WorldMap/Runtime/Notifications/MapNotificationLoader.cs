using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Features.WorldMap
{
    // Màn hình sở hữu dữ liệu hiển thị. Bộ tải chỉ quản lý lịch đọc và thứ tự phản hồi.
    internal sealed class MapNotificationLoader
    {
        private readonly Func<float> _now;
        private readonly MapNotificationRefreshPolicy _policy = new();
        private int _request;
        private bool _polling;

        internal MapNotificationLoader(Func<float> now) => _now = now;

        internal readonly struct Result
        {
            internal readonly string Owner;
            internal readonly GameNotification[] Feed;
            internal readonly string ResultKey;
            internal readonly NextPlaySuggestion Suggestion;
            internal bool Unavailable => Feed == null;

            internal Result(string owner, GameNotification[] feed, string resultKey, NextPlaySuggestion suggestion)
            {
                Owner = owner;
                Feed = feed;
                ResultKey = resultKey;
                Suggestion = suggestion;
            }
        }

        private static int Revision(IAccountGame account) =>
            (account as IAccountRevisions)?.NotificationRevision ?? 0;

        private bool CanPoll(ApplicationServices services) =>
            !_polling && MapTabAccess.CanOpen(services.Account, MapTab.Notifications) && !services.MaintenanceActive &&
            (services.Account as IAccountRevisions)?.InForeground != false;

        internal bool RefreshDue(ApplicationServices services) =>
            CanPoll(services) && _policy.RefreshDue(Revision(services.Account), _now());

        internal void Clear()
        {
            _request++;
            _policy.InvalidateSuggestion();
        }

        internal async Task PollAsync(ApplicationServices services, Result previous,
            Func<bool> panelOpen, Action<Result> publish,
            CancellationToken cancellation)
        {
            if (!CanPoll(services)) return;
            _polling = true;
            try
            {
                int revision = Revision(services.Account);
                var latest = previous;
                await LoadAsync(services, previous, panelOpen, result =>
                {
                    latest = result;
                    publish(result);
                }, cancellation);
                if (!cancellation.IsCancellationRequested)
                    _policy.Schedule(revision, _now(), latest.Unavailable, latest.Feed);
            }
            finally { _polling = false; }
        }

        internal async Task LoadAsync(ApplicationServices services, Result previous,
            Func<bool> panelOpen, Action<Result> publish,
            CancellationToken cancellation, bool refreshProgress = false)
        {
            var account = services.Account;
            if (!MapTabAccess.CanOpen(account, MapTab.Notifications) || cancellation.IsCancellationRequested) return;
            int request = ++_request;
            int revision = Revision(account);
            var owner = account.AccountId;
            var progress = services.Progress;
            bool Current() => !cancellation.IsCancellationRequested && request == _request &&
                account.IsSignedIn && account.AccountId == owner && ReferenceEquals(account, services.Account) &&
                ReferenceEquals(progress, services.Progress);

            GameNotification[] feed;
            try
            {
                await account.SyncAsync(refresh: refreshProgress);
                if (!Current()) return;
                feed = account is IChallengeFeedbackAccount feedback
                    ? await feedback.LoadGameNotificationsAsync(cancellation) : Array.Empty<GameNotification>();
                if (!Current()) return;
            }
            catch (OperationCanceledException) { return; }
            catch (GameServiceException)
            {
                if (Current()) publish(new Result(owner, null, null, null));
                return;
            }

            var latest = Array.Find(feed, item => item.IsMap);
            string key = latest == null ? null : NotificationInbox.Key(latest);
            bool same = previous.Owner == owner && previous.ResultKey == key;
            var next = same ? previous.Suggestion : null;
            if (!same) _policy.InvalidateSuggestion();
            if (account.CanJoinClassrooms && !_policy.CanReuseSuggestion(same, revision, _now()) && (panelOpen() || key != null) &&
                account is INextPlayAccount recommendations)
            {
                try
                {
                    next = await recommendations.LoadNextPlayAsync(cancellation);
                    if (!Current()) return;
                    _policy.CacheSuggestion(revision, _now());
                }
                catch (OperationCanceledException) { return; }
                catch (GameServiceException)
                {
                    if (!Current()) return;
                    _policy.InvalidateSuggestion();
                }
            }

            publish(new Result(owner, feed, key, next));
        }
    }
}
