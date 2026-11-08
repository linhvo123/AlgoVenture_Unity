using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Authentication
{
    // Deliberately unavailable until a real server adapter is supplied. No fabricated sessions.
    public sealed class UnavailableAuthenticationService : IAuthenticationService
    {
        public Task<AuthSession> LoginAsync(string email, string password, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            return Task.FromException<AuthSession>(new AuthenticationUnavailableException());
        }

        public Task<AuthSession> RegisterAsync(string name, string email, string password, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            return Task.FromException<AuthSession>(new AuthenticationUnavailableException());
        }
    }
}
