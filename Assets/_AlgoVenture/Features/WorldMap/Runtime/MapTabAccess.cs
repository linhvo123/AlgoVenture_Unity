using AlgoVenture.Core;

namespace AlgoVenture.Features.WorldMap
{
    // Năm giá trị đầu khớp thứ tự các nút trên thanh điều hướng di động.
    internal enum MapTab { Leaderboard, Classroom, Map, Sandbox, Settings, Notifications, Ai }

    // Dùng chung cho đầu trang, thanh điều hướng và lúc mở màn hình.
    // Việc chờ chuyển scene, lớp học đang làm bài và các cửa sổ đang mở do WorldMapFlow kiểm tra.
    internal static class MapTabAccess
    {
        internal static bool HasClassroomRole(IAccountGame account) =>
            account?.CanJoinClassrooms == true || account is IInstructorPreview { CanPreviewAssignments: true };

        internal static bool CanOpen(IAccountGame account, MapTab tab) => tab switch
        {
            MapTab.Leaderboard => account?.IsSignedIn == true && account.LeaderboardEnabled,
            MapTab.Classroom => account?.IsSignedIn == true && HasClassroomRole(account),
            MapTab.Sandbox => account?.IsSignedIn == true && account.FeatureEnabled("sandbox") && !account.Settings.Maintenance,
            MapTab.Notifications => account?.IsSignedIn == true && HasClassroomRole(account),
            MapTab.Ai => AdaptivePractice.IsEnabled(account),
            _ => true
        };
    }
}
