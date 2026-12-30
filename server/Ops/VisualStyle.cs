using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace XpServer.Ops
{
    /// <summary>
    /// visualstyle: wendet einen Visual Style (.msstyles) in der laufenden Sitzung an, ohne Abmelden, ohne Neustart und
    /// ohne den Dialog "Eigenschaften von Anzeige". Aktionen: status (nur lesen), apply, restore-previous, classic.
    ///
    /// Methode: der Export SetSystemVisualStyle der uxtheme.dll (Ordinal 65, kein Name, undokumentiert):
    ///   HRESULT __stdcall SetSystemVisualStyle(LPCWSTR pszFilename, LPCWSTR pszColor, LPCWSTR pszSize, DWORD dwFlags)
    /// Belege (Disassemblat der echten uxtheme.dll 6.0.2900.5512 und uxtheme.pdb): Das PDB nennt _SetSystemVisualStyle@16
    /// bei RVA 0x2C2A5, das ist in der Export-Tabelle Ordinal 65. Der Code prüft pszFilename mit IsBadStringPtrW (261 Zeichen),
    /// Farbe und Größe (je 260, dürfen NULL sein), lädt die Datei, ruft dann CThemeServices::ApplyTheme(Datei, dwFlags, NULL)
    /// (dasselbe wie der Export ApplyTheme@12, Ordinal 4) und schließt die Datei wieder. ApplyTheme schreibt selbst nach
    /// HKCU\Software\Microsoft\Windows\CurrentVersion\ThemeManager (RegOpenCurrentUser; ThemeActive, DllName, ColorName,
    /// SizeName), sofern dwFlags Bit 0x10 nicht gesetzt ist, und benachrichtigt die Fenster über den Themes-Dienst.
    /// pszFilename = NULL schaltet die Visual Styles ab (klassisch), ThemeActive wird 0.
    /// Ein Style, der sich nicht laden lässt (z. B. Signaturprüfung), liefert ein negatives HRESULT, bevor ApplyTheme etwas
    /// schreibt: Registry und Anzeige bleiben dann unverändert (die Op prüft das nach und meldet es).
    ///
    /// dwFlags: wir übergeben 0 (nur 0 und Bit 0x10 "nicht in die Registry schreiben" sind im Disassemblat nachvollzogen;
    /// die Bedeutung der Bits 1, 2, 4 und 0x20 ist NICHT verifiziert und wird nie gesetzt).
    ///
    /// Gegenwahl und Verworfenes: nur ThemeManager schreiben + WM_THEMECHANGED/WM_SETTINGCHANGE senden ändert die Anzeige
    /// nicht, der Themes-Dienst hält den geladenen Style und die Fenster fragen ihn, nicht die Registry. themeui.dll
    /// (Eigenschaften von Anzeige) ruft intern dieselbe uxtheme-Schicht, braucht aber den Dialog. EnableTheming (Ordinal 41)
    /// schaltet nur per Prozess.
    ///
    /// Sicherung: vor jedem Anwenden wird der Zustand (ThemeActive, DllName, ColorName, SizeName) nach
    /// X:\xpctl\state\visualstyle-previous.json geschrieben, aber erst nach einem Erfolg an die Stelle gesetzt; beim ersten
    /// Mal zusätzlich nach visualstyle-first.json (wird nie überschrieben). restore-previous wendet die Sicherung an und
    /// legt den Zustand davor als neue Sicherung ab (zweimal restore-previous = zurück zum Ausgangspunkt).
    /// Die Op startet nie neu und ändert keine Systemdatei.
    /// </summary>
    public static class VisualStyle
    {
        const string ThemeKey = @"Software\Microsoft\Windows\CurrentVersion\ThemeManager";

        [DllImport("uxtheme.dll", EntryPoint = "#65", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int SetSystemVisualStyle(string file, string color, string size, uint flags);

        [DllImport("uxtheme.dll", ExactSpelling = true)]
        static extern bool IsThemeActive();

        static string Root() { return Path.GetPathRoot(Common.SysRoot()); }
        static string StateDir() { return Path.Combine(Path.Combine(Root(), "xpctl"), "state"); }
        static string PrevPath() { return Path.Combine(StateDir(), "visualstyle-previous.json"); }
        static string FirstPath() { return Path.Combine(StateDir(), "visualstyle-first.json"); }
        static string Uxtheme32() { return Path.Combine(Path.Combine(Common.SysRoot(), "system32"), "uxtheme.dll"); }

        [Op("visualstyle")]
        static J Run(Conn c, Req r)
        {
            string action = (r.Str("action", "status") ?? "status").ToLowerInvariant();
            switch (action)
            {
                case "status": return Status(null);
                case "apply":
                    {
                        string path = r.Str("path");
                        if (string.IsNullOrEmpty(path)) return J.Err("apply braucht path (Pfad der .msstyles auf dem XP-Rechner)", ErrorCode.BadRequest);
                        return Apply(path, r.Or("color", VisualStyleState.DefaultColor), r.Or("size", VisualStyleState.DefaultSize), "apply");
                    }
                case "restore-previous": return RestorePrevious();
                case "classic": return Apply(null, null, null, "classic");
                default: return J.Err("unbekannte Aktion '" + action + "' (status, apply, restore-previous, classic)", ErrorCode.BadRequest);
            }
        }

        // ---------------------------------------------------------------- Zustand lesen

        static Dictionary<string, object> ReadValues()
        {
            var d = new Dictionary<string, object>();
            using (var k = Reg.Open("HKCU", ThemeKey))
            {
                if (k == null) return d;
                foreach (var v in k.Values()) d[v.Name] = Reg.Plain(v.Data);
            }
            return d;
        }

        static VisualStyleState ReadState() { return VisualStyleState.FromValues(ReadValues()); }

        static J FileJ(string raw)
        {
            string p = VisualStyleState.Expand(raw);
            var j = J.O("raw", raw, "path", p, "exists", !string.IsNullOrEmpty(p) && File.Exists(p));
            if ((bool)j["exists"])
            {
                var data = File.ReadAllBytes(p);
                j["size"] = data.LongLength;
                j["md5"] = UxThemePatch.Md5(data);
            }
            return j;
        }

        static J UxthemeJ()
        {
            var j = J.O("path", Uxtheme32(), "supported_version", UxThemePatch.Version);
            try
            {
                var data = File.ReadAllBytes(Uxtheme32());
                j["md5"] = UxThemePatch.Md5(data);
                j["state"] = UxThemePatch.Classify(UxThemePatch.Md5(data));
                j["version"] = FileVersionInfo.GetVersionInfo(Uxtheme32()).FileVersion;
            }
            catch (Exception e) { j["error"] = e.Message; }
            return j;
        }

        static bool UxthemeSupported()
        {
            try
            {
                // Exakt die verifizierte Datei (original oder gepatcht). FileVersion ist kein Vergleichsschlüssel:
                // XP schreibt sie als "6.00.2900.5512 (xpsp...)".
                string state = UxThemePatch.Classify(UxThemePatch.Md5(File.ReadAllBytes(Uxtheme32())));
                return state == UxThemePatch.StateOriginal || state == UxThemePatch.StatePatched;
            }
            catch { return false; }
        }

        static J SnapJ(string path)
        {
            var j = J.O("path", path, "exists", File.Exists(path));
            if (File.Exists(path))
            {
                try { j["state"] = ReadSnap(path).ToJ(); } catch (Exception e) { j["error"] = e.Message; }
            }
            return j;
        }

        static VisualStyleState ReadSnap(string path)
        {
            var o = Json.Parse(File.ReadAllText(path, System.Text.Encoding.UTF8)) as J;
            if (o == null) throw new OpError("Sicherung " + path + " ist kein JSON-Objekt");
            return VisualStyleState.FromJ(o);
        }

        static J Status(J extra)
        {
            var vals = ReadValues();
            var st = VisualStyleState.FromValues(vals);
            var tm = new J();
            foreach (var kv in vals) tm[kv.Key] = kv.Value;
            var j = J.Ok("theme_manager", tm,
                "active", st.ToJ(),
                "file", st.DllName == null ? null : FileJ(st.DllName),
                "is_theme_active", SafeIsThemeActive(),
                "uxtheme", UxthemeJ(),
                "previous", SnapJ(PrevPath()),
                "first", SnapJ(FirstPath()));
            try
            {
                using (var k = Reg.Open("HKLM", @"SYSTEM\CurrentControlSet\Services\Themes"))
                    if (k != null) { var v = k.Query("Start"); j["themes_service_start"] = v == null ? null : v.Data; }   // 2 = automatisch, 4 = deaktiviert
            }
            catch { }
            if (extra != null) foreach (var kv in extra) j[kv.Key] = kv.Value;
            return j;
        }

        static object SafeIsThemeActive() { try { return IsThemeActive(); } catch (Exception e) { return "Fehler: " + e.Message; } }

        // ---------------------------------------------------------------- anwenden

        static void WriteSnap(string path, VisualStyleState s)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, Json.Dump(s.ToJ()), System.Text.Encoding.UTF8);
        }

        /// <summary>Ruft SetSystemVisualStyle in einem eigenen Thread mit Zeitgrenze (der Aufruf spricht mit dem Themes-Dienst).</summary>
        static bool Call(string file, string color, string size, out int hr)
        {
            int result = 0;
            var t = new Thread(() =>
            {
                try { result = SetSystemVisualStyle(file, color, size, 0); }
                catch (Exception) { result = unchecked((int)0x80004005); }
            });
            t.IsBackground = true;
            t.Start();
            bool done = t.Join(60000);
            hr = result;
            return done;
        }

        /// <summary>file == null: klassisch. Sichert vorher, ruft SetSystemVisualStyle, prüft nachher die Registry.</summary>
        static J Apply(string file, string color, string size, string action)
        {
            if (!UxthemeSupported())
                return J.Err("uxtheme.dll ist nicht " + UxThemePatch.Version + ": der Ordinal 65 ist nur für diese Version verifiziert, nichts geändert", ErrorCode.Refused);
            string full = null;
            if (file != null)
            {
                try { full = Path.GetFullPath(VisualStyleState.Expand(file)); } catch (Exception e) { return J.Err("Pfad ungültig: " + e.Message, ErrorCode.BadRequest); }
                if (!File.Exists(full)) return J.Err("Datei nicht gefunden: " + full, ErrorCode.NotFound);
                if (!full.EndsWith(".msstyles", StringComparison.OrdinalIgnoreCase)) return J.Err("keine .msstyles-Datei: " + full, ErrorCode.BadRequest);
                if (full.Length > 259 || color.Length > 259 || size.Length > 259) return J.Err("Pfad, Farbe oder Größe zu lang (uxtheme prüft 260 Zeichen)", ErrorCode.BadRequest);
            }

            var before = ReadState();
            Directory.CreateDirectory(StateDir());
            string tmp = PrevPath() + ".new";
            WriteSnap(tmp, before);

            int hr;
            bool done = Call(full, full == null ? null : color, full == null ? null : size, out hr);
            var after = ReadState();
            var info = J.O("action", action, "file", full, "color", color, "size", size, "hresult", VisualStyleState.Hr(hr), "before", before.ToJ());
            if (!done)
            {
                File.Delete(tmp);
                return Status(J.O("ok", false, "error", "SetSystemVisualStyle antwortet nicht innerhalb von 60 s (Themes-Dienst?), Zustand unbekannt, Registry: " + (after.SameAs(before) ? "unverändert" : "GEÄNDERT"), "details", info));
            }
            if (hr < 0)
            {
                File.Delete(tmp);
                info["registry_unchanged"] = after.SameAs(before);
                object us; UxthemeJ().TryGetValue("state", out us);
                string hint = (full != null && !(us as string == UxThemePatch.StatePatched))
                    ? " (uxtheme.dll ist nicht gepatcht: unsignierte Styles werden von der Signaturprüfung abgelehnt)" : "";
                return Status(J.O("ok", false, "error", "Style konnte nicht angewendet werden: HRESULT " + VisualStyleState.Hr(hr) + hint
                    + "; alter Zustand " + (after.SameAs(before) ? "bleibt (Registry unverändert)" : "Registry weicht ab, bitte status prüfen"), "details", info));
            }

            // Erfolg: Sicherung an ihren Platz, beim ersten Mal auch als "first"
            try
            {
                if (!File.Exists(FirstPath())) WriteSnap(FirstPath(), before);
                if (File.Exists(PrevPath())) File.Delete(PrevPath());
                File.Move(tmp, PrevPath());
            }
            catch (Exception e) { info["backup_warning"] = "Sicherung nicht abgelegt: " + e.Message; }

            info["after"] = after.ToJ();
            bool ok = file == null ? !after.ThemeActive : (after.ThemeActive && string.Equals(after.DllName == null ? null : VisualStyleState.Expand(after.DllName), full, StringComparison.OrdinalIgnoreCase));
            info["registry_matches"] = ok;
            string msg = file == null ? "Visual Styles aus (klassisch)" : "Style angewendet";
            if (!ok) msg += ", ABER die Registry zeigt nicht den erwarteten Zustand (status prüfen)";
            return Status(J.O("message", msg, "details", info));
        }

        static J RestorePrevious()
        {
            string pp = PrevPath();
            if (!File.Exists(pp)) return J.Err("keine Sicherung vorhanden (" + pp + "), nichts geändert", ErrorCode.NotFound);
            VisualStyleState prev;
            try { prev = ReadSnap(pp); } catch (Exception e) { return J.Err("Sicherung unlesbar: " + e.Message); }
            if (prev.IsClassic) return Apply(null, null, null, "restore-previous");
            if (string.IsNullOrEmpty(prev.DllName)) return J.Err("Sicherung hat keinen DllName, nichts geändert");
            return Apply(prev.DllName, string.IsNullOrEmpty(prev.ColorName) ? VisualStyleState.DefaultColor : prev.ColorName,
                string.IsNullOrEmpty(prev.SizeName) ? VisualStyleState.DefaultSize : prev.SizeName, "restore-previous");
        }
    }
}
