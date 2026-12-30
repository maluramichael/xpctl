using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using static XpServer.Lang;

namespace XpServer.Ui
{
    /// <summary>Dark dialog in the look of the main window: title bar, a line on what it is for, the buttons at the bottom right.</summary>
    public class DarkDialog : Form
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        public string Heading, Sub;
        public Color HeadColor = Theme.Text;
        public const int Cap = 28, FootH = 42, Pad = 14;
        readonly List<Chip> _buttons = new List<Chip>();
        readonly Chip _x = new Chip("×", false) { Ghost = true, TabStop = false };

        /// <summary>First free line below title bar and Sub.</summary>
        public int Body { get { return BodyOf(Sub); } }
        public static int BodyOf(string sub) { return Cap + (sub != null ? 29 : 0) + 12; }
        /// <summary>Between Pad left and right.</summary>
        public int Inner { get { return ClientSize.Width - 2 * Pad; } }

        /// <summary>body: height between the lines at the top and the buttons.</summary>
        public DarkDialog(string heading, string sub, int w, int body)
        {
            Heading = heading; Sub = sub;
            Text = "xpserver";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(w, BodyOf(sub) + body + 12 + FootH);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Ui;
            DoubleBuffered = true;
            KeyPreview = true;
            ShowInTaskbar = true;
            TopMost = true;
            Icon = Icon.FromHandle(IconMaker.Draw(32, TrayState.Idle, 0).GetHicon());
            _x.SetBounds(w - 27, 1, 26, Cap - 2);
            _x.Click += (s, e) => Leave2();
            Controls.Add(_x);
        }

        void Leave2() { DialogResult = DialogResult.Cancel; Close(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Leave2();
            base.OnKeyDown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.Y < Cap) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int w = ClientSize.Width, h = ClientSize.Height;
            const TextFormatFlags one = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            g.Clear(Theme.Bg);
            using (var b = new SolidBrush(Theme.Panel2)) g.FillRectangle(b, 0, 0, w, Cap - 1);
            using (var ico = IconMaker.Draw(16, HeadColor == Theme.Red ? TrayState.Error : TrayState.Idle, 0)) g.DrawImage(ico, 8, 6, 16, 16);
            TextRenderer.DrawText(g, Heading, Theme.UiBold, new Rectangle(29, 1, w - 60, Cap - 2), HeadColor == Theme.Red ? Theme.ErrorText : HeadColor, one);
            if (Sub != null) TextRenderer.DrawText(g, Sub, Theme.Ui, new Rectangle(Pad, Cap, w - 2 * Pad, 28), Theme.Dim, one);
            using (var pen = new Pen(Theme.Border))
            {
                g.DrawLine(pen, 0, Cap - 1, w, Cap - 1);
                if (Sub != null) g.DrawLine(pen, 0, Cap + 28, w, Cap + 28);
                g.DrawLine(pen, 0, h - FootH, w, h - FootH);
                g.DrawRectangle(pen, 0, 0, w - 1, h - 1);
            }
        }

        /// <summary>Text mit Umbruch ab y.</summary>
        public Label AddText(string text, int y, int h, Color c)
        {
            var l = new Label { Text = text, ForeColor = c, BackColor = Theme.Bg, Font = Theme.Ui, AutoSize = false, UseMnemonic = false };
            l.SetBounds(Pad - 3, y, Inner + 6, h);
            Controls.Add(l);
            return l;
        }

