using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;

namespace XpServer
{
    /// <summary>Grund-Ops: ping, run, put, get, update.</summary>
    public static class CoreOps
    {
        static string _self;    // the running exe cannot change, only be renamed (update)

        static string SelfSha256()
        {
            if (_self != null) return _self;
            using (var f = File.OpenRead(Program.ExePath))
            using (var h = SHA256.Create()) return _self = Server.Hex(h.ComputeHash(f));
        }

        /// <summary>platform.platform() auf XP: "Windows-XP-5.1.2600-SP3".</summary>
        static string Platform()
        {
            var v = Environment.OSVersion;
            string name = v.Version.Major == 5 && v.Version.Minor == 1 ? "XP" :
                          v.Version.Major == 5 && v.Version.Minor == 2 ? "2003Server" : v.Version.Major + "." + v.Version.Minor;
            string sp = v.ServicePack.Replace("Service Pack ", "SP");
            return string.Format("Windows-{0}-{1}.{2}.{3}{4}", name, v.Version.Major, v.Version.Minor, v.Version.Build,
                sp.Length > 0 ? "-" + sp : "");
        }

        [Op("ping")]
        static J Ping(Conn c, Req r)
        {
            return J.Ok(
                "version", (long)Program.Version,
                "sha256", SelfSha256(),
                "supervised", true,
                "script", Program.ExePath,
                "host", Dns.GetHostName(),
                "os", Platform(),
                "runtime", ".NET " + Environment.Version,
                "kind", "net",
                "time", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                "cwd", Environment.CurrentDirectory);
        }

        [Op("run")]
        static J Run(Conn c, Req r)
        {
            string cmd = r.Need("cmd");
            string cwd = r.Or("cwd", null);
            double timeout = r.Dbl("timeout", 60);
            if (r.Bool("detach"))
                return J.Ok("detached", true, "pid", (long)Proc.Detach(cmd, cwd));
            var res = Proc.Run(Proc.Shell(cmd, cwd), timeout);
            return J.Ok("exit", (long)res.Exit, "timed_out", res.TimedOut,
                "stdout", Proc.Oem.GetString(res.Out), "stderr", Proc.Oem.GetString(res.Err));
        }

        [Op("put")]
        static J Put(Conn c, Req r)
        {
            string path = r.Need("path");
            long size = r.Int("size");
            string name = r.Or("name", "datei");
            if (path.EndsWith("\\") || path.EndsWith("/") || Directory.Exists(path)) path = Path.Combine(path, name);
            string parent = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent))
            {
                if (r.Bool("mkdir")) Directory.CreateDirectory(parent);
                else return J.Err("Zielordner fehlt: " + parent, ErrorCode.NotFound);
            }
            c.SendJson(J.Ok("ready", true, "target", path));
            string part = path + ".part";
            long got = 0;
            using (var h = SHA256.Create())
            {
                // An error (disk full, no access) is reported after all data arrived, otherwise the rest would be read as requests.
                Exception bad = null;
                FileStream f = null;
                try
                {
                    try { f = new FileStream(part, FileMode.Create, FileAccess.Write); }
                    catch (Exception e) { bad = e; }
                    while (got < size)
                    {
                        var data = c.RecvFrame();
                        got += data.Length;
                        if (bad != null) continue;
                        try { f.Write(data, 0, data.Length); } catch (Exception e) { bad = e; }
                        h.TransformBlock(data, 0, data.Length, null, 0);
                    }
                }
                finally
                {
                    if (f != null) try { f.Dispose(); } catch (Exception e) { bad = bad ?? e; }
                }
                h.TransformFinalBlock(new byte[0], 0, 0);
                try
                {
                    if (bad != null) throw bad;
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(part, path);
                }
                catch { if (f != null) try { File.Delete(part); } catch { } throw; }
                return J.Ok("size", got, "sha256", Server.Hex(h.Hash), "target", path);
            }
        }

        [Op("get")]
        static J Get(Conn c, Req r)
        {
            string path = r.Need("path");
            if (!File.Exists(path)) return J.Err("keine Datei: " + path, ErrorCode.NotFound);
            long size = new FileInfo(path).Length;
            using (var h = SHA256.Create())
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                c.SendJson(J.Ok("ready", true, "size", size));
                // Exactly the announced bytes, also when the file grows (a log) or shrinks meanwhile.
                var buf = new byte[Conn.Chunk];
                long left = size;
                string bad = null;
                while (left > 0)
                {
                    int want = (int)Math.Min(buf.Length, left), n = 0;
                    if (bad == null)
                    {
                        try { n = f.Read(buf, 0, want); if (n == 0) bad = "Datei wurde beim Lesen kürzer: " + path; }
                        catch (IOException e) { bad = e.Message; }
                    }
                    if (bad != null) { Array.Clear(buf, 0, buf.Length); n = want; }
                    h.TransformBlock(buf, 0, n, null, 0);
                    c.SendFrame(buf, 0, n);
                    left -= n;
                }
                if (bad != null) return J.Err(bad);
                h.TransformFinalBlock(new byte[0], 0, 0);
                return J.Ok("size", size, "sha256", Server.Hex(h.Hash));
            }
        }

        /// <summary>Ersetzt xpserver.exe durch die gesendete Version und übergibt an sie.
        /// Die alte bleibt als xpserver.exe.bak, bis die neue lauscht; kommt sie nicht hoch, läuft die alte weiter.</summary>
        [Op("update")]
        static J Update(Conn c, Req r)
        {
            long size = r.Int("size");
            string want = r.Need("sha256");
            c.SendJson(J.Ok("ready", true));
            var ms = new MemoryStream();
            while (ms.Length < size) { var d = c.RecvFrame(); ms.Write(d, 0, d.Length); }
            var data = ms.ToArray();
            string got;
            using (var h = SHA256.Create()) got = Server.Hex(h.ComputeHash(data));
            if (got != want) return J.Err("Prüfsumme stimmt nicht");
            if (data.Length < 2 || data[0] != 'M' || data[1] != 'Z')
                return J.Err("keine Exe: xpctl update schickt für diesen Server xpserver.exe (server/dist), nicht xpserver.py", ErrorCode.BadRequest);
            Supervisor.Install(data);
            Log.Write("  Update eingespielt (" + data.Length + " Bytes), starte neu", LogKind.System);
            Supervisor.Handover();
            return J.Ok("restarting", true, "sha256", want);
        }
    }
}
