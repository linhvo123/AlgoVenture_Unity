using System;
using AlgoVenture.Core;

namespace AlgoVenture.Features.WorldMap
{
    // Một lần đọc tiến độ cho nút bài, mô tả chủ đề hoặc popup. Dựng lại khi tiến độ thay đổi.
    internal readonly struct MapLessonPresentation
    {
        private enum Availability { Upcoming, LoginRequired, Unpublished, Locked, Playable }

        private readonly Availability _availability;
        private readonly bool _completed;
        internal readonly string Name;
        internal readonly bool ShowCompletionMark;

        internal MapLessonPresentation(ApplicationServices services, CurriculumCatalog catalog, LessonDefinition lesson)
        {
            var progress = services.Progress;
            bool accessible = services.CanAccessLesson(lesson.id);
            Name = progress.LessonName(lesson.id, lesson.title);
            // Hoàn thành bài có thể mở bài kế trước khi đủ ba mức để đánh dấu trên kim cương.
            _completed = progress.IsCompleted(lesson.id);
            ShowCompletionMark = accessible && progress.HasClearedAllLessonRounds(lesson.id);
            _availability = !lesson.hasPlayableContent ? Availability.Upcoming
                : !accessible ? Availability.LoginRequired
                : !progress.LessonPublished(lesson.id) ? Availability.Unpublished
                : !catalog.CanPlayLesson(progress, lesson) ? Availability.Locked
                : Availability.Playable;
        }

        internal bool RequiresLogin => _availability == Availability.LoginRequired;
        internal bool CanStart => _availability == Availability.Playable;

        internal string Status => _availability switch
        {
            Availability.Upcoming => "Bài học đang được phát triển.",
            Availability.LoginRequired => "Đăng nhập để chơi bài này.",
            Availability.Unpublished => "Bài học không còn được phát hành. Tiến độ trước đây của bạn vẫn được lưu.",
            Availability.Locked => "Hoàn thành bài tiên quyết để mở khóa bài này.",
            _ => ""
        };

        internal string TopicStatus => _availability switch
        {
            Availability.Upcoming => "Sắp ra mắt",
            Availability.LoginRequired => "Cần đăng nhập",
            _ when _completed => "Đã hoàn thành",
            Availability.Playable => "Có thể chơi",
            _ => "Chưa mở khóa"
        };

        internal string NodeLabel(string topicId)
        {
            const string prefix = "Queue · ";
            return topicId == "queue" && Name.StartsWith(prefix, StringComparison.Ordinal)
                ? Name.Substring(prefix.Length) : Name;
        }
    }
}
