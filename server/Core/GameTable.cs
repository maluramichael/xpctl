using System;
using System.Collections.Generic;
using System.IO;
using static XpServer.Lang;

namespace XpServer
{
    /// <summary>Eine gefundene Spiele-Exe mit Datenbank-Treffer.</summary>
    public sealed class GameRow
    {
        public string Name, Exe, Source;        // Source: gog | reg | lnk
        public string Link;                     // desktop shortcut, starts the game with its disc image and arguments
        public long Size = -1;
        public long Ticks;                      // Änderungszeit (UTC-Ticks), Schlüssel für den md5-Cache
        public string Md5;                      // null, solange nicht gehasht
        public bool Confirmed;                  // md5 stimmt mit dem Treffer überein
        public string Problem;                  // Exe fehlt, gesperrt, Exe verändert ...
        public string GogVer;                   // "ver" aus der GOG-Registry
        public GameDb.Entry Hit;

        /// <summary>aktuell | patch | unklar | unbekannt | fehlt</summary>
        public string Status
        {
            get
            {
                if (Size < 0) return "fehlt";
                return Hit == null ? "unbekannt" : Hit.Status;
            }
        }
    }

    /// <summary>The games as a table: columns, texts, filter by text and status. Tested by server/tests/tables.</summary>
    public class GameTable : Table<GameRow>
    {
        public const int StatusCol = 0, Name = 1, Installed = 2, Latest = 3, Found = 4, Md5 = 5;
        /// <summary>In the order of the list: what needs work first.</summary>
        public static readonly string[] States = { "patch", "unklar", "fehlt", "aktuell", "unbekannt" };

        string _text = "", _state;

        public GameTable() : base(
            new Column<GameRow> { Title = T("Status"), Width = 84, Text = r => Label(r.Status), Order = (a, b) => Rank(a).CompareTo(Rank(b)) },
            new Column<GameRow> { Title = T("Game"), Text = r => r.Name },
            new Column<GameRow> { Title = T("Installed"), Text = VersionOf },
            new Column<GameRow> { Title = T("Latest"), Text = r => r.Hit != null ? r.Hit.Latest : "" },
            new Column<GameRow> { Title = T("Found in"), Width = 60, Text = r => r.Source == "gog" ? "GOG" : r.Source == "reg" ? "Registry" : "Desktop" },
            new Column<GameRow> { Title = "MD5", Width = 56, Text = Check })
        {
            NameColumn = Name;
            Only = Match;
        }

        static int Rank(GameRow r) { int i = Array.IndexOf(States, r.Status); return i < 0 ? States.Length : i; }

        /// <summary>state: null = all, "unbekannt" also has the games whose exe is missing.</summary>
        public void SetFilter(string text, string state) { _text = (text ?? "").Trim(); _state = state; }

        bool Match(GameRow r)
        {
            if (_state != null && r.Status != _state && !(_state == "unbekannt" && r.Status == "fehlt")) return false;
            if (_text.Length == 0) return true;
            foreach (var s in new[] { r.Name, Label(r.Status), VersionOf(r), FileName(r.Exe) })
                if ((s ?? "").IndexOf(_text, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        public static string FileName(string path) { return path.Substring(path.LastIndexOf('\\') + 1); }

        public static string Label(string status)
        {
            switch (status)
            {
                case "aktuell": return T("current");
                case "patch": return T("patch out");
                case "unklar": return T("unclear");
                case "fehlt": return T("exe missing");
                default: return T("unknown");
            }
        }

        static string VersionOf(GameRow r)
        {
            if (r.Hit == null) return r.Status == "fehlt" ? FileName(r.Exe) : Say(r.Problem) ?? FileName(r.Exe);
            return (r.Hit.Confidence == "niedrig" ? "? " : "") + r.Hit.Version;
        }

        static string Check(GameRow r)
        {
            return r.Hit == null ? "" : r.Problem != null ? T("error") : r.Confirmed ? T("checked") : r.Md5 == null ? "..." : T("differs");
        }

        /// <summary>Everything known about one game, line by line.</summary>
        public static string Details(GameRow r)
        {
            var h = r.Hit;
            var l = new List<string> { T("Exe: {0}", r.Exe) + (r.Size >= 0 ? "  " + T("({0} bytes)", r.Size.ToString("N0")) : "") };
            if (r.Link != null) l.Add(T("Shortcut: {0}", r.Link));
            if (h != null)
            {
                l.Add(T("Installed: {0}", h.Version) + (h.Confidence != null ? "  " + T("[confidence {0}]", Say(h.Confidence)) : ""));
                l.Add(T("Latest: {0}", h.Latest));
            }
            if (r.GogVer != null) l.Add(T("GOG registry: {0}", r.GogVer));
            if (r.Size >= 0) l.Add("md5: " + (r.Md5 ?? (h == null ? T("not checked (unknown)") : T("being checked ..."))));
            if (r.Problem != null) l.Add(T("Note: {0}", Say(r.Problem)));
            return string.Join("\r\n", l.ToArray());
        }
    }
}
