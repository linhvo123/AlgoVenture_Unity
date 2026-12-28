using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;

namespace AlgoVenture.Infrastructure.Accounts
{
    internal sealed class ProfileService
    {
        private readonly AccountSession _sessions;
        private readonly Func<PlayerProfile> _current;
        private readonly Func<AuthSession, object, CancellationToken, Task> _update;

        internal ProfileService(AccountSession sessions, Func<PlayerProfile> current,
            Func<AuthSession, object, CancellationToken, Task> update)
        {
            _sessions = sessions;
            _current = current;
            _update = update;
        }

        public Task UpdateProfileAsync(string name, string avatarImage, CancellationToken cancellation)
        {
            var session = _sessions.Require("Hãy đăng nhập để cập nhật hồ sơ.");
            string error = AccountValidator.ValidateName(name);
            if (error != null) throw new ArgumentException(error, nameof(name));
            if (!PlayerProfile.IsValidAvatar(avatarImage)) throw new GameServiceException("Ảnh đại diện không hợp lệ.");
            return _update(session, new
            {
                name = name.Trim(),
                avatar = _current().Avatar,
                avatarImage = string.IsNullOrEmpty(avatarImage) ? null : avatarImage
            }, cancellation);
        }
    }
}
