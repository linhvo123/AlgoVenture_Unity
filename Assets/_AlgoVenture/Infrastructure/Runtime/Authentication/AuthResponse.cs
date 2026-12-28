using System;

namespace AlgoVenture.Infrastructure.Authentication
{
    internal sealed class AuthResponse
    {
        public string UserId { get; set; }
        public string FullName { get; set; }
        public string Role { get; set; }
        public string Token { get; set; }
        public string TokenType { get; set; }
        public long ExpiresIn { get; set; }
        public long? ExpiresAt { get; set; }
        public string Email { get; set; }
        public string OnboardingToken { get; set; }
        public DateTimeOffset? OnboardingExpiresAt { get; set; }
    }
}
