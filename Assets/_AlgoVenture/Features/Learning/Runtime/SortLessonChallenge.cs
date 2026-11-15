using System;
using System.Collections.Generic;
using System.Threading;
using AlgoVenture.Core;

namespace AlgoVenture.Features.Learning
{
    internal sealed class SortLessonChallenge : IDisposable
    {
        private CancellationTokenSource _request;
        internal string Status { get; private set; }
        internal string AssignmentId { get; set; }
        internal int TimeLimit { get; private set; } = 300;
        internal int DefaultTimeLimit { get; set; } = 300;
        internal List<GameplayAction> Actions { get; } = new();

        internal async void Start(IAccountGame account, string lesson, int level, Func<int, int[]> localInput,
            Action<int, int[], Guid> begin, Action renderStatus)
        {
            if (_request != null) return;
            TimeLimit = DefaultTimeLimit;
            if (account?.IsSignedIn != true || (level < 2 && AssignmentId == null))
            {
                Status = null;
                begin(level, localInput(level), Guid.NewGuid());
                return;
            }

            using var request = new CancellationTokenSource();
            _request = request;
            Status = "Đang lấy đề từ máy chủ…";
            begin(level, localInput(level), Guid.Empty);
            try
            {
                var challenge = await account.IssueSortChallengeAsync(lesson, AssignmentId, request.Token);
                if (!ReferenceEquals(_request, request)) return;
                TimeLimit = challenge.TimeLimitSeconds;
                Status = null;
                int issuedLevel = challenge.Difficulty == "easy" ? 0 : challenge.Difficulty == "medium" ? 1 : 2;
                begin(issuedLevel, challenge.Input, Guid.Parse(challenge.ClientAttemptId));
            }
            catch (Exception error)
            {
                if (!ReferenceEquals(_request, request)) return;
                Status = (error is GameServiceException ? error.Message : "Chưa lấy được đề sắp xếp.")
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
