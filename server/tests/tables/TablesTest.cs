using System;
using System.Collections.Generic;
using System.Linq;
using XpServer;

namespace XpServer
{
    /// <summary>Stand-in for Core/GameDb.cs, which reads files next to the exe.</summary>
    public sealed class GameDb { public sealed class Entry { public string Version, Latest, Status, Confidence; } }
}

/// <summary>Order, filter, jump by letter and copy of the games and the backup list. Exit 0 = all good.</summary>
static class TablesTest
{
    static int _bad;

    static void Is(object want, object got, string what)
    {
        if (Equals(want, got)) return;
        _bad++;
        Console.WriteLine("FAIL " + what + ": " + got + ", expected " + want);
    }

    static string Names(GameTable t) { return string.Join(",", t.Rows.Select(r => r.Name).ToArray()); }
    static string Names(SaveTable t) { return string.Join(",", t.Rows.Select(r => r.Title).ToArray()); }

    static GameRow Game(string name, string status, string version, string source)
    {
        return new GameRow
        {
            Name = name, Exe = @"C:\Games\" + name + @"\" + name.ToLowerInvariant() + ".exe", Source = source, Size = status == "fehlt" ? -1 : 1000,
            Hit = version == null ? null : new GameDb.Entry { Version = version, Latest = "9.9", Status = status, Confidence = "niedrig" },
        };
    }

    static int Main()
    {
        Lang.Current = "en";
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        Games();
        Saves();
        Console.WriteLine(_bad == 0 ? "ok" : _bad + " failed");
        return _bad == 0 ? 0 : 1;
    }

    static void Games()
    {
        var t = new GameTable();
        t.All = new List<GameRow> {
            Game("Gruntz", "patch", "1.0", "lnk"), Game("Anno", "unklar", "1.5", "reg"), Game("Gone", "fehlt", null, "lnk"),
            Game("Diablo", "aktuell", "1.14", "gog"), Game("Stars", "aktuell", "1.2", "lnk"), Game("Solitaire", "unbekannt", null, "lnk"),
        };
        t.Build();
        Is("Gruntz,Anno,Gone,Diablo,Stars,Solitaire", Names(t), "what needs work first");
        t.SortClick(GameTable.StatusCol); t.Build();
        Is("Solitaire,Diablo,Stars,Gone,Anno,Gruntz", Names(t), "status the other way, same state stays as it came");
        t.SortClick(GameTable.Name); t.Build();
        Is("Anno,Diablo,Gone,Gruntz,Solitaire,Stars", Names(t), "by name");
        t.SortClick(GameTable.Name); t.Build();
        Is("Stars,Solitaire,Gruntz,Gone,Diablo,Anno", Names(t), "by name, down");
        t.SortClick(GameTable.Latest); t.Build();
        Is("Gone,Solitaire", string.Join(",", t.Rows.Skip(4).Select(r => r.Name).ToArray()), "no value: last");
        t.SortClick(GameTable.Latest); t.Build();
        Is("Gone,Solitaire", string.Join(",", t.Rows.Skip(4).Select(r => r.Name).ToArray()), "no value: last, down as well");

        t.SortClick(GameTable.Name); t.Build();
        Is(2, t.Find("g", 0), "letter");
        Is(3, t.Find("g", 3), "same letter again: the next one");
        Is(2, t.Find("G", 4), "from the end back to the top");
        Is(5, t.Find("st", 0), "two letters");
        Is(-1, t.Find("x", 0), "no such game");
        Is(4, t.Find("s", 99), "start behind the end: from the top");

        t.SetFilter("GO", null); t.Build();
        Is("Gone", Names(t), "filter by name");
        t.SetFilter("solitaire.exe", null); t.Build();
        Is("Solitaire", Names(t), "filter by exe");
        t.SetFilter("", "unbekannt"); t.Build();
        Is("Gone,Solitaire", Names(t), "unknown has the missing ones as well");
        t.SetFilter("a", "aktuell"); t.Build();
        Is("Diablo,Stars", Names(t), "text and status");
        t.SetFilter("zzz", null); t.Build();
        Is(-1, t.Find("a", 0), "nothing to jump to");

        t.SetFilter("", null); t.Build();
        Is("unclear\tAnno\t? 1.5\t9.9\tRegistry\t...\r\ncurrent\tDiablo\t? 1.14\t9.9\tGOG\t...", t.Copy(t.Rows.Take(2)), "copy");
        t.All[0].Link = @"C:\Desktop\Gruntz.lnk";
        Is("Exe: C:\\Games\\Gruntz\\gruntz.exe  (1,000 bytes)\r\nShortcut: C:\\Desktop\\Gruntz.lnk\r\nInstalled: 1.0  [confidence low]\r\nLatest: 9.9\r\nmd5: being checked ...",
            GameTable.Details(t.All[0]), "details");
    }

    static void Saves()
    {
        var t = new SaveTable(s => s.Replace("usagi", "retro-pc"));
        t.All = new List<SaveRow> {
            new SaveRow { Id = "d2", Title = "Diablo II", Status = "installiert", Zip = @"Z:\s\d2\d2_2026-11-27_21-34-30.zip", ZipSize = 2048, Files = 3, SaveDir = @"C:\usagi\d2" },
            new SaveRow { Id = "anno", Title = "Anno", Status = "installiert", Files = 12, SaveDir = @"C:\anno" },
            new SaveRow { Id = "cs", Title = "Caesar", Status = "installiert", Zip = @"Z:\s\cs\cs_2026-12-01_08-00-00.zip", ZipSize = 900, Files = 1, SaveDir = @"C:\cs" },
            new SaveRow { Id = "b", Title = "Blood", Status = "leer", Error = "kein Spielstand-Ordner gefunden" },
        };
        t.Build();
        Is("Anno,Blood,Caesar,Diablo II", Names(t), "saves by name");
        t.SortClick(SaveTable.Last); t.Build();
        Is("Caesar,Diablo II", Names(t).Substring(0, 16), "newest zip first");
        t.SortClick(SaveTable.Size); t.Build();
        Is("Diablo II,Caesar", Names(t).Substring(0, 16), "size as a number, not as a text");
        t.SortClick(SaveTable.Restore); t.Build();
        Is(SaveTable.Size, t.SortBy, "the button column does not sort");
        Is("Diablo II\t2026-11-27 21:34\t2.0 KB\t3\tC:\\retro-pc\\d2", t.Copy(t.Rows.Take(1)), "copy without the button");
        Is("none yet", t.Cell(t.All[1], SaveTable.Last), "no zip");
        Is("", t.Cell(t.All[1], SaveTable.Restore), "no zip, no button");
        Is("no save folder found", t.Cell(t.All[3], SaveTable.Folder), "no folder: the reason");
    }
}
