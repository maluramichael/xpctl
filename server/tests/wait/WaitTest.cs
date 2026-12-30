using System;
using System.Collections.Generic;
using XpServer;

/// <summary>
/// Every condition of Core/Wait.cs and the time-out, against a stub with its own clock (no real waiting).
/// Exit 0 = all good.
/// </summary>
static class WaitTest
{
    /// <summary>The machine as a function of time: each member gets the milliseconds since the start.</summary>
    class Stub : IWaitProbe
    {
        public long T;
        public int Looks;
        public Func<long, string[]> Win = t => new string[0];           // "title|exe"
        public Func<long, string[]> Procs = t => new string[0];         // "name:pid"
        public Func<long, long[]> FileAt = t => null;                   // size, mtime
        public Func<long, string[]> LogAt = t => null;
        public Func<long, long> FpsAt = t => -1;
        public readonly List<long> Watched = new List<long>();

        public long Now() { return T; }
        public void Sleep(int ms) { T += ms; Looks++; }
        public List<J> Windows()
        {
            var r = new List<J>();
            foreach (var s in Win(T)) { var p = s.Split('|'); r.Add(J.O("hwnd", 0x1a2bL, "text", p[0], "exe", p[1], "pid", 7L)); }
            return r;
        }
        public List<J> Processes()
        {
            var r = new List<J>();
            foreach (var s in Procs(T)) { var p = s.Split(':'); r.Add(J.O("name", p[0], "pid", long.Parse(p[1]))); }
            return r;
        }
        public void Watch(long pid) { Watched.Add(pid); }
        public long? ExitCode(long pid) { return Watched.Contains(pid) ? 3 : (long?)null; }
        public bool JobExited(string id, out long? code)
        {
            if (id != "j3") throw new OpError("no job " + id);
            code = T < 1000 ? (long?)null : 3;
            return T >= 1000;
        }
        public bool File(string path, out long size, out long mtime)
        {
            var f = FileAt(T);
            size = f == null ? 0 : f[0]; mtime = f == null ? 0 : f[1];
            return f != null;
        }
        public List<string> Log(string path, out long firstNo) { firstNo = 1; var l = LogAt(T); return l == null ? null : new List<string>(l); }
        public J Fps() { long f = FpsAt(T); return f < 0 ? null : J.O("fps", f, "game", "g.exe", "api", "D3D9", "pid", 7L); }
    }

