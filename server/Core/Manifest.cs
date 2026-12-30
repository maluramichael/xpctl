using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace XpServer
{
    /// <summary>What lies in a folder: every file with relative name, size, time and md5 (op manifest).</summary>
    public class Manifest
    {
        public const int MaxFiles = 50000;     // the answer has to fit into one frame

        /// <summary>name, size, mtime, md5 (null if not asked for) or name, error.</summary>
        public readonly List<object> Files = new List<object>();
        public readonly List<object> Dirs = new List<object>();
        /// <summary>Junctions. Not entered: what is behind them is outside of the folder.</summary>
        public readonly List<object> Links = new List<object>();
        /// <summary>Folders that cannot be read: name, error.</summary>
        public readonly List<object> Errors = new List<object>();

        readonly Md5Cache _cache;
        readonly HashSet<string> _only;

        /// <summary>only: relative names (with \) that need an md5, null = all.</summary>
        public Manifest(string root, IEnumerable<string> only, Md5Cache cache)
        {
            _cache = cache;
            if (only != null)
            {
                _only = new HashSet<string>();
                foreach (var n in only) _only.Add(n.ToLowerInvariant());
            }
            Walk(new DirectoryInfo(root), "");
            cache.Save();
        }

        void Walk(DirectoryInfo dir, string prefix)
        {
            FileSystemInfo[] all;
            try { all = dir.GetFileSystemInfos(); }
            catch (Exception e)
            {
                Errors.Add(J.O("name", prefix.TrimEnd('\\'), "error", e.Message));
                return;
            }
            Array.Sort(all, (a, b) => string.CompareOrdinal(a.Name.ToLowerInvariant(), b.Name.ToLowerInvariant()));
            foreach (var e in all)
            {
                string name = prefix + e.Name;
                var sub = e as DirectoryInfo;
                if (sub == null) { Add((FileInfo)e, name); continue; }
                if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) { Links.Add(name); continue; }
                Dirs.Add(name);
                Walk(sub, name + "\\");
            }
        }

        void Add(FileInfo f, string name)
        {
            if (Files.Count >= MaxFiles) throw new InvalidOperationException("mehr als " + MaxFiles + " Dateien, einen Unterordner nehmen");
            try
            {
                long size = f.Length, ticks = f.LastWriteTimeUtc.Ticks;
                string md5 = _only == null || _only.Contains(name.ToLowerInvariant()) ? _cache.Md5(f.FullName, size, ticks) : null;
                Files.Add(J.O("name", name, "size", size,
                    "mtime", f.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), "md5", md5));
            }
            catch (Exception e) { Files.Add(J.O("name", name, "error", e.Message)); }
        }
    }
}
