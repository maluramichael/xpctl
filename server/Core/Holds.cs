using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using static XpServer.Lang;

namespace XpServer
{
    /// <summary>Who has the machine until when.</summary>
    public sealed class HoldInfo
    {
        public string Owner;        // null: folder without a readable owner.txt
        public string Reason = "";
        public DateTime Since, Until;   // UTC
        public double Minutes;

        /// <summary>Taken back by the person at the machine (tray menu).</summary>
        public bool Local { get { return Owner == Holds.LocalOwner; } }

        public int MinutesLeft(DateTime nowUtc) { return Math.Max(1, (int)Math.Ceiling((Until - nowUtc).TotalMinutes)); }

        /// <summary>For the tray tip and the menu: "held by re-nfsu, 7 min left".</summary>
        public string Text(DateTime nowUtc)
        {
            string who = Local ? T("taken back") : Owner == null ? T("held, no owner") : T("held by {0}", Short(Owner, 28));
            return who + ", " + T("{0} min left", MinutesLeft(nowUtc));
        }

        public static string Short(string s, int n) { return s.Length > n ? s.Substring(0, n - 3) + "..." : s; }

        public J ToJ(DateTime nowUtc)
        {
            return J.O("owner", Owner, "reason", Reason, "minutes", Minutes, "since", Stamp(Since), "until", Stamp(Until),
                "left", (long)Math.Max(0, Math.Ceiling((Until - nowUtc).TotalSeconds)), "local", Local);
        }

