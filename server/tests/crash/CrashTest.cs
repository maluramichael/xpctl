using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using XpServer;

/// <summary>Dr. Watson log, event strings and import check of the op crash. Exit 0 = all good.
/// dotnet run -- --write DIR writes the test programs for the XP machine: null.exe (writes to address 0) and
/// nodll.exe (linked against a DLL that does not exist), gdip.exe (gdiplus.dll without a manifest, has to end with 0).</summary>
static class CrashTest
{
    static int _fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok    " : "FAILED") + "  " + what); if (!ok) _fails++; }

    /// <summary>A minimal 32-bit PE file: one section, code at its start, the given imports ("dll:fn,fn") and exports.</summary>
    static byte[] Pe(byte[] code, string[] imports, string[] exports = null, ushort machine = 0x14C, string manifest = "")
    {
        const int rva = 0x1000, raw = 0x200, size = 0x1000;
        var d = new byte[raw + size];
        Action<int, int> u16 = (o, v) => { d[o] = (byte)v; d[o + 1] = (byte)(v >> 8); };
        Action<int, int> u32 = (o, v) => { u16(o, v); u16(o + 2, v >> 16); };
        Action<int, string> str = (o, s) => Encoding.ASCII.GetBytes(s).CopyTo(d, o);
        u16(0, 0x5A4D); u32(60, 0x40);
        u32(0x40, 0x4550); u16(0x44, machine); u16(0x46, 1); u16(0x54, 0xE0); u16(0x56, exports == null ? 0x0103 : 0x2102);
        int opt = 0x58;
        u16(opt, 0x10B); u32(opt + 4, size); u32(opt + 16, rva); u32(opt + 20, rva); u32(opt + 24, rva);
        u32(opt + 28, 0x400000); u32(opt + 32, 0x1000); u32(opt + 36, 0x200);
        u16(opt + 40, 4); u16(opt + 48, 4); u32(opt + 56, 0x2000); u32(opt + 60, 0x200); u16(opt + 68, 2);   // Windows 4.0, GUI
        u32(opt + 72, 0x100000); u32(opt + 76, 0x1000); u32(opt + 80, 0x100000); u32(opt + 84, 0x1000); u32(opt + 92, 16);
        int sec = opt + 0xE0;
        str(sec, ".text"); u32(sec + 8, size); u32(sec + 12, rva); u32(sec + 16, size); u32(sec + 20, raw); u32(sec + 36, unchecked((int)0xE0000020));
        code.CopyTo(d, raw);
        int at = 0x100, desc = 0x40;   // relative to the section
        Func<string, int> text = s => { int o = at; str(raw + o, s); at += s.Length + 1 + (s.Length + 1) % 2; return o + rva; };
        if (imports.Length > 0) { u32(opt + 104, rva + desc); u32(opt + 108, 20 * (imports.Length + 1)); }
        for (int i = 0; i < imports.Length; i++)
        {
            var p = imports[i].Split(':');
            var fns = p[1].Split(',');
            int name = text(p[0]);
            int table = i == 0 ? 0xC0 : at;   // the first address table sits at a known place, the test code calls through it
            if (i > 0) at += 4 * (fns.Length + 1);
            for (int f = 0; f < fns.Length; f++)
                u32(raw + table + 4 * f, fns[f][0] == '#' ? unchecked((int)0x80000000) | int.Parse(fns[f].Substring(1)) : text("\0\0" + fns[f]));
            u32(raw + desc + 20 * i + 12, name);
            u32(raw + desc + 20 * i + 16, rva + table);
        }
        if (exports != null)
        {
            int e = at; at += 40;
            int funcs = at; at += 4 * exports.Length;
            int names = at; at += 4 * exports.Length;
            u32(opt + 96, rva + e); u32(opt + 100, 40);
            u32(raw + e + 16, 5); u32(raw + e + 20, exports.Length); u32(raw + e + 24, exports.Length);
            u32(raw + e + 28, rva + funcs); u32(raw + e + 32, rva + names);
            for (int i = 0; i < exports.Length; i++) { u32(raw + funcs + 4 * i, rva); u32(raw + names + 4 * i, text(exports[i])); }
        }
        str(raw + 0xC00, manifest);
        return d;
    }

    static readonly byte[] WriteToNull = { 0x31, 0xC0, 0x90, 0x90, 0x89, 0x00, 0xC3 };                      // xor eax,eax; nop; nop; mov [eax],eax
    static readonly byte[] ExitZero = { 0x6A, 0x00, 0xFF, 0x15, 0xC0, 0x10, 0x40, 0x00 };                    // push 0; call [ExitProcess]

