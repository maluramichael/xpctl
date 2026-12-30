using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using static XpServer.Lang;

namespace XpServer
{
    public enum LogKind { Info, Op, Ok, Error, Denied, System }

    /// <summary>One row of the live window: a command with its result, or a line of the server itself.</summary>
    public class LogLine
    {
        public DateTime Time;
        public string Text;
        public LogKind Kind;
        public string Client;   // IP oder null
        public long Ms = -1;    // how long the op took, -1 = still running or not known
        public string Exit;     // exit code of run
        public string Error;    // why the op failed
        public string Request, Answer;      // JSON, only for the newest ops of this run

        /// <summary>The text in the language of the window. Commands stay as they came.</summary>
        public string Shown { get { return Kind == LogKind.Op ? Text : Lang.Say(Text); } }

        public bool Failed { get { return Error != null || Kind == LogKind.Error || Kind == LogKind.Denied; } }

        /// <summary>Name of the op: the text up to the first blank or colon.</summary>
        public string Op
        {
            get
            {
                if (Kind != LogKind.Op) return null;
                int i = Text.IndexOfAny(new[] { ' ', ':' });
                return i < 0 ? Text : Text.Substring(0, i);
            }
        }
    }

    /// <summary>Log in xpserver.log (UTF-8, wie bisher) und ein Ringpuffer für das Fenster.</summary>
    public static class Log
    {
        static readonly object Lock = new object();
        static readonly List<LogLine> Ring = new List<LogLine>();
        const int RingMax = 3000;
        public static string FilePath;

        /// <summary>Wird bei jeder Zeile aufgerufen (aus beliebigem Thread).</summary>
        public static event Action<LogLine> Line;

        /// <summary>A command got its result (from any thread).</summary>
        public static event Action<LogLine> Changed;

        public static LogLine Write(string msg, LogKind kind = LogKind.Info, string client = null, string request = null)
        {
            var l = new LogLine { Time = DateTime.Now, Text = msg, Kind = kind, Client = client, Request = Cut(request, MaxRequest) };
            lock (Lock)
            {
                Ring.Add(l);
                if (Ring.Count > RingMax) Ring.RemoveRange(0, Ring.Count - RingMax);
                Append(Stamp(l.Time) + l.Shown + "\r\n");
                if (request != null)
                {
                    Bodies.Enqueue(l);
                    if (Bodies.Count > MaxBodies) { var old = Bodies.Dequeue(); old.Request = old.Answer = null; }
                }
            }
            Fire(Line, l);
            return l;
        }

        /// <summary>The result of a command. The file gets it as lines of their own behind the command: a command that
        /// takes the machine down with it is in the file, without a result.</summary>
        public static void End(LogLine l, long ms, string exit, string error, string answer)
        {
            var sb = new StringBuilder();
            string stamp = Stamp(DateTime.Now);
            if (error != null) sb.Append(stamp).Append("  ").Append(Lang.Say("Fehler: " + error.Replace("\r", "").Replace('\n', ' '))).Append("\r\n");
            if (exit != null) sb.Append(stamp).Append("  exit=").Append(exit).Append("\r\n");
            sb.Append(stamp).Append("  ").Append(l.Op).Append(", ").Append(ms).Append(" ms\r\n");
            lock (Lock)
            {
                l.Exit = exit; l.Error = error; l.Ms = ms;
                if (l.Request != null) l.Answer = Cut(answer, MaxAnswer);
                Append(sb.ToString());
            }
            Fire(Changed, l);
        }

        // Memory for "request and answer": the newest ops only, long answers cut
        const int MaxBodies = 500, MaxRequest = 4000, MaxAnswer = 16000;
        static readonly Queue<LogLine> Bodies = new Queue<LogLine>();

        static string Cut(string s, int max) { return s == null || s.Length <= max ? s : s.Substring(0, max) + " ... (" + s.Length + ")"; }

        static string Stamp(DateTime t) { return t.ToString("yyyy-MM-dd HH:mm:ss") + "  "; }

        static void Append(string text)
        {
            if (FilePath == null) return;
            try { File.AppendAllText(FilePath, text, new UTF8Encoding(false)); }
            catch { }
        }

