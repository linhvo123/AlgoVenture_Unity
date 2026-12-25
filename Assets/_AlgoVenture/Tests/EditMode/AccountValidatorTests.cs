using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class AccountValidatorTests
    {
        [Test]
        public void RegistrationHonoursUtf8ByteLimit()
        {
            string password = new string('ế', 25); // 25 đơn vị mã UTF-16, tương đương 75 byte UTF-8.
            Assert.That(AccountValidator.Validate(true, "Người chơi", "a@example.com", password, password), Does.Contain("72 byte"));
        }

        [Test]
        public void PasswordWhitespaceIsNotRewrittenBeforeConfirmation()
        {
            Assert.That(AccountValidator.Validate(true, "Người chơi", "a@example.com", " Secret1! ", "Secret1!"), Is.Not.Null);
            Assert.That(AccountValidator.Validate(true, "Người chơi", "a@example.com", " Secret1! ", " Secret1! "), Is.Null);
        }

        [TestCase("secret1234!")]
        [TestCase("SECRET1234!")]
        [TestCase("Secretwords!")]
        [TestCase("Secret1234")]
        public void BothRegistrationFlowsRequireAllCharacterGroups(string password)
        {
            Assert.That(AccountValidator.Validate(true, "Player", "a@example.com", password, password),
                Is.EqualTo(AccountValidator.RegistrationPasswordRequirements));
            Assert.That(AccountValidator.ValidateNewPassword(password, password),
                Is.EqualTo(AccountValidator.RegistrationPasswordRequirements));
        }

        [TestCase("Ábc12!", true)]
        [TestCase("Abcd😀e", true)]
        [TestCase("Ab1!d", false)]
        [TestCase("Ab!😀d", false)]
        [TestCase("abc12!", false)]
        [TestCase("Abc123 ", false)]
        public void ResetMatchesPortalRules(string password, bool valid)
        {
            Assert.That(AccountValidator.ValidateResetPassword(password, password) == null, Is.EqualTo(valid));
        }

        [Test]
        public void ResetChecksUtf8LimitAndPasswordConfirmation()
        {
            string atLimit = "Á!" + new string('é', 34) + "a";
            string overLimit = atLimit + "a";
            Assert.That(AccountValidator.ValidateResetPassword(atLimit, atLimit), Is.Null);
            Assert.That(AccountValidator.ValidateResetPassword(overLimit, overLimit), Does.Contain("72 byte"));
            Assert.That(AccountValidator.ValidateResetPassword("Abc12!", "Abc21!"), Does.Contain("chưa khớp"));
        }

        [TestCase("invalid username")]
        [TestCase("a@-invalid.example")]
        [TestCase("a@example..com")]
        public void InvalidEmailCannotPass(string email) => Assert.That(AccountValidator.Validate(false, "", email, "secret", ""), Is.Not.Null);

        [Test]
        public void LoginAcceptsUsernameAndRegistrationStillRequiresEmail()
        {
            Assert.That(AccountValidator.Validate(false, "", " Player.123 ", "secret", ""), Is.Null);
            Assert.That(AccountValidator.Validate(true, "Player", "Player.123", "secret", "secret"), Is.Not.Null);
        }

        [Test]
        public void ValidVietnameseNameAndEmailCanPass() => Assert.That(AccountValidator.Validate(true, "Nguyễn Văn An", "  a@example.com ", "Ábc12!", "Ábc12!"), Is.Null);
    }
}
