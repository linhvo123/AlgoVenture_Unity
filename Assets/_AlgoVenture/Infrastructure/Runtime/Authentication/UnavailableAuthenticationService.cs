using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Authentication
{
    // Tính năng chỉ khả dụng khi được cung cấp bộ kết nối đến máy chủ thật. Không tạo phiên giả.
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