        static void Fire(Action<LogLine> h, LogLine l)
        {
            if (h != null) { try { h(l); } catch { } }
        }

        /// <summary>Letzte Zeilen aus xpserver.log in den Ringpuffer laden (Verlauf über Neustarts/Updates hinweg).</summary>
        public static void LoadHistory(int max)
        {
            if (FilePath == null || !File.Exists(FilePath)) return;
            try
            {
                byte[] all;
                using (var f = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long start = Math.Max(0, f.Length - 200 * 1024);
                    f.Seek(start, SeekOrigin.Begin);
                    all = new byte[f.Length - start];
                    int got = 0;
                    while (got < all.Length) { int n = f.Read(all, got, all.Length - got); if (n <= 0) break; got += n; }
                }
                var lines = Encoding.UTF8.GetString(all).Split('\n');
                var tail = new List<string>();
                for (int i = Math.Max(1, lines.Length - max - 1); i < lines.Length; i++) tail.Add(lines[i].TrimEnd('\r'));
                var hist = Parse(tail);
                lock (Lock) Ring.InsertRange(0, hist);
            }
            catch { }
        }

        static readonly Regex Took = new Regex(@"^  (\w+), (\d+) ms$");

        /// <summary>Lines of the file as rows: error, exit code and duration go to the command they belong to.</summary>
        public static List<LogLine> Parse(IEnumerable<string> lines)
        {
            var rows = new List<LogLine>();
            var pending = new List<LogLine>();      // error and exit code, their command is known with the duration
            foreach (string ln in lines)
            {
                DateTime t;
                if (ln.Length < 21 || !DateTime.TryParseExact(ln.Substring(0, 19), "yyyy-MM-dd HH:mm:ss",
                    System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out t)) continue;
                var l = new LogLine { Time = t, Text = ln.Substring(21) };
                l.Kind = Guess(l.Text);
                var took = Took.Match(l.Text);
                if (took.Success)
                {
                    var op = rows.FindLast(r => r.Ms < 0 && r.Op == took.Groups[1].Value);
                    Settle(rows, pending, op);
                    if (op != null) op.Ms = long.Parse(took.Groups[2].Value);
                    continue;
                }
                if (l.Text.StartsWith("  Fehler: ") || l.Text.StartsWith("  Error: ") || l.Kind == LogKind.Ok) { pending.Add(l); continue; }
                Settle(rows, pending, null);        // written by a version without durations
                rows.Add(l);
            }
            Settle(rows, pending, null);
            return rows;
        }

        static void Settle(List<LogLine> rows, List<LogLine> pending, LogLine op)
        {
            if (op == null && rows.Count > 0 && rows[rows.Count - 1].Kind == LogKind.Op) op = rows[rows.Count - 1];
            foreach (var p in pending)
            {
                if (op == null) rows.Add(p);
                else if (p.Kind == LogKind.Ok) op.Exit = p.Text.Substring(7);
                else op.Error = p.Text.Substring(p.Text.IndexOf(": ") + 2);
            }
            pending.Clear();
        }

        static LogKind Guess(string m)
        {
            if (m.StartsWith("ABGELEHNT") || m.StartsWith("REFUSED")) return LogKind.Denied;
            if (m.StartsWith("  Fehler:") || m.StartsWith("Verbindungsfehler") || m.StartsWith("ABSTURZ") || m.StartsWith("UI-Fehler") ||
                m.StartsWith("  Error:") || m.StartsWith("Connection error") || m.StartsWith("CRASH") || m.StartsWith("UI error")) return LogKind.Error;
            if (m.StartsWith("  exit=")) return LogKind.Ok;
            // names of ops are lower case, everything else is a line of the server itself
            if (m.StartsWith(" ") || m.StartsWith("xpserver v") || m.StartsWith("beendet") || m.StartsWith("ended.") ||
                m.Length > 0 && !char.IsLower(m[0])) return LogKind.System;
            return LogKind.Op;
        }

        public static LogLine[] Snapshot()
        {
            lock (Lock) return Ring.ToArray();
        }
    }
}
