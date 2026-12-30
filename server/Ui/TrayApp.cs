using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using static XpServer.Lang;

namespace XpServer.Ui
{
    /// <summary>Symbol im Infobereich: Zustand (bereit, arbeitet, Fehler, gesperrt), Menü, Live-Fenster.
    /// Nimmt nie selbst den Fokus und zeigt keine Hinweise, solange etwas im Vollbild läuft.</summary>
    public class TrayApp : ApplicationContext
    {
        static TrayApp _inst;
        readonly NotifyIcon _icon = new NotifyIcon();
        readonly Timer _anim = new Timer { Interval = 90 };
        readonly Activity _act = new Activity();
        ToolStripMenuItem _head, _held, _take, _give, _locked, _notify, _autostart, _fps;
        Dashboard _dash;
        IntPtr _hicon;
        float _phase;
        DateTime _errorUntil = DateTime.MinValue;
        TrayState _shown = (TrayState)(-1);
        string _lastTip;
        HoldInfo _hold;                 // as of the last look, once a second
        int _holdLook = Environment.TickCount - 1000;
        readonly System.Threading.SynchronizationContext _ui;

        public TrayApp()
        {
            _inst = this;
            // Immer einen WinForms-Kontext auf diesem (UI-)Thread anlegen. Nach einem Dialog vor dem Start
            // (Ersteinrichtung, Passwort) steht in Current nur der Standardkontext, dessen Post im Threadpool
            // landet: Fenster aus Post wären dann auf einem Thread ohne Nachrichtenschleife und hängen.
            _ui = new WindowsFormsSynchronizationContext();
            System.Threading.SynchronizationContext.SetSynchronizationContext(_ui);

            _act.Load(Log.Snapshot());
            _icon.ContextMenuStrip = Menu();
            _icon.DoubleClick += (s, e) => ShowDash();
            _icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowDash(); };
            Server.OpStarted += (ip, desc, x) =>
            {
                _act.Hit();
                if (Desk.GetFlag("notify", false)) Post(() => Balloon(T("Command from {0}", ip), desc, ToolTipIcon.None));
            };
            Server.OpFinished += (ip, op, ok) => { if (!ok) _errorUntil = DateTime.Now.AddSeconds(8); };
            _anim.Tick += (s, e) => Animate();
            Render(TrayState.Idle);
            _icon.Visible = true;
            _anim.Start();

            // Sicherung (Knopf oder Befehl): Fortschritt anzeigen, per Befehl nie über einem Vollbildspiel
            Ops.SaveBackup.Started += (job, remote) => Post(() =>
            {
                if (remote && Desk.FullscreenActive()) return;
                new BackupDialog(job, remote).Show();
            });

            // FPS-Anzeige: der systemweite Hook gehört zu diesem (UI-)Thread
            if (!Program.Opt.Demo) Fps.Start();

            if (Program.Opt.Demo) Post(ShowDash);   // Demo: Fenster gleich zeigen
            else if (!Program.Opt.AfterUpdate && Program.Opt.CrashCount == 0 && !Desk.GetFlag("welcomed", false))
            {
                Desk.SetFlag("welcomed", true);
                Balloon(T("xpserver is running"), T("Port {0}. A click on the icon shows the live window.", Program.Opt.Port), ToolTipIcon.Info);
            }
        }

