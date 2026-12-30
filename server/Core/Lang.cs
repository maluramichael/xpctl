using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace XpServer
{
    /// <summary>
    /// The language of window, dialogs, tray menu and log: English or German. Two ways, both tables are in LangTexts.cs:
    /// <list type="bullet">
    /// <item><see cref="T"/> for texts of the UI: English in the code, German from the table.</item>
    /// <item><see cref="Say"/> for texts that also travel in answers or come from xpfps.dll. Those are German in the code
    /// and stay so on the wire (old clients), the window and the log file show them in English.</item>
    /// </list>
    /// server/tests/lang fails if a text is missing in one of the tables.
    /// </summary>
    public static partial class Lang
    {
        public static readonly string[] All = { "en", "de" }, Names = { "English", "Deutsch" };
        public static string Current = "en";

        public static bool Known(string code) { return Array.IndexOf(All, code) >= 0; }

        /// <summary>The language set by hand, otherwise the display language of Windows: German or English.</summary>
        public static void Choose(string set)
        {
            Current = Known(set) ? set : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? "de" : "en";
        }

        /// <summary>The English text in the current language, with values for {0}, {1} ...</summary>
        public static string T(string english, params object[] values)
        {
            string s = english, german;
            if (Current == "de" && German.TryGetValue(english, out german)) s = german;
            return values.Length == 0 ? s : string.Format(s, values);
        }

        static readonly Dictionary<string, string> Cache = new Dictionary<string, string>();
        static List<Template> _templates;

        class Template
        {
            public string Start, English;     // Start: the text before the first value, a cheap test before the regex
            public Regex Rx;
        }

        /// <summary>A German text of the server in the current language. Values in it are translated as well, unknown texts stay.</summary>
        public static string Say(string german)
        {
            if (string.IsNullOrEmpty(german) || Current == "de") return german;
            lock (Cache)
            {
                string s;
                if (Cache.TryGetValue(german, out s)) return s;
                if (Cache.Count > 4000) Cache.Clear();
                return Cache[german] = Translate(german);
            }
        }

        // "FileNotFoundError: text" and the same in quotes, as errors stand in the log
        static readonly Regex Typed = new Regex(@"^(['""]?(?:\w+(?:Error|Exception|Expired): )?)(.*?)(['""]?)$", RegexOptions.Singleline);

        static string Translate(string german)
        {
            string text = german.Trim(' '), english;
            if (text.Length == 0) return german;
            if (text.Length < german.Length)
            {
                int at = german.IndexOf(text, StringComparison.Ordinal);
                return german.Substring(0, at) + Translate(text) + german.Substring(at + text.Length);
            }
            if (English.TryGetValue(text, out english)) return english;
            if (_templates == null) _templates = Compile();
            foreach (var t in _templates)
            {
                if (!text.StartsWith(t.Start, StringComparison.Ordinal)) continue;
                var m = t.Rx.Match(text);
                if (!m.Success) continue;
                var values = new object[m.Groups.Count - 1];
                for (int i = 0; i < values.Length; i++) values[i] = Translate(m.Groups["v" + i].Value);
                return string.Format(t.English, values);
            }
            var typed = Typed.Match(text);
            if (typed.Success && typed.Groups[2].Length > 0 && typed.Groups[2].Length < text.Length)
                return typed.Groups[1].Value + Translate(typed.Groups[2].Value) + typed.Groups[3].Value;
            int dot = text.IndexOf(". ", StringComparison.Ordinal);           // several sentences, as in the probe log
            if (dot > 0) return Translate(text.Substring(0, dot)) + ". " + Translate(text.Substring(dot + 2));
            return text.Length > 1 && text.EndsWith(".") ? Translate(text.Substring(0, text.Length - 1)) + "." : text;
        }

        static List<Template> Compile()
        {
            var r = new List<Template>();
            var keys = new List<string>(English.Keys);
            // The text with the most fixed characters first: it says most about what it is.
            keys.Sort((a, b) => { int c = Fixed(b).CompareTo(Fixed(a)); return c != 0 ? c : string.CompareOrdinal(a, b); });
            foreach (var k in keys)
            {
                var parts = Regex.Split(k, @"\{(\d)\}");
                if (parts.Length == 1) continue;
                var rx = new StringBuilder("^");
                for (int i = 0; i < parts.Length; i++)
                    rx.Append(i % 2 == 0 ? Regex.Escape(parts[i]) : "(?<v" + parts[i] + ">.*" + (i < parts.Length - 2 ? "?" : "") + ")");
                r.Add(new Template { Start = parts[0], English = English[k], Rx = new Regex(rx.Append("$").ToString(), RegexOptions.Singleline) });
            }
            return r;
        }

        static int Fixed(string s) { return Regex.Replace(s, @"\{\d\}", "").Length; }
    }
}
