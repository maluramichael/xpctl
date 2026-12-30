using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace XpServer
{
    /// <summary>crash: everything Windows knows about a program that died: event log, Dr. Watson log and dump, exit code of the
    /// job, missing imports. setup and undo: Dr. Watson as the debugger, dumps in \xpctl\dumps, and back.</summary>
    public static class CrashOps
    {
        const string AeDebug = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\AeDebug";
        const string Watson = @"SOFTWARE\Microsoft\DrWatson";
        const long LogCap = 8L * 1024 * 1024;

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int RegCreateKeyExW(UIntPtr hKey, string sub, int res, string cls, int opts, int sam, IntPtr sec, out UIntPtr key, out int disp);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int RegSetValueExW(UIntPtr hKey, string name, int res, int type, byte[] data, int len);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int RegDeleteValueW(UIntPtr hKey, string name);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int RegQueryValueExW(UIntPtr hKey, string name, IntPtr res, out int type, byte[] data, ref int len);
        [DllImport("advapi32.dll")] static extern int RegCloseKey(UIntPtr hKey);

        static string Own(string name) { return Path.Combine(Path.Combine(Path.GetPathRoot(Common.SysRoot()), "xpctl"), name); }
        static string DumpDir { get { return Own("dumps"); } }
        static string BackupPath { get { return Path.Combine(Own("state"), "crash-previous.json"); } }

        [Op("crash")]
        static J Crash(Conn c, Req r)
        {
            switch (r.Or("action", "show"))
            {
                case "show": return Show(r);
                case "setup": return Setup();
                case "undo": return Undo();
                default: return J.Err("crash: action ist show, setup oder undo", ErrorCode.BadRequest);
            }
        }

        // ---------- show ----------

        static J Show(Req r)
        {
            string want = r.Or("exe", null);
            DateTime since = CrashInfo.Since(r["since"], DateTime.Now);
            var notes = new List<object>();
            var events = new List<object>();
            Events("Application", since, want, events, notes);
            Events("System", since, want, events, notes);

            var all = new List<WatsonCrash>();
            string log = LogPath();
            try { if (File.Exists(log)) all = CrashInfo.ParseWatson(ReadEnd(log)); }
            catch (IOException e) { notes.Add("drwtsn32.log: " + e.Message); }
            catch (UnauthorizedAccessException e) { notes.Add("drwtsn32.log: " + e.Message); }
            var crashes = all.FindAll(x => x.When >= since && CrashInfo.IsExe(x.Exe, want));

            var jobs = new List<object>();
            string exe = want != null && want.IndexOfAny(new[] { '\\', '/' }) >= 0 ? Path.GetFullPath(want) : null, cwd = null;
            foreach (J j in (List<object>)Jobs.List()["jobs"])
            {
                DateTime end = DateTime.ParseExact((string)j["started"], "yyyy-MM-dd HH:mm:ss", null).AddSeconds((double)j["seconds"] + 1);
                bool bad = (string)j["state"] == "lost" || (string)j["state"] == "exited" && j["exit"] != null && (long)j["exit"] != 0;
                if (end < since || !CrashInfo.IsExe((string)j["exe"], want) || want == null && !bad) continue;
                j.Remove("ok");
                uint code = j["exit"] == null ? 0 : (uint)(long)j["exit"];
                j["code"] = j["exit"] == null ? null : CrashInfo.Hex(code);
                j["name"] = CrashInfo.StatusName(code);
                jobs.Add(j);
                if (exe == null || CrashInfo.Base(exe) == exe || string.Equals(exe, (string)j["exe"], StringComparison.OrdinalIgnoreCase))
                {
                    exe = (string)j["exe"];   // the newest one comes last
                    cwd = (string)j["cwd"];
                }
            }
            if (exe == null && crashes.Count > 0) exe = crashes[crashes.Count - 1].Exe;

            return J.Ok("since", since.ToString("yyyy-MM-dd HH:mm:ss"), "events", events, "crashes", crashes.ConvertAll(x => (object)x.ToJ()),
                "dump", Dump(all, since, want), "jobs", jobs, "imports", Imports(exe, cwd, notes), "log", log, "setup", File.Exists(BackupPath), "notes", notes);
        }

        static void Events(string name, DateTime since, string want, List<object> res, List<object> notes)
        {
            try
            {
                using (var log = new EventLog(name))
                {
                    var l = new List<object>();
                    for (int i = log.Entries.Count - 1; i >= 0; i--)
                    {
                        var e = log.Entries[i];
                        if (e.TimeGenerated < since) break;
                        string src = e.Source;
                        bool net = src.StartsWith(".NET Runtime", StringComparison.Ordinal);
                        if (name == "System" ? src != "Application Popup" : src != "Application Error" && src != "Application Hang" && src != "DrWatson" && !net) continue;
                        if (net && e.EntryType != EventLogEntryType.Error) continue;   // the rest is housekeeping of ngen
                        var s = e.ReplacementStrings ?? new string[0];
                        long id = e.InstanceId & 0xFFFF;
                        string text;
                        try { text = e.Message; } catch (Exception) { text = string.Join("; ", s); }
                        var j = J.O("time", e.TimeGenerated.ToString("yyyy-MM-dd HH:mm:ss"), "log", name, "source", src, "id", id, "text", text.Trim());
                        foreach (var f in CrashInfo.EventFields(src, id, s)) j[f.Key] = f.Value;
                        object exe;
                        bool hit = j.TryGetValue("exe", out exe) ? CrashInfo.IsExe((string)exe, want)
                            : want == null || text.IndexOf(CrashInfo.Stem(want), StringComparison.OrdinalIgnoreCase) >= 0;
                        if (hit) l.Add(j);
                    }
                    l.Reverse();
                    res.AddRange(l);
                }
            }
            catch (Exception e) { notes.Add("Ereignisprotokoll " + name + ": " + e.Message); }   // cleared or damaged: show the rest
        }

        static string WatsonPath(string value, string file)
        {
            string p = Reg.Get("HKLM", Watson, value) as string;
            p = string.IsNullOrEmpty(p) ? Path.Combine(Common.FolderPath(0x23), "Microsoft\\Dr Watson") : Environment.ExpandEnvironmentVariables(p);
            return value == "CrashDumpFile" && p.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase) ? p : Path.Combine(p, file);
        }

        static string LogPath() { return WatsonPath("LogFilePath", "drwtsn32.log"); }

        static string ReadEnd(string path)
        {
            using (var f = FilesOps.OpenRead(path))
            {
                var head = new byte[2];
                bool wide = f.Read(head, 0, 2) == 2 && head[0] == 0xFF && head[1] == 0xFE;
                f.Seek(Math.Max(0, f.Length - LogCap) & ~1L, SeekOrigin.Begin);
                var d = FilesOps.ReadAll(f);
                return (wide ? Encoding.Unicode : Encoding.Default).GetString(d);
            }
        }

        /// <summary>There is one dump file, every crash overwrites it: it belongs to the newest crash in the log if the times fit.</summary>
        static J Dump(List<WatsonCrash> all, DateTime since, string want)
        {
            var f = new FileInfo(WatsonPath("CrashDumpFile", "user.dmp"));
            if (!f.Exists || f.LastWriteTime < since) return null;
            var last = all.Count > 0 ? all[all.Count - 1] : null;
            if (last != null && Math.Abs((f.LastWriteTime - last.When).TotalSeconds) > 120) last = null;
            if (!string.IsNullOrEmpty(want) && (last == null || !CrashInfo.IsExe(last.Exe, want))) return null;
            return J.O("path", f.FullName, "size", f.Length, "time", f.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"),
                "exe", last == null ? null : last.Exe, "pid", last == null ? null : (object)last.Pid);
        }

        static J Imports(string exe, string cwd, List<object> notes)
        {
            if (exe == null) return null;
            if (!File.Exists(exe)) { notes.Add("Importe nicht geprüft, keine Datei: " + exe); return null; }
            string root = Common.SysRoot(), sys = Path.Combine(root, "system32"), own = Path.GetDirectoryName(exe);
            var known = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var v in Reg.Vals("HKLM", @"SYSTEM\CurrentControlSet\Control\Session Manager\KnownDLLs").Values)
                if (v is string) known[(string)v] = true;
            // the order of XP SP2 and later (SafeDllSearchMode)
            var dirs = new List<string> { own, sys, Path.Combine(root, "system"), root };
            if (!string.IsNullOrEmpty(cwd)) dirs.Add(cwd);
            foreach (var p in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                if (p.Trim().Length > 0) dirs.Add(Environment.ExpandEnvironmentVariables(p.Trim().Trim('"')));
            string[] sxs = Directory.Exists(Path.Combine(root, "WinSxS")) ? Directory.GetDirectories(Path.Combine(root, "WinSxS")) : new string[0];
            Array.Sort(sxs, StringComparer.OrdinalIgnoreCase);

            Func<string, string, string> shared = (assembly, dll) =>
            {
                for (int i = sxs.Length - 1; i >= 0; i--)   // highest version first
                    if (Path.GetFileName(sxs[i]).StartsWith("x86_" + assembly + "_", StringComparison.OrdinalIgnoreCase))
                    {
                        string s = Join(sxs[i], dll);
                        if (s != null) return s;
                    }
                return null;
            };
            ImportCheck.Finder find = (dll, assemblies) =>
            {
                if (dll.IndexOf('.') < 0) dll += ".dll";
                foreach (var a in assemblies)
                {
                    string s = Join(Path.Combine(own, a), dll) ?? shared(a, dll);
                    if (s != null) return s;
                }
                if (known.ContainsKey(dll)) return Join(sys, dll);
                foreach (var d in dirs) { string p = Join(d, dll); if (p != null) return p; }
                // XP hands this one out without a manifest too (checked with tests/crash gdip.exe)
                return dll.Equals("gdiplus.dll", StringComparison.OrdinalIgnoreCase) ? shared("Microsoft.Windows.GdiPlus", dll) : null;
            };
            return new ImportCheck(find, p => { using (var f = FilesOps.OpenRead(p)) return FilesOps.ReadAll(f); }).Run(exe);
        }

        static string Join(string dir, string file)
        {
            try { string p = Path.Combine(dir, file); return File.Exists(p) ? p : null; }
            catch (ArgumentException) { return null; }   // junk in PATH or in a packed import table
        }

        // ---------- setup, undo ----------

        sealed class Val
        {
            public string Key, Name;
            public int Type;
            public byte[] Data;   // null: the value does not exist

            public J ToJ() { return J.O("key", Key, "name", Name, "type", (long)Type, "data", Data == null ? null : Convert.ToBase64String(Data)); }
            public static Val FromJ(J o)
            {
                var r = new Req(o);
                return new Val { Key = r.Need("key"), Name = r.Need("name"), Type = (int)r.Int("type"), Data = r.Has("data") ? Convert.FromBase64String(r.Need("data")) : null };
            }
            public bool Same(Val o)
            {
                return Data == null ? o.Data == null : o.Data != null && Type == o.Type && Convert.ToBase64String(Data) == Convert.ToBase64String(o.Data);
            }
        }

        static Val Text(string key, string name, int type, string s) { return new Val { Key = key, Name = name, Type = type, Data = Encoding.Unicode.GetBytes(s + "\0") }; }
        static Val Num(string name, int n) { return new Val { Key = Watson, Name = name, Type = 4, Data = BitConverter.GetBytes(n) }; }

        static List<Val> Wanted()
        {
            return new List<Val> {
                Text(AeDebug, "Debugger", 1, "drwtsn32 -p %ld -e %ld -g"),
                Text(AeDebug, "Auto", 1, "1"),                                     // no "OK to terminate, Cancel to debug" box
                Text(Watson, "CrashDumpFile", 2, Path.Combine(DumpDir, "user.dmp")),
                Text(Watson, "LogFilePath", 2, DumpDir),
                Num("CreateCrashDump", 1), Num("AppendToLogFile", 1), Num("VisualNotification", 0),
                Num("MaximumCrashes", 100000),   // after that many Dr. Watson writes no more events, the default is 10
            };
        }

        static Val Read(Val v)
        {
            var r = new Val { Key = v.Key, Name = v.Name };
            using (var k = Reg.Open(Reg.HKLM, v.Key))
            {
                int len = 0;
                if (k == null) return r;
                int rc = RegQueryValueExW(k.H, v.Name, IntPtr.Zero, out r.Type, null, ref len);
                if (rc == 2) { r.Type = 0; return r; }
                var d = new byte[len];
                if (rc == 0) rc = RegQueryValueExW(k.H, v.Name, IntPtr.Zero, out r.Type, d, ref len);
                if (rc != 0) throw new OpError("OSError", v.Key + "\\" + v.Name + ": Fehler " + rc);
                r.Data = d;
            }
            return r;
        }

        static void Write(Val v)
        {
            UIntPtr h;
            int disp;
            int rc = RegCreateKeyExW(Reg.HKLM, v.Key, 0, null, 0, 0x2001F, IntPtr.Zero, out h, out disp);
            if (rc != 0) throw new OpError("OSError", v.Key + ": Fehler " + rc + " (Administratorrechte?)") { Code = rc == 5 ? ErrorCode.Refused : null };
            try
            {
                rc = v.Data == null ? RegDeleteValueW(h, v.Name) : RegSetValueExW(h, v.Name, 0, v.Type, v.Data, v.Data.Length);
                if (rc != 0 && !(v.Data == null && rc == 2)) throw new OpError("OSError", v.Key + "\\" + v.Name + ": Fehler " + rc);
            }
            finally { RegCloseKey(h); }
            if (!Read(v).Same(v)) throw new OpError("OSError", v.Key + "\\" + v.Name + " steht nach dem Schreiben anders da");
        }

        static J Setup()
        {
            var want = Wanted();
            Directory.CreateDirectory(DumpDir);
            Directory.CreateDirectory(Path.GetDirectoryName(BackupPath));
            bool first = !File.Exists(BackupPath);
            if (first)   // a second setup must not take our own values for the old ones
            {
                string tmp = BackupPath + ".tmp";
                File.WriteAllText(tmp, Json.Dump(J.O("values", want.ConvertAll(v => (object)Read(v).ToJ()))), new UTF8Encoding(false));
                File.Move(tmp, BackupPath);
            }
            try { foreach (var v in want) Write(v); }
            catch (Exception)
            {
                if (first) Undo();
                throw;
            }
            return J.Ok("dumps", DumpDir, "backup", BackupPath, "first", first);
        }

        static J Undo()
        {
            if (!File.Exists(BackupPath)) return J.Err("nichts zurückzusetzen, crash --setup ist nicht aktiv", ErrorCode.NotFound);
            var old = new List<Val>();
            foreach (var o in (List<object>)((J)Json.Parse(File.ReadAllText(BackupPath, Encoding.UTF8)))["values"]) old.Add(Val.FromJ((J)o));
            foreach (var v in old) Write(v);   // checks each one, the backup stays if one fails
            File.Delete(BackupPath);
            return J.Ok("restored", (long)old.Count, "dumps", DumpDir);
        }
    }
}