    const string Log =
        "\r\nMicrosoft (R) DrWtsn32\r\nCopyright (C) 1985-2001 Microsoft Corp. All rights reserved.\r\n\r\n\r\n" +
        "Application exception occurred:\r\n        App: C:\\Games\\A B\\one.exe (pid=152)\r\n        When: 11/30/2026 @ 13:28:01.796\r\n" +
        "        Exception number: c0000005 (access violation)\r\n\r\n*----> Module List <----*\r\n" +
        "(0000000000400000 - 0000000000452000: C:\\Games\\A B\\one.exe\r\n(00000000011d0000 - 0000000001234000: C:\\Games\\A B\\D3D.dll\r\n\r\n" +
        "*----> State Dump for Thread Id 0xd8 <----*\r\n\r\nfunction: ntdll!Other\r\n        7c90e514 c3               ret\r\n\r\n" +
        "*----> Stack Back Trace <----*\r\nChildEBP RetAddr  Args to Child              \r\n0012f000 00dca120 00000004 0012f730 00000004 ntdll!Other+0x1\r\n\r\n" +
        "*----> State Dump for Thread Id 0xd9 <----*\r\n\r\nfunction: D3D!letterbox\r\n        011eb4a8 8b43fc           mov     eax,[ebx-0x4]\r\n" +
        "FAULT ->011eb4ab 894118           mov     [ecx+0x18],eax    ds:0023:04427d18=????????\r\n        011eb4ae 8b03             mov     eax,[ebx]\r\n\r\n" +
        "*----> Stack Back Trace <----*\r\nWARNING: Stack unwind information not available.\r\nChildEBP RetAddr  Args to Child              \r\n" +
        "0012f6f4 00dca120 00000004 0012f730 00000004 D3D!letterbox+0x2c7b\r\n0012f7c8 00ded4fd 01555808 0261eb9c 00000000 one+0x10a120\r\n\r\n" +
        "*----> Raw Stack Dump <----*\r\n000000000012f6e4  c0 c7 8b 03 e8 b8 93 03 - 48 f7 12 00 04 00 00 00  ........H.......\r\n\r\n" +
        "Anwendungsausnahme aufgetreten:\r\n        Anwendung: C:\\two.exe (pid=7)\r\n        Wann: 1/2/2027 @ 03:04:05.006\r\n        Ausnahmenummer: c0000095 \r\n\r\n" +
        "(0000000000400000 - 0000000000452000: C:\\two.exe\r\n\r\nfunction: <nosymbols>\r\nFAULT ->00000000 ??               ???\r\n";

