using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace XpServer
{
    /// <summary>One crash out of drwtsn32.log.</summary>
    public sealed class WatsonCrash
    {
        public string Exe, Module, ModulePath, Function, Fault;
        public long Pid;
        public DateTime When;
        public uint Code;
        public long? Address, Offset;   // Offset: relative to the start of Module
        public List<string> Stack = new List<string>();

        public J ToJ()
        {
            return J.O("exe", Exe, "pid", Pid, "time", When.ToString("yyyy-MM-dd HH:mm:ss"), "code", CrashInfo.Hex(Code), "name", CrashInfo.StatusName(Code),
                "address", Address == null ? null : CrashInfo.Hex(Address.Value), "module", Module, "module_path", ModulePath,
                "offset", Offset == null ? null : CrashInfo.Hex(Offset.Value), "function", Function, "fault", Fault, "stack", Stack.ConvertAll(x => (object)x));
        }
    }

    /// <summary>What the op crash can work out without Windows calls, tested by tests/crash on any system.</summary>
    public static class CrashInfo
    {
        static readonly Dictionary<uint, string> Names = new Dictionary<uint, string> {
            {0x80000002, "STATUS_DATATYPE_MISALIGNMENT"}, {0x80000003, "STATUS_BREAKPOINT"}, {0x80000004, "STATUS_SINGLE_STEP"},
            {0xC0000005, "STATUS_ACCESS_VIOLATION"}, {0xC0000006, "STATUS_IN_PAGE_ERROR"}, {0xC0000008, "STATUS_INVALID_HANDLE"},
            {0xC0000017, "STATUS_NO_MEMORY"}, {0xC000001D, "STATUS_ILLEGAL_INSTRUCTION"}, {0xC000001E, "STATUS_INVALID_LOCK_SEQUENCE"},
            {0xC0000022, "STATUS_ACCESS_DENIED"}, {0xC0000025, "STATUS_NONCONTINUABLE_EXCEPTION"}, {0xC0000026, "STATUS_INVALID_DISPOSITION"},
            {0xC000007B, "STATUS_INVALID_IMAGE_FORMAT"}, {0xC000008C, "STATUS_ARRAY_BOUNDS_EXCEEDED"}, {0xC000008D, "STATUS_FLOAT_DENORMAL_OPERAND"},
            {0xC000008E, "STATUS_FLOAT_DIVIDE_BY_ZERO"}, {0xC000008F, "STATUS_FLOAT_INEXACT_RESULT"}, {0xC0000090, "STATUS_FLOAT_INVALID_OPERATION"},
            {0xC0000091, "STATUS_FLOAT_OVERFLOW"}, {0xC0000092, "STATUS_FLOAT_STACK_CHECK"}, {0xC0000093, "STATUS_FLOAT_UNDERFLOW"},
            {0xC0000094, "STATUS_INTEGER_DIVIDE_BY_ZERO"}, {0xC0000095, "STATUS_INTEGER_OVERFLOW"}, {0xC0000096, "STATUS_PRIVILEGED_INSTRUCTION"},
            {0xC00000FD, "STATUS_STACK_OVERFLOW"}, {0xC0000135, "STATUS_DLL_NOT_FOUND"}, {0xC0000138, "STATUS_ORDINAL_NOT_FOUND"},
            {0xC0000139, "STATUS_ENTRYPOINT_NOT_FOUND"}, {0xC000013A, "STATUS_CONTROL_C_EXIT"}, {0xC0000142, "STATUS_DLL_INIT_FAILED"},
            {0xC0000374, "STATUS_HEAP_CORRUPTION"}, {0xC0000409, "STATUS_STACK_BUFFER_OVERRUN"}, {0xC0000420, "STATUS_ASSERTION_FAILURE"},
            {0xC0150002, "STATUS_SXS_CANT_GEN_ACTCTX"}, {0xE06D7363, "C++ exception"}, {0xE0434F4D, ".NET exception"} };

        /// <summary>NTSTATUS name, null if the code is not one we know.</summary>
        public static string StatusName(uint code) { string s; return Names.TryGetValue(code, out s) ? s : null; }

        public static string Hex(long v) { return "0x" + v.ToString("X8"); }

        /// <summary>File name of a Windows path, on every system.</summary>
        public static string Base(string path) { return path == null ? null : path.Substring(path.LastIndexOfAny(new[] { '\\', '/' }) + 1); }

        /// <summary>Is path the program somebody asked for? want: null (everything), file name with or without .exe, or path.</summary>
        public static bool IsExe(string path, string want)
        {
            if (string.IsNullOrEmpty(want)) return true;
            if (path == null) return false;
            return string.Equals(Stem(path), Stem(want), StringComparison.OrdinalIgnoreCase);
        }

        public static string Stem(string path)
        {
            string b = Base(path);
            return b.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? b.Substring(0, b.Length - 4) : b;
        }

        static readonly Regex AppRe = new Regex(@"^\s+[^:]+: (.+) \(pid=(\d+)\)\s*$");
        static readonly Regex WhenRe = new Regex(@"^\s+[^:]+: (\d+)/(\d+)/(\d{4}) @ (\d+):(\d+):(\d+)");
        static readonly Regex CodeRe = new Regex(@"^\s+[^:]+: ([0-9a-fA-F]{8})\b");
        static readonly Regex ModRe = new Regex(@"^\(([0-9a-fA-F]+) - ([0-9a-fA-F]+): (.*)$");
        static readonly Regex FaultRe = new Regex(@"^FAULT ->([0-9a-fA-F]+)\s*(.*)$");
        static readonly Regex FuncRe = new Regex(@"^function: (.+)$");
        static readonly Regex FrameRe = new Regex(@"^[0-9a-fA-F]{8} [0-9a-fA-F]{8} ");

        static long FromHex(string s) { return long.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture); }

        /// <summary>All crashes of a drwtsn32.log, oldest first. Goes by the shape of the lines, not by their labels, which Windows translates.</summary>
        public static List<WatsonCrash> ParseWatson(string text)
        {
            var res = new List<WatsonCrash>();
            var lines = text.Split('\n');
            WatsonCrash c = null;
            var mods = new List<Match>();
            string func = null;
            bool frames = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i].TrimEnd('\r');
                Match m;
                if (i + 2 < lines.Length && (m = AppRe.Match(l)).Success)
                {
                    Match w = WhenRe.Match(lines[i + 1]), n = CodeRe.Match(lines[i + 2]);
                    if (!w.Success || !n.Success) continue;
                    Func<int, int> g = k => int.Parse(w.Groups[k].Value, CultureInfo.InvariantCulture);
                    c = new WatsonCrash { Exe = m.Groups[1].Value, Pid = long.Parse(m.Groups[2].Value), Code = (uint)FromHex(n.Groups[1].Value) };
                    try { c.When = new DateTime(g(3), g(1), g(2), g(4), g(5), g(6)); } catch (ArgumentException) { }
                    res.Add(c);
                    mods.Clear();
                    func = null;
                    frames = false;
                    i += 2;
                    continue;
                }
                if (c == null) continue;
                if (frames)   // the first back trace after the FAULT line belongs to the thread that crashed
                {
                    if (FrameRe.IsMatch(l)) { if (c.Stack.Count < 20) c.Stack.Add(l.TrimEnd()); }
                    else if (c.Stack.Count > 0) frames = false;
                }
                if (c.Address != null) continue;
                if ((m = ModRe.Match(l)).Success) mods.Add(m);
                else if ((m = FuncRe.Match(l)).Success) func = m.Groups[1].Value.Trim();
                else if ((m = FaultRe.Match(l)).Success)
                {
                    c.Address = FromHex(m.Groups[1].Value);
                    c.Fault = Regex.Replace(m.Groups[2].Value.Trim(), @"\s+", " ");
                    c.Function = func == "<nosymbols>" ? null : func;
                    frames = true;
                    foreach (var d in mods)
                    {
                        long from = FromHex(d.Groups[1].Value);
                        if (c.Address < from || c.Address >= FromHex(d.Groups[2].Value)) continue;
                        c.ModulePath = d.Groups[3].Value.Trim();
                        c.Module = Base(c.ModulePath);
                        c.Offset = c.Address - from;
                    }
                }
            }
            return res;
        }

        /// <summary>Fields hidden in the strings of an event: DrWatson 4097, Application Error 1000, Application Popup 26.</summary>
        public static J EventFields(string source, long id, string[] s)
        {
            var r = new J();
            if (source == "DrWatson" && id == 4097 && s.Length >= 11)
            {
                r["exe"] = s[0];
                r["code"] = "0x" + s[8].ToUpperInvariant();
                uint code;
                r["name"] = uint.TryParse(s[8], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code) ? StatusName(code) : null;
                r["address"] = "0x" + s[9].ToUpperInvariant();
                r["function"] = s[10];
            }
            else if (source == "Application Error" && id == 1000 && s.Length >= 5)
            {
                r["exe"] = s[0];
                r["module"] = s[2];
                r["offset"] = "0x" + s[4].ToUpperInvariant();
            }
            else if (source == "Application Popup" && s.Length >= 2)
            {
                int i = s[0].LastIndexOf(" - ", StringComparison.Ordinal);
                r["exe"] = i < 0 ? s[0] : s[0].Substring(0, i);
                var m = Regex.Match(s[1], @"([^\s""]+\.(?:dll|ocx|drv))\b", RegexOptions.IgnoreCase);
                if (m.Success) r["dll"] = m.Groups[1].Value;
            }
            return r;
        }

        /// <summary>since: empty = the last 24 hours, a number = seconds back from now, else a local date with or without time.</summary>
        public static DateTime Since(object since, DateTime now)
        {
            if (since == null) return now.AddDays(-1);
            if (since is long) return now.AddSeconds(-(long)since);
            if (since is double) return now.AddSeconds(-(double)since);
            DateTime t;
            if (DateTime.TryParseExact(since.ToString().Trim().Replace('T', ' '), new[] { "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd" },
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return t;
            throw new OpError("since: '" + since + "' ist keine Zeit (YYYY-MM-DD [hh:mm[:ss]])") { Code = ErrorCode.BadRequest };
        }
    }
}
