using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace XpServer
{
    /// <summary>wait: answers once, as soon as a window, process, file, log line or frame rate is there (v31).</summary>
    public static class WaitOps
    {
        [Op("wait")]
        static J Wait(Conn c, Req r)
        {
            using (var probe = new WaitProbe(c.Sock)) return new Waiter(probe, r).Run();
        }
    }

    /// <summary>The real machine behind Core/Wait.cs. Starts no child process: it runs four times a second beside a game.</summary>
    sealed class WaitProbe : IWaitProbe, IDisposable
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PROCESSENTRY32W
        {
            public uint dwSize, cntUsage, th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID, cntThreads, th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
        }

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr snap, ref PROCESSENTRY32W e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr snap, ref PROCESSENTRY32W e);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out uint code);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        const long LogCap = 4L * 1024 * 1024;   // like cat

        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly Socket _client;
        /// <summary>Open handles: the exit code stays readable and Windows does not reuse the pid.</summary>
        readonly Dictionary<long, IntPtr> _handles = new Dictionary<long, IntPtr>();
        long _logSize = -1, _logFirst;
        List<string> _log;

        public WaitProbe(Socket client) { _client = client; }

        public void Dispose() { foreach (var h in _handles.Values) if (h != IntPtr.Zero) CloseHandle(h); }

        public long Now() { return _clock.ElapsedMilliseconds; }

        public void Sleep(int ms)
        {
            Thread.Sleep(ms);
            // client gone (Ctrl+C): do not go on waiting for nobody
            if (_client.Poll(0, SelectMode.SelectRead) && _client.Available == 0) throw new EndOfConnection();
        }

        public List<J> Windows() { return UiOps.TitledWindows(); }

        public List<J> Processes()
        {
            var r = new List<J>();
            IntPtr snap = CreateToolhelp32Snapshot(2, 0);
            if (snap == new IntPtr(-1)) throw new OpError("OSError", "Prozessliste: Fehler " + Marshal.GetLastWin32Error());
            try
            {
                var e = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32W)) };
                for (bool ok = Process32FirstW(snap, ref e); ok; ok = Process32NextW(snap, ref e))
                    // no threads: already ended, only a handle (ours, for example) keeps it in the list
                    if (e.cntThreads > 0) r.Add(J.O("name", e.szExeFile, "pid", (long)e.th32ProcessID));
            }
            finally { CloseHandle(snap); }
            return r;
        }

        public void Watch(long pid)
        {
            if (!_handles.ContainsKey(pid)) _handles[pid] = OpenProcess(0x00100400, false, (uint)pid);   // SYNCHRONIZE | QUERY_INFORMATION
        }

        public long? ExitCode(long pid)
        {
            IntPtr h;
            uint code;
            if (!_handles.TryGetValue(pid, out h) || h == IntPtr.Zero) return null;
            if (WaitForSingleObject(h, 1000) != 0 || !GetExitCodeProcess(h, out code)) return null;
            return (int)code;   // signed like `run`: a crash is -1073741819, not 3221225477
        }

        public bool JobExited(string id, out long? code) { return Jobs.Exited(id, out code); }

        public bool File(string path, out long size, out long mtime)
        {
            size = mtime = 0;
            var f = new FileInfo(path);
            if (!f.Exists) return false;
            size = f.Length;
            mtime = f.LastWriteTimeUtc.Ticks;
            return true;
        }

        public List<string> Log(string path, out long firstNo)
        {
            firstNo = 0;
            try
            {
                using (var f = FilesOps.OpenRead(path))
                {
                    if (f.Length != _logSize)
                    {
                        long size = f.Length;
                        if (size > LogCap) f.Seek(size - LogCap, SeekOrigin.Begin);
                        _log = FilesOps.SplitLines(FilesOps.Decode(FilesOps.ReadAll(f)));
                        _logFirst = size > LogCap ? 0 : 1;
                        _logSize = size;
                    }
                }
            }
            catch (IOException) { _logSize = -1; return null; }
            catch (UnauthorizedAccessException) { _logSize = -1; return null; }
            firstNo = _logFirst;
            return _log;
        }

        public J Fps()
        {
            var l = XpServer.Fps.Current();
            return l == null ? null : J.O("fps", (long)l.Fps, "game", l.Exe, "api", l.Api, "pid", (long)l.Pid);
        }
    }
}
