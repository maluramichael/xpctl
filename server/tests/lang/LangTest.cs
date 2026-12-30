using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using XpServer;

/// <summary>Reads the source of the server: a text that is missing in one language is an error. Exit 0 = all good.</summary>
static class LangTest
{
    static int _bad;

    static void Fail(string what) { _bad++; Console.WriteLine("FAIL " + what); }
    static void Is(string want, string got, string what) { if (want != got) Fail(what + ": " + (got ?? "null") + ", expected " + want); }

    const string Str = "@\"(?:[^\"]|\"\")*\"|\"(?:[^\"\\\\]|\\\\.)*\"";

    /// <summary>Source without comments, strings stay as they are.</summary>
    static string Code(string file)
    {
        return Regex.Replace(File.ReadAllText(file), Str + "|'(?:[^'\\\\]|\\\\.)+'|//[^\n]*|/\\*.*?\\*/", m => m.Value[0] == '/' ? "" : m.Value, RegexOptions.Singleline);
    }

    static string Text(string literal)
    {
        return literal[0] == '@' ? literal.Substring(2, literal.Length - 3).Replace("\"\"", "\"") : Regex.Unescape(literal.Substring(1, literal.Length - 2));
    }

    static int Line(string code, int at) { return code.Take(at).Count(c => c == '\n') + 1; }

    /// <summary>The first argument of a call, from behind its opening bracket.</summary>
    static string Argument(string code, int at)
    {
        int depth = 0, i = at;
        while (i < code.Length)
        {
            var s = Regex.Match(code.Substring(i, Math.Min(2000, code.Length - i)), "^(?:" + Str + "|'(?:[^'\\\\]|\\\\.)+')", RegexOptions.Singleline);
            if (s.Success) { i += s.Length; continue; }
            char c = code[i];
            if (c == '(' || c == '{' || c == '[') depth++;
            else if (c == ')' || c == '}' || c == ']') { if (depth-- == 0) break; }
            else if ((c == ',' || c == ';') && depth == 0) break;
            i++;
        }
        return code.Substring(at, i - at);
    }

    /// <summary>What an expression like "a " + x + " b" gives at run time, with 7 for every value. A choice (x ? "a" : "b") gives both.</summary>
    static IEnumerable<string> Samples(string expr)
    {
        expr = expr.Trim();
        var choice = Regex.Match(expr, "^[^\"?]*[^\"?]\\?\\s(" + Str + ")\\s*:\\s*(.*)$", RegexOptions.Singleline);
        if (choice.Success) return new[] { Text(choice.Groups[1].Value) }.Concat(Samples(choice.Groups[2].Value));
        var format = Regex.Match(expr, "^string\\.Format\\(\\s*(" + Str + ")");
        if (format.Success) return new[] { Regex.Replace(Text(format.Groups[1].Value), "\\{\\d\\}", "7") };
        var sb = new StringBuilder();
        int depth = 0;
        bool value = false;
        for (int i = 0; i < expr.Length; )
        {
            var s = Regex.Match(expr.Substring(i), "^(?:" + Str + ")", RegexOptions.Singleline);
            if (s.Success) { if (depth == 0) sb.Append(Text(s.Value)); i += s.Length; continue; }
            char c = expr[i++];
            if (c == '(' || c == '[')
            {
                if (depth++ == 0 && !value) { value = true; sb.Append('7'); }
            }
            else if (c == ')' || c == ']') depth--;
            else if (depth == 0 && c == '+') value = false;
            else if (depth == 0 && !char.IsWhiteSpace(c) && !value) { value = true; sb.Append('7'); }
        }
        return new[] { sb.ToString() };
    }

    static bool HasWords(string s) { return Regex.IsMatch(s, "\\p{L}{3}"); }

    static readonly HashSet<string> SaidKeys = new HashSet<string>();

