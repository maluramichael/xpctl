using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace XpServer
{
    /// <summary>Imports and exports of an exe or DLL, read from the file.</summary>
    public sealed class PeFile
    {
        public ushort Machine;
        /// <summary>DLL name and what is wanted from it: function names, or "#12" for ordinal 12.</summary>
        public readonly List<KeyValuePair<string, List<string>>> Imports = new List<KeyValuePair<string, List<string>>>();
        public readonly Dictionary<string, bool> Exports = new Dictionary<string, bool>(StringComparer.Ordinal);

        readonly byte[] _d;
        readonly List<uint[]> _sections = new List<uint[]>();   // virtual address, size, file offset
        uint _headers;

        /// <summary>InvalidDataException if the file is no readable PE file.</summary>
        public PeFile(byte[] data)
        {
            _d = data;
            try { Read(); }
            catch (IndexOutOfRangeException) { throw new InvalidDataException("PE-Tabellen zeigen aus der Datei heraus"); }
        }

        void Read()
        {
            if (_d.Length < 64 || U16(0) != 0x5A4D) throw new InvalidDataException("keine PE-Datei (MZ fehlt)");
            uint pe = U32(60);
            if (U32(pe) != 0x4550) throw new InvalidDataException("keine PE-Datei (alte DOS- oder 16-Bit-Datei)");
            Machine = U16(pe + 4);
            uint opt = pe + 24, n = U16(pe + 6), first = opt + U16(pe + 20);
            if (Machine != 0x14C || U16(opt) != 0x10B) return;   // not for 32-bit x86, nothing in it matters any more
            _headers = U32(opt + 60);
            for (uint i = 0; i < n; i++)
            {
                uint s = first + i * 40;
                _sections.Add(new[] { U32(s + 12), Math.Max(U32(s + 8), U32(s + 16)), U32(s + 20) });
            }
            uint dirs = U32(opt + 92);
            if (dirs > 0) ReadExports(U32(opt + 96));
            if (dirs > 1) ReadImports(U32(opt + 104));
        }

        void ReadExports(uint rva)
        {
            if (rva == 0) return;
            uint e = Off(rva), ordBase = U32(e + 16), funcs = U32(e + 20), names = U32(e + 24);
            if (funcs > 65536 || names > 65536) throw new InvalidDataException("Export-Tabelle beschädigt");
            for (uint i = 0, t = funcs == 0 ? 0 : Off(U32(e + 28)); i < funcs; i++)
                if (U32(t + i * 4) != 0) Exports["#" + (ordBase + i)] = true;
            for (uint i = 0, t = names == 0 ? 0 : Off(U32(e + 32)); i < names; i++) Exports[Text(Off(U32(t + i * 4)))] = true;
        }

        void ReadImports(uint rva)
        {
            if (rva == 0) return;
            for (uint d = Off(rva); U32(d + 12) != 0 && Imports.Count < 1000; d += 20)
            {
                var want = new List<string>();
                uint table = U32(d) != 0 ? U32(d) : U32(d + 16);   // old linkers leave the lookup table out
                for (uint t = Off(table); U32(t) != 0 && want.Count < 65536; t += 4)
                    want.Add((U32(t) & 0x80000000) != 0 ? "#" + (U32(t) & 0xFFFF) : Text(Off(U32(t)) + 2));
                Imports.Add(new KeyValuePair<string, List<string>>(Text(Off(U32(d + 12))), want));
            }
        }

        uint Off(uint rva)
        {
            foreach (var s in _sections) if (rva >= s[0] && rva - s[0] < s[1]) return rva - s[0] + s[2];
            if (rva < _headers) return rva;
            throw new InvalidDataException("Adresse 0x" + rva.ToString("X") + " liegt in keiner Sektion");
        }

        byte B(uint o) { if (o >= _d.Length) throw new IndexOutOfRangeException(); return _d[o]; }
        ushort U16(uint o) { return (ushort)(B(o) | B(o + 1) << 8); }
        uint U32(uint o) { return U16(o) | (uint)U16(o + 2) << 16; }

        string Text(uint o)
        {
            var sb = new StringBuilder();
            for (byte b; (b = B(o)) != 0 && sb.Length < 4096; o++) sb.Append((char)b);
            return sb.ToString();
        }
    }

    /// <summary>What the Windows loader would not find: missing DLLs and functions, also those of the DLLs an exe pulls in.
    /// Delay-loaded DLLs and LoadLibrary calls are not in it, the program decides about them itself.</summary>
    public sealed class ImportCheck
    {
        /// <summary>Path of a DLL as the loader would pick it, null = not there. Second argument: assemblies named in the manifests.</summary>
        public delegate string Finder(string dll, List<string> assemblies);

        public readonly List<object> Dlls = new List<object>(), Functions = new List<object>(), Broken = new List<object>();
        public int Modules;

        readonly Finder _find;
        readonly Func<string, byte[]> _read;
        readonly Dictionary<string, PeFile> _seen = new Dictionary<string, PeFile>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, bool> _said = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        List<string> _exeAssemblies = new List<string>();

        public ImportCheck(Finder find, Func<string, byte[]> read) { _find = find; _read = read; }

        public J Run(string exe)
        {
            var data = _read(exe);
            _exeAssemblies = Assemblies(data);
            Load(exe, data);
            return J.O("exe", exe, "modules", (long)Modules, "dlls", Dlls, "functions", Functions, "broken", Broken);
        }

        PeFile Load(string path, byte[] data)
        {
            PeFile f = null;
            _seen[path] = null;
            try
            {
                if (data == null) data = _read(path);
                f = new PeFile(data);
                if (f.Machine != 0x14C) { Say(Broken, path, J.O("path", path, "why", "nicht für 32-Bit-x86 (Machine 0x" + f.Machine.ToString("X4") + ")")); f = null; }
            }
            catch (InvalidDataException e) { Say(Broken, path, J.O("path", path, "why", e.Message)); }
            catch (IOException e) { Say(Broken, path, J.O("path", path, "why", e.Message)); }
            catch (UnauthorizedAccessException e) { Say(Broken, path, J.O("path", path, "why", e.Message)); }
            _seen[path] = f;   // before its imports: DLLs may import each other
            if (f == null) return null;
            Modules++;
            var names = new List<string>(_exeAssemblies);
            if (f.Imports.Count > 0) names.AddRange(Assemblies(data));
            string by = CrashInfo.Base(path);
            foreach (var imp in f.Imports)
            {
                string dll = _find(imp.Key, names);
                if (dll == null) { Say(Dlls, imp.Key, J.O("dll", imp.Key, "by", by)); continue; }
                PeFile t;
                if (!_seen.TryGetValue(dll, out t)) t = Load(dll, null);
                if (t == null) continue;   // broken, already said
                foreach (var fn in imp.Value)
                    if (!t.Exports.ContainsKey(fn)) Say(Functions, imp.Key + "!" + fn, J.O("dll", imp.Key, "function", fn, "by", by));
            }
            return f;
        }

        void Say(List<object> list, string key, J entry)
        {
            if (_said.ContainsKey(key)) return;
            _said[key] = true;
            list.Add(entry);
        }

        /// <summary>Names of the side-by-side assemblies the manifest in a file asks for.</summary>
        public static List<string> Assemblies(byte[] data)
        {
            var r = new List<string>();
            string s = Encoding.GetEncoding(28591).GetString(data);
            int at = s.IndexOf("<dependentAssembly", StringComparison.Ordinal);
            if (at < 0) return r;
            foreach (Match m in Regex.Matches(s.Substring(at), @"<dependentAssembly\b.*?<assemblyIdentity\b[^>]*?\bname\s*=\s*[""']([^""']+)", RegexOptions.Singleline))
                r.Add(m.Groups[1].Value);
            return r;
        }
    }
}
