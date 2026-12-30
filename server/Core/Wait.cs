using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace XpServer
{
    /// <summary>What `wait` looks at. The real one is WaitProbe in Ops/Wait.cs, the test (server/tests/wait) has a stub.</summary>
    public interface IWaitProbe
    {
        /// <summary>Milliseconds since the wait began.</summary>
        long Now();
        void Sleep(int ms);
        /// <summary>Visible top-level windows with a title: hwnd, text, exe, pid.</summary>
        List<J> Windows();
        /// <summary>Running processes: name, pid.</summary>
        List<J> Processes();
        /// <summary>Remember this running process, so that ExitCode still knows it when it is gone.</summary>
        void Watch(long pid);
        /// <summary>Exit code of a watched process that is gone now, null if unknown.</summary>
        long? ExitCode(long pid);
        /// <summary>Has the program of this job (op start) ended? Error for an unknown job.</summary>
        bool JobExited(string id, out long? code);
        bool File(string path, out long size, out long mtime);
        /// <summary>Lines of a text file, null while it is missing or not readable. firstNo: number of the first line,
        /// 0 if unknown because only the end of a big file was read.</summary>
        List<string> Log(string path, out long firstNo);
        /// <summary>The game that is being measured (fps, game, api), null if none.</summary>
        J Fps();
    }

    /// <summary>Blocks until one of the requested conditions holds. The first one that holds wins.</summary>
    public class Waiter
    {
        public const int StepMs = 250;

        /// <summary>One look: what was seen if the condition holds, otherwise null and a short text in last.</summary>
        delegate J Check(out string last);

        readonly IWaitProbe _p;
        readonly List<KeyValuePair<string, Check>> _checks = new List<KeyValuePair<string, Check>>();
        readonly double _timeout;

        public Waiter(IWaitProbe probe, Req r)
        {
            _p = probe;
            _timeout = r.Dbl("timeout", 60);
            if (r.Has("window")) { var rx = Rx(r.Str("window")); Add("window", delegate (out string l) { return Window(rx, out l); }); }
            if (r.Has("no_window")) { var rx = Rx(r.Str("no_window")); Add("no_window", delegate (out string l) { return NoWindow(rx, out l); }); }
            if (r.Has("process")) { var n = r.Str("process"); Add("process", delegate (out string l) { return Process(n, out l); }); }
            if (r.Has("file")) { var f = r.Str("file"); var s = r.Dbl("stable"); Add("file", delegate (out string l) { return File(f, s, out l); }); }
            if (r.Has("log"))
            {
                var f = r.Str("log");
                var m = Matcher(r.Str("grep"));
                Add("log", delegate (out string l) { return Log(f, m, out l); });
            }
            if (r.Has("fps_above")) { var n = r.Dbl("fps_above"); Add("fps_above", delegate (out string l) { return FpsAbove(n, out l); }); }
            // last on purpose: a file or log line written right before the exit counts as the answer
            if (r.Has("exit")) { var t = r.Str("exit"); Add("exit", delegate (out string l) { return Exit(t, out l); }); }
            if (_checks.Count == 0)
                throw new OpError("wait braucht eine Bedingung: window, no_window, process, exit, file, log + grep oder fps_above") { Code = ErrorCode.BadRequest };
        }

        void Add(string name, Check c) { _checks.Add(new KeyValuePair<string, Check>(name, c)); }

        public J Run()
        {
            long end = (long)(Math.Max(0, _timeout) * 1000);
            while (true)
            {
                var last = new J();
                foreach (var c in _checks)
                {
                    string l;
                    var seen = c.Value(out l);
                    if (seen != null) return J.Ok("met", true, "condition", c.Key, "seen", seen, "waited", Waited());
                    last[c.Key] = l;
                }
                long left = end - _p.Now();
                if (left <= 0) return J.Ok("met", false, "last", last, "waited", Waited());
                _p.Sleep((int)Math.Min(StepMs, left));
            }
        }

        double Waited() { return Math.Round(_p.Now() / 1000.0, 2); }

        // ---------- Conditions ----------

        static Regex Rx(string s) { return new Regex(s, RegexOptions.IgnoreCase); }

        /// <summary>Like `cat --grep`: part of the line without case, or /regex/.</summary>
        static Predicate<string> Matcher(string g)
        {
            if (string.IsNullOrEmpty(g)) throw new OpError("log braucht grep (Teilstring oder /regex/)") { Code = ErrorCode.BadRequest };
            if (g.Length > 2 && g.StartsWith("/") && g.EndsWith("/"))
            {
                var rx = Rx(g.Substring(1, g.Length - 2));
                return s => rx.IsMatch(s);
            }
            return s => s.IndexOf(g, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Same rule as `press --window`: title or exe.</summary>
        J FindWindow(Regex rx, out List<J> all)
        {
            all = _p.Windows();
            foreach (var w in all) if (rx.IsMatch((string)w["text"]) || rx.IsMatch((string)w["exe"])) return w;
            return null;
        }

        J Window(Regex rx, out string last)
        {
            List<J> all;
            var hit = FindWindow(rx, out all);
            var titles = new List<string>();
            foreach (var w in all) if (titles.Count < 15) titles.Add((string)w["text"]);
            last = "offen: " + string.Join(" | ", titles.ToArray());
            return hit;
        }

        J NoWindow(Regex rx, out string last)
        {
            List<J> all;
            var hit = FindWindow(rx, out all);
            last = hit == null ? null : "noch offen: " + hit["text"];
            return hit == null ? new J() : null;
        }

        static bool SameName(string name, string want)
        {
            return string.Equals(name, want, StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, want + ".exe", StringComparison.OrdinalIgnoreCase);
        }

        J Process(string name, out string last)
        {
            last = "läuft nicht: " + name;
            foreach (var p in _p.Processes()) if (SameName((string)p["name"], name)) return p;
            return null;
        }

        J _running;   // the process --exit waits for, once it was seen

        J Exit(string target, out string last)
        {
            if (JobStore.IsId(target))   // "j3" from start: the server keeps its exit code, also if it ended long ago
            {
                long? code;
                bool ended = _p.JobExited(target, out code);
                last = ended ? null : "läuft noch: Job " + target;
                return ended ? J.O("name", target, "pid", null, "was_running", true, "exit", code == null ? null : (object)code.Value) : null;
            }
            long pid;
            bool byPid = long.TryParse(target, NumberStyles.None, CultureInfo.InvariantCulture, out pid);
            foreach (var p in _p.Processes())
            {
                // a pid that suddenly has another name belongs to a new process
                bool hit = byPid
                    ? (long)p["pid"] == pid && (_running == null || Equals(p["name"], _running["name"]))
                    : SameName((string)p["name"], target);
                if (!hit) continue;
                _running = p;
                _p.Watch((long)p["pid"]);
                last = "läuft noch: " + p["name"] + " " + p["pid"];
                return null;
            }
            last = null;
            if (_running == null) return J.O("name", byPid ? null : target, "pid", byPid ? (object)pid : null, "was_running", false, "exit", null);
            return J.O("name", _running["name"], "pid", _running["pid"], "was_running", true, "exit", _p.ExitCode((long)_running["pid"]));
        }

        long _size = -1, _mtime, _since;

        J File(string path, double stable, out string last)
        {
            long size, mtime;
            if (!_p.File(path, out size, out mtime)) { _size = -1; last = "fehlt: " + path; return null; }
            if (size != _size || mtime != _mtime) { _size = size; _mtime = mtime; _since = _p.Now(); }
            last = "ändert sich noch: " + size + " Bytes";
            return _p.Now() - _since >= stable * 1000 ? J.O("path", path, "size", size) : null;
        }

        J Log(string path, Predicate<string> match, out string last)
        {
            long first;
            var lines = _p.Log(path, out first);
            if (lines == null) { last = "fehlt oder nicht lesbar: " + path; return null; }
            for (int i = 0; i < lines.Count; i++)
                if (match(lines[i])) { last = null; return J.O("line", lines[i], "line_no", first > 0 ? first + i : 0L); }
            last = lines.Count == 0 ? "leer" : "letzte Zeile: " + lines[lines.Count - 1];
            return null;
        }

        J FpsAbove(double n, out string last)
        {
            var f = _p.Fps();
            last = f == null ? "kein Spiel misst gerade" : f["game"] + ": " + f["fps"] + " FPS";
            return f != null && (long)f["fps"] > n ? f : null;
        }
    }
}
