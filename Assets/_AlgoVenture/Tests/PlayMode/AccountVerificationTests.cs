using System;
using System.Collections;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AlgoVenture.Tests
{
    public sealed class AccountVerificationTests
    {
        [Test]
        public void VerifiedRegistrationAndOtpRulesRemainCompatible()
        {
            Assert.That(AccountValidator.ValidateOtp("012345"), Is.Null);
            Assert.That(AccountValidator.ValidateOtp("01234"), Is.Not.Null);
            Assert.That(AccountValidator.ValidateOtp("１２３４５６"), Is.Not.Null);
            Assert.That(AccountValidator.ValidateNewPassword("123456789", "123456789"), Is.Not.Null);
            string atLimit = "A1!a" + new string('é', 34);
            string overLimit = atLimit + "é";
            Assert.That(AccountValidator.ValidateNewPassword(atLimit, atLimit), Is.Null);
            Assert.That(AccountValidator.ValidateNewPassword(overLimit, overLimit), Does.Contain("72 byte"));
            Assert.That(AccountValidator.ValidateNewPassword("LongPassword1!", "Mismatch"), Does.Contain("chưa khớp"));
        }

        [UnityTest]
        public IEnumerator RealBackendRegistersResetsAndReopensTheSameAccountProgress()
        {
            string api = Environment.GetEnvironmentVariable("ALGOVENTURE_UNITY_TEST_API");
            string mailDirectory = Environment.GetEnvironmentVariable("ALGOVENTURE_UNITY_TEST_MAIL");
            if (string.IsNullOrEmpty(api) || string.IsNullOrEmpty(mailDirectory))
                Assert.Ignore("Set the isolated Backend URL and SMTP fixture directory to run this integration test.");

            string save = Path.Combine(Path.GetTempPath(), "AlgoVenture-Unity-Test-" + Guid.NewGuid().ToString("N"));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var run = VerifyAsync(api, mailDirectory, save, timeout.Token);
            try
            {
                while (!run.IsCompleted) yield return null;
                run.GetAwaiter().GetResult();
            }
            finally
            {
                timeout.Cancel();
                if (Directory.Exists(save)) Directory.Delete(save, true);
            }
        }

        private static async Task VerifyAsync(string api, string mailbox, string save, CancellationToken cancellation)
        {
            string email = "unity-" + Guid.NewGuid().ToString("N") + "@example.test";
            const string original = "Original-Test-Password-42";
            const string updated = "Ábc12!";
            var account = new GameAccountService(api, save);

            var challenge = await account.StartRegistrationAsync(email, cancellation);
            string otp = await ReadOtpAsync(mailbox, email, cancellation);
            await ExpectFailureAsync(() => account.VerifyRegistrationAsync(challenge.RegistrationId, Wrong(otp),
                "Unity Test", original, cancellation), 400);
            await account.VerifyRegistrationAsync(challenge.RegistrationId, otp, "Unity Test", original, cancellation);

            var first = await account.LoginAsync(email, original, cancellation);
            var progress = await account.OpenAsync(first, cancellation);
            Assert.That(first.Role, Is.EqualTo("LEARNER"));
            progress.CompleteBubbleLevel(0, recordGuestPractice: false);
            await account.CloseAsync();

            File.Delete(Path.Combine(mailbox, email + ".otp"));
            await account.RequestResetCodeAsync(email, false, cancellation);
            string resetOtp = await ReadOtpAsync(mailbox, email, cancellation);
            await ExpectFailureAsync(() => account.VerifyResetCodeAsync(email, Wrong(resetOtp), cancellation), 400);
            var grant = await account.VerifyResetCodeAsync(email, resetOtp, cancellation);
            await ExpectFailureAsync(() => account.ResetPasswordAsync(grant.Token, "Ab1!d", cancellation), 400);
            await ExpectFailureAsync(() => account.ResetPasswordAsync(grant.Token, "abc12!", cancellation), 400);
            await ExpectFailureAsync(() => account.ResetPasswordAsync(grant.Token, "Abc123 ", cancellation), 400);
            await account.ResetPasswordAsync(grant.Token, updated, cancellation);
            await ExpectFailureAsync(() => account.ResetPasswordAsync(grant.Token, updated, cancellation), 400);
            await ExpectFailureAsync(() => account.LoginAsync(email, original, cancellation), 401);

            var second = await account.LoginAsync(email, updated, cancellation);
            Assert.That(second.UserId, Is.EqualTo(first.UserId));
            Assert.That((await account.OpenAsync(second, cancellation)).IsBubbleLevelCompleted(0), Is.True);
            await account.CloseAsync();
        }

        private static async Task ExpectFailureAsync(Func<Task> action, long expectedStatus)
        {
            try { await action(); }
            catch (GameServiceException error)
            {
                Assert.That(error.StatusCode, Is.EqualTo(expectedStatus));
                return;
            }
            Assert.Fail($"Expected HTTP {expectedStatus}.");
        }

        private static string Wrong(string otp) => otp == "012345" ? "987654" : "012345";

        private static async Task<string> ReadOtpAsync(string mailbox, string email, CancellationToken cancellation)
        {
            string path = Path.Combine(mailbox, email + ".otp");
            while (true)
            {
                cancellation.ThrowIfCancellationRequested();
                if (File.Exists(path))
                {
                    string code = File.ReadAllText(path).Trim();
                    if (AccountValidator.ValidateOtp(code) == null) return code;
                }
                await Awaitable.NextFrameAsync(cancellation);
            }
        }
    }
}
