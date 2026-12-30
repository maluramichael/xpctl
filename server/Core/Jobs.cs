using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace XpServer
{
    /// <summary>Programs started with the op start: each one in its own Windows job object, output in files, exit code kept.
    /// A server restart finds them again through job.json and the name of the job object. The program itself holds a handle
    /// to its job object, so the name also survives a crash of the server.</summary>
    public static class Jobs
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct STARTUPINFO
        {
            public int cb; public string lpReserved, lpDesktop, lpTitle;
            public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
            public short wShowWindow, cbReserved2;
            public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int pid, tid; }
        [StructLayout(LayoutKind.Sequential)]
        struct SECURITY_ATTRIBUTES { public int nLength; public IntPtr sd; public int bInheritHandle; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateProcessW(string app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env,
            string cwd, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateFileW(string name, uint access, uint share, ref SECURITY_ATTRIBUTES sa, uint disp, uint flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateJobObjectW(IntPtr sa, string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr OpenJobObjectW(uint access, bool inherit, string name);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr proc);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool TerminateJobObject(IntPtr job, uint code);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool QueryInformationJobObject(IntPtr job, int cls, IntPtr buf, int len, IntPtr ret);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DuplicateHandle(IntPtr srcProc, IntPtr src, IntPtr dstProc, out IntPtr dst, uint access, bool inherit, uint opt);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool TerminateProcess(IntPtr h, uint code);
        [DllImport("kernel32.dll")] static extern uint ResumeThread(IntPtr h);
        [DllImport("kernel32.dll")] static extern int WaitForSingleObject(IntPtr h, int ms);
        [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out uint code);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        const uint CREATE_SUSPENDED = 4, CREATE_NO_WINDOW = 0x08000000, CREATE_DEFAULT_ERROR_MODE = 0x04000000;
        const uint JOB_ALL_ACCESS = 0x1F001F, JOB_QUERY = 4;
        const uint PROCESS_WATCH = 0x00100000 | 0x0400;   // SYNCHRONIZE | PROCESS_QUERY_INFORMATION
        static readonly IntPtr Invalid = new IntPtr(-1);

        sealed class Entry
        {
            public JobState S;
            public IntPtr Job;    // Zero: job object gone, no process of it is left
            public IntPtr Proc;   // Zero: ended, exit code already in S
            public bool GaveUp;   // EndExpired could not end it, do not try every two seconds
        }

        static readonly object Lock = new object();
        static readonly Dictionary<string, Entry> All = new Dictionary<string, Entry>();
        static JobStore _store;

        public static bool IsId(string s) { return JobStore.IsId(s); }

        /// <summary>At server start, while the old version still runs after an update: take over all known jobs.</summary>
        public static void Load(string root)
        {
            lock (Lock)
            {
                _store = new JobStore(root);
                foreach (var id in _store.Ids())
                {
                    var s = _store.Load(id);
                    if (s == null) continue;
                    var e = new Entry { S = s, Job = OpenJobObjectW(JOB_ALL_ACCESS, false, s.Name) };
                    All[id] = e;
                    if (s.Ended != 0) continue;
                    IntPtr h = OpenProcess(PROCESS_WATCH, false, (int)s.Pid);
                    long created, exited, k, u;
                    if (h != IntPtr.Zero && GetProcessTimes(h, out created, out exited, out k, out u) && created == s.Created)
                    {
                        e.Proc = h;
                        Watch(e);
                        continue;
                    }
                    if (h != IntPtr.Zero) CloseHandle(h);
                    s.Ended = DateTime.Now.ToFileTime();   // ended while no server was watching
                    TrySave(s);
                }
            }
        }

        static void TrySave(JobState s)
        {
            try { _store.Save(s); } catch (Exception e) { Log.Write("job.json von " + s.Id + " nicht geschrieben: " + e.Message, LogKind.Error); }
        }

        static void Watch(Entry e)
        {
            IntPtr mine;   // own handle: Refresh closes e.Proc as soon as somebody asks
            if (!DuplicateHandle(GetCurrentProcess(), e.Proc, GetCurrentProcess(), out mine, 0, false, 2)) return;
            new Thread(() =>
            {
                WaitForSingleObject(mine, -1);
                CloseHandle(mine);
                lock (Lock) Refresh(e);
            }, 64 * 1024) { IsBackground = true, Name = "job " + e.S.Id }.Start();
        }

        /// <summary>Records the end of the program. Call with Lock held.</summary>
        static void Refresh(Entry e)
        {
            if (e.Proc == IntPtr.Zero || WaitForSingleObject(e.Proc, 0) != 0) return;
            uint code;
            long created, exited, k, u;
            if (GetExitCodeProcess(e.Proc, out code)) e.S.Exit = (int)code;   // signed like run and wait: a crash is -1073741819
            e.S.Ended = GetProcessTimes(e.Proc, out created, out exited, out k, out u) && exited != 0 ? exited : DateTime.Now.ToFileTime();
            CloseHandle(e.Proc);
            e.Proc = IntPtr.Zero;
            TrySave(e.S);
        }

        static Entry Find(string id)
        {
            Entry e;
            if (!All.TryGetValue(id ?? "", out e)) throw new OpError("kein Job " + id + " (job --list zeigt alle)") { Code = ErrorCode.NotFound };
            Refresh(e);
            return e;
        }

        /// <summary>Pids still alive in the job object, children included.</summary>
        static List<int> Pids(Entry e)
        {
            var l = new List<int>();
            if (e.Job == IntPtr.Zero) return l;
            const int max = 1000;
            int len = 8 + max * IntPtr.Size;
            IntPtr buf = Marshal.AllocHGlobal(len);
            try
            {
                if (!QueryInformationJobObject(e.Job, 3, buf, len, IntPtr.Zero)) throw new Win32Exception();   // JobObjectBasicProcessIdList
                int n = Marshal.ReadInt32(buf, 4);
                for (int i = 0; i < n; i++) l.Add((int)Marshal.ReadIntPtr(buf, 8 + i * IntPtr.Size));
            }
            finally { Marshal.FreeHGlobal(buf); }
            return l;
        }

        static IntPtr OpenInheritable(string path, uint access, uint disposition)
        {
            var sa = new SECURITY_ATTRIBUTES { bInheritHandle = 1 };
            sa.nLength = Marshal.SizeOf(sa);
            IntPtr h = CreateFileW(path, access, 7, ref sa, disposition, 0x80, IntPtr.Zero);
            if (h == Invalid) throw new OpError("OSError", path + ": " + new Win32Exception().Message);
            return h;
        }

        public static J Start(string exe, List<string> args, string cwd, long limit)
        {
            bool isPath = exe.IndexOfAny(new[] { '\\', '/', ':' }) >= 0;
            if (isPath)
            {
                exe = Path.GetFullPath(exe);
                if (!File.Exists(exe)) return J.Err("keine Datei: " + exe, ErrorCode.NotFound);
                if (string.IsNullOrEmpty(cwd)) cwd = Path.GetDirectoryName(exe);
            }
            if (!string.IsNullOrEmpty(cwd) && !Directory.Exists(cwd)) return J.Err("Ordner fehlt: " + cwd, ErrorCode.NotFound);
            lock (Lock)
            {
                Prune();
                string id = _store.NewId();
                var opened = new List<IntPtr>();
                IntPtr job = IntPtr.Zero;
                bool ok = false;
                try
                {
                    var s = new JobState { Id = id, Name = "xpctl-job-" + Guid.NewGuid().ToString("N"), Exe = exe, Args = args, Cwd = cwd, Limit = limit };
                    var si = new STARTUPINFO { dwFlags = 0x100 };   // STARTF_USESTDHANDLES
                    si.cb = Marshal.SizeOf(si);
                    // FILE_APPEND_DATA | SYNCHRONIZE: two writers never overwrite each other
                    opened.Add(si.hStdInput = OpenInheritable("NUL", 0x80000000, 3));
                    opened.Add(si.hStdOutput = OpenInheritable(_store.File_(id, "stdout.txt"), 0x00100004, 2));
                    opened.Add(si.hStdError = OpenInheritable(_store.File_(id, "stderr.txt"), 0x00100004, 2));
                    job = CreateJobObjectW(IntPtr.Zero, s.Name);
                    if (job == IntPtr.Zero) throw new OpError("OSError", "CreateJobObject: " + new Win32Exception().Message);
                    PROCESS_INFORMATION pi;
                    if (!CreateProcessW(isPath ? exe : null, new StringBuilder(JobStore.CommandLine(exe, args)), IntPtr.Zero, IntPtr.Zero, true,
                            CREATE_SUSPENDED | CREATE_NO_WINDOW | CREATE_DEFAULT_ERROR_MODE, IntPtr.Zero, string.IsNullOrEmpty(cwd) ? null : cwd, ref si, out pi))
                        throw new OpError("OSError", exe + ": " + new Win32Exception().Message);
                    opened.Add(pi.hThread);
                    if (!AssignProcessToJobObject(job, pi.hProcess))
                    {
                        string why = new Win32Exception().Message;
                        TerminateProcess(pi.hProcess, 1);
                        CloseHandle(pi.hProcess);
                        throw new OpError("OSError", "AssignProcessToJobObject: " + why + " (läuft xpserver selbst in einem Job?)");
                    }
                    IntPtr inChild;
                    DuplicateHandle(GetCurrentProcess(), job, pi.hProcess, out inChild, JOB_QUERY, false, 0);
                    long created, exited, k, u;
                    GetProcessTimes(pi.hProcess, out created, out exited, out k, out u);
                    s.Pid = pi.pid;
                    s.Created = created;
                    var e = new Entry { S = s, Job = job, Proc = pi.hProcess };
                    All[id] = e;
                    TrySave(s);
                    ok = true;
                    ResumeThread(pi.hThread);
                    Watch(e);
                    return J.Ok("id", id, "pid", s.Pid, "exe", exe, "dir", _store.Dir(id));
                }
                finally
                {
                    foreach (var h in opened) CloseHandle(h);
                    if (!ok)
                    {
                        if (job != IntPtr.Zero) CloseHandle(job);
                        try { Directory.Delete(_store.Dir(id), true); } catch { }
                    }
                }
            }
        }

        static void Prune()
        {
            foreach (var id in JobStore.Surplus(_store.Ids(), Busy, JobStore.Keep - 1))
            {
                Entry e;
                if (All.TryGetValue(id, out e) && e.Job != IntPtr.Zero) CloseHandle(e.Job);
                All.Remove(id);
                try { Directory.Delete(_store.Dir(id), true); } catch { }
            }
        }

        static bool Busy(string id)
        {
            Entry e;
            if (!All.TryGetValue(id, out e)) return false;
            Refresh(e);
            return e.S.Ended == 0 || Pids(e).Count > 0;
        }

        /// <summary>Has the started program ended? code is null if the exit code was lost. OpError for an unknown id.</summary>
        public static bool Exited(string id, out long? code)
        {
            lock (Lock)
            {
                var s = Find(id).S;
                code = s.Exit;
                return s.Ended != 0;
            }
        }

        static J Row(Entry e)
        {
            var s = e.S;
            var procs = new List<object>();
            foreach (int pid in Pids(e))
            {
                string name = "?";
                try { using (var p = Process.GetProcessById(pid)) name = p.ProcessName + ".exe"; } catch { }
                procs.Add(J.O("pid", (long)pid, "name", name));
            }
            long end = s.Ended != 0 ? s.Ended : DateTime.Now.ToFileTime();
            return J.Ok("id", s.Id, "state", s.State, "exit", s.Exit == null ? null : (object)s.Exit.Value, "pid", s.Pid,
                "exe", s.Exe, "args", s.Args.ConvertAll(x => (object)x), "cwd", s.Cwd,
                "started", DateTime.FromFileTime(s.Created).ToString("yyyy-MM-dd HH:mm:ss"),
                "seconds", Math.Round(Math.Max(0, end - s.Created) / 1e7, 1), "procs", procs,
                "limit", s.Limit, "expired", s.Expired);
        }

        public static J List()
        {
            lock (Lock)
            {
                var l = new List<object>();
                foreach (var id in _store.Ids())
                {
                    Entry e;
                    if (All.TryGetValue(id, out e)) { Refresh(e); l.Add(Row(e)); }
                }
                return J.Ok("jobs", l);
            }
        }

        public static J Show(string id, int tail)
        {
            J r;
            lock (Lock) r = Row(Find(id));
            r["dir"] = _store.Dir(id);
            foreach (var n in new[] { "stdout", "stderr" })
            {
                string path = _store.File_(id, n + ".txt");
                long size;
                var lines = JobStore.Tail(path, tail, Proc.Oem, out size);
                r[n] = J.O("path", path, "size", size, "lines", lines.ConvertAll(x => (object)x));
            }
            return r;
        }

        /// <summary>Ends every job whose limit is over, its children too, also when the client that started it is long gone.</summary>
        public static void EndExpired()
        {
            var due = new List<string>();
            lock (Lock)
            {
                long now = DateTime.Now.ToFileTime();
                foreach (var kv in All)
                {
                    var s = kv.Value.S;
                    if (s.Deadline == 0 || now < s.Deadline || kv.Value.GaveUp) continue;
                    Refresh(kv.Value);
                    if (s.Ended == 0) s.Expired = true;
                    else if (Pids(kv.Value).Count == 0) continue;
                    due.Add(kv.Key);
                }
            }
            foreach (var id in due)
            {
                Log.Write("Job " + id + ": Zeitlimit vorbei, wird beendet", LogKind.System);
                try { Kill(id); }
                catch (Exception e)
                {
                    Log.Write("Job " + id + " nicht beendet: " + e.Message, LogKind.Error);
                    lock (Lock) { Entry x; if (All.TryGetValue(id, out x)) x.GaveUp = true; }
                }
            }
        }

        /// <summary>Ends every process of the job object and waits until none is left (at most 10 s).</summary>
        public static void Kill(string id)
        {
            Entry e;
            lock (Lock)
            {
                e = Find(id);
                if (e.S.Ended == 0)
                {
                    if (e.Job == IntPtr.Zero) throw new OpError("Job-Objekt von " + id + " ist weg, Prozess läuft noch: kill " + e.S.Pid + " --tree");
                    e.S.Killed = true;
                }
                if (e.Job == IntPtr.Zero) return;
                if (!TerminateJobObject(e.Job, 1)) throw new OpError("OSError", "TerminateJobObject: " + new Win32Exception().Message);
            }
            for (int i = 0; i < 100; i++)
            {
                lock (Lock)
                {
                    Refresh(e);
                    if (e.S.Ended != 0 && Pids(e).Count == 0) return;
                }
                Thread.Sleep(100);
            }
            throw new OpError("nicht alle Prozesse von " + id + " beendet (hängt evtl. im Kernel-I/O)") { Code = ErrorCode.Timeout };
        }
    }
}
