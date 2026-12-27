using System;
using AlgoVenture.Core;
using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    internal static class SortLessonChallenge
    {
        internal static void Start(this SortLessonSetup setup, MonoBehaviour owner, IAccountGame account, string lesson,
            int level, Action<int, int[], Guid> begin) =>
            setup.Start(lesson, level,
                receive => LessonChallengeLoader.Run(owner, account, lesson, level, setup.AssignmentId, true, receive), begin);
    }
}
