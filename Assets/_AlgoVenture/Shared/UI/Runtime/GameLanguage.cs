using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace AlgoVenture.UI
{
    public static class GameLanguage
    {
        private const int MinLiteralLength = 3;
        private const string Preference = "AlgoVenture.Language";
        private const string PreviousPreference = "algoventure.leaderboard.language";
        private static readonly Regex Placeholder = new Regex(@"\{(\d+)\}", RegexOptions.CultureInvariant);
        private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
        private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
        private static bool? _english;
        public static bool BilingualEnabled { get; private set; } = true;
        private static Catalog _englishText, _vietnameseText;

        public static event Action Changed;
        private static bool PrefersEnglish => _english ??= PlayerPrefs.GetInt(Preference, PlayerPrefs.GetInt(PreviousPreference)) == 1;
        public static bool IsEnglish => BilingualEnabled && PrefersEnglish;

        public static void SetBilingualEnabled(bool enabled)
        {
            if (BilingualEnabled == enabled) return;
            BilingualEnabled = enabled;
            Changed?.Invoke();
        }
        public static CultureInfo Culture => IsEnglish ? English : Vietnamese;

        public static void Select(bool english)
        {
            if (!BilingualEnabled || PrefersEnglish == english) return;
            _english = english;
            PlayerPrefs.SetInt(Preference, english ? 1 : 0);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static string Text(string source)
        {
            if (string.IsNullOrWhiteSpace(source)) return source;
            var catalog = IsEnglish ? (_englishText ??= new Catalog("English")) :
                (_vietnameseText ??= new Catalog("Vietnamese"));
            return catalog.Translate(source.Replace("\r\n", "\n"), 0);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            _english = null;
            BilingualEnabled = true;
            _englishText = _vietnameseText = null;
            Changed = null;
        }

        [Serializable]
        private sealed class CatalogData { public Entry[] entries = Array.Empty<Entry>(); }

        [Serializable]
        private sealed class Entry { public string source, text; }

        private sealed class Catalog
        {
            private readonly Dictionary<string, string> _exact = new Dictionary<string, string>(StringComparer.Ordinal);
            private readonly Dictionary<char, Template[]> _byPrefix;
            private readonly Template[] _withLeadingValue;

            internal Catalog(string name)
            {
                var asset = Resources.Load<TextAsset>("Localization/" + name);
                var data = asset ? JsonUtility.FromJson<CatalogData>(asset.text) : new CatalogData();
                var templates = new List<Template>();
                foreach (var entry in data.entries)
                {
                    var hole = Placeholder.Match(entry.source);
                    if (!hole.Success) _exact[entry.source] = entry.text;
                    else templates.Add(new Template(entry.source, entry.text, hole));
                }
                var ordered = templates.Where(template => template.LiteralLength >= MinLiteralLength)
                    .OrderByDescending(template => template.LiteralLength).ToArray();
                _byPrefix = ordered.Where(template => template.Prefix.Length > 0)
                    .GroupBy(template => template.Prefix[0]).ToDictionary(group => group.Key, group => group.ToArray());
                _withLeadingValue = ordered.Where(template => template.Prefix.Length == 0).ToArray();
            }

            internal string Translate(string source, int depth)
            {
                if (_exact.TryGetValue(source, out string translation)) return translation;
                if (source.Length > 2048 || depth >= 3) return source;
                if (source.Length >= MinLiteralLength)
                {
                    if (_byPrefix.TryGetValue(source[0], out var options))
                        foreach (var template in options)
                            if (template.TryApply(source, this, depth, out translation)) return translation;
                    foreach (var template in _withLeadingValue)
                        if (template.TryApply(source, this, depth, out translation)) return translation;
                }
                if (source.IndexOf('\n') < 0) return source;
                var lines = source.Split('\n');
                for (int i = 0; i < lines.Length; i++) lines[i] = Translate(lines[i], depth + 1);
                return string.Join("\n", lines);
            }
        }

        private sealed class Template
        {
            internal readonly string Prefix;
            internal readonly int LiteralLength;
            private readonly string _source, _suffix, _translation, _singleHole;
            private Regex _match;

            internal Template(string source, string translation, Match first)
            {
                _source = source;
                _translation = translation;
                Prefix = source.Substring(0, first.Index);
                var last = first;
                LiteralLength = source.Length - first.Length;
                for (var next = first.NextMatch(); next.Success; next = next.NextMatch())
                {
                    last = next;
                    LiteralLength -= next.Length;
                }
                _suffix = source.Substring(last.Index + last.Length);
                if (first == last && !Placeholder.IsMatch(translation.Replace(first.Value, "")))
                    _singleHole = first.Value;
            }

            // Chỉ tạo biểu thức chính quy khi một chuỗi thực sự khớp cả đầu và cuối mẫu phức tạp.
            private Regex BuildPattern()
            {
                var pattern = new StringBuilder(@"\A");
                var seen = new HashSet<string>();
                int start = 0;
                foreach (Match placeholder in Placeholder.Matches(_source))
                {
                    string id = "arg" + placeholder.Groups[1].Value;
                    pattern.Append(Regex.Escape(_source.Substring(start, placeholder.Index - start)));
                    pattern.Append(seen.Add(id) ? "(?<" + id + ">.*?)" : @"\k<" + id + ">");
                    start = placeholder.Index + placeholder.Length;
                }
                pattern.Append(Regex.Escape(_suffix)).Append(@"\z");
                return new Regex(pattern.ToString(), RegexOptions.CultureInvariant | RegexOptions.Singleline, TimeSpan.FromMilliseconds(40));
            }

            internal bool TryApply(string source, Catalog catalog, int depth, out string result)
            {
                result = null;
                if (source.Length < LiteralLength || !source.StartsWith(Prefix, StringComparison.Ordinal) ||
                    !source.EndsWith(_suffix, StringComparison.Ordinal)) return false;
                if (_singleHole != null)
                {
                    var value = source.Substring(Prefix.Length, source.Length - LiteralLength);
                    result = _translation.Replace(_singleHole, catalog.Translate(value, depth + 1));
                    return true;
                }
                return TryMatch(source, catalog, depth, out result);
            }

            private bool TryMatch(string source, Catalog catalog, int depth, out string result)
            {
                result = null;
                Match match;
                try { match = (_match ??= BuildPattern()).Match(source); }
                catch (RegexMatchTimeoutException) { return false; }
                if (!match.Success) return false;
                result = Placeholder.Replace(_translation, hole => catalog.Translate(match.Groups["arg" + hole.Groups[1].Value].Value, depth + 1));
                return true;
            }
        }
    }
}
