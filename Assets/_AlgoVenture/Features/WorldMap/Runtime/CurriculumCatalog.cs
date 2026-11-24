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

        public bool CanPlayLesson(ProgressService progress, LessonDefinition lesson)
        {
            if (!lesson.hasPlayableContent || !progress.CanPlayLesson(lesson.id, lesson.prerequisites)) return false;
            // Replays stay available. For new lessons, only an earlier playable step can hold up the route.
            return progress.IsCompleted(lesson.id) || PlayableLessons
                .TakeWhile(previous => previous.id != lesson.id)
                .Where(previous => !CollectionMixedExercise.Supports(previous.id))
                .All(previous => progress.IsCompleted(previous.id) ||
                    !progress.CanPlayLesson(previous.id, previous.prerequisites));
        }

        public LessonLaunch NextPlayableLesson(ProgressService progress, string currentId)
        {
            if (!progress.IsCompleted(currentId)) return null;
            var lesson = PlayableLessons.SkipWhile(previous => previous.id != currentId).Skip(1)
                .FirstOrDefault(candidate => CanPlayLesson(progress, candidate));
            if (lesson == null) return null;
            return new LessonLaunch(lesson.id, progress.LessonName(lesson.id, lesson.title), LearningMode.Challenge);
        }

        public LessonLaunch Resume(ProgressService progress)
        {
            var lesson = PlayableLessons.FirstOrDefault(row => !progress.IsCompleted(row.id) && CanPlayLesson(progress, row));
            return lesson == null ? null : new LessonLaunch(lesson.id, progress.LessonName(lesson.id, lesson.title), LearningMode.Challenge);
        }

        public bool IsComplete(ProgressService progress)
        {
            var published = PlayableLessons.Where(lesson => progress.LessonPublished(lesson.id)).ToArray();
            return published.Length > 0 && published.All(lesson => progress.IsCompleted(lesson.id));
        }
    }
}
