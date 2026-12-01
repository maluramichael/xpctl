using System;
using System.Collections.Generic;
using System.IO;
using XpServer;

/// <summary>
/// Reine Logik der Op visualstyle (Core/VisualStyleState.cs): Zustand aus den ThemeManager-Werten, JSON-Sicherung
/// (Rundlauf), HRESULT-Text. Mit der echten uxtheme.dll (falls unter ~/development/projects/themeloom-fixtures) wird
/// zusätzlich geprüft, dass Ordinal 65 der Export bei RVA 0x2C2A5 ist und dass der Code dort die erwarteten Stapel-
/// parameter benutzt (4 Argumente, ret 0x10). Exit 0 = alles gut.
/// </summary>
static class VisualStyleTest
{
    static int _fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok    " : "FEHLER") + "  " + what); if (!ok) _fails++; }

    static int Main()
    {
        var luna = new Dictionary<string, object> {
            { "ThemeActive", "1" }, { "DllName", @"%SystemRoot%\resources\themes\Luna\Luna.msstyles" },
            { "ColorName", "NormalColor" }, { "SizeName", "NormalSize" }, { "LoadedBefore", "1" } };
        var s = VisualStyleState.FromValues(luna);
        Check(s.ThemeActive && s.ColorName == "NormalColor" && s.SizeName == "NormalSize" && s.DllName.EndsWith("Luna.msstyles"), "FromValues: Luna aktiv");
        Check(!VisualStyleState.FromValues(new Dictionary<string, object> { { "ThemeActive", "0" } }).ThemeActive, "ThemeActive \"0\" = klassisch");
        Check(VisualStyleState.FromValues(new Dictionary<string, object> { { "ThemeActive", 1L } }).ThemeActive, "ThemeActive als DWORD 1 = aktiv");
        Check(!VisualStyleState.FromValues(new Dictionary<string, object>()).ThemeActive && VisualStyleState.FromValues(new Dictionary<string, object>()).IsClassic, "leerer Schlüssel = klassisch");

        // JSON-Rundlauf über den echten Writer/Parser des Servers
        string json = Json.Dump(s.ToJ());
        var back = VisualStyleState.FromJ((J)Json.Parse(json));
        Check(back.SameAs(s) && back.ThemeActive, "Sicherung: JSON-Rundlauf ist identisch (" + json + ")");
        var classic = new VisualStyleState { ThemeActive = false, DllName = s.DllName, ColorName = s.ColorName, SizeName = s.SizeName };
        var back2 = VisualStyleState.FromJ((J)Json.Parse(Json.Dump(classic.ToJ())));
        Check(!back2.ThemeActive && back2.IsClassic && back2.DllName == s.DllName, "Sicherung: klassisch bleibt klassisch (Namen bleiben erhalten)");
        Check(!classic.SameAs(s), "SameAs: aktiv und klassisch unterscheiden sich");
        var upper = new VisualStyleState { ThemeActive = true, DllName = s.DllName.ToUpperInvariant(), ColorName = "normalcolor", SizeName = "NORMALSIZE" };
        Check(upper.SameAs(s), "SameAs: Groß-/Kleinschreibung egal");
        Check(!new VisualStyleState { ThemeActive = true, DllName = s.DllName, ColorName = "Metallic", SizeName = "NormalSize" }.SameAs(s), "SameAs: andere Farbe ist anders");
        Check(!s.SameAs(null), "SameAs(null) = false");

        // HRESULT-Text
        Check(VisualStyleState.Hr(unchecked((int)0x80070057)) == "0x80070057 (E_INVALIDARG)", "Hr: E_INVALIDARG");
        Check(VisualStyleState.Hr(unchecked((int)0x80004003)) == "0x80004003 (E_POINTER)", "Hr: E_POINTER");
        Check(VisualStyleState.Hr(unchecked((int)0x800700C1)) == "0x800700C1 (Win32 193)", "Hr: unbekannter Win32-Code wird als Win32 193 gezeigt");
        Check(VisualStyleState.Hr(0) == "0x00000000", "Hr: S_OK ohne Namen");
        Check(VisualStyleState.Hr(unchecked((int)0xC0000005)) == "0xC0000005", "Hr: fremde Facility ohne erfundenen Namen");

        // Echte uxtheme.dll: Ordinal 65 = Export bei RVA 0x2C2A5, Funktion endet mit ret 0x10 (16 Bytes Argumente = 4 Parameter)
        string fx = Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? Environment.GetEnvironmentVariable("USERPROFILE") ?? "",
            "development", "projects", "themeloom-fixtures", "uxtheme-5512.dll");
        if (File.Exists(fx))
        {
            var d = File.ReadAllBytes(fx);
            int pe = BitConverter.ToInt32(d, 0x3C);
            int nsec = BitConverter.ToUInt16(d, pe + 6), optSize = BitConverter.ToUInt16(d, pe + 20);
            int opt = pe + 24;
            uint expRva = BitConverter.ToUInt32(d, opt + 96);   // DataDirectory[0]
            Func<uint, int> off = rva =>
            {
                for (int i = 0; i < nsec; i++)
                {
                    int sh = opt + optSize + 40 * i;
                    uint va = BitConverter.ToUInt32(d, sh + 12), raw = BitConverter.ToUInt32(d, sh + 20), vs = BitConverter.ToUInt32(d, sh + 8);
                    if (rva >= va && rva < va + Math.Max(vs, BitConverter.ToUInt32(d, sh + 16))) return (int)(rva - va + raw);
                }
                return -1;
            };
            int e = off(expRva);
            uint ordBase = BitConverter.ToUInt32(d, e + 16);
            uint funcs = BitConverter.ToUInt32(d, e + 28);
            uint rva65 = BitConverter.ToUInt32(d, off(funcs) + (int)(65 - ordBase) * 4);
            Check(rva65 == 0x2C2A5, "echt: Ordinal 65 liegt bei RVA 0x2C2A5 (= _SetSystemVisualStyle@16 laut uxtheme.pdb), ist 0x" + rva65.ToString("X"));
            int f = off(rva65);
            Check(d[f] == 0x8B && d[f + 1] == 0xFF && d[f + 2] == 0x55, "echt: Funktion beginnt mit mov edi,edi; push ebp");
            int ret = -1;
            for (int i = f; i < f + 0x120; i++) if (d[i] == 0xC2 && d[i + 1] == 0x10 && d[i + 2] == 0x00) { ret = i; break; }
            Check(ret > 0, "echt: ret 0x10 in der Funktion (4 Stapel-Argumente, stdcall)");
            bool a8 = false, a14 = false;
            for (int i = f; i < f + 0x100; i++) { if (d[i] == 0xFF && d[i + 1] == 0x75 && d[i + 2] == 0x14) a14 = true; if (d[i] == 0xFF && d[i + 1] == 0x75 && d[i + 2] == 0x08) a8 = true; }
            Check(a8 && a14, "echt: liest [ebp+8] (Datei) und [ebp+0x14] (Flags)");
        }
        else Console.WriteLine("hinweis  echte uxtheme-5512.dll nicht vorhanden, Export-Prüfung übersprungen");

        Console.WriteLine(_fails == 0 ? "ALLES OK" : _fails + " FEHLER");
        return _fails == 0 ? 0 : 1;
    }
}
