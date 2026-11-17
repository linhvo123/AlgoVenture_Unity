using System;
using AlgoVenture.Core;
using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    internal sealed class SortLessonChallenge
    {
        internal string AssignmentId { get; set; }
        internal int TimeLimit { get; private set; } = 300;
        internal int DefaultTimeLimit { get; set; } = 300;
        internal bool ServerIssued { get; private set; }
        internal PreviewLessonConfiguration Preview { get; set; }

        internal void Start(MonoBehaviour owner, IAccountGame account, string lesson, int level,
            Func<int, int[]> localInput, Action<int, int[], Guid> begin)
        {
            TimeLimit = DefaultTimeLimit;
            if (Preview != null)
            {
                ServerIssued = false;
                TimeLimit = Preview.TimeLimitSeconds ?? DefaultTimeLimit;
                begin(Preview.Level, Preview.Input == null ? localInput(Preview.Level) : (int[])Preview.Input.Clone(), Guid.NewGuid());
                return;
            }
            LessonChallengeLoader.Run(owner, account, lesson, level, AssignmentId,
                level == 2 || AssignmentId != null, challenge =>
            {
                ServerIssued = challenge != null;
                if (ServerIssued) TimeLimit = challenge.TimeLimitSeconds;
                int issuedLevel = challenge == null ? level :
                    challenge.Difficulty == "easy" ? 0 : challenge.Difficulty == "medium" ? 1 : 2;
                begin(issuedLevel, challenge?.Input ?? localInput(issuedLevel), challenge?.AttemptId ?? Guid.NewGuid());
            });
        }
    }
}
