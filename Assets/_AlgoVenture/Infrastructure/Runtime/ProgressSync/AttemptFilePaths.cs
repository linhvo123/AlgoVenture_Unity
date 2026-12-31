using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AlgoVenture.Infrastructure.ProgressSync
{
    internal static class AttemptFilePaths
    {
        internal const string GuestBubbleSuffix = ".guest-bubble.pending.json";
        internal const string LegacyAdviceSuffix = ".level-advice.pending.json";
        internal const string WinSuffix = ".gameplay.win";

        internal static IEnumerable<string> UnpublishedWins(string directory) =>
            Directory.Exists(directory) ? Directory.EnumerateFiles(directory, "*" + WinSuffix) : Array.Empty<string>();

        internal static string AccountDirectory(string saveRoot, string serverKey, string userId) =>
            Path.Combine(saveRoot, "accounts", serverKey, userId);

        internal static string GuestDirectory(string saveRoot, Guid trialId) =>
            Path.Combine(saveRoot, "guest-bubble", trialId.ToString("D"));

        internal static IEnumerable<string> PendingFiles(string directory) =>
            Directory.Exists(directory) ? Directory.EnumerateFiles(directory, "*.pending.json") : Array.Empty<string>();

        internal static IEnumerable<string> SessionPendingFiles(string accountDirectory, string saveRoot, Guid? guestTrialId)
        {
            var files = PendingFiles(accountDirectory);
            return guestTrialId is Guid trialId
                ? files.Concat(PendingFiles(GuestDirectory(saveRoot, trialId)).Where(file => file.EndsWith(GuestBubbleSuffix, StringComparison.Ordinal)))
                : files;
        }

        internal static Guid PendingAttemptId(string file)
        {
            string name = Path.GetFileName(file);
            int separator = name.IndexOf('.');
            return separator > 0 && Guid.TryParse(name.Substring(0, separator), out var id) ? id : Guid.Empty;
        }

        internal static IEnumerable<string> RejectedLogs(string directory, string attempt, bool includeBubble)
        {
            // Keep the search pattern short and recognize both legacy and compact archives.
            foreach (string path in Directory.GetFiles(directory, attempt + ".*.rejected"))
            {
                string suffix = Path.GetFileName(path).Substring(attempt.Length);
                if (suffix.StartsWith(".gameplay.pending.json.", StringComparison.Ordinal) ||
                    suffix.StartsWith(".g.", StringComparison.Ordinal) ||
                    (includeBubble && (suffix.StartsWith(".pending.json.", StringComparison.Ordinal) ||
                                       suffix.StartsWith(".b.", StringComparison.Ordinal))))
                    yield return path;
            }
        }

        internal static void Reject(string path)
        {
            string kind = path.EndsWith(".gameplay.pending.json", StringComparison.Ordinal) ? "g" :
                Path.GetFileName(path) == PendingAttemptId(path) + ".pending.json" ? "b" : "other";
            Archive(path, path + "." + Guid.NewGuid().ToString("N") + ".rejected", kind, ".rejected");
        }

        // A version change ends only this old board. Keep its evidence outside the upload queue.
        internal static bool UnderVerification(string directory, Guid id) =>
            Directory.Exists(directory) && Directory.EnumerateFiles(directory, id + ".*.verification").Any();

        internal static void RetainForVerification(string path) =>
            Archive(path, path + "." + Guid.NewGuid().ToString("N") + ".verification", "v", ".verification");

        internal static void Archive(string source, string destination, string kind, string extension)
        {
            // Unity on Windows can move a file past MAX_PATH but fail to read it afterwards.
            if (Path.DirectorySeparatorChar == '\\' && destination.Length >= 260)
            {
                string prefix = Path.Combine(Path.GetDirectoryName(source), PendingAttemptId(source) + "." + kind + ".");
                do destination = prefix + Guid.NewGuid().ToString("N").Substring(0, 8) + extension;
                while (File.Exists(destination));
            }
            File.Move(source, destination);
        }
    }
}
