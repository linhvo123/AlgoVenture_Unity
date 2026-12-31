using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Http
{
    internal interface IGameApi
    {
        Task<T> SendAsync<T>(string method, string path, AuthSession session, object body = null,
            CancellationToken cancellation = default, string apiPrefix = "/api/game", string csrfToken = null, string leaveWork = null);
    }
}