        public static int HeightOf(string text, int w)
        {
            return TextRenderer.MeasureText(text, Theme.Ui, new Size(w - 2 * Pad - 6, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 4;
        }

        public Field AddField(string label, int y, bool password, int labelW)
        {
            var f = new Field(label, password, labelW);
            f.SetBounds(Pad, y, Inner, Field.High);
            Controls.Add(f);
            return f;
        }

        public Check AddCheck(string text, int x, int y, bool on)
        {
            var c = new Check(text) { Checked = on };
            c.SetBounds(x, y, c.Wide, 17);
            Controls.Add(c);
            return c;
        }

        /// <summary>From left to right in this order, the last one ends at the right edge. primary: Enter presses it.</summary>
        public Chip AddButton(string text, bool primary, DialogResult res)
        {
            var b = new Chip(text, primary) { On = primary };
            b.SetBounds(0, ClientSize.Height - FootH + 10, Math.Max(75, TextRenderer.MeasureText(text, Theme.Ui).Width + 18), 23);
            b.Click += (s, e) => { if (res != DialogResult.None) { DialogResult = res; Close(); } };
            if (primary) AcceptButton = b;
            Controls.Add(b);
            _buttons.Add(b);
            int x = ClientSize.Width - Pad;
            for (int i = _buttons.Count - 1; i >= 0; i--) { x -= _buttons[i].Width; _buttons[i].Left = x; x -= 7; }
            return b;
        }
    }

    public static class Dialogs
    {
        public static void Error(string msg) { Show(T("Attention"), msg, Theme.Red); }
        public static void Info(string title, string msg) { Show(title, msg, Theme.Text); }

        static void Show(string title, string msg, Color c)
        {
            int h = DarkDialog.HeightOf(msg, 440);
            using (var d = new DarkDialog(title, null, 440, h) { HeadColor = c })
            {
                d.AddText(msg, d.Body, h, Theme.Text);
                var ok = d.AddButton("OK", true, DialogResult.OK);
                d.Shown += (s, e) => ok.Focus();
                d.ShowDialog();
            }
        }

        public static bool Confirm(string title, string msg)
        {
            int h = DarkDialog.HeightOf(msg, 420);
            using (var d = new DarkDialog(title, null, 420, h))
            {
                d.AddText(msg, d.Body, h, Theme.Text);
                var yes = d.AddButton(T("Yes"), true, DialogResult.Yes);
                d.AddButton(T("Cancel"), false, DialogResult.No);
                d.Shown += (s, e) => yes.Focus();
                return d.ShowDialog() == DialogResult.Yes;
            }
        }

        /// <summary>Several lines to read and copy.</summary>
        public static void Read(IWin32Window owner, string title, string text)
        {
            using (var d = new DarkDialog(title, null, 560, 150) { TopMost = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent })
            {
                var box = new DarkText(text);
                box.SetBounds(DarkDialog.Pad, d.Body, d.Inner, 150);
                d.Controls.Add(box);
                var copy = d.AddButton(T("Copy"), false, DialogResult.None);
                copy.Click += (s, e) => DarkText.ToClipboard(text);
                var close = d.AddButton(T("Close"), true, DialogResult.OK);
                d.Shown += (s, e) => close.Focus();
                d.ShowDialog(owner);
            }
        }

        public static string AskPassword(out bool remember)
        {
            remember = false;
            using (var d = new DarkDialog(T("Password"), T("For the login of xpctl"), 400, 52))
            {
                var f = d.AddField(T("Password:"), d.Body, true, Field.Wide(T("Password:")));
                var c = d.AddCheck(T("Remember it (xpctl.key next to xpserver.exe)"), DarkDialog.Pad, d.Body + 32, true);
                d.AddButton(T("Start"), true, DialogResult.OK);
                d.AddButton(T("Cancel"), false, DialogResult.Cancel);
                d.Shown += (s, e) => f.Box.Focus();
                if (d.ShowDialog() != DialogResult.OK) return null;
                remember = c.Checked;
                return f.Box.Text;
            }
        }
    }

    /// <summary>Ersteinrichtung: Passwort, erlaubtes Netz, Autostart, Firewall. Schreibt xpserver.json und xpctl.key.</summary>
    public static class Setup
    {
        public static string ConfigJson(List<string> allow)
        {
            var sb = new StringBuilder();
            sb.Append("{\r\n  \"allow\": [");
            for (int i = 0; i < allow.Count; i++) sb.Append(i > 0 ? ", " : "").Append(Json.Dump(allow[i]));
            sb.Append("]\r\n}\r\n");
            return sb.ToString();
        }

        /// <summary>Netz des Rechners als /24 (z. B. 192.168.1.0/24).</summary>
        public static string GuessNet()
        {
            try
            {
                foreach (var a in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
                {
                    if (a.AddressFamily != AddressFamily.InterNetwork) continue;
                    var b = a.GetAddressBytes();
                    if (b[0] == 127 || (b[0] == 169 && b[1] == 254)) continue;
                    return b[0] + "." + b[1] + "." + b[2] + ".0/24";
                }
            }
            catch { }
            return "192.168.1.0/24";
        }

        public static string MyIp()
        {
            try
            {
                foreach (var a in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
                    if (a.AddressFamily == AddressFamily.InterNetwork && a.GetAddressBytes()[0] != 127) return a.ToString();
            }
            catch { }
            return "?";
        }

        /// <summary>Zeigt den Assistenten. Liefert false bei Abbruch.</summary>
        public static bool Run(string cfgPath, string keyPath, bool needKey)
        {
            var typed = new[] { "", "", Program.Show(GuessNet()) };
            DialogResult r;
            do r = Show(cfgPath, keyPath, needKey, typed); while (r == DialogResult.Retry);     // Retry: other language, same input
            return r == DialogResult.OK;
        }

        static DialogResult Show(string cfgPath, string keyPath, bool needKey, string[] typed)
        {
            string sub = T("This computer ({0}) can then be controlled with xpctl.", Program.Show(MyIp()));
            using (var d = new DarkDialog(T("Set up xpserver"), sub, 460, needKey ? 178 : 122))
            {
                int y = d.Body, lw = Field.Wide(T("Password:"), T("Repeat:"), T("Allowed network:"));
                Field pw = null, pw2 = null;
                if (needKey)
                {
                    pw = d.AddField(T("Password:"), y, true, lw);
                    var show = d.AddCheck(T("Show"), 0, y + 2, false);
                    show.Left = d.ClientSize.Width - DarkDialog.Pad - show.Width;
                    pw.Width = show.Left - 10 - pw.Left;
                    pw2 = d.AddField(T("Repeat:"), y + 28, true, lw);
                    pw2.Width = pw.Width;
                    show.CheckedChanged += (s, e) => pw.Box.UseSystemPasswordChar = pw2.Box.UseSystemPasswordChar = !show.Checked;
                    y += 56;
                }
                var net = d.AddField(T("Allowed network:"), y, false, lw);
                net.Box.Text = typed[2];
                y += 32;
                var auto = d.AddCheck(T("Start with Windows"), DarkDialog.Pad, y, true);
                var fw = d.AddCheck(T("Set up the firewall exception"), auto.Right + 14, y, true);
                y += 27;

                // What to type on the other side, with the values of this machine
                string line = "xpctl.py " + (Program.ShownPort != Program.DefaultPort ? "--port " + Program.ShownPort + " " : "") + "init " +
                    Program.Show(Environment.MachineName).ToLowerInvariant() + " " + Program.Show(MyIp());
                d.AddText(T("Then on your other computer, with the same password:"), y, 15, Theme.Accent);
                var cmd = d.AddField("", y + 19, false, 0);
                cmd.Box.Text = line;
                cmd.Box.ReadOnly = true;
                cmd.Box.Font = Theme.Mono;
                var copy = new Chip(T("Copy"), false);
                copy.SetBounds(d.ClientSize.Width - DarkDialog.Pad - 75, y + 19, 75, Field.High);
                copy.Click += (s, e) => DarkText.ToClipboard(line);
                cmd.Width = copy.Left - 7 - cmd.Left;
                d.Controls.Add(copy);
                var err = d.AddText("", y + 47, 16, Theme.ErrorText);
                var ok = d.AddButton(T("Set up and start"), true, DialogResult.None);
                d.AddButton(T("Cancel"), false, DialogResult.Cancel);
                ok.Click += (s, e) =>
                {
                    if (needKey && pw.Box.Text.Trim().Length < 4) { err.Text = T("Password: at least 4 characters."); return; }
                    if (needKey && pw.Box.Text != pw2.Box.Text) { err.Text = T("The passwords are different."); return; }
                    var nets = new List<string>();
                    foreach (var p in net.Box.Text.Split(','))
                    {
                        if (p.Trim().Length == 0) continue;
                        try { new Cidr(p); nets.Add(p.Trim()); }
                        catch { err.Text = T("Invalid network: {0}", p.Trim()); return; }
                    }
                    if (nets.Count == 0) { err.Text = T("Enter at least one network."); return; }
                    try
                    {
                        if (File.Exists(cfgPath))
                        {
                            var o = Json.Parse(File.ReadAllText(cfgPath, Encoding.UTF8)) as J ?? new J();
                            o["allow"] = nets.ConvertAll(x => (object)x);
                            File.WriteAllText(cfgPath, Json.Dump(o), new UTF8Encoding(false));
                        }
                        else File.WriteAllText(cfgPath, ConfigJson(nets), new UTF8Encoding(false));
                        if (needKey) File.WriteAllBytes(keyPath, Encoding.UTF8.GetBytes(pw.Box.Text.Trim()));
                        if (auto.Checked) Desk.Autostart = true;
                        if (fw.Checked) Log.Write("Firewall: " + Desk.AllowFirewall().Replace("\r", " ").Replace("\n", " "), LogKind.System);
                    }
                    catch (Exception ex) { err.Text = ex.Message; return; }
                    d.DialogResult = DialogResult.OK;
                    d.Close();
                };
                if (needKey) { pw.Box.Text = typed[0]; pw2.Box.Text = typed[1]; }
                for (int i = 0; i < Lang.All.Length; i++)
                {
                    string code = Lang.All[i];
                    var b = new Chip(Lang.Names[i], true) { On = Lang.Current == code };
                    b.SetBounds(d.ClientSize.Width - 32 - (Lang.All.Length - i) * 62, 4, 58, 19);
                    b.Click += (s, e) =>
                    {
                        if (Lang.Current == code) return;
                        Desk.Language = Lang.Current = code;
                        if (needKey) { typed[0] = pw.Box.Text; typed[1] = pw2.Box.Text; }
                        typed[2] = net.Box.Text;
                        d.DialogResult = DialogResult.Retry;
                        d.Close();
                    };
                    d.Controls.Add(b);
                }
                d.Shown += (s, e) => { if (pw != null) pw.Box.Focus(); };
                return d.ShowDialog();
            }
        }
    }
}