        ContextMenuStrip Menu()
        {
            var m = new ContextMenuStrip { Renderer = new DarkMenu(), ShowImageMargin = true, Font = Theme.Ui };
            m.BackColor = Theme.Panel;
            _head = new ToolStripMenuItem("xpserver") { Enabled = false, Tag = "head", Font = Theme.UiBold };
            m.Items.Add(_head);
            _held = new ToolStripMenuItem { Enabled = false, Tag = "held" };
            m.Items.Add(_held);
            m.Items.Add(new ToolStripSeparator());
            var open = new ToolStripMenuItem(T("Open live window"), null, (s, e) => ShowDash()) { Font = Theme.UiBold };
            m.Items.Add(open);
            _take = new ToolStripMenuItem(T("Take the computer back for"));
            _take.DropDown.Renderer = new DarkMenu();
            _take.DropDown.BackColor = Theme.Panel;
            foreach (var x in new[] { 30, 60, 120, 240 })
            {
                int min = x;
                _take.DropDownItems.Add(min < 60 ? T("{0} minutes", min) : min == 60 ? T("1 hour") : T("{0} hours", min / 60), null, (s, e) => TakeBack(min));
            }
            m.Items.Add(_take);
            _give = new ToolStripMenuItem(T("Give the computer back"), null, (s, e) => TakeBack(0));
            m.Items.Add(_give);
            _locked = new ToolStripMenuItem(T("Lock connections"), null, (s, e) => SetLocked(!Server.Locked));
            m.Items.Add(_locked);
            _notify = new ToolStripMenuItem(T("Notify on every command"), null, (s, e) =>
            {
                Desk.SetFlag("notify", !Desk.GetFlag("notify", false));
            });
            m.Items.Add(_notify);
            _fps = new ToolStripMenuItem(T("FPS counter in the game"), null, (s, e) => Fps.Enabled = !Fps.Enabled);
            m.Items.Add(_fps);
            m.Items.Add(new ToolStripSeparator());
            var more = new ToolStripMenuItem(T("Setup"));
            more.DropDown.Renderer = new DarkMenu();
            more.DropDown.BackColor = Theme.Panel;
            _autostart = new ToolStripMenuItem(T("Start with Windows"), null, (s, e) =>
            {
                try { Desk.Autostart = !Desk.Autostart; }
                catch (Exception ex) { Dialogs.Error(T("Autostart not changed: {0}", ex.Message)); }
            });
            more.DropDownItems.Add(_autostart);
            var lang = new ToolStripMenuItem(T("Language"));
            lang.DropDown.Renderer = new DarkMenu();
            lang.DropDown.BackColor = Theme.Panel;
            string set = Desk.Language;
            lang.DropDownItems.Add(new ToolStripMenuItem(T("As Windows"), null, (s, e) => Post(() => SetLanguage(null))) { Checked = !Lang.Known(set) });
            for (int i = 0; i < Lang.All.Length; i++)
            {
                string code = Lang.All[i];
                lang.DropDownItems.Add(new ToolStripMenuItem(Lang.Names[i], null, (s, e) => Post(() => SetLanguage(code))) { Checked = set == code });
            }
            more.DropDownItems.Add(lang);
            more.DropDownItems.Add(T("Set up the firewall exception"), null, (s, e) =>
                Dialogs.Info(T("Firewall"), Desk.AllowFirewall()));
            more.DropDownItems.Add(T("Open the configuration (xpserver.json)"), null, (s, e) => Desk.Open(EnsureConfig()));
            more.DropDownItems.Add(T("Open the log file"), null, (s, e) => Desk.Open(Log.FilePath));
            more.DropDownItems.Add(T("Open the folder"), null, (s, e) => Desk.Open(Program.Here));
            m.Items.Add(more);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(T("Restart"), null, (s, e) => Supervisor.Restart());
            m.Items.Add(T("Quit"), null, (s, e) =>
            {
                if (Dialogs.Confirm(T("Quit xpserver?"), T("xpctl cannot reach this computer afterwards.")))
                    Quit(0);
            });
            Space(m);
            Space(more.DropDown);
            Space(_take.DropDown);
            Space(lang.DropDown);
            m.Opening += (s, e) =>
            {
                _head.Text = "xpserver v" + Program.Version + "  ·  Port " + Program.ShownPort;
                var h = Holds.Current();
                _held.Visible = h != null;
                if (h != null) _held.Text = h.Text(DateTime.UtcNow) + (h.Reason.Length > 0 ? "  ·  " + HoldInfo.Short(h.Reason, 50) : "");
                _give.Visible = h != null && h.Local;
                _locked.Checked = Server.Locked;
                _notify.Checked = Desk.GetFlag("notify", false);
                _autostart.Checked = Desk.Autostart;
                _fps.Checked = Fps.Enabled;
            };

            return m;
        }

        /// <summary>Other language at once: new menu, new window. null = as Windows.</summary>
        void SetLanguage(string code)
        {
            Desk.Language = code;
            Lang.Choose(code);
            var old = _icon.ContextMenuStrip;
            _icon.ContextMenuStrip = Menu();
            if (old != null) old.Dispose();
            if (_dash == null || _dash.IsDisposed) return;
            bool open = _dash.Visible;
            _dash.Dispose();
            if (open) ShowDash();
        }

