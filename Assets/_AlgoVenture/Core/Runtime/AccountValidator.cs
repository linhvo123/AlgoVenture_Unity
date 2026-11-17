using System.Text;
using System.Text.RegularExpressions;

namespace AlgoVenture.Core
{
    public static class AccountValidator
    {
        public const string RegistrationPasswordRequirements =
            "Mật khẩu phải có ít nhất một chữ hoa, một chữ thường, một chữ số và một ký tự đặc biệt.";

        private static readonly Regex EmailPattern = new Regex(
            @"^[a-zA-Z0-9.!#$%&'*+/=?^_`{|}~-]+@[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?(?:\.[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?)*$",
            RegexOptions.CultureInvariant);
        private static readonly Regex UsernamePattern = new Regex(
            @"^[A-Za-z0-9][A-Za-z0-9_.-]{2,29}$", RegexOptions.CultureInvariant);

        public static string ValidateUsername(string username) =>
            UsernamePattern.IsMatch(username?.Trim() ?? "") ? null :
                "Tên đăng nhập cần 3–30 ký tự, dùng chữ cái, số, dấu chấm, gạch dưới hoặc gạch ngang.";

        public static string ValidateName(string name, int maximumLength = 24)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Hãy nhập tên hiển thị.";
            return name.Trim().Length > maximumLength ? $"Tên tối đa {maximumLength} ký tự." : null;
        }

        public static string ValidateEmail(string email)
        {
            email = email?.Trim() ?? "";
            if (email.Length == 0) return "Hãy nhập email.";
            return email.Length > 254 || !EmailPattern.IsMatch(email)
                ? "Email chưa hợp lệ. Ví dụ: ban@example.com." : null;
        }

        public static string ValidateNewPassword(string password, string confirmation)
        {
            if (string.IsNullOrWhiteSpace(password) || password.Length < 10)
                return "Mật khẩu cần ít nhất 10 ký tự.";
            if (Encoding.UTF8.GetByteCount(password) > 72) return "Mật khẩu vượt quá 72 byte UTF-8.";
            if (!HasRegistrationPasswordComplexity(password)) return RegistrationPasswordRequirements;
            if (password != confirmation) return "Mật khẩu xác nhận chưa khớp.";
            return null;
        }

        private static bool HasRegistrationPasswordComplexity(string password)
        {
            bool uppercase = false, lowercase = false, digit = false, special = false;
            for (int index = 0; index < password.Length; index += char.IsSurrogatePair(password, index) ? 2 : 1)
            {
                uppercase |= char.IsUpper(password, index);
                lowercase |= char.IsLower(password, index);
                digit |= char.IsDigit(password, index);
                special |= char.IsPunctuation(password, index) || char.IsSymbol(password, index);
            }
            return uppercase && lowercase && digit && special;
        }

        public static string ValidateResetPassword(string password, string confirmation)
        {
            if (string.IsNullOrWhiteSpace(password)) return "Mật khẩu phải có ít nhất 6 ký tự.";
            int length = 0;
            bool uppercase = false;
            bool special = false;
            for (int index = 0; index < password.Length; index += char.IsSurrogatePair(password, index) ? 2 : 1)
            {
                length++;
                uppercase |= char.IsUpper(password, index);
                special |= char.IsPunctuation(password, index) || char.IsSymbol(password, index);
            }
            if (length < 6) return "Mật khẩu phải có ít nhất 6 ký tự.";
            if (Encoding.UTF8.GetByteCount(password) > 72) return "Mật khẩu vượt quá 72 byte UTF-8.";
            if (!uppercase || !special) return "Mật khẩu phải có ít nhất một chữ hoa và một ký tự đặc biệt.";
            return password == confirmation ? null : "Mật khẩu xác nhận chưa khớp.";
        }

        public static string ValidateOtp(string otp)
        {
            if (otp?.Length == 6)
            {
                foreach (char digit in otp)
                    if (digit < '0' || digit > '9') return "Hãy nhập mã gồm 6 chữ số.";
                return null;
            }
            return "Hãy nhập mã gồm 6 chữ số.";
        }

        public static string Validate(bool register, string name, string email, string password, string confirmation)
        {
            if (register)
            {
                string nameError = ValidateName(name, 100);
                if (nameError != null) return nameError;
            }
            string identifierError = register || (email?.Contains("@") ?? false)
                ? ValidateEmail(email) : ValidateUsername(email);
            if (identifierError != null) return identifierError;
            if (string.IsNullOrWhiteSpace(password)) return "Hãy nhập mật khẩu.";
            if (register)
            {
                if (password.Length < 6 || password.Length > 72) return "Mật khẩu cần từ 6 đến 72 ký tự.";
                if (Encoding.UTF8.GetByteCount(password) > 72) return "Mật khẩu vượt quá 72 byte UTF-8.";
                if (!HasRegistrationPasswordComplexity(password)) return RegistrationPasswordRequirements;
                if (string.IsNullOrEmpty(confirmation)) return "Hãy xác nhận mật khẩu.";
                if (password != confirmation) return "Mật khẩu xác nhận chưa khớp.";
            }
            else if (password.Length > 100) return "Mật khẩu đăng nhập tối đa 100 ký tự.";
            return null;
        }
    }
}
