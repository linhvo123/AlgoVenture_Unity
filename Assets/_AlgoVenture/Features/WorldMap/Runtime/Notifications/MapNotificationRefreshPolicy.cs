using System;
using AlgoVenture.Core;

namespace AlgoVenture.Features.WorldMap
{
    // Lịch riêng cho nội dung bản đồ. AppBootstrap vẫn kiểm tra phiên bản /sync-status.
    internal sealed class MapNotificationRefreshPolicy
    {
        private int _feedRevision, _suggestionRevision;
        private float _refreshAt, _suggestionExpires;

        internal bool RefreshDue(int revision, float now) => revision != _feedRevision || now >= _refreshAt;

        internal void Schedule(int revision, float now, bool unavailable, GameNotification[] feed)
        {
            // Bài giao có thể hết hạn dù phiên bản dữ liệu chưa đổi.
            _feedRevision = revision;
            _refreshAt = unavailable ? now + 60f :
                Array.Exists(feed, item => item.AssignmentId != null) ? now + 300f : float.PositiveInfinity;
        }

        internal bool CanReuseSuggestion(bool sameResult, int revision, float now) =>
            sameResult && revision == _suggestionRevision && now < _suggestionExpires;

        // Phản hồi 204 cũng là kết quả hợp lệ. Lỗi HTTP thì cho phép thử lại ngay khi có yêu cầu.
        internal void CacheSuggestion(int revision, float now)
        {
            _suggestionRevision = revision;
            _suggestionExpires = now + 120f;
        }

        internal void InvalidateSuggestion() => _suggestionExpires = 0;
    }
}
