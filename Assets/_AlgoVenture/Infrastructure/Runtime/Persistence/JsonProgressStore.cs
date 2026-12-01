using System;
using System.IO;
using System.Text;
using AlgoVenture.Core;
using UnityEngine;

namespace AlgoVenture.Infrastructure.Persistence
{
    public sealed class JsonProgressStore : IProgressStore
    {
        private readonly string _path;
        private readonly string _backup;
        private bool _recoveredFromBackup;

        public JsonProgressStore(string path)
        {
            _path = Path.GetFullPath(path ?? throw new ArgumentNullException(nameof(path)));
            _backup = _path + ".bak";
        }

        public ProgressSnapshot Load()
        {
            bool primaryExists = File.Exists(_path);
            if (primaryExists)
            {
                try
                {
                    var current = Read(_path);
                    _recoveredFromBackup = false;
                    return current;
                }
                catch (Exception error) when (error is ArgumentException || error is FormatException)
                {
                    // Preserve the original for diagnosis. Never classify IO/access failures as corrupt data.
                    File.Copy(_path, _path + ".corrupt-" + Guid.NewGuid().ToString("N"));
                    Debug.LogWarning("Local progress was invalid. Attempting backup recovery.");
                }
            }
            if (File.Exists(_backup))
            {
                var backup = Read(_backup);
                _recoveredFromBackup = true;
                return backup;
            }
            if (primaryExists) throw new FormatException("Local progress and its backup cannot be recovered.");
            return new ProgressSnapshot();
        }

        private static ProgressSnapshot Read(string path)
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            // JsonUtility can return default field values for empty JSON; reject missing version explicitly.
            if (string.IsNullOrWhiteSpace(text) || !text.Contains("\"schemaVersion\"")) throw new FormatException("Missing save schema.");
            ProgressSnapshot data = JsonUtility.FromJson<ProgressSnapshot>(text);
            if (data == null) throw new FormatException("Empty progress data.");
            data.Validate();
            return data;
        }

        public void Save(ProgressSnapshot snapshot)
        {
            snapshot.Validate();
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            string temporary = _path + ".tmp";
            try
            {
                File.WriteAllText(temporary, JsonUtility.ToJson(snapshot, true), new UTF8Encoding(false));
                // After recovery, keep the valid backup instead of rotating the damaged primary into it.
                if (File.Exists(_path))
                    File.Replace(temporary, _path, _recoveredFromBackup ? null : _backup);
                else File.Move(temporary, _path);
                _recoveredFromBackup = false;
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}
