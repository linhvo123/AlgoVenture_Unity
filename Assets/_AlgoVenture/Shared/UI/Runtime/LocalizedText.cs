using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AlgoVenture.UI
{
    [DisallowMultipleComponent]
    public sealed class LocalizedText : MonoBehaviour, ITextPreprocessor
    {
        private TMP_Text _label;
        private string _source, _translation;
        private bool _english, _literal;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            SceneManager.sceneLoaded -= BindScene;
            SceneManager.sceneLoaded += BindScene;
        }

        private static void BindScene(Scene scene, LoadSceneMode mode)
        {
            foreach (var root in scene.GetRootGameObjects()) BindHierarchy(root);
        }

        public static void BindHierarchy(GameObject root)
        {
            var inputText = new HashSet<TMP_Text>();
            foreach (var input in root.GetComponentsInChildren<TMP_InputField>(true)) inputText.Add(input.textComponent);
            foreach (var label in root.GetComponentsInChildren<TMP_Text>(true))
                if (!inputText.Contains(label)) Bind(label);
        }

        public static void Bind(TMP_Text label, bool literal = false)
        {
            if (label && !label.TryGetComponent<LocalizedText>(out _))
                label.gameObject.AddComponent<LocalizedText>()._literal = literal;
        }

        private void OnEnable()
        {
            _label = GetComponent<TMP_Text>();
            _label.textPreprocessor = this;
            GameLanguage.Changed += Refresh;
            Refresh();
        }

        private void OnDisable() => GameLanguage.Changed -= Refresh;

        private void Refresh()
        {
            _source = null;
            _label.havePropertiesChanged = true;
            _label.SetAllDirty();
        }

        public string PreprocessText(string text)
        {
            if (_literal) return text;
            bool english = GameLanguage.IsEnglish;
            if (_source != text || _english != english)
            {
                _source = text;
                _english = english;
                _translation = GameLanguage.Text(text);
            }
            return _translation ?? text;
        }
    }
}
