using System;
using System.IO;
using System.Linq;
using XpServer;

/// <summary>Commands with result and duration: written, read back after a restart, filtered, sorted, copied. Exit 0 = all good.</summary>
static class LogTest
{
    static int _bad;

    static void Is(object want, object got, string what)
    {
        if (Equals(want, got)) return;
        _bad++;
        Console.WriteLine("FAIL " + what + ": " + got + ", expected " + want);
    }

    static string Ops(LogTable t) { return string.Join(" ", t.Rows.Select(l => t.Cell(l, LogTable.Op)).ToArray()); }

    static int Main()
    {
        Lang.Current = "en";
        Log.FilePath = Path.Combine(AppContext.BaseDirectory, "log-test.log");
        File.Delete(Log.FilePath);
        int changed = 0;
        Log.Changed += l => changed++;

        Log.Write("xpserver v42 lauscht auf 0.0.0.0:5050, erlaubt: 192.168.1.0/24", LogKind.System);
        var ls = Log.Write("ls path=C:\\Games", LogKind.Op, "192.168.1.17", "{\"op\": \"ls\"}");
        var wait = Log.Write("wait window=Demo", LogKind.Op, "192.168.1.18", "{\"op\": \"wait\"}");
        Log.End(ls, 12, null, null, "{\"ok\": true, \"n\": [1, 2], \"e\": [], \"s\": \"\\u00e4, {\\\"x\\\"}\"}");
        var run = Log.Write("run: dir Z:\\", LogKind.Op, "192.168.1.17", "{}");
        Log.End(run, 40, "1", null, "{}");
        var bad = Log.Write("mount path=D:\\a.mds", LogKind.Op, "192.168.1.17", "{}");
        Log.End(bad, 14, null, "FileNotFoundError: Zielordner gibt es nicht: Z:\\s (Laufwerk verbunden, Freigabe erreichbar?)", "{}");
        Log.Write("ABGELEHNT 192.168.1.9 (falsches Passwort)", LogKind.Denied, "192.168.1.9");
        Is(3, changed, "a result is reported");

        // The same rows from memory and from the file, there without address and answer
        var hist = Log.Parse(File.ReadAllLines(Log.FilePath));
        foreach (var rows in new[] { Log.Snapshot(), hist.ToArray() })
        {
            string from = rows[1].Client == null ? "file" : "memory";
            var t = new LogTable();
            t.Add(rows);
            t.Build();
            Is("refused mount run wait ls server", Ops(t), from + ", newest first");
            Is("1", t.Cell(t.Rows[2], LogTable.Detail).Substring(5, 1), from + ", exit code");
            Is("exit 1: dir Z:\\", t.Cell(t.Rows[2], LogTable.Detail), from + ", run");
            Is("FileNotFoundError: the target folder does not exist: Z:\\s (drive connected, share reachable?)  (path=D:\\a.mds)",
                t.Cell(t.Rows[1], LogTable.Detail), from + ", error in the row of the command");
            Is("14", t.Cell(t.Rows[1], LogTable.Took), from + ", duration");
            Is(from == "file" ? "" : "...", t.Cell(t.Rows[3], LogTable.Took), from + ", no result");
            t.OnlyErrors = true; t.Build();
            Is("refused mount", Ops(t), from + ", errors only");
            t.OnlyErrors = false; t.Filter = "z:\\"; t.Build();
            Is("mount run", Ops(t), from + ", filter");
            t.Filter = ""; t.SortClick(LogTable.Took); t.Build();
            Is("run mount ls", Ops(t).Substring(0, 12), from + ", slowest first");
            t.SortClick(LogTable.Op); t.Build();
            Is("ls mount refused run server wait", Ops(t), from + ", by op");
            t.SortClick(LogTable.Op); t.Build();
            Is("wait server run refused mount ls", Ops(t), from + ", by op, other way round");
        }

        var table = new LogTable { Show = s => s.Replace("Games", "Demo") };
        Is(ls.Time.ToString("yyyy-MM-dd HH:mm:ss") + "\tls\tpath=C:\\Demo\t192.168.1.17\t12", table.Copy(new[] { ls }), "copied row");
        Is(2, table.Copy(new[] { ls, run }).Split('\n').Length, "copied rows");

        var many = new LogLine { Text = "ls files_only=False, force=False, limit=5, path=C:\\x, patterns=None", Kind = LogKind.Op };
        Is("limit=5, path=C:\\x", table.Cell(many, LogTable.Detail), "options that were not given");

        // A file of the versions before: no durations, the result belongs to the line above
        var old = Log.Parse(new[] { "2026-12-01 10:00:00  run: x", "2026-12-01 10:00:01    exit=0", "2026-12-01 10:00:02  ls path=Q",
            "2026-12-01 10:00:02    Fehler: OSError: weg", "2026-12-01 10:00:03  ping", "broken line" });
        Is(3, old.Count, "old file, rows");
        Is("0", old[0].Exit, "old file, exit code");
        Is("OSError: weg", old[1].Error, "old file, error");
        Is(-1L, old[2].Ms, "old file, no duration");

        Is("{\r\n  \"ok\": true,\r\n  \"n\": [\r\n    1,\r\n    2\r\n  ],\r\n  \"e\": [],\r\n  \"s\": \"ä, {\\\"x\\\"}\"\r\n}", LogTable.Pretty(ls.Answer), "answer to read");
        LogTable.Pretty("{\"a\": \"cut \\u00");     // must not throw

        // Memory: only the newest 500 keep request and answer
        for (int i = 0; i < 500; i++) Log.Write("ping", LogKind.Op, "x", "{}");
        Is(null, ls.Request, "old request let go");
        Log.End(ls, 1, null, null, "{}");
        Is(null, ls.Answer, "no answer without the request");

        Console.WriteLine(_bad == 0 ? "ok" : _bad + " failed");
        return _bad == 0 ? 0 : 1;
    }
}
