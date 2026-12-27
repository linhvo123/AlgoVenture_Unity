using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using UnityEngine;

namespace AlgoVenture.Features.WorldMap
{
    [Serializable]
    public sealed class LessonDefinition
    {
        public string id;
        public string title;
        public string mapLabel;
        public string branch;
        public string[] prerequisites = Array.Empty<string>();
        public bool hasPlayableContent;
    }

    [Serializable]
    public sealed class TopicDefinition
    {
        public string id;
        public string title;
        public LessonDefinition[] lessons = Array.Empty<LessonDefinition>();
    }

    [CreateAssetMenu(menuName = "AlgoVenture/Content/Curriculum", fileName = "Curriculum_Main")]
    public sealed class CurriculumCatalog : ScriptableObject
    {
        public TopicDefinition[] topics = Array.Empty<TopicDefinition>();

        private IEnumerable<LessonDefinition> PlayableLessons =>
            topics.SelectMany(topic => topic.lessons).Where(lesson => lesson.hasPlayableContent);

        internal LessonDefinition FindLesson(string id) => FindLesson(id, out _);

        internal LessonDefinition FindLesson(string id, out string topicId)
        {
            foreach (TopicDefinition topic in topics)
                foreach (LessonDefinition lesson in topic.lessons)
                    if (lesson.id == id)
                    {
                        topicId = topic.id;
                        return lesson;
                    }
            topicId = null;
            return null;
        }

        public bool CanPlayLesson(ProgressService progress, LessonDefinition lesson)
        {
            if (!lesson.hasPlayableContent || !progress.LessonPublished(lesson.id)) return false;
            if (progress.HasServerMapProgress) return progress.HasMapLessonAccess(lesson.id);
            if (!progress.CanPlayLesson(lesson.id, lesson.prerequisites)) return false;
            return progress.IsCompleted(lesson.id) || PlayableLessons
                .TakeWhile(previous => previous.id != lesson.id)
                .Where(previous => !CollectionMixedExercise.Supports(previous.id))
                .All(previous => progress.IsCompleted(previous.id) || !progress.CanPlayLesson(previous.id, previous.prerequisites));
        }

        public (string TopicId, string TopicTitle, LessonLaunch Demo)? MapDemoForLesson(ProgressService progress, string lessonId)
        {
            foreach (var topic in topics)
            {
                var lesson = Array.Find(topic.lessons, row => row.id == lessonId);
                if (lesson == null) continue;
                if (!CanPlayLesson(progress, lesson)) return null;
                return (topic.id, topic.title, new LessonLaunch(lesson.id, progress.LessonName(lesson.id, lesson.title),
                    LearningMode.Demo, bubbleLevel: ChallengeProgression.ForLesson(lesson.id) == ChallengeProgression.Kind.SelectableDifficulties
                        ? progress.LessonDifficulty(lesson.id, 0) : 0, progressionDemo: true));
            }
            return null;
        }
        public LessonLaunch NextPlayableLesson(ProgressService progress, string currentId)
        {
            if (!progress.IsCompleted(currentId) && !progress.HasPassedMapEasy(currentId)) return null;
            var after = PlayableLessons.SkipWhile(previous => previous.id != currentId).Skip(1);
            var lesson = progress.HasServerMapProgress
                ? after.FirstOrDefault(candidate => progress.LessonPublished(candidate.id))
                : after.FirstOrDefault(candidate => CanPlayLesson(progress, candidate));
            if (lesson == null || !CanPlayLesson(progress, lesson)) return null;
            return new LessonLaunch(lesson.id, progress.LessonName(lesson.id, lesson.title), LearningMode.Challenge);
        }

        public LessonLaunch Resume(ProgressService progress)
        {
            var lesson = PlayableLessons.FirstOrDefault(row => CanPlayLesson(progress, row) &&
                (progress.HasServerMapProgress ? !progress.HasPassedMapEasy(row.id) : !progress.IsCompleted(row.id)));
            return lesson == null ? null : new LessonLaunch(lesson.id, progress.LessonName(lesson.id, lesson.title), LearningMode.Challenge);
        }

        public LessonLaunch NextJourneyDemo(ProgressService progress)
        {
            if (!progress.HasServerMapProgress) return null;
            var published = PlayableLessons.Where(lesson => progress.LessonPublished(lesson.id)).ToArray();
            for (int level = 0; level <= 2; level++)
            {
                var remaining = published.Where(lesson => !progress.IsMapRoundCleared(lesson.id, level)).ToArray();
                if (remaining.Length == 0) continue;
                var next = remaining.FirstOrDefault(lesson => CanPlayLesson(progress, lesson) &&
                    progress.CanStartMapRound(lesson.id, level));
                // Nếu các phần còn lại của cấp độ này chưa mở khóa, giữ người học ở cấp độ hiện tại.
                return next == null ? null : new LessonLaunch(next.id, progress.LessonName(next.id, next.title),
                    LearningMode.Demo, bubbleLevel: level, progressionDemo: true);
            }
            return null;
        }

        public bool IsComplete(ProgressService progress)
        {
            var published = PlayableLessons.Where(lesson => progress.LessonPublished(lesson.id)).ToArray();
            return published.Length > 0 && published.All(lesson => progress.HasServerMapProgress
                ? Enumerable.Range(0, 3).All(level => progress.IsMapRoundCleared(lesson.id, level))
                : progress.IsCompleted(lesson.id));
        }
    }
}
