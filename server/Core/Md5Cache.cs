using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace XpServer
{
    /// <summary>
    /// md5 of files, remembered with path, size and time in a text file ("path TAB size TAB ticks TAB md5" per line).
    /// Used by the game scan and by manifest.
    /// </summary>
    public class Md5Cache
    {
        /// <summary>A file written this recently can change again without a new time stamp (FAT counts in steps of 2 s).</summary>
        public static readonly TimeSpan Settle = TimeSpan.FromSeconds(3);

        readonly string _file;
        readonly Action<string> _error;
        readonly object _lock = new object();
        Dictionary<string, string[]> _cache;   // path (lower case) -> [size, ticks, md5]
        bool _dirty;

        public Md5Cache(string file, Action<string> error) { _file = file; _error = error; }

        static string N(long v) { return v.ToString(CultureInfo.InvariantCulture); }

        /// <summary>md5 known for exactly this size and time, or null.</summary>
        public string Get(string path, long size, long ticks)
        {
            lock (_lock)
            {
                Load();
                string[] c;
                return _cache.TryGetValue(path.ToLowerInvariant(), out c) && c[0] == N(size) && c[1] == N(ticks) ? c[2] : null;
            }
        }

        public void Set(string path, long size, long ticks, string md5)
        {
            lock (_lock) { Load(); _cache[path.ToLowerInvariant()] = new[] { N(size), N(ticks), md5 }; _dirty = true; }
        }

        /// <summary>From the cache, otherwise reads the file. Remembers it only if the file stood still while it was read.</summary>
        public string Md5(string path, long size, long ticks)
        {
            string md5 = Get(path, size, ticks);
            if (md5 != null) return md5;
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024))
            using (var h = MD5.Create())
            {
                var sb = new StringBuilder(32);
                foreach (byte b in h.ComputeHash(f)) sb.Append(b.ToString("x2"));
                md5 = sb.ToString();
            }
            var fi = new FileInfo(path);
            if (fi.Length == size && fi.LastWriteTimeUtc.Ticks == ticks && ticks < (DateTime.UtcNow - Settle).Ticks)
                Set(path, size, ticks, md5);
            return md5;
        }

        void Load()
        {
            if (_cache != null) return;
            _cache = new Dictionary<string, string[]>();
            try
            {
                if (!File.Exists(_file)) return;
                foreach (var line in File.ReadAllLines(_file, Encoding.UTF8))
                {
                    var p = line.Split('\t');
                    if (p.Length == 4 && p[3].Length == 32) _cache[p[0]] = new[] { p[1], p[2], p[3] };
                }
            }
            catch (Exception e) { _error("md5-Cache unlesbar, fange neu an: " + e.Message); _cache.Clear(); }
        }

        public void Save()
        {
            lock (_lock)
            {
                if (!_dirty) return;
                try
                {
                    var sb = new StringBuilder();
                    foreach (var kv in _cache) sb.Append(kv.Key).Append('\t').Append(kv.Value[0]).Append('\t').Append(kv.Value[1]).Append('\t').Append(kv.Value[2]).Append("\r\n");
                    string tmp = _file + ".tmp";
                    File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                    if (File.Exists(_file)) File.Delete(_file);
                    File.Move(tmp, _file);
                    _dirty = false;
                }
                catch (Exception e) { _error("md5-Cache nicht gespeichert: " + e.Message); }
            }
        }
    }
}
