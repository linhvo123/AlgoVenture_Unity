using System;
using System.Collections.Generic;
using System.Threading;
using AlgoVenture.Core;

namespace AlgoVenture.Features.Learning
{
    internal sealed class LinkedStageChallenge : IDisposable
    {
        private CancellationTokenSource _request;
        internal string Status { get; private set; }
        internal List<GameplayAction> Actions { get; } = new();

        internal async void Start(IAccountGame account, string lesson, int stage, bool demo, string assignmentId,
            Action<int, bool, Guid> begin, Action renderStatus)
        {
            if (_request != null) return;
            Actions.Clear();
            if (demo || account?.IsSignedIn != true)
            {
                Status = null;
                begin(stage, demo, Guid.NewGuid());
                return;
            }

            using var request = new CancellationTokenSource();
            _request = request;
            Status = "Đang lấy đề từ máy chủ…";
            begin(stage, false, Guid.Empty);
            try
            {
                var attempt = await account.IssueLinkedRouteChallengeAsync(lesson, stage, assignmentId, request.Token);
                if (!ReferenceEquals(_request, request)) return;
                Status = null;
                begin(stage, false, attempt);
            }
            catch (Exception error)
            {
                if (!ReferenceEquals(_request, request)) return;
                Status = (error is GameServiceException ? error.Message : "Chưa lấy được đề danh sách liên kết.")
                    + " Nhấn Chơi lại để thử lại.";
                renderStatus();
            }
            finally
            {
                if (ReferenceEquals(_request, request)) _request = null;
            }
        }

        public void Dispose()
        {
            var request = _request;
            _request = null;
            request?.Cancel();
        }
    }
}
