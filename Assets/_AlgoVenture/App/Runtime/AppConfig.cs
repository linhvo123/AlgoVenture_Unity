using UnityEngine;

namespace AlgoVenture.App
{
    [CreateAssetMenu(menuName = "AlgoVenture/App/Configuration", fileName = "AppConfig_Default")]
    public sealed class AppConfig : ScriptableObject
    {
        [Range(30, 120)] public int targetFrameRate = 60;
        public string entryScene = "Assets/_AlgoVenture/Features/Entry/Scenes/01_Entry.unity";
        public string worldMapScene = "Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity";
        public string learningScene = "Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity";
        public string guestSaveFile = "guest-progress.v1.json";
        public string gameApiBaseUrl = "http://127.0.0.1:8081";
    }
}
