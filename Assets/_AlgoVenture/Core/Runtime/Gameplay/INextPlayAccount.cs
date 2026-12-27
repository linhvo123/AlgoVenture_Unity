using System.Threading;
using System.Threading.Tasks;

namespace AlgoVenture.Core
{
    public interface INextPlayAccount
    {
        Task<NextPlaySuggestion> LoadNextPlayAsync(CancellationToken cancellation);
        Task<LessonChallenge> IssueRecommendedExerciseAsync(string lessonId, int level, string exerciseId, CancellationToken cancellation);
    }
}