    /// <summary>A German text of the server has to come out in English.</summary>
    static void Said(string sample, string where)
    {
        string s = sample.Trim();
        if (!HasWords(s) || Regex.IsMatch(s, "^7?(exit=7)?7*$")) return;
        SaidKeys.Add(s);
        Lang.Current = "en";
        string en = Lang.Say(s);
        if (en == s && !Same.Contains(s) || Regex.IsMatch(en, "[äöüßÄÖÜ]|\\b(nicht|kein|keine|und|der|die|das|ist|fehlt|fehlgeschlagen)\\b"))
            Fail(where + ": no English for '" + s + "' (" + en + "), add it to English in Core/LangTexts.cs");
    }

    static readonly HashSet<string> Same = new HashSet<string> { "Firewall: 7", "FPS: 7" };

    static int Main()
    {
        string server = Path.GetFullPath(Path.Combine(Here(), "..", ".."));
        var files = new[] { "Core", "Ops", "Ui" }.SelectMany(d => Directory.GetFiles(Path.Combine(server, d), "*.cs"))
            .Where(f => !Path.GetFileName(f).StartsWith("Lang")).ToList();
        Is("True", (files.Count > 40).ToString(), "source found");

        // T("..."): the table has exactly the texts of the code
        var used = new HashSet<string>();
        foreach (var f in files)
        {
            string code = Code(f), name = Path.GetFileName(f);
            foreach (Match m in Regex.Matches(code, "(?<![\\w.])T\\(\\s*(" + Str + ")?"))
            {
                if (!m.Groups[1].Success) { if (!m.Value.Contains("static")) Fail(name + ":" + Line(code, m.Index) + ": T needs the text itself, not an expression"); continue; }
                string en = Text(m.Groups[1].Value);
                used.Add(en);
                if (!Lang.German.ContainsKey(en)) Fail(name + ":" + Line(code, m.Index) + ": no German for '" + en + "', add it to German in Core/LangTexts.cs");
                if (Regex.IsMatch(en, "[äöüßÄÖÜ]")) Fail(name + ":" + Line(code, m.Index) + ": '" + en + "' has to be English");
            }

            // No text of the window goes past the tables
            if (Path.GetFileName(Path.GetDirectoryName(f)) == "Ui")
                foreach (Match m in Regex.Matches(code, Str))
                {
                    string s = Text(m.Value), before = code.Substring(Math.Max(0, m.Index - 60), Math.Min(60, m.Index));
                    bool label = Regex.IsMatch(before, "(new Chip|new ToolStripMenuItem|new Field|Add\\w*|Dialogs\\.\\w+|DrawText\\(g,)\\(? ?$") && Regex.IsMatch(s, "\\p{L}{4}");
                    if (!label && !Regex.IsMatch(s, "[äöüßÄÖÜ]|\\p{L}{3,} \\p{L}{2,}|^[A-Z]?[a-z]{3,} ?[.:!]")) continue;
                    if (Regex.IsMatch(before, "(\\bT\\(\\s*|\\bSay\\(|DllImport\\(|new Font\\(|Name = |Log\\.Write\\([^;]*|StartsWith\\(|Without\\([^;]*|OpError\\(|case |== |cmd = )$")) continue;
                    if (s.StartsWith("netsh ") || s.Contains("scope=SUBNET") || s == "explorer.exe" || s == "xpctl.py " || s == "nicht installiert" || s.Contains("Software\\") || s == "xpserver") continue;
                    Fail(name + ":" + Line(code, m.Index) + ": '" + s + "' goes past the tables, wrap it in T(...)");
                }

            // What the server writes into the log or shows as an error of the window
            var calls = "Log\\.Write\\(|(?<![\\w.])log\\(|_error\\(";
            if (Regex.IsMatch(name, "^(Dashboard.*|Fps|SaveBackup|SaveRestore|GameDb|GameScan|Config)\\.cs$")) calls += "|new OpError\\(";
            foreach (Match m in Regex.Matches(code, calls))
                foreach (var s in Samples(Argument(code, m.Index + m.Length))) Said(s, name + ":" + Line(code, m.Index));
            foreach (Match m in Regex.Matches(code, "\\b(?:Problem|ProbeText|r\\.Error|r\\.Status|[^\\w]Status) = (?=[^;=])"))
                foreach (var s in Samples(Argument(code, m.Index + m.Length))) Said(s, name + ":" + Line(code, m.Index));
        }
        foreach (var en in Lang.German.Keys.Where(k => !used.Contains(k))) Fail("German has '" + en + "', the code does not");

        // Messages of xpfps.dll
        int dll = 0;
        foreach (var f in Directory.GetFiles(Path.Combine(server, "native", "xpfps"), "*.cpp"))
        {
            string code = Code(f);
            foreach (Match m in Regex.Matches(code, "(?:(\\bevent)\\(|appendf\\(log, \\w+(?:\\(log\\))?, |(\\bwhy) = |shotAbort\\()(" + Str + ")"))
            {
                string s = Regex.Replace(Text(m.Groups[3].Value), "%(?:l?[a-zA-Z])", "7");
                if (s.Contains(" = ") && s.StartsWith("d")) continue;       // names and numbers only
                Said(m.Groups[1].Success ? "game.exe: " + s : s, Path.GetFileName(f) + ":" + Line(code, m.Index));
                dll++;
            }
        }
        Is("True", (dll > 35).ToString(), "messages of xpfps.dll found (" + dll + ")");

        // Same values in both languages
        foreach (var kv in Lang.German.Concat(Lang.English))
        {
            Func<string, string> values = s => string.Join(" ", Regex.Matches(s, "\\{\\d\\}").Cast<Match>().Select(m => m.Value).Distinct().OrderBy(x => x).ToArray());
            Is(values(kv.Key), values(kv.Value), "values of '" + kv.Key + "'");
            if (kv.Value.Contains("\u2014")) Fail("em dash in '" + kv.Value + "'");
        }
        foreach (var kv in Lang.English)
            if (Regex.IsMatch(kv.Value, "[äöüßÄÖÜ]")) Fail("'" + kv.Value + "' has to be English");

        // How it works
        Lang.Current = "en";
        Is("Backup failed: x", Lang.T("Backup failed: {0}", "x"), "T, English");
        Is("  Error: 'FileNotFoundError: the target folder does not exist: Z:\\s (drive connected, share reachable?)'",
            Lang.Say("  Fehler: 'FileNotFoundError: Zielordner gibt es nicht: Z:\\s (Laufwerk verbunden, Freigabe erreichbar?)'"), "Say, error in the log");
        Is("d3d9: 3 devices, 2 targets. ddraw: no DLL. (812 ms)", Lang.Say("d3d9: 3 Devices, 2 Ziele. ddraw: keine DLL. (812 ms)"), "Say, probe log");
        Is("a.exe: D3D9 hook at +1F0 not set: target is missing", Lang.Say("a.exe: D3D9-Hook an +1F0 nicht gesetzt: Ziel fehlt"), "Say, text in a text");
        Is("something {0} unknown", Lang.Say("something {0} unknown"), "Say, unknown text");
        Is(null, Lang.Say(null), "Say, nothing");
        Lang.Current = "de";
        Is("Sicherung fehlgeschlagen: x", Lang.T("Backup failed: {0}", "x"), "T, German");
        Is("neu", Lang.Say("neu"), "Say, German");
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("de-AT");
        Lang.Choose(null); Is("de", Lang.Current, "German Windows");
        Lang.Choose("en"); Is("en", Lang.Current, "set by hand wins");
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("fr-FR");
        Lang.Choose("xx"); Is("en", Lang.Current, "any other Windows and an unknown setting");

        // The texts beside the exe
        Is("True", (File.Exists(Path.Combine(server, "README.txt")) && File.Exists(Path.Combine(server, "LIESMICH.txt"))).ToString(), "README.txt and LIESMICH.txt");

        Console.WriteLine(_bad == 0 ? "ok (" + used.Count + " texts of the window, " + SaidKeys.Count + " of the log and the errors)" : _bad + " failed");
        return _bad == 0 ? 0 : 1;
    }

    static string Here([CallerFilePath] string path = null) { return Path.GetDirectoryName(path); }
}