        void Post(Action a) { _ui.Post(_ => a(), null); }

        /// <summary>Auf dem UI-Thread ausführen (aus beliebigem Thread).</summary>
        public static void OnUiThread(Action a) { if (_inst != null) _inst.Post(a); }

        /// <summary>Hinweisblase, aber nie über einem Vollbildprogramm (Spiel).</summary>
        void Balloon(string title, string text, ToolTipIcon ic)
        {
            if (Desk.FullscreenActive()) return;
            _icon.ShowBalloonTip(4000, title, text.Length > 200 ? text.Substring(0, 200) + " ..." : text, ic);
        }

        void ShowDash()
        {
            if (_dash == null || _dash.IsDisposed) _dash = new Dashboard(_act);
            _dash.ShowByUser();
        }

        void Animate()
        {
            TrayState st = Server.Locked ? TrayState.Locked : Server.ActiveOps > 0 ? TrayState.Busy :
                           DateTime.Now < _errorUntil ? TrayState.Error : TrayState.Idle;
            if (st == TrayState.Busy)
            {
                _phase = (_phase + 0.09f) % 1f;
                Render(st);
            }
            else if (st != _shown) Render(st);
            string tip = T("xpserver :{0}  ·  {1}\n{2} commands, {3} errors", Program.ShownPort,
                st == TrayState.Locked ? T("locked") : st == TrayState.Busy ? T("working") : T("ready"), Server.OpsTotal, Server.ErrorsTotal);
            if (Environment.TickCount - _holdLook >= 1000)
            {
                _holdLook = Environment.TickCount;
                try { _hold = Holds.Current(); } catch (Exception) { _hold = null; }     // folder not readable
            }
            if (_hold != null) tip = _hold.Text(DateTime.UtcNow) + "\n" + tip.Split('\n')[0];     // 63 characters at most
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            if (tip != _lastTip) { _icon.Text = tip; _lastTip = tip; }
        }

        void Render(TrayState st)
        {
            _shown = st;
            using (var bmp = IconMaker.Draw(16, st, _phase))
                _icon.Icon = IconMaker.ToIcon(bmp, ref _hicon);
        }

        string EnsureConfig()
        {
            string p = Cfg.PathUsed ?? Path.Combine(Program.Here, Cfg.Name);
            if (!File.Exists(p))
                File.WriteAllText(p, Setup.ConfigJson(Program.Allow.ConvertAll(c => c.ToString())), new System.Text.UTF8Encoding(false));
            return p;
        }

        /// <summary>The person at the machine takes it for so many minutes, 0 gives it back.</summary>
        static void TakeBack(int minutes)
        {
            try
            {
                var h = Holds.Current();
                if (minutes == 0) Holds.GiveBack(); else Holds.TakeBack(minutes);
                Log.Write(minutes == 0 ? "Rechner wieder freigegeben" : "Rechner zurückgenommen für " + minutes + " min" +
                    (h != null && !h.Local ? ", " + h.Text(DateTime.UtcNow) : ""), LogKind.System);
            }
            catch (Exception e) { Dialogs.Error(T("Hold not written: {0}", e.Message)); }
        }

        public static void SetLocked(bool on)
        {
            Server.Locked = on;
            Log.Write(on ? "Verbindungen gesperrt (über das Symbol)" : "Verbindungen wieder erlaubt", LogKind.System);
        }

        /// <summary>Beendet die Anwendung mit Exit-Code (aus beliebigem Thread).</summary>
        public static void Quit(int code)
        {
            try { if (_inst != null) _inst._icon.Visible = false; } catch { }
            try { if (code == 0) Log.Write("beendet.", LogKind.System); } catch { }
            Environment.Exit(code);
        }

        /// <summary>Einheitliche Abstände im Menü: Luft oben/unten, etwas höhere Zeilen.</summary>
        static void Space(ToolStripDropDown d)
        {
            d.Padding = new Padding(0, 4, 0, 4);
            foreach (ToolStripItem it in d.Items)
                if (!(it is ToolStripSeparator)) it.Padding = new Padding(0, 3, 0, 3);
        }
    }
}
