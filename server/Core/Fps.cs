using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace XpServer
{
    /// <summary>
    /// FPS-Anzeige im Spiel (eigener Fraps-Nachbau). Die Arbeit im Spiel macht die native DLL xpfps.dll
    /// (Quelle in server/native/xpfps, eingebettet in die Exe). xpserver
    /// <list type="bullet">
    /// <item>legt die DLL neben die Exe (Name mit Prüfsumme: eine alte Version, die ein laufendes Spiel festhält, stört nicht),</item>
    /// <item>legt den gemeinsamen Speicher "xpctl_xpfps" an und schreibt die Einstellungen hinein,</item>
    /// <item>lässt "rundll32 xpfps.dll,Probe" die Adressen von Present/Flip ermitteln (eigener Prozess, ein Treiberabsturz trifft nur den),</item>
    /// <item>setzt den systemweiten Hook (SetWindowsHookEx), der die DLL in die GUI-Prozesse bringt,</item>
    /// <item>schreibt Meldungen der Spiele ins Log und speichert Screenshots als JPEG.</item>
    /// </list>
    /// Offsets des gemeinsamen Speichers: server/native/xpfps/shared.h (dort per static_assert festgeschrieben).
    /// </summary>
    public static class Fps
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
        static extern IntPtr CreateFileMappingA(IntPtr file, IntPtr sa, uint protect, uint high, uint low, string name);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
        static extern IntPtr OpenFileMappingA(uint access, bool inherit, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr MapViewOfFile(IntPtr map, uint access, uint high, uint low, UIntPtr bytes);
        [DllImport("kernel32.dll")] static extern bool UnmapViewOfFile(IntPtr view);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryW(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr mod, string name);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookExW(int id, IntPtr proc, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

        const uint PAGE_READWRITE = 4, FILE_MAP_ALL_ACCESS = 0xF001F, FILE_MAP_READ = 4;
        const int WH_GETMESSAGE = 3, WH_CBT = 5;
        const string MapName = "xpctl_xpfps";
        const uint Magic = 0x31504658, Version = 1, Size = 8192;

        // Offsets wie in shared.h
        const int OffMagic = 0, OffVersion = 4, OffSize = 8, OffEnabled = 12, OffKeyShot = 16, OffKeyOverlay = 20, OffCorner = 24,
            OffProbeState = 28, OffLivePid = 32, OffLiveTick = 36, OffFps = 40, OffEventSeq = 44, OffShotSeq = 48, OffShotAck = 52,
            OffShotW = 56, OffShotH = 60, OffShotPid = 64, OffFrames = 68, OffShotDir = 128, OffBlacklist = 400, OffLiveExe = 1424,
            OffLiveApi = 1488, OffShotMap = 1504, OffShotExe = 1568, OffShotStamp = 1632, OffProbeLog = 1664, OffEvents = 2176,
            OffModules = 6400, ModuleSize = 400;
        const int ProbeDone = 2;

        const string UiKey = @"Software\xpctl\xpserver";
        public const int DefaultKeyShot = 0x79, DefaultKeyOverlay = 0x7B;   // F10, F12 wie Fraps

        static IntPtr _map, _view, _hookMsg, _hookCbt, _dll;
        static string _dllPath;
        static int _lastEvent;
        static Timer _poll;
        static volatile bool _saving;
        static int _framesAtRelease = -1, _pidAtRelease;    // after the last request: see FrameRequest.Settle
        static bool _grabbing;                  // a request of the server is under way, its frame is not for the screenshot folder
        static int _dropUntil;                  // TickCount: a frame that comes after its request gave up is thrown away
        static bool _drop;
        static readonly object ShotGate = new object(), GrabOne = new object();
        static readonly object Sync = new object();

        /// <summary>Ergebnis des Probe-Laufs für die Oberfläche.</summary>
        public static string ProbeText = "noch nicht gelaufen";
        /// <summary>Letzte Meldungen der Spiele (neueste zuletzt).</summary>
        public static readonly List<string> Recent = new List<string>();
        public static event Action Changed;

        // ---------- Einstellungen (HKCU wie backup_dir) ----------

        static object RegGet(string name)
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(UiKey)) return k == null ? null : k.GetValue(name); }
            catch { return null; }
        }

        static void RegSet(string name, object v, RegistryValueKind kind)
        {
            if (Program.Opt.Demo) return;
            using (var k = Registry.CurrentUser.CreateSubKey(UiKey))
            {
                if (v == null || (v is string && ((string)v).Length == 0)) k.DeleteValue(name, false);
                else k.SetValue(name, v, kind);
            }
        }

        public static bool Enabled
        {
            get { var v = RegGet("fps_enabled"); return v == null || Convert.ToInt32(v) != 0; }
            set { RegSet("fps_enabled", value ? 1 : 0, RegistryValueKind.DWord); Apply(); }
        }

        public static int KeyShot
        {
            get { var v = RegGet("fps_key_shot"); return v == null ? DefaultKeyShot : Convert.ToInt32(v); }
            set { RegSet("fps_key_shot", value, RegistryValueKind.DWord); WriteConfig(); }
        }

        public static int KeyOverlay
        {
            get { var v = RegGet("fps_key_overlay"); return v == null ? DefaultKeyOverlay : Convert.ToInt32(v); }
            set { RegSet("fps_key_overlay", value, RegistryValueKind.DWord); WriteConfig(); }
        }

        /// <summary>Ordner für Screenshots. Muss existieren, wird nie angelegt (wie der Zielordner der Sicherung).</summary>
        public static string ShotDir
        {
            get { var v = RegGet("shot_dir") as string; return string.IsNullOrEmpty(v) ? null : v; }
            set { RegSet("shot_dir", value, RegistryValueKind.String); WriteConfig(); }
        }

        /// <summary>Exe-Namen ohne Anzeige, durch ; getrennt (gilt für Spiele, die danach starten).</summary>
        public static string Blacklist
        {
            get { return RegGet("fps_blacklist") as string ?? ""; }
            set { RegSet("fps_blacklist", value, RegistryValueKind.String); WriteConfig(); }
        }

        public static string KeyName(int vk) { return vk == 0 ? "aus" : ((System.Windows.Forms.Keys)vk).ToString(); }

        /// <summary>"F10", "Pause", "aus" -> virtueller Tastencode.</summary>
        public static int ParseKey(string s)
        {
            s = (s ?? "").Trim();
            if (s.Length == 0 || s.Equals("aus", StringComparison.OrdinalIgnoreCase) || s.Equals("off", StringComparison.OrdinalIgnoreCase)) return 0;
            try
            {
                var k = (System.Windows.Forms.Keys)Enum.Parse(typeof(System.Windows.Forms.Keys), s, true);
                int vk = (int)k & 0xFF;
                if (vk > 0 && (int)k == vk) return vk;
            }
            catch { }
            throw new OpError("unbekannte Taste: " + s + " (z. B. F10, F11, Scroll, Pause)") { Code = ErrorCode.BadRequest };
        }

        // ---------- Start ----------

        /// <summary>Beim Start der Oberfläche (UI-Thread, der Hook hängt an diesem Thread).</summary>
        public static void Start()
        {
            try
            {
                _dllPath = ExtractDll();
                OpenShared();
                WriteConfig();
                _poll = new Timer(_ => Poll(), null, 500, 250);
                var t = new Thread(() =>
                {
                    RunProbe();
                    Ui.TrayApp.OnUiThread(Apply);
                }) { IsBackground = true, Name = "fps-probe" };
                t.Start();
            }
            catch (Exception ex)
            {
                ProbeText = "Fehler: " + ex.Message;
                Log.Write("FPS-Anzeige nicht gestartet: " + ex.Message, LogKind.Error);
            }
        }

        static string ExtractDll()
        {
            byte[] data;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("xpfps.dll"))
            {
                if (s == null) throw new InvalidOperationException("xpfps.dll fehlt in der Exe");
                data = new byte[s.Length];
                int off = 0;
                while (off < data.Length) { int n = s.Read(data, off, data.Length - off); if (n <= 0) break; off += n; }
            }
            string hash;
            using (var md5 = MD5.Create()) hash = Server.Hex(md5.ComputeHash(data)).Substring(0, 8);
            string path = Path.Combine(Program.Here, "xpfps-" + hash + ".dll");
            if (!File.Exists(path) || new FileInfo(path).Length != data.Length) File.WriteAllBytes(path, data);
            // ältere Versionen aufräumen, soweit kein Spiel sie mehr festhält
            foreach (var old in Directory.GetFiles(Program.Here, "xpfps-*.dll"))
                if (!string.Equals(old, path, StringComparison.OrdinalIgnoreCase))
                    try { File.Delete(old); } catch { }
            return path;
        }

        static void OpenShared()
        {
            _map = CreateFileMappingA(new IntPtr(-1), IntPtr.Zero, PAGE_READWRITE, 0, Size, MapName);
            if (_map == IntPtr.Zero) throw new InvalidOperationException("gemeinsamer Speicher: Fehler " + Marshal.GetLastWin32Error());
            _view = MapViewOfFile(_map, FILE_MAP_ALL_ACCESS, 0, 0, new UIntPtr(Size));
            if (_view == IntPtr.Zero) throw new InvalidOperationException("gemeinsamer Speicher: Fehler " + Marshal.GetLastWin32Error());
            // Ein laufendes Spiel kann den Speicher von einem früheren xpserver noch offen halten: Zähler dann behalten
            if ((uint)Marshal.ReadInt32(_view, OffMagic) != Magic || (uint)Marshal.ReadInt32(_view, OffVersion) != Version)
            {
                Marshal.Copy(new byte[Size], 0, _view, (int)Size);
                Marshal.WriteInt32(_view, OffVersion, (int)Version);
                Marshal.WriteInt32(_view, OffSize, (int)Size);
                Marshal.WriteInt32(_view, OffMagic, unchecked((int)Magic));
            }
            Marshal.WriteInt32(_view, OffShotAck, Marshal.ReadInt32(_view, OffShotSeq));
            _lastEvent = Marshal.ReadInt32(_view, OffEventSeq);
        }

        static void WriteStr(int off, int max, string s)
        {
            var b = Encoding.Default.GetBytes(s ?? "");
            int n = Math.Min(b.Length, max - 1);
            Marshal.Copy(b, 0, new IntPtr(_view.ToInt64() + off), n);
            Marshal.WriteByte(_view, off + n, 0);
        }

        static string ReadStr(int off, int max)
        {
            var b = new byte[max];
            Marshal.Copy(new IntPtr(_view.ToInt64() + off), b, 0, max);
            int n = Array.IndexOf(b, (byte)0);
            return Encoding.Default.GetString(b, 0, n < 0 ? max : n);
        }

        static bool _armed;

        /// <summary>For the time of a request the DLL listens to FrameRequest.Key instead of the user's key.</summary>
        static void Arm(bool on)
        {
            lock (Sync)
            {
                _armed = on;
                Marshal.WriteInt32(_view, OffKeyShot, on ? FrameRequest.Key : KeyShot);
                WriteStr(OffShotDir, 272, ShotDir ?? (on ? "-" : ""));
            }
        }

        static void WriteConfig()
        {
            if (_view == IntPtr.Zero || Program.Opt.Demo) return;
            lock (Sync)
            {
                Marshal.WriteInt32(_view, OffKeyShot, _armed ? FrameRequest.Key : KeyShot);
                Marshal.WriteInt32(_view, OffKeyOverlay, KeyOverlay);
                WriteStr(OffShotDir, 272, ShotDir ?? (_armed ? "-" : ""));   // the DLL refuses without a folder
                WriteStr(OffBlacklist, 1024, Blacklist.ToLowerInvariant());
                Marshal.WriteInt32(_view, OffEnabled, Enabled ? 1 : 0);
            }
            var c = Changed;
            if (c != null) c();
        }

        /// <summary>Hook an oder aus, je nach Einstellung. Nur auf dem UI-Thread aufrufen.</summary>
        static void Apply()
        {
            WriteConfig();
            if (_view == IntPtr.Zero || _dllPath == null) return;
            bool on = Enabled;
            if (on && _hookMsg == IntPtr.Zero)
            {
                if (_dll == IntPtr.Zero) _dll = LoadLibraryW(_dllPath);
                IntPtr msg = _dll == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(_dll, "XpfpsMsgProc");
                IntPtr cbt = _dll == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(_dll, "XpfpsCbtProc");
                if (msg == IntPtr.Zero || cbt == IntPtr.Zero)
                {
                    Log.Write("FPS-Anzeige: " + Path.GetFileName(_dllPath) + " nicht ladbar (Fehler " + Marshal.GetLastWin32Error() + ")", LogKind.Error);
                    return;
                }
                _hookMsg = SetWindowsHookExW(WH_GETMESSAGE, msg, _dll, 0);
                _hookCbt = SetWindowsHookExW(WH_CBT, cbt, _dll, 0);
                if (_hookMsg == IntPtr.Zero) Log.Write("FPS-Anzeige: SetWindowsHookEx fehlgeschlagen (" + Marshal.GetLastWin32Error() + ")", LogKind.Error);
                else Log.Write("FPS-Anzeige an (" + Path.GetFileName(_dllPath) + ", Screenshot " + KeyName(KeyShot) + ", Anzeige " + KeyName(KeyOverlay) + ")", LogKind.System);
            }
            else if (!on && _hookMsg != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hookMsg);
                if (_hookCbt != IntPtr.Zero) UnhookWindowsHookEx(_hookCbt);
                _hookMsg = _hookCbt = IntPtr.Zero;
                Log.Write("FPS-Anzeige aus (laufende Spiele zeigen nichts mehr, neue bekommen keinen Hook)", LogKind.System);
            }
        }

        public static bool Hooked { get { return _hookMsg != IntPtr.Zero; } }

        static void RunProbe()
        {
            Marshal.WriteInt32(_view, OffProbeState, 0);
            string rundll = Path.Combine(Environment.SystemDirectory, "rundll32.exe");
            var psi = new ProcessStartInfo(rundll, "\"" + _dllPath + "\",Probe") { UseShellExecute = false, CreateNoWindow = true };
            var sw = Stopwatch.StartNew();
            try
            {
                using (var p = Process.Start(psi))
                    if (!p.WaitForExit(30000)) { try { p.Kill(); } catch { } }
            }
            catch (Exception ex) { ProbeText = "rundll32 nicht startbar: " + ex.Message; }
            int state = Marshal.ReadInt32(_view, OffProbeState);
            string log = ReadStr(OffProbeLog, 512).Trim();
            if (state != ProbeDone)
            {
                // abgestürzt oder hängengeblieben: ohne Adressen weiter (OpenGL braucht keine)
                Marshal.Copy(new byte[ModuleSize * 3], 0, new IntPtr(_view.ToInt64() + OffModules), ModuleSize * 3);
                Marshal.WriteInt32(_view, OffProbeState, ProbeDone);
                ProbeText = "Probe-Lauf fehlgeschlagen, nur OpenGL. " + log;
                Log.Write("FPS-Anzeige: " + ProbeText, LogKind.Error);
            }
            else
            {
                ProbeText = log + " (" + sw.ElapsedMilliseconds + " ms)";
                Log.Write("FPS-Anzeige, Probe-Lauf: " + ProbeText, LogKind.System);
            }
            var c = Changed;
            if (c != null) c();
        }

        // ---------- Meldungen und Screenshots aus den Spielen ----------

        static void Poll()
        {
            try
            {
                int seq = Marshal.ReadInt32(_view, OffEventSeq);
                if (seq - _lastEvent > 16) _lastEvent = seq - 16;
                while (_lastEvent != seq)
                {
                    int s = _lastEvent + 1;
                    int off = OffEvents + (s % 16) * 256;
                    if (Marshal.ReadInt32(_view, off) != s) break;   // Text noch nicht fertig geschrieben
                    _lastEvent = s;
                    string text = ReadStr(off + 4, 252);
                    bool bad = text.IndexOf("fehl", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("nicht", StringComparison.OrdinalIgnoreCase) >= 0;
                    Remember(text);
                    Log.Write("  FPS: " + text, bad ? LogKind.Error : LogKind.Info);
                }
                lock (ShotGate)
                {
                    if (_drop && Environment.TickCount - _dropUntil > 0) _drop = false;
                    int shot = Marshal.ReadInt32(_view, OffShotSeq);
                    if (!_saving && !_grabbing && shot != Marshal.ReadInt32(_view, OffShotAck))
                    {
                        if (_drop) { _drop = false; Marshal.WriteInt32(_view, OffShotAck, shot); }
                        else
                        {
                            _saving = true;
                            new Thread(SaveShot) { IsBackground = true, Name = "fps-screenshot" }.Start();
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Write("FPS-Anzeige: " + ex.Message, LogKind.Error); }
        }

        static void Remember(string text)
        {
            lock (Recent)
            {
                Recent.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + text);
                while (Recent.Count > 8) Recent.RemoveAt(0);
            }
            var c = Changed;
            if (c != null) c();
        }

        static void SaveShot()
        {
            int seq = Marshal.ReadInt32(_view, OffShotSeq);
            string map = ReadStr(OffShotMap, 64), exe = ReadStr(OffShotExe, 64), stamp = ReadStr(OffShotStamp, 32);
            int w = Marshal.ReadInt32(_view, OffShotW), h = Marshal.ReadInt32(_view, OffShotH);
            try
            {
                string dir = ShotDir;
                if (dir == null) throw new OpError("kein Ordner eingestellt") { Code = ErrorCode.NotConfigured };
                if (!Directory.Exists(dir)) throw new OpError("Ordner fehlt: " + dir + " (wird nicht angelegt)") { Code = ErrorCode.NotFound };
                string name = Path.GetFileNameWithoutExtension(exe);
                if (name.Length == 0) name = "spiel";
                string path = Path.Combine(dir, name + "_" + stamp + ".jpg");
                for (int i = 2; File.Exists(path); i++) path = Path.Combine(dir, name + "_" + stamp + "_" + i + ".jpg");
                var sw = Stopwatch.StartNew();
                Encode(map, w, h, path);
                string text = "Screenshot gespeichert: " + path + " (" + w + "x" + h + ", " + (new FileInfo(path).Length / 1024) + " KB, " + sw.ElapsedMilliseconds + " ms)";
                Remember(text);
                Log.Write("  FPS: " + text, LogKind.Ok);
            }
            catch (Exception ex)
            {
                string text = "Screenshot nicht gespeichert: " + ex.Message;
                Remember(text);
                Log.Write("  FPS: " + text, LogKind.Error);
            }
            finally
            {
                Marshal.WriteInt32(_view, OffShotAck, seq);
                _saving = false;
            }
        }

        /// <summary>
        /// The next frame of the game with this process id, straight from its back buffer. The game has to be in front
        /// (the DLL looks at keys only then). OpError when no frame comes.
        /// </summary>
        public static Bitmap Grab(int pid, int timeoutMs)
        {
            lock (GrabOne)
            {
                for (int waited = 0; ; waited += 20)     // an F10 shot may still be on its way to the disk
                {
                    lock (ShotGate)
                        if (!_saving && Marshal.ReadInt32(_view, OffShotSeq) == Marshal.ReadInt32(_view, OffShotAck)) { _grabbing = true; break; }
                    if (waited >= 3000) throw new OpError("der vorige Screenshot wird noch gespeichert") { Code = ErrorCode.Busy };
                    Thread.Sleep(20);
                }
                bool came = false;
                try
                {
                    if (_pidAtRelease == pid)
                        FrameRequest.Settle(() => Marshal.ReadInt32(_view, OffFrames), _framesAtRelease, Thread.Sleep, 1000);
                    came = FrameRequest.Run(() => Marshal.ReadInt32(_view, OffShotSeq), Arm,
                        down => keybd_event(FrameRequest.Key, 0, down ? 0u : 2u, UIntPtr.Zero), Thread.Sleep, timeoutMs);
                    _pidAtRelease = pid;
                    _framesAtRelease = Marshal.ReadInt32(_view, OffFrames);
                    if (!came) throw new OpError("das Spiel hat in " + timeoutMs + " ms kein Bild geliefert (Grund evtl. im Log)") { Code = ErrorCode.Timeout };
                    int from = Marshal.ReadInt32(_view, OffShotPid);
                    if (from != pid) throw new OpError("Bild kam von einem anderen Programm (pid " + from + ")");
                    Bitmap copy = null;
                    WithPixels(ReadStr(OffShotMap, 64), Marshal.ReadInt32(_view, OffShotW), Marshal.ReadInt32(_view, OffShotH),
                        b => copy = b.Clone(new Rectangle(0, 0, b.Width, b.Height), PixelFormat.Format24bppRgb));
                    return copy;
                }
                finally
                {
                    lock (ShotGate)
                    {
                        if (came) Marshal.WriteInt32(_view, OffShotAck, Marshal.ReadInt32(_view, OffShotSeq));
                        else { _drop = true; _dropUntil = Environment.TickCount + 2000; }
                        _grabbing = false;
                    }
                }
            }
        }

        public static void SaveJpeg(Bitmap bmp, Stream to, int quality)
        {
            ImageCodecInfo jpeg = null;
            foreach (var c in ImageCodecInfo.GetImageEncoders()) if (c.MimeType == "image/jpeg") jpeg = c;
            using (var ps = new EncoderParameters(1))
            {
                ps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)quality);
                bmp.Save(to, jpeg, ps);
            }
        }

        static void Encode(string map, int w, int h, string path)
        {
            string part = path + ".part";
            WithPixels(map, w, h, bmp => { using (var f = File.Create(part)) SaveJpeg(bmp, f, 92); });
            File.Move(part, path);
        }

        /// <summary>Hands the pixels a game left in the shared memory to use(), valid only during that call.</summary>
        static void WithPixels(string map, int w, int h, Action<Bitmap> use)
        {
            if (w <= 0 || h <= 0 || w > 8192 || h > 8192) throw new OpError("ungültige Größe " + w + "x" + h);
            IntPtr m = OpenFileMappingA(FILE_MAP_READ, false, map);
            if (m == IntPtr.Zero) throw new OpError("Bilddaten weg (Spiel beendet?)");
            IntPtr v = MapViewOfFile(m, FILE_MAP_READ, 0, 0, new UIntPtr((uint)(w * h * 4)));
            try
            {
                if (v == IntPtr.Zero) throw new OpError("Bilddaten nicht lesbar");
                using (var bmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppRgb, v)) use(bmp);
            }
            finally
            {
                if (v != IntPtr.Zero) UnmapViewOfFile(v);
                CloseHandle(m);
            }
        }

        // ---------- Zustand für Oberfläche und Op ----------

        public sealed class Live { public string Exe, Api; public int Fps, Pid; public long Frames; public int AgeMs; }

        /// <summary>--demo has no hook of its own, it only reads what the real server beside it measures.</summary>
        static bool Look()
        {
            if (!Program.Opt.Demo) return false;
            if (_map == IntPtr.Zero) _map = OpenFileMappingA(FILE_MAP_READ, false, MapName);
            if (_map == IntPtr.Zero) return false;
            var v = MapViewOfFile(_map, FILE_MAP_READ, 0, 0, new UIntPtr(Size));
            if (v == IntPtr.Zero) return false;
            _view = v;
            string probe = ReadStr(OffProbeLog, 512);
            if (probe.Length > 0) ProbeText = probe.Trim();
            return true;
        }

        /// <summary>Zuletzt gemessenes Spiel, null wenn seit 2 s nichts kam.</summary>
        public static Live Current()
        {
            if (_view == IntPtr.Zero && !Look()) return null;
            int tick = Marshal.ReadInt32(_view, OffLiveTick);
            if (tick == 0) return null;
            int age = Environment.TickCount - tick;
            if (age < 0 || age > 2000) return null;
            return new Live
            {
                Exe = ReadStr(OffLiveExe, 64), Api = ReadStr(OffLiveApi, 16), Fps = Marshal.ReadInt32(_view, OffFps),
                Pid = Marshal.ReadInt32(_view, OffLivePid), Frames = (uint)Marshal.ReadInt32(_view, OffFrames), AgeMs = age,
            };
        }

        /// <summary>xpctl fps: aktuelle FPS des laufenden Spiels (nichts wird gespeichert).</summary>
        [Op("fps")]
        static J FpsOp(Conn c, Req r)
        {
            var l = Current();
            var o = J.Ok("enabled", Enabled, "hooked", Hooked, "probe", ProbeText);
            if (l == null) { o["game"] = null; return o; }
            o["game"] = l.Exe;
            o["pid"] = (long)l.Pid;
            o["api"] = l.Api;
            o["fps"] = (long)l.Fps;
            o["frames"] = l.Frames;
            o["age_ms"] = (long)l.AgeMs;
            return o;
        }
    }
}
