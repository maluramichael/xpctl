using System;
using System.Collections.Generic;
using System.Windows.Forms;
using static XpServer.Lang;

namespace XpServer.Ui
{
    /// <summary>The backup tab as a list: every installed game with its newest zip and a button that restores one.</summary>
    public class SavesView : TableList<SaveRow>
    {
        public event Action<List<string>> BackUp;
        public event Action<SaveRow> Restore;

        public SavesView() : base(new SaveTable(Program.Show))
        {
            Empty = T("reading ...");
            MarkColor = r => r >= Data.Rows.Count ? Theme.Dim : Failed(Data.Rows[r]) ? Theme.ErrorText : Data.Rows[r].Zip != null ? Theme.Accent : Theme.Dim;
            RowMark = r => r >= Data.Rows.Count ? Mark.None : Failed(Data.Rows[r]) ? Mark.Cross : Data.Rows[r].Zip != null ? Mark.Tick : Mark.Dash;
            CellColor = (r, c) =>
            {
                if (r >= Data.Rows.Count) return Theme.Text;
                var g = Data.Rows[r];
                if (c == SaveTable.Folder) return Failed(g) ? Theme.ErrorText : Theme.Dim;
                return c == SaveTable.Name && g.SaveDir != null ? Theme.Text : g.Zip == null ? Theme.Dim : Theme.Text;
            };
            ButtonClick += r => Ask(Data.Rows[r]);
            Activated += () => Ask(Current);

            var m = DarkMenu.New();
            var restore = DarkMenu.Default(T("Restore ..."), () => Ask(Current));
            var backup = DarkMenu.Item(T("Back up saves"), () => { if (BackUp != null) BackUp(Picks.ConvertAll(g => g.Id)); });
            var folder = DarkMenu.Item(T("Open save folder"), () => Desk.Open(Current.SaveDir));
            var zip = DarkMenu.Item(T("Show the zip"), () => Desk.Reveal(Current.Zip));
            m.Items.AddRange(new ToolStripItem[] { restore, backup, new ToolStripSeparator(), folder, zip, new ToolStripSeparator(), DarkMenu.Copy(CopyRows) });
            m.Opening += (s, e) =>
            {
                var g = Current;
                if (g == null) { e.Cancel = true; return; }
                restore.Enabled = zip.Enabled = g.Zip != null;
                folder.Enabled = g.SaveDir != null;
            };
            ContextMenuStrip = m;
        }

        /// <summary>A game that was never started has no save folder yet, that is no error.</summary>
        static bool Failed(SaveRow g) { return g.Status == "fehler"; }

        void Ask(SaveRow g) { if (g != null && g.Zip != null && Restore != null) Restore(g); }
    }
}
