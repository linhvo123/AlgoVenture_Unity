using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    // One cancellable request per lesson. The overlay blocks input and the lesson clock stays paused.
    public sealed class LessonChallengeLoader : MonoBehaviour
    {
        private MonoBehaviour _owner;
        private TMP_FontAsset _font;
        private Action _back;
        private CancellationTokenSource _request;
        private FoxLoadingScreen _overlay;
        public bool Loading { get; private set; }

        public static void Configure(MonoBehaviour owner, TMP_FontAsset font, Action back)
        {
            var loader = owner.gameObject.AddComponent<LessonChallengeLoader>();
            loader._owner = owner;
            loader._font = font;
            loader._back = back;
        }

        public static void Run(MonoBehaviour owner, IAccountGame account, string lesson, int level,
            string assignment, bool required, Action<LessonChallenge> ready,
            Func<CancellationToken, Task<LessonChallenge>> request = null)
        {
            var loader = owner.GetComponent<LessonChallengeLoader>();
            loader.Cancel();
            if (!required || account?.IsSignedIn != true) { ready(null); return; }
            loader._request = new CancellationTokenSource();
            loader.Loading = true;
            owner.enabled = false;
            loader.ShowOverlay();
            _ = loader.LoadAsync(request ?? (cancellation => account.IssueLessonChallengeAsync(lesson, level, assignment, cancellation)),
                ready, assignment == null ? () => Run(owner, account, lesson, level, assignment, required, ready, request) : null,
                loader._request.Token);
        }

        private async Task LoadAsync(Func<CancellationToken, Task<LessonChallenge>> request, Action<LessonChallenge> ready,
            Action retry, CancellationToken cancellation)
        {
            try
            {
                var challenge = await request(cancellation);
                if (cancellation.IsCancellationRequested || !this || !_owner) return;
                ready(challenge);
                Loading = false;
                _owner.enabled = true;
                _overlay.Hide();
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (cancellation.IsCancellationRequested || !this) return;
                _overlay.ShowError(error is GameServiceException ? error.Message : "Chưa tải được lượt chơi.", retry);
            }
        }

        private void ShowOverlay()
        {
            if (!_overlay) _overlay = FoxLoadingScreen.Create(transform, () => { Cancel(); _back?.Invoke(); }, _font);
            _overlay.Show(FoxLoadingScreen.LessonMessage);
        }

        private void Cancel()
        {
            _request?.Cancel(); _request?.Dispose(); _request = null;
            Loading = false;
            if (_overlay) _overlay.Hide();
            if (_owner) _owner.enabled = true;
        }
        private void OnDestroy() => Cancel();
    }
}