    static int _fails;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "ok    " : "FAILED") + "  " + what);
        if (!ok) _fails++;
    }

    static J Run(Stub s, params object[] req) { return new Waiter(s, new Req(J.O(req))).Run(); }

    static void Met(Stub s, long at, string seen, string what, params object[] req)
    {
        var r = Run(s, req);
        string got = Json.Dump(r.ContainsKey("seen") ? r["seen"] : null);
        bool ok = (bool)r["met"] && s.T == at && got == seen;
        Check(ok, what + (ok ? "" : ": at " + s.T + " " + Json.Dump(r)));
    }

    static void TimedOut(Stub s, string last, string what, params object[] req)
    {
        var r = Run(s, req);
        string got = r.ContainsKey("last") ? Json.Dump(r["last"]) : "";
        bool ok = (bool)r["ok"] && !(bool)r["met"] && got.Contains(last);
        Check(ok, what + (ok ? "" : ": " + Json.Dump(r)));
    }

    static void Refused(string what, params object[] req)
    {
        try { Run(new Stub(), req); Check(false, what); }
        catch (OpError) { Check(true, what); }
        catch (ArgumentException) { Check(true, what); }
    }

    static int Main()
    {
        const string Setup = "{\"hwnd\": 6699, \"text\": \"My Setup\", \"exe\": \"inst.exe\", \"pid\": 7}";
        Func<long, string[]> later = t => t < 1000 ? new[] { "Desktop|explorer.exe" } : new[] { "Desktop|explorer.exe", "My Setup|inst.exe" };
        Met(new Stub { Win = later }, 1000, Setup, "window: by title, at the first look that has it", "window", "setup", "timeout", 120L);
        Met(new Stub { Win = later }, 1000, Setup, "window: by exe", "window", "^inst", "timeout", 120L);
        TimedOut(new Stub { Win = later }, "Desktop | My Setup", "window: time-out names the open windows", "window", "nope", "timeout", 5L);
        Met(new Stub { Win = t => t < 750 ? new[] { "My Setup|inst.exe" } : new string[0] }, 750, "{}", "no_window: gone", "no_window", "setup");
        TimedOut(new Stub { Win = t => new[] { "My Setup|inst.exe" } }, "My Setup", "no_window: time-out", "no_window", "setup", "timeout", 1L);

        Func<long, string[]> game = t => t < 500 ? new string[0] : t < 2000 ? new[] { "Game.exe:42" } : new string[0];
        Met(new Stub { Procs = game }, 500, "{\"name\": \"Game.exe\", \"pid\": 42}", "process: name without .exe and case", "process", "game");
        TimedOut(new Stub { Procs = t => new[] { "Game2.exe:42" } }, "game", "process: only the whole name, time-out", "process", "game", "timeout", 1L);

        const string Gone = "{\"name\": \"Game.exe\", \"pid\": 42, \"was_running\": true, \"exit\": 3}";
        Met(new Stub { T = 500, Procs = game }, 2000, Gone, "exit: by name, with exit code", "exit", "game.exe");
        Met(new Stub { T = 500, Procs = game }, 2000, Gone, "exit: by pid (as number)", "exit", 42L);
        Met(new Stub { Procs = t => new[] { t < 1000 ? "Game.exe:42" : "other.exe:42" } }, 1000, Gone, "exit: pid reused by another program", "exit", "42");
        Met(new Stub(), 0, "{\"name\": \"game\", \"pid\": null, \"was_running\": false, \"exit\": null}", "exit: was not running, says so", "exit", "game");
        TimedOut(new Stub { Procs = t => new[] { "Game.exe:42" } }, "Game.exe 42", "exit: time-out", "exit", "game", "timeout", 1L);

        Met(new Stub(), 1000, "{\"name\": \"j3\", \"pid\": null, \"was_running\": true, \"exit\": 3}", "exit: job id from start", "exit", "j3");
        TimedOut(new Stub(), "Job j3", "exit: job still running, time-out", "exit", "j3", "timeout", 0.5);
        Refused("exit: unknown job is an error", "exit", "j9");

        // the file appears at 500, grows until 1500 and then stays
        Func<long, long[]> file = t => t < 500 ? null : new[] { Math.Min(t, 1500), 1L };
        Met(new Stub { FileAt = file }, 500, "{\"path\": \"a.bmp\", \"size\": 500}", "file: exists", "file", "a.bmp");
        Met(new Stub { FileAt = file }, 3500, "{\"path\": \"a.bmp\", \"size\": 1500}", "file: unchanged for 2 s", "file", "a.bmp", "stable", 2L);
        TimedOut(new Stub { FileAt = t => new[] { t, 1L } }, "Bytes", "file: keeps growing, time-out", "file", "a.bmp", "stable", 1L, "timeout", 5L);
        TimedOut(new Stub { FileAt = t => new[] { 9L, t } }, "Bytes", "file: rewritten in the same size counts as a change", "file", "a.bmp", "stable", 1L, "timeout", 5L);
        TimedOut(new Stub(), "a.bmp", "file: missing, time-out", "file", "a.bmp", "timeout", 1L);

        Func<long, string[]> log = t => t < 250 ? null : t < 1250 ? new[] { "start" } : new[] { "start", "Level 13 loaded" };
        const string Line = "{\"line\": \"Level 13 loaded\", \"line_no\": 2}";
        Met(new Stub { LogAt = log }, 1250, Line, "log: part of a line, file appears later", "log", "g.log", "grep", "level 13");
        Met(new Stub { LogAt = log }, 1250, Line, "log: /regex/", "log", "g.log", "grep", "/^level \\d+ loaded$/");
        TimedOut(new Stub { LogAt = log }, "Level 13 loaded", "log: time-out names the last line", "log", "g.log", "grep", "error", "timeout", 3L);

        Met(new Stub { FpsAt = t => t < 500 ? -1 : t / 25 }, 1750, "{\"fps\": 70, \"game\": \"g.exe\", \"api\": \"D3D9\", \"pid\": 7}",
            "fps_above", "fps_above", 60L);
        TimedOut(new Stub { FpsAt = t => 60 }, "60 FPS", "fps_above: 60 is not above 60, time-out", "fps_above", 60L, "timeout", 1L);

        var two = Run(new Stub { T = 500, Procs = game }, "file", "a.bmp", "exit", "game");
        Check((string)two["condition"] == "exit", "two conditions: the first one that holds wins");
        var tie = Run(new Stub { T = 500, Procs = game, FileAt = t => t < 2000 ? null : new[] { 1L, 1L } }, "exit", "game", "file", "a.bmp");
        Check((string)tie["condition"] == "file", "two conditions at once: exit comes last");

        var s1 = new Stub();
        Run(s1, "process", "x", "timeout", 1.1);
        Check(s1.T == 1100 && s1.Looks == 5, "four looks a second, the last one exactly at the time-out");
        var s0 = new Stub();
        Run(s0, "process", "x", "timeout", 0L);
        Check(s0.T == 0 && s0.Looks == 0, "timeout 0: one look");
        var d = new Stub();
        Run(d, "process", "x");
        Check(d.T == 60000, "default time-out 60 s");

        Refused("no condition is an error", "timeout", 1L);
        Refused("log without grep is an error", "log", "g.log");
        Refused("broken regex is an error", "window", "(");

        Console.WriteLine(_fails == 0 ? "all good" : _fails + " failed");
        return _fails == 0 ? 0 : 1;
    }
}
