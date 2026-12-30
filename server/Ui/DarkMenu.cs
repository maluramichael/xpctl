using System;
using System.Drawing;
using System.Windows.Forms;
using static XpServer.Lang;

namespace XpServer.Ui
{
    /// <summary>Dark context menu, flat: the selected entry is a filled row.</summary>
    public class DarkMenu : ToolStripProfessionalRenderer
    {
        public DarkMenu() : base(new Colors()) { RoundedEdges = false; }

        public static ContextMenuStrip New() { return new ContextMenuStrip { Renderer = new DarkMenu(), BackColor = Theme.Panel, Font = Theme.Ui }; }

        public static ToolStripMenuItem Item(string text, Action act) { return new ToolStripMenuItem(text, null, (s, e) => act()); }

        /// <summary>The entry that Enter and double click choose as well.</summary>
        public static ToolStripMenuItem Default(string text, Action act)
        {
            var i = Item(text, act);
            i.Font = Theme.UiBold;
            i.ShortcutKeyDisplayString = T("Enter");
            return i;
        }

        public static ToolStripMenuItem Copy(Action act)
        {
            var i = Item(T("Copy"), act);
            i.ShortcutKeyDisplayString = T("Ctrl+C");
            return i;
        }

        class Colors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Theme.Panel; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Panel; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Panel; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Panel; } }
            public override Color MenuBorder { get { return Theme.Border; } }
            public override Color MenuItemBorder { get { return Theme.Panel2; } }
            public override Color MenuItemSelected { get { return Theme.Panel2; } }
            public override Color SeparatorDark { get { return Theme.Border; } }
            public override Color SeparatorLight { get { return Theme.Panel; } }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            using (var b = new SolidBrush(Theme.Selected)) e.Graphics.FillRectangle(b, 2, 0, e.Item.Width - 4, e.Item.Height);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if ((e.Item.Tag as string) == "head")
            {
                // Der Basis-Renderer färbt deaktivierte Einträge grau, die Kopfzeile selbst zeichnen
                TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, Theme.Accent, e.TextFormat);
                return;
            }
            if ((e.Item.Tag as string) == "held")
            {
                TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, Theme.Amber, e.TextFormat);
                return;
            }
            e.TextColor = !e.Item.Enabled ? Theme.Faint : e.Item.Selected ? Color.White : Theme.Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle;
            Theme.DrawMark(e.Graphics, Mark.Tick, r.X + (r.Width - 9) / 2, r.Y + (r.Height - 9) / 2, Theme.Accent);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var pen = new Pen(Theme.Border)) e.Graphics.DrawLine(pen, 3, y, e.Item.Width - 4, y);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Theme.Dim;
            base.OnRenderArrow(e);
        }
    }
}
