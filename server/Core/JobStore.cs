using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace XpServer
{
    /// <summary>What is known about one started program, one job.json per job folder.</summary>
    public sealed class JobState
    {
        public string Id, Name, Exe, Cwd;
        public List<string> Args = new List<string>();
        public long Pid;
        public long Created;     // creation time of the process (FILETIME), tells a reused pid apart
        public long Ended;       // FILETIME, 0 = still running
        public long? Exit;       // null after the end: exit code lost while no server was running
        public bool Killed;
        public long Limit;       // seconds the program may run, 0 = no limit (v37)
        public bool Expired;     // killed by the server because Limit was over

        /// <summary>FILETIME at which the server ends the job, 0 = never.</summary>
        public long Deadline { get { return Limit <= 0 ? 0 : Created + Limit * 10000000; } }

        public string State
        {
            get { return Ended == 0 ? "running" : Killed ? "killed" : Exit == null ? "lost" : "exited"; }
        }

        public J ToJ()
        {
            return J.O("id", Id, "name", Name, "exe", Exe, "args", Args.ConvertAll(x => (object)x), "cwd", Cwd, "pid", Pid,
                "created", Created, "ended", Ended, "exit", Exit == null ? null : (object)Exit.Value, "killed", Killed,
                "limit", Limit, "expired", Expired);
        }

        public static JobState FromJ(J o)
        {
            var r = new Req(o);
            return new JobState
            {
                Id = r.Need("id"), Name = r.Need("name"), Exe = r.Need("exe"), Cwd = r.Str("cwd"), Args = r.Strs("args"),
                Pid = r.Int("pid"), Created = r.Int("created"), Ended = r.Int("ended"),
                Exit = r.Has("exit") ? r.Int("exit") : (long?)null, Killed = r.Bool("killed"),
                Limit = r.Int("limit", 0), Expired = r.Bool("expired"),
            };
        }
    }

    /// <summary>Job folders on disk: ids, state files, output tails, command line. No Win32, tested by tests/jobs on any system.</summary>
    public sealed class JobStore
    {
        public const int Keep = 50;
        public readonly string Root;
        public JobStore(string root) { Root = root; }

        public static bool IsId(string s) { return s != null && Regex.IsMatch(s, @"^j[0-9]{1,9}\z"); }
        static int Num(string id) { return int.Parse(id.Substring(1)); }

        public string Dir(string id) { return Path.Combine(Root, id); }
        public string File_(string id, string name) { return Path.Combine(Dir(id), name); }

        /// <summary>All job ids, oldest first.</summary>
        public List<string> Ids()
        {
            var ids = new List<string>();
            if (Directory.Exists(Root))
                foreach (var d in Directory.GetDirectories(Root))
                    if (IsId(Path.GetFileName(d))) ids.Add(Path.GetFileName(d));
            ids.Sort((a, b) => Num(a).CompareTo(Num(b)));
            return ids;
        }

        /// <summary>Creates the folder of the next job.</summary>
        public string NewId()
        {
            var ids = Ids();
            string id = "j" + (ids.Count == 0 ? 1 : Num(ids[ids.Count - 1]) + 1);
            Directory.CreateDirectory(Dir(id));
            return id;
        }

        public void Save(JobState s)
        {
            string path = File_(s.Id, "job.json"), tmp = path + "." + System.Diagnostics.Process.GetCurrentProcess().Id + ".tmp";
            File.WriteAllText(tmp, Json.Dump(s.ToJ()), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        /// <summary>null if there is no readable state (start failed half way, file damaged).</summary>
        public JobState Load(string id)
        {
            try
            {
                var s = JobState.FromJ((J)Json.Parse(File.ReadAllText(File_(id, "job.json"), Encoding.UTF8)));
                return s.Id == id ? s : null;
            }
            catch { return null; }
        }

        /// <summary>Folders to delete so that at most Keep jobs stay, oldest first; busy ones are never in it.</summary>
        public static List<string> Surplus(List<string> ids, Predicate<string> busy, int keep)
        {
            var del = new List<string>();
            foreach (var id in ids)
            {
                if (ids.Count - del.Count <= keep) break;
                if (!busy(id)) del.Add(id);
            }
            return del;
        }

        /// <summary>Last lines of an output file. Reads at most 256 KB from the end, also while the program writes.</summary>
        public static List<string> Tail(string path, int lines, Encoding fallback, out long size)
        {
            const int cap = 256 * 1024;
            size = 0;
            var res = new List<string>();
            if (!File.Exists(path)) return res;
            byte[] data;
            bool cut;
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                size = f.Length;
                cut = size > cap;
                if (cut) f.Seek(size - cap, SeekOrigin.Begin);
                data = new byte[Math.Min(size, cap)];
                int got = 0, n;
                while (got < data.Length && (n = f.Read(data, got, data.Length - got)) > 0) got += n;
                if (got < data.Length) Array.Resize(ref data, got);
            }
            int start = cut ? Array.IndexOf(data, (byte)'\n') + 1 : 0;   // drop the line cut in half
            string text;
            try { text = new UTF8Encoding(false, true).GetString(data, start, data.Length - start); }
            catch (ArgumentException) { text = fallback.GetString(data, start, data.Length - start); }
            if (text.EndsWith("\n")) text = text.Substring(0, text.Length - 1);
            if (text.Length == 0 || lines <= 0) return res;
            foreach (var l in text.Split('\n')) res.Add(l.TrimEnd('\r'));
            return res.Count > lines ? res.GetRange(res.Count - lines, lines) : res;
        }

        /// <summary>Command line that CommandLineToArgvW and the C runtime split back into exactly these arguments.</summary>
        public static string CommandLine(string exe, IEnumerable<string> args)
        {
            var sb = new StringBuilder("\"" + exe + "\"");
            foreach (var a in args)
            {
                sb.Append(' ');
                if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"' }) < 0) { sb.Append(a); continue; }
                sb.Append('"');
                int bs = 0;
                foreach (char c in a)
                {
                    if (c == '\\') { bs++; continue; }
                    sb.Append('\\', c == '"' ? bs * 2 + 1 : bs).Append(c);
                    bs = 0;
                }
                sb.Append('\\', bs * 2).Append('"');
            }
            return sb.ToString();
        }
    }
}
