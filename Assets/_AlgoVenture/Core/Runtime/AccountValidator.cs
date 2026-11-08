using System.Text;
using System.Text.RegularExpressions;

namespace AlgoVenture.Core
{
    public static class AccountValidator
    {
        private static readonly Regex EmailPattern = new Regex(
            @"^[a-zA-Z0-9.!#$%&'*+/=?^_`{|}~-]+@[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?(?:\.[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?)*$",
            RegexOptions.CultureInvariant);

        public static string ValidateName(string name, int maximumLength = 24)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Hãy nhập tên hiển thị.";
            return name.Trim().Length > maximumLength ? $"Tên tối đa {maximumLength} ký tự." : null;
        }

        public static string Validate(bool register, string name, string email, string password, string confirmation)
        {
            if (register)
            {
                string nameError = ValidateName(name, 100);
                if (nameError != null) return nameError;
            }
            email = email?.Trim() ?? "";
            if (email.Length == 0) return "Hãy nhập email.";
            if (email.Length > 254 || !EmailPattern.IsMatch(email)) return "Email chưa hợp lệ. Ví dụ: ban@example.com.";
            if (string.IsNullOrWhiteSpace(password)) return "Hãy nhập mật khẩu.";
            if (register)
            {
                if (password.Length < 6 || password.Length > 72) return "Mật khẩu cần từ 6 đến 72 ký tự.";
                if (Encoding.UTF8.GetByteCount(password) > 72) return "Mật khẩu vượt quá 72 byte UTF-8.";
                if (string.IsNullOrEmpty(confirmation)) return "Hãy xác nhận mật khẩu.";
                if (password != confirmation) return "Mật khẩu xác nhận chưa khớp.";
            }
            else if (password.Length > 100) return "Mật khẩu đăng nhập tối đa 100 ký tự.";
            return null;
        }
    }
}
