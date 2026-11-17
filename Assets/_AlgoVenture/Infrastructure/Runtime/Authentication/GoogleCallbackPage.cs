using System;
using System.Globalization;

namespace AlgoVenture.Infrastructure.Authentication
{
    internal static class GoogleCallbackPage
    {
        internal static string SelectLanguage(string acceptLanguage)
        {
            string selected = "en";
            float bestQuality = 0;
            foreach (string entry in acceptLanguage.Split(','))
            {
                var parts = entry.Trim().Split(';');
                string tag = parts[0].Trim();
                int subtag = tag.IndexOf('-');
                string language = (subtag < 0 ? tag : tag.Substring(0, subtag)).ToLowerInvariant();
                if (language != "en" && language != "vi") continue;

                float quality = 1;
                if (parts.Length > 1)
                {
                    string weight = parts[1].Trim();
                    if (!weight.StartsWith("q=", StringComparison.OrdinalIgnoreCase) ||
                        !float.TryParse(weight.Substring(2), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out quality) ||
                        quality > 1) continue;
                }
                if (quality <= bestQuality) continue;
                bestQuality = quality;
                selected = language;
            }
            return selected;
        }

        internal static string Render(string template, string language, bool valid, bool hasCode)
        {
            bool vietnamese = language == "vi";
            var (title, message) = (valid, hasCode, vietnamese) switch
            {
                (true, true, true) => ("Quay lại AlgoVenture", "Game đã nhận phản hồi từ Google. Quay lại game để hoàn tất đăng nhập."),
                (true, true, false) => ("Return to AlgoVenture", "The game received Google's response. Switch back to the game to finish signing in."),
                (true, false, true) => ("Đã hủy đăng nhập Google", "Quay lại AlgoVenture để đăng nhập lại."),
                (true, false, false) => ("Google sign-in canceled", "Return to AlgoVenture to try signing in again."),
                (false, _, true) => ("Yêu cầu đăng nhập không hợp lệ", "Quay lại AlgoVenture và bắt đầu đăng nhập Google lại từ game."),
                _ => ("Invalid sign-in request", "Return to AlgoVenture and start Google sign-in again from the game.")
            };
            return template.Replace("{{LANG}}", language)
                .Replace("{{TITLE}}", title)
                .Replace("{{MESSAGE}}", message)
                .Replace("{{CLOSE}}", vietnamese ? "Bạn có thể đóng tab này." : "You can close this tab.");
        }
    }
}
