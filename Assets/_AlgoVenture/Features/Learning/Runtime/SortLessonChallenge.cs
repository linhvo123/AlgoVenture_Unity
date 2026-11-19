using System;
using AlgoVenture.Core;
using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    internal sealed class SortLessonChallenge
    {
        internal string AssignmentId { get; set; }
        internal int TimeLimit { get; private set; } = 300;
        internal Func<int, int> TimeLimitForLevel { get; set; } = _ => 300;
        internal string DefaultSortOrder { get; set; } = "random";
        internal string SortOrder { get; private set; } = SortDirection.Ascending;
        internal bool ServerIssued { get; private set; }
        internal PreviewLessonConfiguration Preview { get; set; }

        internal void Start(MonoBehaviour owner, IAccountGame account, string lesson, int level,
            Func<int, int[]> localInput, Action<int, int[], Guid> begin)
        {
            TimeLimit = TimeLimitForLevel(level);
            if (Preview != null)
            {
                SortOrder = SortDirection.Resolve(Preview.SortOrder ?? DefaultSortOrder, UnityEngine.Random.Range(0, 2) == 0);
                ServerIssued = false;
                TimeLimit = Preview.TimeLimitSeconds ?? TimeLimitForLevel(Preview.Level);
                begin(Preview.Level, Preview.Input == null ? localInput(Preview.Level) : (int[])Preview.Input.Clone(), Guid.NewGuid());
                return;
            }
            LessonChallengeLoader.Run(owner, account, lesson, level, AssignmentId, true, challenge =>
            {
                ServerIssued = challenge != null;
                if (ServerIssued)
                {
                    TimeLimit = challenge.TimeLimitSeconds;
                    SortOrder = challenge.SortOrder ?? SortDirection.Ascending;
                }
                else SortOrder = SortDirection.Resolve(DefaultSortOrder, UnityEngine.Random.Range(0, 2) == 0);
                int issuedLevel = challenge == null ? level :
                    challenge.Difficulty == "easy" ? 0 : challenge.Difficulty == "medium" ? 1 : 2;
                begin(issuedLevel, challenge?.Input ?? localInput(issuedLevel), challenge?.AttemptId ?? Guid.NewGuid());
            });
        }
    }
}
