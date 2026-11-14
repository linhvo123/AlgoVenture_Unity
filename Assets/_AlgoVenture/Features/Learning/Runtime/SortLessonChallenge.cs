using System;
using AlgoVenture.Core;
using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    internal sealed class SortLessonChallenge
    {
        internal string AssignmentId { get; set; }
        internal int TimeLimit { get; private set; } = 300;

        internal void Start(MonoBehaviour owner, IAccountGame account, string lesson, int level,
            Func<int, int[]> localInput, Action<int, int[], Guid> begin)
        {
            TimeLimit = 300;
            LessonChallengeLoader.Run(owner, account, lesson, level, AssignmentId,
                level == 2 || AssignmentId != null, challenge =>
            {
                if (challenge != null) TimeLimit = challenge.TimeLimitSeconds;
                int issuedLevel = challenge == null ? level :
                    challenge.Difficulty == "easy" ? 0 : challenge.Difficulty == "medium" ? 1 : 2;
                begin(issuedLevel, challenge?.Input ?? localInput(issuedLevel), challenge?.AttemptId ?? Guid.NewGuid());
            });
        }
    }
}
