using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AlgoVenture.App;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.UI;
using UnityEditor;
using UnityEngine;

namespace AlgoVenture.Editor
{
    public static class ProjectValidation
    {
        [Serializable] private sealed class Report
        {
            public string unityVersion;
            public string utc;
            public int prefabCount;
            public int topicCount;
            public int lessonCount;
            public int mapLessonNodeCount;
            public int audioCueCount;
            public string[] errors;
        }

        [MenuItem("AlgoVenture/Validation/Validate project")]
        public static void ValidateAndWriteReport()
        {
            var errors = new List<string>();
            string root = StarterProjectSetup.Root;
            var config = AssetDatabase.LoadAssetAtPath<AppConfig>(root + "/App/Config/AppConfig_Default.asset");
            var theme = AssetDatabase.LoadAssetAtPath<UiTheme>(root + "/Shared/UI/Themes/Theme_Default.asset");
            var catalog = AssetDatabase.LoadAssetAtPath<CurriculumCatalog>(root + "/Features/WorldMap/Data/Curriculum_Main.asset");
            if (!config) errors.Add("AppConfig is missing.");
            if (!theme || !theme.bodyFont || !theme.headingFont || !theme.primaryButton || !theme.secondaryButton) errors.Add("UI theme has missing assets.");
            if (EditorBuildSettings.scenes.Length == 0 || EditorBuildSettings.scenes[0].path != StarterProjectSetup.BootstrapScene || !EditorBuildSettings.scenes[0].enabled)
                errors.Add("Bootstrap must be the first enabled build scene.");
            foreach (string path in new[] { StarterProjectSetup.BootstrapScene, StarterProjectSetup.EntryScene, StarterProjectSetup.MapScene, StarterProjectSetup.LearningScene })
            {
                if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(path)) errors.Add("Missing scene: " + path);
                if (!EditorBuildSettings.scenes.Any(s => s.enabled && s.path == path)) errors.Add("Scene is absent from build settings: " + path);
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            if (!catalog || catalog.topics.Length == 0) errors.Add("Curriculum is empty.");
            else
            {
                foreach (TopicDefinition topic in catalog.topics)
                    foreach (LessonDefinition lesson in topic.lessons)
                        if (string.IsNullOrWhiteSpace(lesson.id) || !ids.Add(lesson.id)) errors.Add("Invalid/duplicate lesson: " + lesson.id);
                foreach (TopicDefinition topic in catalog.topics)
                    foreach (LessonDefinition lesson in topic.lessons)
                        foreach (string prerequisite in lesson.prerequisites)
                            if (!ids.Contains(prerequisite) || prerequisite == lesson.id) errors.Add("Invalid prerequisite on: " + lesson.id);
            }
            string[] prefabs = AssetDatabase.FindAssets("t:Prefab", new[] { root });
            int mapNodes = 0, audioCues = 0;
            foreach (string guid in prefabs)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab.GetComponentInChildren<MapJourneyLayout>(true))
                    mapNodes += ValidateMapLessonNodes(path, ids, errors);
                foreach(var popup in prefab.GetComponentsInChildren<MapLessonPopup>(true))
                    if(!popup.safeBounds||!popup.title||!popup.status||!popup.actions||!popup.demo||!popup.challenge||!popup.demoGroup||!popup.challengeGroup||!popup.infoClose)
                        errors.Add("Lesson popup is missing a required UI reference: " + path);
                foreach (var audio in prefab.GetComponentsInChildren<AlgoVenture.Infrastructure.Audio.UiAudioService>(true))
                {
                    var audioFields = new SerializedObject(audio);
                    foreach (string cue in new[] { "tap", "islandSelect", "locked", "uiOpen", "uiClose", "soundOn" })
                    {
                        var clip = audioFields.FindProperty(cue).objectReferenceValue as AudioClip;
                        if (!clip || clip.length <= 0) errors.Add("Missing audio cue: " + cue + " on " + path);
                        else audioCues++;
                    }
                }
                foreach (Transform transform in prefab.GetComponentsInChildren<Transform>(true))
                    if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject) > 0) errors.Add("Missing script: " + path + "/" + transform.name);
                foreach (MonoBehaviour component in prefab.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (!component) continue;
                    var serialized = new SerializedObject(component);
                    SerializedProperty iterator = serialized.GetIterator();
                    while (iterator.NextVisible(true))
                        if (iterator.propertyType == SerializedPropertyType.ObjectReference && iterator.objectReferenceValue == null && !iterator.objectReferenceEntityIdValue.Equals(default(EntityId)))
                            errors.Add("Broken reference: " + path + " / " + iterator.propertyPath);
                }
            }
            var report = new Report { unityVersion = Application.unityVersion, utc = DateTime.UtcNow.ToString("O"), prefabCount = prefabs.Length, topicCount = catalog ? catalog.topics.Length : 0, lessonCount = ids.Count, mapLessonNodeCount = mapNodes, audioCueCount = audioCues, errors = errors.ToArray() };
            Directory.CreateDirectory("_Artifacts/Validation");
            File.WriteAllText("_Artifacts/Validation/ProjectValidation.json", JsonUtility.ToJson(report, true));
            if (errors.Count > 0) throw new InvalidOperationException(string.Join("\n", errors));
            Debug.Log($"AlgoVenture validation passed: {prefabs.Length} prefabs, {report.topicCount} topics, {ids.Count} lessons.");
        }

        private static int ValidateMapLessonNodes(string path, HashSet<string> curriculumIds, List<string> errors)
        {
            var map = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (var flow in map.GetComponentsInChildren<WorldMapFlow>(true)) flow.AddCollectionRoutes();
                var nodes = map.GetComponentsInChildren<MapLessonView>(true);
                var nodeIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var node in nodes)
                {
                    if (!nodeIds.Add(node.lessonId)) errors.Add($"Duplicate map lesson '{node.lessonId}' in {path}");
                    if (!curriculumIds.Contains(node.lessonId)) errors.Add($"Unknown map lesson '{node.lessonId}' on {node.name} in {path}");
                }
                foreach (string id in curriculumIds.Except(nodeIds).OrderBy(id => id, StringComparer.Ordinal))
                    errors.Add($"Missing map lesson '{id}' in {path}");
                return nodes.Length;
            }
            finally { PrefabUtility.UnloadPrefabContents(map); }
        }
    }
}
