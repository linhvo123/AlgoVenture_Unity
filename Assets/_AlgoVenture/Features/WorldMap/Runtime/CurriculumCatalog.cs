using System;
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
    }
}
