using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Learning
{
    // One cancellable request per lesson. The overlay blocks input and the lesson clock stays paused.
    public sealed class LessonChallengeLoader : MonoBehaviour
    {
        private MonoBehaviour _owner;
        private TMP_FontAsset _font;
        private Action _back;
        private CancellationTokenSource _request;
        private GameObject _overlay;
        private TMP_Text _message;
        private Button _retry;
        public bool Loading { get; private set; }

        public static void Configure(MonoBehaviour owner, TMP_FontAsset font, Action back)
        {
            var loader = owner.gameObject.AddComponent<LessonChallengeLoader>();
            loader._owner = owner;
            loader._font = font;
            loader._back = back;
        }

        public static void Run(MonoBehaviour owner, IAccountGame account, string lesson, int level,
            string assignment, bool required, Action<LessonChallenge> ready)
        {
            var loader = owner.GetComponent<LessonChallengeLoader>();
            loader.Cancel();
            if (!required || account?.IsSignedIn != true) { ready(null); return; }
            loader._request = new CancellationTokenSource();
            loader.Loading = true;
            owner.enabled = false;
            loader.ShowOverlay();
            loader._retry.onClick.RemoveAllListeners();
            loader._retry.onClick.AddListener(() => Run(owner, account, lesson, level, assignment, required, ready));
            _ = loader.LoadAsync(account, lesson, level, assignment, ready, loader._request.Token);
        }

        private async Task LoadAsync(IAccountGame account, string lesson, int level, string assignment,
            Action<LessonChallenge> ready, CancellationToken cancellation)
        {
            try
            {
                var challenge = await account.IssueLessonChallengeAsync(lesson, level, assignment, cancellation);
                if (cancellation.IsCancellationRequested || !this || !_owner) return;
                ready(challenge);
                Loading = false;
                _owner.enabled = true;
                _overlay.SetActive(false);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (cancellation.IsCancellationRequested || !this) return;
                _message.text = error is GameServiceException ? error.Message : "Chưa tải được lượt chơi. Hãy thử lại.";
                _retry.gameObject.SetActive(true);
            }
        }

        private void ShowOverlay()
        {
            if (!_overlay)
            {
                _overlay = new GameObject("Tải lượt chơi", typeof(RectTransform), typeof(Image));
                var rect = (RectTransform)_overlay.transform;
                rect.SetParent(transform, false);
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                _overlay.GetComponent<Image>().color = new Color(.12f, .13f, .2f, .96f);
                _message = Text(_overlay.transform, "Đang tải lượt chơi…", 0);
                _retry = ActionButton("Thử lại", -65, () => { });
                ActionButton("Về bản đồ", -130, () => { Cancel(); _back?.Invoke(); });
            }
            _overlay.transform.SetAsLastSibling();
            _overlay.SetActive(true);
            _message.text = "Đang tải lượt chơi…";
            _retry.gameObject.SetActive(false);
        }

        private TMP_Text Text(Transform parent, string value, float y)
        {
            var text = new GameObject(value, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            text.transform.SetParent(parent, false);
            text.rectTransform.sizeDelta = new Vector2(600, 80);
            text.rectTransform.anchoredPosition = new Vector2(0, y);
            text.font = _font; text.fontSize = 22; text.alignment = TextAlignmentOptions.Center;
            text.text = value; text.raycastTarget = false;
            return text;
        }

        private Button ActionButton(string label, float y, Action action)
        {
            var button = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
            button.transform.SetParent(_overlay.transform, false);
            var rect = (RectTransform)button.transform;
            rect.sizeDelta = new Vector2(220, 50); rect.anchoredPosition = new Vector2(0, y);
            button.image.color = new Color(.95f, .77f, .18f);
            var text = Text(button.transform, label, 0); text.color = Color.black;
            button.onClick.AddListener(() => action());
            return button;
        }

        private void Cancel()
        {
            _request?.Cancel(); _request?.Dispose(); _request = null;
            Loading = false;
            if (_overlay) _overlay.SetActive(false);
            if (_owner) _owner.enabled = true;
        }
        private void OnDestroy() => Cancel();
    }
}
