using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace XpServer.Ops
{
    /// <summary>
    /// uxtheme: schaltet die Signaturprüfung für Visual Styles in der uxtheme.dll 6.0.2900.5512 ab (Byte-Patch
    /// und PE-Checksumme in Core/UxThemePatch.cs), damit unsignierte .msstyles laden. Aktionen: status (nur lesen),
    /// patch, restore. Nur die bekannte Originaldatei (md5) oder die schon gepatchte wird angefasst, jede andere
    /// Version lehnt die Op ab. Die Op startet nie neu: die DLL in system32 ist geladen, der Austausch dort
    /// passiert beim nächsten Start.
    ///
    /// Verfahren (Reihenfolge ist Absicht):
    ///  1. Sicherung des Originals nach X:\xpctl\backup\uxtheme-6.0.2900.5512.dll (md5 geprüft), vorher nichts ändern.
    ///  2. Die gepatchte (bzw. beim restore die originale) Datei wird als X:\xpctl\staging\uxtheme.dll bereitgelegt.
    ///  3. dllcache und ServicePackFiles\i386 werden sofort ersetzt (dort ist die Datei nicht geladen): Datei
    ///     daneben schreiben, md5 prüfen, per File.Replace tauschen. Scheitert das, ist system32 noch unberührt.
    ///  4. system32 per MoveFileEx(MOVEFILE_DELAY_UNTIL_REBOOT | MOVEFILE_REPLACE_EXISTING): der Eintrag in
    ///     PendingFileRenameOperations wird vom Session Manager beim nächsten Start abgearbeitet, bevor winlogon
    ///     (und damit Windows File Protection) läuft. So gibt es kein Fenster, in dem WFP die Datei zurückholt,
    ///     und kein Umbenennen einer geladenen DLL.
    /// </summary>
    public static class UxTheme
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool MoveFileExW(string src, string dst, int flags);
        const int MOVEFILE_REPLACE_EXISTING = 1, MOVEFILE_DELAY_UNTIL_REBOOT = 4;

        const string SessionKey = @"SYSTEM\CurrentControlSet\Control\Session Manager";

        class Copy
        {
            public string Name, Path, Md5, State, Version;
            public bool Exists;
            public long Size;
            public byte[] Data;
        }

        static string Root() { return Path.GetPathRoot(Common.SysRoot()); }
        static string Sys32() { return Path.Combine(Path.Combine(Common.SysRoot(), "system32"), "uxtheme.dll"); }
        static string Cache() { return Path.Combine(Path.Combine(Path.Combine(Common.SysRoot(), "system32"), "dllcache"), "uxtheme.dll"); }
        static string Spf() { return Path.Combine(Path.Combine(Path.Combine(Common.SysRoot(), "ServicePackFiles"), "i386"), "uxtheme.dll"); }
        static string BackupPath() { return Path.Combine(Path.Combine(Path.Combine(Root(), "xpctl"), "backup"), "uxtheme-" + UxThemePatch.Version + ".dll"); }
        static string StagingPath() { return Path.Combine(Path.Combine(Path.Combine(Root(), "xpctl"), "staging"), "uxtheme.dll"); }

        [Op("uxtheme")]
        static J Run(Conn c, Req r)
        {
            string action = (r.Str("action", "status") ?? "status").ToLowerInvariant();
            switch (action)
            {
                case "status": return Status(null);
                case "patch": return Apply(true);
                case "restore": return Apply(false);
                default: return J.Err("unbekannte Aktion '" + action + "' (status, patch, restore)", ErrorCode.BadRequest);
            }
        }

        static Copy Load(string name, string path)
        {
            var cp = new Copy { Name = name, Path = path, Exists = File.Exists(path) };
            if (!cp.Exists) { cp.State = "fehlt"; return cp; }
            cp.Data = File.ReadAllBytes(path);
            cp.Size = cp.Data.Length;
            cp.Md5 = UxThemePatch.Md5(cp.Data);
            cp.State = UxThemePatch.Classify(cp.Md5);
            try { cp.Version = FileVersionInfo.GetVersionInfo(path).FileVersion; } catch { }
            return cp;
        }

        static J CopyJ(Copy cp)
        {
            var j = J.O("name", cp.Name, "path", cp.Path, "exists", cp.Exists, "state", cp.State);
            if (cp.Exists) { j["size"] = cp.Size; j["md5"] = cp.Md5; j["version"] = cp.Version; }
            return j;
        }

        // ---------------------------------------------------------------- ausstehende Umbenennungen

        static string Norm(string s)
        {
            if (s.StartsWith("!")) s = s.Substring(1);
            if (s.StartsWith(@"\??\")) s = s.Substring(4);
            return s.ToLowerInvariant();
        }

        /// <summary>Einträge aus PendingFileRenameOperations (MULTI_SZ, Quelle und Ziel abwechselnd).</summary>
        static List<string> PendingList()
        {
            var l = new List<string>();
            using (var k = Reg.Open("HKLM", SessionKey))
            {
                if (k == null) return l;
                var v = k.Query("PendingFileRenameOperations");
                var list = v == null ? null : v.Data as List<object>;
                if (list != null) foreach (var o in list) l.Add(Convert.ToString(o));
            }
            return l;
        }

        class Pending
        {
            public bool Sys32;      // für system32\uxtheme.dll steht ein Austausch an
            public bool Ours;       // und er stammt aus unserem Staging-Ordner
            public List<object> Entries = new List<object>();
        }

        static Pending ReadPending()
        {
            var p = new Pending();
            var l = PendingList();
            string target = Sys32().ToLowerInvariant(), staging = StagingPath().ToLowerInvariant();
            for (int i = 0; i < l.Count; i++)
            {
                string n = Norm(l[i]);
                if (n.IndexOf("uxtheme") < 0) continue;
                p.Entries.Add(l[i]);
                if (n == target)
                {
                    p.Sys32 = true;
                    // Quelle steht davor; leere Ziele (Löschungen) fehlen beim Lesen, deshalb nur das Vorgängerelement prüfen
                    p.Ours = i > 0 && Norm(l[i - 1]) == staging;
                }
            }
            return p;
        }

        // ---------------------------------------------------------------- status

        static J Status(J extra)
        {
            var copies = new List<Copy> { Load("system32", Sys32()), Load("dllcache", Cache()), Load("servicepackfiles", Spf()) };
            var pend = ReadPending();
            var bp = BackupPath();
            var backup = J.O("path", bp, "exists", File.Exists(bp));
            if (File.Exists(bp))
            {
                var m = UxThemePatch.Md5(File.ReadAllBytes(bp));
                backup["md5"] = m;
                backup["ok"] = m == UxThemePatch.OriginalMd5;
            }
            var cj = new List<object>();
            foreach (var cp in copies) cj.Add(CopyJ(cp));
            var sp = StagingPath();
            var j = J.Ok("supported_version", UxThemePatch.Version, "original_md5", UxThemePatch.OriginalMd5,
                "patched_md5", UxThemePatch.PatchedMd5, "copies", cj, "backup", backup,
                "pending", J.O("system32", pend.Sys32, "ours", pend.Ours, "entries", pend.Entries),
                "staging", J.O("path", sp, "exists", File.Exists(sp)));
            if (extra != null) foreach (var kv in extra) j[kv.Key] = kv.Value;
            return j;
        }

        // ---------------------------------------------------------------- patch / restore

        static J Apply(bool patch)
        {
            string verb = patch ? "patch" : "restore";
            var sys = Load("system32", Sys32());
            var cache = Load("dllcache", Cache());
            var spf = Load("servicepackfiles", Spf());
            var all = new[] { sys, cache, spf };
            if (!sys.Exists) return J.Err("system32\\uxtheme.dll fehlt", ErrorCode.NotFound);
            foreach (var cp in all)
                if (cp.Exists && cp.State == UxThemePatch.StateUnknown)
                    return J.Err(cp.Name + ": uxtheme.dll mit md5 " + cp.Md5 + " (Version " + cp.Version + ") ist weder das Original " +
                                 UxThemePatch.Version + " noch die gepatchte Datei, nichts geändert");

            var pend = ReadPending();
            if (pend.Sys32 && !pend.Ours)
                return J.Err("für system32\\uxtheme.dll steht schon ein fremder Austausch an (PendingFileRenameOperations), nichts geändert", ErrorCode.Refused);

            // Original beschaffen: Sicherung, sonst eine unveränderte Kopie (die dann zur Sicherung wird)
            string bp = BackupPath();
            byte[] orig = null;
            string backupNote = null;
            if (File.Exists(bp))
            {
                var d = File.ReadAllBytes(bp);
                if (UxThemePatch.Md5(d) != UxThemePatch.OriginalMd5)
                    return J.Err("Sicherung " + bp + " hat nicht das erwartete md5 " + UxThemePatch.OriginalMd5 + ", nichts geändert");
                orig = d;
            }
            else
            {
                foreach (var cp in all)
                    if (cp.Exists && cp.State == UxThemePatch.StateOriginal) { orig = cp.Data; break; }
                if (orig == null)
                    return J.Err("keine Originaldatei vorhanden (weder Sicherung noch unveränderte Kopie), nichts geändert", ErrorCode.NotFound);
                Directory.CreateDirectory(Path.GetDirectoryName(bp));
                File.WriteAllBytes(bp, orig);
                if (UxThemePatch.Md5(File.ReadAllBytes(bp)) != UxThemePatch.OriginalMd5)
                    return J.Err("Sicherung nach " + bp + " fehlgeschlagen (md5 stimmt nicht)");
                backupNote = "Original gesichert nach " + bp;
            }

            byte[] want;
            string wantMd5, wantState;
            if (patch)
            {
                try { want = UxThemePatch.Patch(orig); } catch (ArgumentException e) { return J.Err("Patch nicht möglich: " + e.Message); }
                wantMd5 = UxThemePatch.Md5(want);
                if (wantMd5 != UxThemePatch.PatchedMd5)
                    return J.Err("gepatchte Datei hat md5 " + wantMd5 + ", erwartet " + UxThemePatch.PatchedMd5 + ", nichts geändert");
                wantState = UxThemePatch.StatePatched;
            }
            else { want = orig; wantMd5 = UxThemePatch.OriginalMd5; wantState = UxThemePatch.StateOriginal; }

            var log = new List<object>();
            if (backupNote != null) log.Add(backupNote);
            bool changed = false;

            // dllcache und ServicePackFiles zuerst (sofort wirksam, Datei nicht geladen)
            foreach (var cp in new[] { cache, spf })
            {
                if (!cp.Exists) { log.Add(cp.Name + ": Datei fehlt, übersprungen"); continue; }
                if (cp.Md5 == wantMd5) { log.Add(cp.Name + ": schon " + wantState); continue; }
                string err = ReplaceNow(cp.Path, want, wantMd5);
                if (err != null) return Status(J.O("ok", false, "error", cp.Name + ": " + err + " (system32 unverändert)", "log", log));
                log.Add(cp.Name + ": ersetzt (" + wantState + ", md5 " + wantMd5 + ")");
                changed = true;
            }

            // system32 beim nächsten Start
            bool reboot = false;
            if (pend.Sys32)
            {
                // Austausch steht schon an: nur den Inhalt der bereitgelegten Datei auf das neue Ziel setzen
                string err = Stage(want, wantMd5);
                if (err != null) return Status(J.O("ok", false, "error", err, "log", log));
                AllowProtectedRenames();
                log.Add("system32: Austausch stand schon an, bereitgelegte Datei auf " + wantState + " gesetzt");
                reboot = true; changed = true;
            }
            else if (sys.Md5 == wantMd5)
            {
                log.Add("system32: schon " + wantState);
            }
            else
            {
                string err = Stage(want, wantMd5);
                if (err != null) return Status(J.O("ok", false, "error", err, "log", log));
                if (!MoveFileExW(StagingPath(), sys.Path, MOVEFILE_REPLACE_EXISTING | MOVEFILE_DELAY_UNTIL_REBOOT))
                    return Status(J.O("ok", false, "error", "MoveFileEx fehlgeschlagen (Win32-Fehler " + Marshal.GetLastWin32Error() + ")", "log", log));
                // Ohne AllowProtectedRenames=1 überspringt smss beim Start den Tausch von WFP-geschützten Dateien
                // (am 01.12.2026 auf usagi beobachtet: Eintrag verbraucht, Staging leer, system32 unberührt).
                AllowProtectedRenames();
                log.Add("system32: Austausch beim nächsten Start vorgemerkt (" + wantState + ", md5 " + wantMd5 + "), AllowProtectedRenames=1");
                reboot = true; changed = true;
            }

            string msg = !changed ? "nichts zu tun, alles schon " + wantState
                : reboot ? (patch ? "gepatcht" : "Original zurück") + ": wirksam nach Neustart (system32 wird beim Start getauscht, kein Neustart ausgelöst)"
                : (patch ? "gepatcht" : "Original zurück") + " (system32 war schon so)";
            return Status(J.O("action", verb, "changed", changed, "reboot_required", reboot, "message", msg, "log", log));
        }

        /// <summary>Erlaubt smss, beim nächsten Start WFP-geschützte Dateien umzubenennen (smss löscht den Wert danach).</summary>
        static void AllowProtectedRenames()
        {
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager", true))
                k.SetValue("AllowProtectedRenames", 1, Microsoft.Win32.RegistryValueKind.DWord);
        }

        /// <summary>Legt die Zieldatei als X:\xpctl\staging\uxtheme.dll bereit und prüft das md5. null = gut.</summary>
        static string Stage(byte[] data, string md5)
        {
            try
            {
                string sp = StagingPath();
                Directory.CreateDirectory(Path.GetDirectoryName(sp));
                if (File.Exists(sp)) File.SetAttributes(sp, FileAttributes.Normal);
                File.WriteAllBytes(sp, data);
                if (UxThemePatch.Md5(File.ReadAllBytes(sp)) != md5) return "Staging-Datei hat falsches md5";
                return null;
            }
            catch (Exception e) { return "Staging fehlgeschlagen: " + e.Message; }
        }

        /// <summary>Ersetzt eine nicht geladene Datei sofort: daneben schreiben, md5 prüfen, tauschen, nochmal prüfen. null = gut.</summary>
        static string ReplaceNow(string path, byte[] data, string md5)
        {
            string tmp = path + ".xpctl-new";
            try
            {
                var attrs = File.GetAttributes(path);
                if (File.Exists(tmp)) { File.SetAttributes(tmp, FileAttributes.Normal); File.Delete(tmp); }
                File.WriteAllBytes(tmp, data);
                if (UxThemePatch.Md5(File.ReadAllBytes(tmp)) != md5) { File.Delete(tmp); return "temporäre Datei hat falsches md5"; }
                File.SetAttributes(path, FileAttributes.Normal);
                File.Replace(tmp, path, null);
                File.SetAttributes(path, attrs);
                if (UxThemePatch.Md5(File.ReadAllBytes(path)) != md5) return "md5 nach dem Tausch stimmt nicht";
                return null;
            }
            catch (Exception e)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                return "Ersetzen fehlgeschlagen: " + e.Message;
            }
        }
    }
}
