using System;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Authentication
{
    internal sealed class AccountSession
    {
        internal const string SignInAgain = "Phiên đăng nhập đã hết hạn hoặc không còn quyền truy cập. Hãy đăng nhập lại.";
        private readonly ServerClock _clock;
        private readonly Action<string> _onInvalidated;

        internal AccountSession(ServerClock clock, Action<string> onInvalidated)
        {
            _clock = clock;
            _onInvalidated = onInvalidated;
        }

        internal AuthSession Current { get; private set; }
        internal bool Invalidated { get; private set; }

        internal void ObserveServerTime(DateTimeOffset now) => _clock.Calibrate(now, precise: true);

        internal void Replace(AuthSession session)
        {
            Current = session;
            Invalidated = false;
        }

        internal bool RequiresSignIn()
        {
            var session = Current;
            if (session != null && session.ExpiresAtUnixMs <= _clock.Now.ToUnixTimeMilliseconds())
                Invalidate(session, SignInAgain);
            return Invalidated;
        }

        internal void Invalidate(AuthSession session, string message)
        {
            if (session == null || !ReferenceEquals(Current, session) || Invalidated) return;
            Invalidated = true;
            _onInvalidated(message);
        }

        internal AuthSession Require(string message, int status = 0)
        {
            var session = Current ?? throw new GameServiceException(message, status);
            if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
            return session;
        }

        internal void CheckCurrent(AuthSession session)
        {
            if (!ReferenceEquals(Current, session)) throw new OperationCanceledException();
        }
    }
}
