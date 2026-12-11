using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace EfcToXamarinAndroid.Core.Services
{
    /// <summary>
    /// Persisted set of processed IMAP fingerprints "UIDVALIDITY:UID" (W2-1)
    /// plus oldest-first UID selection above the watermark (W2-10).
    /// A UIDVALIDITY change naturally resets the effective fingerprint set.
    /// </summary>
    public sealed class ProcessedEmailStore
    {
        private readonly string _path;
        private readonly HashSet<string> _fingerprints = new(StringComparer.Ordinal);

        public ProcessedEmailStore(string? path = null)
        {
            _path = path ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Personal),
                "processed-emails.txt");
            Load();
        }

        public static string Fingerprint(uint uidValidity, uint uid) => $"{uidValidity}:{uid}";

        public bool IsProcessed(uint uidValidity, uint uid)
            => _fingerprints.Contains(Fingerprint(uidValidity, uid));

        /// <summary>Uids not yet processed for this UIDVALIDITY, oldest first. No silent cap.</summary>
        public List<uint> SelectUidsToProcess(uint uidValidity, IEnumerable<uint> uids)
            => uids.Where(u => !IsProcessed(uidValidity, u)).OrderBy(u => u).ToList();

        public void MarkProcessed(uint uidValidity, uint uid)
        {
            var fp = Fingerprint(uidValidity, uid);
            if (!_fingerprints.Add(fp)) return;
            try
            {
                var dir = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.AppendAllText(_path, fp + Environment.NewLine);
            }
            catch
            {
                // In-memory set still prevents duplicates within this run.
            }
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_path)) return;
                foreach (var line in File.ReadAllLines(_path))
                {
                    var t = line.Trim();
                    if (t.Length > 0) _fingerprints.Add(t);
                }
            }
            catch { /* start empty; worst case is a re-scan */ }
        }
    }
}