        static string Stamp(DateTime utc) { return utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture); }
    }

    /// <summary>The lock of the machine: ops hold and release, and "take the machine back" in the tray menu.
    /// The state is the folder that older clients make with mkdir (owner.txt: "name start minutes reason"), so both see each
    /// other. The time runs from the change time of the file, the start written in it comes from the clock of the client.
    /// No Win32, tested by tests/holds on any system.</summary>
    public static class Holds
    {
        public const string LocalOwner = "am-XP";
        const double NoOwnerMinutes = 10;       // a client that died between mkdir and owner.txt
        const double MaxMinutes = 7 * 24 * 60;

        public static string Dir = LockFolder.Dir;
        public static Func<DateTime> Now = () => DateTime.UtcNow;

        static readonly object Gate = new object();
        static HoldInfo _local;                 // wins over the folder, which any client can delete

        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        static string OwnerFile { get { return Path.Combine(Dir, "owner.txt"); } }

        /// <summary>Ops that act on the screen, the drives or start a program.</summary>
        static readonly HashSet<string> Input = new HashSet<string> {
            "click", "press", "settext", "key", "type", "focus", "close", "winmove", "mount", "eject", "start" };

        // ---------- ops ----------

        /// <summary>Op hold. Without owner it only tells who has the machine.</summary>
        public static J Hold(Req r)
        {
            lock (Gate)
            {
                var now = Now();
                var cur = Read(now);
                if (!r.Has("owner")) return J.Ok("held", cur == null ? null : cur.ToJ(now));
                string owner = r.Need("owner");
                double min = r.Dbl("minutes", 60);
                if (!Regex.IsMatch(owner, @"^[\w.-]{1,64}\z") || owner.Equals(LocalOwner, StringComparison.OrdinalIgnoreCase))
                    return J.Err("owner: ein Name ohne Leerzeichen, höchstens 64 Zeichen, nicht " + LocalOwner, ErrorCode.BadRequest);
                if (!(min > 0 && min <= MaxMinutes)) return J.Err("minutes: mehr als 0, höchstens " + MaxMinutes, ErrorCode.BadRequest);
                if (cur != null && cur.Owner != owner) return Busy(cur, now);
                string reason = HoldInfo.Short(Regex.Replace(r.Str("reason", ""), @"\s+", " ").Trim(), 120);
                var h = new HoldInfo { Owner = owner, Reason = reason, Minutes = min, Since = now, Until = now.AddMinutes(min) };
                Write(h);
                return J.Ok("held", h.ToJ(now));
            }
        }

        /// <summary>Op release. force also removes the hold of somebody else, but never a machine taken back at the screen.</summary>
        public static J Release(Req r)
        {
            lock (Gate)
            {
                var now = Now();
                var cur = Read(now);
                if (cur != null && (cur.Local || cur.Owner != r.Str("owner") && !r.Bool("force"))) return Busy(cur, now);
                Delete();
                return J.Ok("held", null);
            }
        }

        static J Busy(HoldInfo h, DateTime now)
        {
            string until = h.Until.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
            var e = J.Err(h.Local ? "am XP zurückgenommen bis " + until :
                (h.Owner == null ? "belegt, ohne Besitzer" : "belegt von " + h.Owner) + " bis " + until, ErrorCode.Busy);
            e["held"] = h.ToJ(now);
            return e;
        }

        /// <summary>The answer to a request that has to wait because the machine was taken back, otherwise null.</summary>
        public static J Refuse(Req r)
        {
            bool input = Input.Contains(r.Op) || r.Op == "run" && r.Bool("detach") || r.Op == "uninstall" && r.Bool("run") ||
                r.Op == "install" && !r.Bool("detect_only");
            if (!input) return null;
            lock (Gate)
            {
                var now = Now();
                var cur = Read(now);
                return cur != null && cur.Local ? Busy(cur, now) : null;
            }
        }

        // ---------- the person at the machine ----------

        /// <summary>Ends whatever hold there is and refuses input for so many minutes.</summary>
        public static void TakeBack(double minutes)
        {
            lock (Gate)
            {
                var now = Now();
                _local = new HoldInfo { Owner = LocalOwner, Minutes = minutes, Since = now, Until = now.AddMinutes(minutes) };
                Write(_local);
            }
        }

        public static void GiveBack()
        {
            lock (Gate)
            {
                _local = null;
                Delete();
            }
        }

        public static HoldInfo Current() { lock (Gate) return Read(Now()); }

        /// <summary>Removes a lock whose time is up. Under the same gate as hold, so it never deletes one just taken.</summary>
        public static bool Sweep() { lock (Gate) return LockFolder.Sweep(Dir, Now()); }

        // ---------- state ----------

        static HoldInfo Read(DateTime now)
        {
            if (_local != null && now < _local.Until) return _local;
            _local = null;
            if (!Directory.Exists(Dir)) return null;
            HoldInfo h = null;
            try { h = Parse(); } catch (IOException) { }     // an older client is writing it right now
            if (h == null)
            {
                var made = Directory.GetLastWriteTimeUtc(Dir);
                h = new HoldInfo { Minutes = NoOwnerMinutes, Since = made, Until = made.AddMinutes(NoOwnerMinutes) };
            }
            if (now >= h.Until) return null;
            if (h.Local) _local = h;                         // after a restart
            return h;
        }

        static HoldInfo Parse()
        {
            if (!File.Exists(OwnerFile)) return null;
            string text;
            using (var f = new FileStream(OwnerFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var rd = new StreamReader(f, Encoding.UTF8)) text = rd.ReadToEnd();
            var p = text.Trim().Split(new[] { ' ' }, 4);
            double min;
            if (p.Length < 3 || !double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out min) || !(min >= 0 && min < 1e6)) return null;
            var since = File.GetLastWriteTimeUtc(OwnerFile);
            return new HoldInfo { Owner = p[0], Reason = p.Length > 3 ? p[3].Trim() : "", Minutes = min, Since = since, Until = since.AddMinutes(min) };
        }

        static void Write(HoldInfo h)
        {
            Directory.CreateDirectory(Dir);
            string line = h.Owner + " " + (h.Since - Epoch).TotalSeconds.ToString("F0", CultureInfo.InvariantCulture) + " " +
                h.Minutes.ToString("0.###", CultureInfo.InvariantCulture) + (h.Reason.Length > 0 ? " " + h.Reason : "");
            File.WriteAllText(OwnerFile, line + "\r\n", new UTF8Encoding(false));
            File.SetLastWriteTimeUtc(OwnerFile, h.Since);
        }

        static void Delete()
        {
            if (Directory.Exists(Dir)) Directory.Delete(Dir, true);
        }
    }
}
