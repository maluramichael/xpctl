using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;
using static XpServer.Lang;

namespace XpServer.Ui
{
    /// <summary>Vollbild-Erkennung, Einstellungen der Oberfläche (HKCU), Autostart.</summary>
    public static class Desk
    {
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder sb, int n);

        /// <summary>Läuft gerade etwas im Vollbild (Spiel, Video)? Dann keine Hinweise einblenden.</summary>
        public static bool FullscreenActive()
        {
            try
            {
                IntPtr h = GetForegroundWindow();
                if (h == IntPtr.Zero) return false;
                var sb = new StringBuilder(64);
                GetClassNameW(h, sb, 64);
                string cls = sb.ToString();
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return false;
                RECT r;
                if (!GetWindowRect(h, out r)) return false;
                var scr = Screen.FromHandle(h).Bounds;
                return r.L <= scr.Left && r.T <= scr.Top && r.R >= scr.Right && r.B >= scr.Bottom;
            }
            catch { return false; }
        }

        const string UiKey = @"Software\xpctl\xpserver";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool GetFlag(string name, bool def)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(UiKey))
                {
                    var v = k == null ? null : k.GetValue(name);
                    return v == null ? def : Convert.ToInt32(v) != 0;
                }
            }
            catch { return def; }
        }

        public static void SetFlag(string name, bool on)
        {
            if (Program.Opt.Demo) return;
            try { using (var k = Registry.CurrentUser.CreateSubKey(UiKey)) k.SetValue(name, on ? 1 : 0, RegistryValueKind.DWord); }
            catch { }
        }

        /// <summary>Language set by hand ("en", "de"), null = as Windows.</summary>
        public static string Language
        {
            get
            {
                try { using (var k = Registry.CurrentUser.OpenSubKey(UiKey)) return k == null ? null : k.GetValue("lang") as string; }
                catch { return null; }
            }
            set
            {
                if (Program.Opt.Demo) return;
                try
                {
                    using (var k = Registry.CurrentUser.CreateSubKey(UiKey))
                        if (value != null) k.SetValue("lang", value); else k.DeleteValue("lang", false);
                }
                catch { }
            }
        }

        /// <summary>Autostart über HKCU\...\Run (nur dieser Benutzer).</summary>
        public static bool Autostart
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    {
                        var v = k == null ? null : k.GetValue("xpserver") as string;
                        return v != null && v.IndexOf(Program.ExePath, StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                }
                catch { return false; }
            }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue("xpserver", "\"" + Program.ExePath + "\"");
                    else if (k.GetValue("xpserver") != null) k.DeleteValue("xpserver");
                }
            }
        }

        /// <summary>Firewall-Ausnahme für die Exe (XP: netsh firewall). Liefert die Ausgabe von netsh.</summary>
        public static string AllowFirewall()
        {
            string cmd = "netsh firewall add allowedprogram program=\"" + Program.ExePath + "\" name=xpserver mode=ENABLE scope=SUBNET";
            return Proc.Sh(cmd, 30).Trim();
        }

        /// <summary>Folder of a file in the Explorer, with the file selected.</summary>
        public static void Reveal(string file)
        {
            if (System.IO.File.Exists(file)) Run("explorer.exe", "/select,\"" + file + "\"", null);
            else Open(System.IO.Path.GetDirectoryName(file));
        }

        /// <summary>A program with its own folder as the working folder, or a shortcut.</summary>
        public static void Start(string file) { Run(file, "", System.IO.Path.GetDirectoryName(file)); }

        static void Run(string file, string args, string dir)
        {
            try { Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true, WorkingDirectory = dir ?? "" }); }
            catch (Exception e) { Dialogs.Error(T("Cannot be opened: {0}", e.Message)); }
        }

        public static void Open(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception e) { Dialogs.Error(T("Cannot be opened: {0}", e.Message)); }
        }
    }
}
