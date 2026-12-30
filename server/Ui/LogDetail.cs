using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static XpServer.Lang;

namespace XpServer.Ui
{
    /// <summary>Several lines of text to read and copy, with the dark scroll bar.</summary>
    public class DarkText : Panel
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        const int EM_LINESCROLL = 0xB6, EM_GETLINECOUNT = 0xBA, EM_GETFIRSTVISIBLELINE = 0xCE;

        class Native : TextBox
        {
            public event Action Moved;
            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if ((m.Msg == 0x0F || m.Msg == 0x20A || m.Msg == 0x115 || m.Msg == 0x100) && Moved != null) Moved();    // paint, wheel, scroll, key
            }
            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.A) { SelectAll(); e.SuppressKeyPress = true; }     // a TextBox with several lines has no Ctrl+A
                base.OnKeyDown(e);
            }
        }

        readonly Native _box = new Native();
        readonly DarkScroll _bar;

        public DarkText(string text)
        {
            BackColor = Theme.Edge;
            _box.Multiline = _box.ReadOnly = _box.WordWrap = true;
            _box.ScrollBars = ScrollBars.Vertical;
            _box.BorderStyle = BorderStyle.None;
            _box.BackColor = Theme.Deep;
            _box.ForeColor = Theme.Text;
            _box.Font = Theme.Mono;
            _box.MaxLength = 0;
            _box.Text = text;
            _bar = new DarkScroll(() => Send(EM_GETLINECOUNT), () => _box.Height / _box.Font.Height, () => Send(EM_GETFIRSTVISIBLELINE),
                t => SendMessage(_box.Handle, EM_LINESCROLL, IntPtr.Zero, (IntPtr)(t - Send(EM_GETFIRSTVISIBLELINE))));
            _box.Moved += _bar.Look;
            Controls.AddRange(new Control[] { _bar, _box });
        }

        int Send(int msg) { return _box.IsHandleCreated ? (int)SendMessage(_box.Handle, msg, IntPtr.Zero, IntPtr.Zero) : 0; }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int inner = Math.Max(20, Width - 2 - DarkScroll.Wide);
            _box.SetBounds(1, 1, inner + SystemInformation.VerticalScrollBarWidth, Height - 2);
            _bar.SetBounds(1 + inner, 1, DarkScroll.Wide, Height - 2);
        }

        public static void ToClipboard(string text)
        {
            try { Clipboard.SetDataObject(text, true, 5, 100); }
            catch (ExternalException ex) { Dialogs.Error(T("Not copied: {0}", ex.Message)); }     // another program holds the clipboard
        }
    }

    /// <summary>One command with its full request and answer.</summary>
    public class LogDetail : DarkDialog
    {
        public LogDetail(LogLine l, LogTable t) : base(t.Cell(l, LogTable.Op), Under(l, t), 620, 330)
        {
            TopMost = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            if (l.Failed) HeadColor = Theme.Red;
            string gone = T("Not kept. Request and answer are there for the newest 500 commands since the start.");
            string ask = l.Request != null ? Read(l.Request) : Program.Show(l.Shown.Trim());
            string got = l.Answer != null ? Read(l.Answer) : l.Request != null && l.Ms < 0 ? T("running ...") : gone;
            int y = Body, h = ClientSize.Height - FootH - 12 - y;
            if (l.Kind != LogKind.Op) Add(T("Message"), t.Cell(l, LogTable.Detail), y, h);
            else
            {
                Add(T("Request"), ask, y, 100);
                Add(T("Answer"), got, y + 108, h - 108);
            }
            var copy = AddButton(T("Copy"), false, DialogResult.None);
            copy.Click += (s, e) => DarkText.ToClipboard(t.Copy(new[] { l }) + "\r\n\r\n" + ask + (l.Kind == LogKind.Op ? "\r\n\r\n" + got : ""));
            var close = AddButton(T("Close"), true, DialogResult.OK);
            Shown += (s, e) => close.Focus();
        }

        static string Under(LogLine l, LogTable t)
        {
            string from = t.Cell(l, LogTable.From);
            return l.Time.ToString("yyyy-MM-dd HH:mm:ss") + (from.Length > 0 ? ", " + from : "") + (l.Ms >= 0 ? ", " + l.Ms + " ms" : "");
        }

        static string Read(string json) { return Program.Show(LogTable.Pretty(json)); }

        void Add(string label, string text, int y, int h)
        {
            var l = new Label { Text = label, ForeColor = Theme.Dim, BackColor = Theme.Bg, AutoSize = false };
            l.SetBounds(Pad - 3, y, Inner, 15);
            var box = new DarkText(text);
            box.SetBounds(Pad, y + 16, Inner, h - 16);
            Controls.AddRange(new Control[] { l, box });
        }
    }
}
