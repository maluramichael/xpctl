using System;
using System.Collections.Generic;

namespace XpServer
{
    /// <summary>
    /// Reine Logik für die Op visualstyle (ohne Windows-Aufrufe, deshalb mit dem dotnet SDK testbar, siehe tests/visualstyle):
    /// Zustand des aktiven Visual Styles aus HKCU\...\ThemeManager, Sicherung als JSON, HRESULT-Text.
    /// </summary>
    public class VisualStyleState
    {
        public const string DefaultColor = "NormalColor", DefaultSize = "NormalSize";

        public bool ThemeActive;
        public string DllName, ColorName, SizeName;

        /// <summary>ThemeActive steht auf XP als REG_SZ "1"/"0", sonst auch als DWORD.</summary>
        public static bool ParseActive(object v)
        {
            if (v == null) return false;
            string s = Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture).Trim();
            return s == "1";
        }

        public static string Str(object v) { return v == null ? null : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture); }

        public static VisualStyleState FromValues(IDictionary<string, object> v)
        {
            Func<string, object> g = k => { object o; return v.TryGetValue(k, out o) ? o : null; };
            return new VisualStyleState { ThemeActive = ParseActive(g("ThemeActive")), DllName = Str(g("DllName")), ColorName = Str(g("ColorName")), SizeName = Str(g("SizeName")) };
        }

        public J ToJ()
        {
            return J.O("theme_active", ThemeActive, "dll_name", DllName, "color_name", ColorName, "size_name", SizeName);
        }

        public static VisualStyleState FromJ(J j)
        {
            Func<string, string> s = k => { object o; return j.TryGetValue(k, out o) ? Str(o) : null; };
            object a; j.TryGetValue("theme_active", out a);
            return new VisualStyleState { ThemeActive = a is bool ? (bool)a : ParseActive(a), DllName = s("dll_name"), ColorName = s("color_name"), SizeName = s("size_name") };
        }

        public bool SameAs(VisualStyleState o)
        {
            if (o == null) return false;
            return ThemeActive == o.ThemeActive
                && string.Equals(DllName ?? "", o.DllName ?? "", StringComparison.OrdinalIgnoreCase)
                && string.Equals(ColorName ?? "", o.ColorName ?? "", StringComparison.OrdinalIgnoreCase)
                && string.Equals(SizeName ?? "", o.SizeName ?? "", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Was restore-previous tun muss: null = Visual Styles aus (klassisch), sonst Datei, Farbe, Größe.</summary>
        public bool IsClassic { get { return !ThemeActive; } }

        /// <summary>%SystemRoot% und Co. im DllName auflösen (REG_EXPAND_SZ wird von der Registry-Lesehilfe nicht expandiert).</summary>
        public static string Expand(string p) { return string.IsNullOrEmpty(p) ? p : Environment.ExpandEnvironmentVariables(p); }

        /// <summary>Anzeige eines HRESULT: 0x%08X plus Name, wo er sicher ist. Facility 7 (0x8007xxxx) ist ein Win32-Fehlercode.</summary>
        public static string Hr(int hr)
        {
            uint u = unchecked((uint)hr);
            string name = null;
            switch (u)
            {
                case 0x80004005: name = "E_FAIL"; break;
                case 0x80004003: name = "E_POINTER"; break;
                case 0x80004001: name = "E_NOTIMPL"; break;
                case 0x8007000E: name = "E_OUTOFMEMORY"; break;
                case 0x80070057: name = "E_INVALIDARG"; break;
                case 0x80070002: name = "Win32 2 (ERROR_FILE_NOT_FOUND)"; break;
                case 0x80070005: name = "Win32 5 (ERROR_ACCESS_DENIED)"; break;
                case 0x80070006: name = "Win32 6 (ERROR_INVALID_HANDLE)"; break;
                default:
                    if ((u & 0xFFFF0000) == 0x80070000) name = "Win32 " + (u & 0xFFFF);
                    break;
            }
            return "0x" + u.ToString("X8") + (name == null ? "" : " (" + name + ")");
        }
    }
}
