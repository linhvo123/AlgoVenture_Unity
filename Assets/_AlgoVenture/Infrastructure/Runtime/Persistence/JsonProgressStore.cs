using System;
using System.IO;
using System.Text;
using AlgoVenture.Core;
using UnityEngine;

namespace AlgoVenture.Infrastructure.Persistence
{
    public sealed class JsonProgressStore : IRecoverableProgressStore
    {
        private readonly string _path;
        private readonly string _backup;
        private readonly bool _recoverInvalid;
        private bool _recoveredFromBackup;
        public bool SaveReset { get; private set; }
        public bool GuestSaveReset => SaveReset;

        public JsonProgressStore(string path, bool recoverGuest = false, bool recoverAccount = false)
        {
            _path = Path.GetFullPath(path ?? throw new ArgumentNullException(nameof(path)));
            _backup = _path + ".bak";
            _recoverInvalid = recoverGuest || recoverAccount;
        }

        public ProgressSnapshot Load()
        {
            SaveReset = false;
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
                    // Giữ tệp gốc để tìm nguyên nhân. Lỗi nhập xuất hoặc lỗi quyền truy cập không đồng nghĩa với dữ liệu hỏng.
                    if (_recoverInvalid) Quarantine(_path);
                    else File.Copy(_path, _path + ".corrupt-" + Guid.NewGuid().ToString("N"));
                    Debug.LogWarning("Local progress was invalid. Attempting backup recovery.");
                }
            }
            bool backupExists = File.Exists(_backup);
            if (backupExists)
            {
                try
                {
                    var backup = Read(_backup);
                    _recoveredFromBackup = true;
                    return backup;
                }
                catch (Exception error) when (_recoverInvalid && (error is ArgumentException || error is FormatException))
                {
                    Quarantine(_backup);
                }
            }
            if (primaryExists && !_recoverInvalid) throw new FormatException("Local progress and its backup cannot be recovered.");
            SaveReset = primaryExists || backupExists;
            _recoveredFromBackup = false;
            return new ProgressSnapshot();
        }

        private static void Quarantine(string path) => File.Move(path, path + ".corrupt-" + Guid.NewGuid().ToString("N"));

        private string RetirementPath(Guid trial) => _path + ".retired-" + trial.ToString("N");

        // This receipt must survive rollback to the previous guest snapshot.
        public void RecordRetirement(Guid trial)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            // The name is the receipt. There is no payload to truncate or parse.
            using var receipt = new FileStream(RetirementPath(trial), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            receipt.Flush(true);
        }

        private ProgressSnapshot Read(string path)
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            // JsonUtility có thể trả các giá trị mặc định khi JSON rỗng. Cần kiểm tra riêng trường hợp thiếu phiên bản.
            if (string.IsNullOrWhiteSpace(text) || !text.Contains("\"schemaVersion\"")) throw new FormatException("Missing save schema.");
            ProgressSnapshot data = JsonUtility.FromJson<ProgressSnapshot>(text);
            if (data == null) throw new FormatException("Empty progress data.");
            data.Validate();
            if (Guid.TryParse(data.guestBubbleTrialId, out var trial) && File.Exists(RetirementPath(trial)))
                data.RetireGuestTrial(trial);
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
                // Sau khi khôi phục, giữ bản sao lưu hợp lệ. Tránh thay thế nó bằng tệp chính đã hỏng.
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
