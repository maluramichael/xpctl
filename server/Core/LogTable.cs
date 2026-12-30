using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using static XpServer.Lang;

namespace XpServer
{
    /// <summary>The log as a table: rows, filter, order and texts, without a window. Tested by server/tests/log.</summary>
    public class LogTable
    {
        public const int Time = 0, Op = 1, Detail = 2, From = 3, Took = 4, Columns = 5;
        public const int Max = 3000;

        readonly List<LogLine> _all = new List<LogLine>();
        public List<LogLine> Rows = new List<LogLine>();
        public string Filter = "";
        public bool OnlyErrors;
        public int SortBy = Time;
        public bool Down = true;        // newest first
        /// <summary>Last step before a text is shown (--demo puts neutral names in).</summary>
        public Func<string, string> Show = s => s;

        public int Count { get { return _all.Count; } }

        public void Add(IEnumerable<LogLine> lines)
        {
            _all.AddRange(lines);
            if (_all.Count > Max) _all.RemoveRange(0, _all.Count - Max);
        }

        public void Clear() { _all.Clear(); }

        /// <summary>A click on a column header: other column, or the other direction. Time and duration start with the largest.</summary>
        public void SortClick(int column)
        {
            if (column == SortBy) Down = !Down;
            else { SortBy = column; Down = column == Time || column == Took; }
        }

        public void Build()
        {
            var at = new Dictionary<LogLine, int>();
            var rows = new List<LogLine>();
            foreach (var l in _all) if (Match(l)) { at[l] = rows.Count; rows.Add(l); }
            if (SortBy == Time) { if (Down) rows.Reverse(); }
            else
            {
                var keys = new Dictionary<LogLine, string>();
                if (SortBy != Took) foreach (var l in rows) keys[l] = Cell(l, SortBy);
                rows.Sort((a, b) =>
                {
                    int c = SortBy == Took ? a.Ms.CompareTo(b.Ms) : string.Compare(keys[a], keys[b], StringComparison.CurrentCultureIgnoreCase);
                    if (Down) c = -c;
                    return c != 0 ? c : at[b].CompareTo(at[a]);     // same value: newest first
                });
            }
            Rows = rows;
        }

        bool Match(LogLine l)
        {
            if (OnlyErrors && !l.Failed) return false;
            if (Filter.Length == 0) return true;
            for (int c = Op; c <= From; c++)
                if (Cell(l, c).IndexOf(Filter, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        public string Cell(LogLine l, int column)
        {
            switch (column)
            {
                case Time: return l.Time.ToString("HH:mm:ss");
                case Op: return l.Op ?? (l.Kind == LogKind.Denied ? T("refused") : l.Kind == LogKind.Error ? T("error") : "server");
                case Detail: return Show(DetailOf(l));
                case From: return l.Kind == LogKind.Op ? Show(l.Client ?? "") : "";
                default: return l.Kind != LogKind.Op ? "" : l.Ms >= 0 ? l.Ms.ToString(CultureInfo.InvariantCulture) : l.Client != null ? "..." : "";
            }
        }

        // Options that were not given say nothing, "Request and answer" still has them
        static readonly Regex Unset = new Regex(@"(?:^|, )\w+=(?:None|False)(?=, |$)");

        static string DetailOf(LogLine l)
        {
            if (l.Kind != LogKind.Op) return l.Shown.Trim();
            string d = Unset.Replace(l.Text.Substring(l.Op.Length).TrimStart(':', ' '), "").TrimStart(',', ' ');
            if (l.Error != null) return Say(l.Error) + (d.Length > 0 ? "  (" + d + ")" : "");
            return l.Exit != null ? "exit " + l.Exit + ": " + d : d;
        }

        /// <summary>For the clipboard: one line per row, columns apart by tabs, with the date.</summary>
        public string Copy(IEnumerable<LogLine> rows)
        {
            var sb = new StringBuilder();
            foreach (var l in rows)
            {
                if (sb.Length > 0) sb.Append("\r\n");
                sb.Append(l.Time.ToString("yyyy-MM-dd "));
                for (int c = 0; c < Columns; c++) sb.Append(c > 0 ? "\t" : "").Append(Cell(l, c).Replace('\t', ' ').Replace("\r", "").Replace('\n', ' '));
            }
            return sb.ToString();
        }

        /// <summary>JSON to read: indented, \u00e4 as a letter. Also for a text that was cut in the middle.</summary>
        public static string Pretty(string json)
        {
            var sb = new StringBuilder();
            int depth = 0;
            bool text = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (text)
                {
                    int code;
                    if (c == '\\' && i + 5 < json.Length && json[i + 1] == 'u' &&
                        int.TryParse(json.Substring(i + 2, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out code) && code >= 32)
                    { sb.Append((char)code); i += 5; continue; }
                    sb.Append(c);
                    if (c == '\\' && i + 1 < json.Length) sb.Append(json[++i]);
                    else if (c == '"') text = false;
                    continue;
                }
                if (c == '"') { text = true; sb.Append(c); }
                else if ((c == '{' || c == '[') && i + 1 < json.Length && (json[i + 1] == '}' || json[i + 1] == ']')) sb.Append(c).Append(json[++i]);
                else if (c == '{' || c == '[') Break(sb.Append(c), ++depth);
                else if (c == '}' || c == ']') { Break(sb, --depth); sb.Append(c); }
                else if (c == ',') { Break(sb.Append(c), depth); if (i + 1 < json.Length && json[i + 1] == ' ') i++; }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        static void Break(StringBuilder sb, int depth) { sb.Append("\r\n").Append(' ', 2 * Math.Max(0, depth)); }
    }
}
