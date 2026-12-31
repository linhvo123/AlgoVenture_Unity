using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Http;
using Newtonsoft.Json;
using static AlgoVenture.Infrastructure.Http.GameJson;

namespace AlgoVenture.Infrastructure.Configuration
{
    internal sealed class GameConfigurationService
    {
        private readonly string _configurationCache;
        private readonly Action _changed;
        private readonly Action _practiceChanged;
        private Dictionary<string, bool> _features = new(StringComparer.Ordinal);
        internal GameSettings Settings { get; private set; } = new GameSettings();
        internal bool FeatureEnabled(string id) => !_features.TryGetValue(id, out bool enabled) || enabled;

        internal GameConfigurationService(string directory, Action changed, Action practiceChanged)
        {
            _configurationCache = directory;
            _changed = changed;
            _practiceChanged = practiceChanged;
        }

        internal void CacheRules(LessonRule[] rules) => WriteCache("lessons", rules);

        internal void EnterMaintenance(MaintenanceState maintenance, string message)
        {
            Settings.Maintenance = true;
            Settings.MaintenanceState = maintenance ?? new MaintenanceState { Enabled = true, Reason = message };
            WriteCache("settings", new CachedSettings { Features = _features, Settings = Settings });
            _changed();
        }

        internal void RestoreConfiguration(ProgressService progress)
        {
            var rules = ReadCache<LessonRule[]>("lessons");
            if (rules != null) progress.ApplyLessonRules(rules);
            var cached = ReadCache<CachedSettings>("settings");
            if (cached?.Settings != null && cached.Features != null)
            {
                Settings = cached.Settings;
                Settings.TopicNames ??= new Dictionary<string, string>();
                Settings.AchievementAvailability ??= new Dictionary<string, bool>();
                _features = cached.Features;
            }
        }

        private T ReadCache<T>(string name) where T : class
        {
            try
            {
                string file = Path.Combine(_configurationCache, name + ".json");
                return File.Exists(file) ? JsonConvert.DeserializeObject<T>(File.ReadAllText(file), Json) : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (JsonException) { return null; }
        }

        private void WriteCache<T>(string name, T data)
        {
            try
            {
                Directory.CreateDirectory(_configurationCache);
                string file = Path.Combine(_configurationCache, name + ".json");
                string temporary = file + ".tmp";
                File.WriteAllText(temporary, JsonConvert.SerializeObject(data, Json));
                if (File.Exists(file)) File.Replace(temporary, file, null);
                else File.Move(temporary, file);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal async Task RefreshSettingsAsync(IGameApi api, CancellationToken cancellation)
        {
            await RefreshConfigurationAsync(api, cancellation);
            await RefreshFeaturesAsync(api, cancellation);
        }

        internal async Task RefreshConfigurationAsync(IGameApi api, CancellationToken cancellation)
        {
            // Trạng thái khả dụng vẫn được áp dụng kể cả khi yêu cầu lấy tính năng sau đó thất bại.
            var configuration = await api.SendAsync<GameSettings>("GET", "/settings", null, null, cancellation);
            configuration.TopicNames ??= new Dictionary<string, string>();
            configuration.AchievementAvailability ??= new Dictionary<string, bool>();
            bool changed = Settings.PlatformName != configuration.PlatformName || Settings.Maintenance != configuration.Maintenance ||
                Settings.MaintenanceState?.UpdatedAt != configuration.MaintenanceState?.UpdatedAt ||
                Settings.MaintenanceState?.Reason != configuration.MaintenanceState?.Reason ||
                !Settings.TopicNames.OrderBy(pair => pair.Key).SequenceEqual(configuration.TopicNames.OrderBy(pair => pair.Key)) ||
                !Settings.AchievementAvailability.OrderBy(pair => pair.Key).SequenceEqual(configuration.AchievementAvailability.OrderBy(pair => pair.Key));
            Settings = configuration;
            if (changed)
            {
                WriteCache("settings", new CachedSettings { Features = _features, Settings = configuration });
                _changed();
            }
        }

        internal async Task RefreshFeaturesAsync(IGameApi api, CancellationToken cancellation)
        {
            var flags = await api.SendAsync<FeatureFlag[]>("GET", "/features", null, null, cancellation);
            var next = flags.Where(flag => flag != null && !string.IsNullOrEmpty(flag.Id))
                .ToDictionary(flag => flag.Id, flag => flag.Enabled, StringComparer.Ordinal);
            if (next.Count != _features.Count || next.Any(flag => !_features.TryGetValue(flag.Key, out bool enabled) || enabled != flag.Value))
            {
                if (FeatureEnabled("practice") != next.GetValueOrDefault("practice", true))
                    _practiceChanged();
                _features = next;
                WriteCache("settings", new CachedSettings {Features = next, Settings = Settings});
                _changed();
            }
        }

        internal static bool ReadableDuringMaintenance(string method, string path, string prefix) =>
            prefix == "/api/game" && (path.StartsWith("/auth/", StringComparison.Ordinal) || method == "GET" &&
                (path == "/settings" || path == "/features" || path == "/lesson-rules" || path == "/curriculum" ||
                 path == "/sync-status" || path == "/me/sync-status")) ||
            prefix == "/api/learner" && (method == "GET" && path == "/game-notifications" ||
                method == "POST" && IsNoticeRead(path));

        private static bool IsNoticeRead(string path)
        {
            const string start = "/game-notifications/", end = "/read";
            if (!path.StartsWith(start, StringComparison.Ordinal) || !path.EndsWith(end, StringComparison.Ordinal) ||
                path.Length <= start.Length + end.Length) return false;
            for (int i = start.Length; i < path.Length - end.Length; i++)
                if (path[i] is < '0' or > '9') return false;
            return true;
        }

        private sealed class CachedSettings
        {
            public GameSettings Settings { get; set; }
            public Dictionary<string, bool> Features { get; set; }
        }

        private sealed class FeatureFlag
        {
            public string Id { get; set; }
            public bool Enabled { get; set; }
        }
    }
}
