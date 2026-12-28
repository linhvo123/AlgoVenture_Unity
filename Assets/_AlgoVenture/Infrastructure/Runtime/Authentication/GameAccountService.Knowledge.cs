using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService : IKnowledgeState
    {
        public Task<KnowledgeState> LoadKnowledgeStateAsync(CancellationToken cancellation, string lessonId = "bubble") =>
            _practice.LoadKnowledgeStateAsync(cancellation, lessonId);
    }
}