    static int Main(string[] args)
    {
        var crash = Pe(WriteToNull, new[] { "KERNEL32.dll:ExitProcess" });
        var nodll = Pe(ExitZero, new[] { "KERNEL32.dll:ExitProcess", "xpctl-missing.dll:Hello" });
        if (args.Length == 2 && args[0] == "--write")
        {
            File.WriteAllBytes(Path.Combine(args[1], "null.exe"), crash);
            File.WriteAllBytes(Path.Combine(args[1], "nodll.exe"), nodll);
            File.WriteAllBytes(Path.Combine(args[1], "gdip.exe"), Pe(ExitZero, new[] { "KERNEL32.dll:ExitProcess", "gdiplus.dll:GdiplusShutdown" }));
            return 0;
        }

        var l = CrashInfo.ParseWatson(Log);
        Check(l.Count == 2, "two crashes");
        var c = l[0];
        Check(c.Exe == @"C:\Games\A B\one.exe" && c.Pid == 152 && c.When == new DateTime(2026, 11, 30, 13, 28, 1) && c.Code == 0xC0000005, "program, pid, time, code");
        Check(c.Module == "D3D.dll" && c.Offset == 0x1B4AB && c.Address == 0x11EB4AB && c.Function == "D3D!letterbox", "module and offset of the fault");
        Check(c.Stack.Count == 2 && c.Stack[0].EndsWith("D3D!letterbox+0x2c7b"), "back trace of the thread that crashed only");
        Check(l[1].Exe == @"C:\two.exe" && l[1].When == new DateTime(2027, 1, 2, 3, 4, 5) && l[1].Address == 0 && l[1].Module == null && l[1].Function == null, "translated labels, jump to 0");
        Check((string)c.ToJ()["offset"] == "0x0001B4AB" && (string)c.ToJ()["name"] == "STATUS_ACCESS_VIOLATION", "answer fields");
        Check(CrashInfo.ParseWatson("").Count == 0 && CrashInfo.ParseWatson("  App: x (pid=1)").Count == 0, "empty and cut off log");

        Check(CrashInfo.StatusName(0xC0000135) == "STATUS_DLL_NOT_FOUND" && CrashInfo.StatusName(3) == null, "status names");
        Check(CrashInfo.IsExe(@"C:\x\Game.EXE", "game") && CrashInfo.IsExe("game.exe", @"D:\y\game.exe") && !CrashInfo.IsExe("game2.exe", "game") && CrashInfo.IsExe(null, null), "program filter");

        var e = CrashInfo.EventFields("DrWatson", 4097, @"C:\e.exe;11;20;2026;15;43;54;859;c0000005;10014B8E;CNC!Ord88".Split(';'));
        Check((string)e["exe"] == @"C:\e.exe" && (string)e["code"] == "0xC0000005" && (string)e["name"] == "STATUS_ACCESS_VIOLATION" && (string)e["address"] == "0x10014B8E", "event of Dr. Watson");
        e = CrashInfo.EventFields("Application Error", 1000, new[] { "a.exe", "1.0", "b.dll", "2.0", "0001b4ab" });
        Check((string)e["module"] == "b.dll" && (string)e["offset"] == "0x0001B4AB", "event 1000");
        e = CrashInfo.EventFields("Application Popup", 26, new[] { "runblack.exe - Unable To Locate Component", "This application has failed to start because P5DLL.dll was not found. Re-installing" });
        Check((string)e["exe"] == "runblack.exe" && (string)e["dll"] == "P5DLL.dll", "message box about a missing DLL");

        var now = new DateTime(2026, 12, 30, 20, 0, 0);
        Check(CrashInfo.Since(null, now) == now.AddDays(-1) && CrashInfo.Since(600L, now) == now.AddMinutes(-10) &&
              CrashInfo.Since("2026-12-30 19:30", now) == now.AddMinutes(-30), "since");
        try { CrashInfo.Since("gestern", now); Check(false, "since: nonsense refused"); } catch (OpError) { Check(true, "since: nonsense refused"); }

        var files = new Dictionary<string, byte[]> {
            { "game.exe", Pe(ExitZero, new[] { "kernel32.dll:ExitProcess,GetTickCount64", "mid.dll:#5,#9", "gone.dll:X", "x64.dll:Y", "CRT.dll:malloc" }, null, 0x14C,
                "<dependency><dependentAssembly><assemblyIdentity type='win32' name='My.CRT' version='9.0'/></dependentAssembly></dependency>") },
            { "kernel32.dll", Pe(ExitZero, new string[0], new[] { "ExitProcess" }) },
            { "mid.dll", Pe(ExitZero, new[] { "deep.dll:Z", "game.exe:Back" }, new[] { "Five" }) },
            { "x64.dll", Pe(ExitZero, new string[0], new[] { "Y" }, 0x8664) },
            { "sxs-crt", Pe(ExitZero, new string[0], new[] { "malloc" }) },
        };
        var chk = new ImportCheck((dll, asm) => dll == "CRT.dll" ? (asm.Contains("My.CRT") ? "sxs-crt" : null) : files.ContainsKey(dll) ? dll : null, p => files[p]);
        string json = Json.Dump(chk.Run("game.exe"));
        Check(json == Json.Dump(J.O("exe", "game.exe", "modules", 4L,
            "dlls", new List<object> { J.O("dll", "deep.dll", "by", "mid.dll"), J.O("dll", "gone.dll", "by", "game.exe") },
            "functions", new List<object> { J.O("dll", "kernel32.dll", "function", "GetTickCount64", "by", "game.exe"),
                J.O("dll", "game.exe", "function", "Back", "by", "mid.dll"), J.O("dll", "mid.dll", "function", "#9", "by", "game.exe") },
            "broken", new List<object> { J.O("path", "x64.dll", "why", "nicht für 32-Bit-x86 (Machine 0x8664)") })), "missing DLLs, functions, wrong machine, side-by-side: " + json);

        int bad = 0;
        for (int i = 0; i < nodll.Length; i += 3)   // damaged and packed files: an answer or InvalidDataException, nothing else
        {
            var d = (byte[])nodll.Clone();
            d[i] ^= 0xFF;
            try { new PeFile(d); } catch (InvalidDataException) { bad++; }
        }
        Check(bad > 0, "damaged files are refused, " + bad + " of them");
        foreach (var d in new[] { new byte[0], Encoding.ASCII.GetBytes("MZ"), new byte[100] })
            try { new PeFile(d); Check(false, "no PE file"); } catch (InvalidDataException) { Check(true, "no PE file: " + d.Length + " bytes"); }

        Console.WriteLine(_fails == 0 ? "all ok" : _fails + " failed");
        return _fails == 0 ? 0 : 1;
    }
}
