using System;
using System.Globalization;
using static XpServer.Lang;

namespace XpServer
{
    /// <summary>One game of the backup tab.</summary>
    public sealed class SaveRow
    {
        public string Id, Title, Status, Zip, SaveDir, Version, Error;      // Status: installiert | leer | fehler
        public int Files;
        public long ZipSize;
    }

    /// <summary>The installed games with their save folder and newest zip as a table. Tested by server/tests/tables.</summary>
    public class SaveTable : Table<SaveRow>
    {
        public const int Name = 0, Last = 1, Size = 2, FilesCol = 3, Folder = 4, Restore = 5;

        public SaveTable(Func<string, string> show) : base(
            new Column<SaveRow> { Title = T("Game"), Share = 2, Text = r => r.Title },
            new Column<SaveRow> { Title = T("Last zip"), Width = 112, Down = true, Text = LastOf, Order = (a, b) => string.CompareOrdinal(Stamp(a), Stamp(b)) },
            new Column<SaveRow> { Title = T("Size"), Width = 60, Right = true, Down = true, Text = r => r.Zip == null ? "" : Bytes(r.ZipSize), Order = (a, b) => a.ZipSize.CompareTo(b.ZipSize) },
            new Column<SaveRow> { Title = T("Files"), Width = 44, Right = true, Down = true, Text = r => r.SaveDir == null ? "" : r.Files.ToString(CultureInfo.InvariantCulture), Order = (a, b) => a.Files.CompareTo(b.Files) },
            new Column<SaveRow> { Title = T("Save folder"), Share = 3, Text = r => r.Error != null ? Say(r.Error) : show(r.SaveDir) },
            new Column<SaveRow> { Title = "", Width = 80, Button = true, Text = r => r.Zip != null ? T("Restore ...") : "" })
        { }

        static string Stamp(SaveRow r) { return r.Zip == null ? "" : SaveZips.When(r.Zip); }
        static string LastOf(SaveRow r) { return r.Zip == null ? T("none yet") : Stamp(r).Substring(0, 16); }

        public static string Bytes(long n)
        {
            return n < 1024 ? n + " B" : n < 1024 * 1024 ? (n / 1024.0).ToString("0.0") + " KB" : (n / 1048576.0).ToString("0.0") + " MB";
        }
    }
}
