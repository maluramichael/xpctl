using System;
using System.IO;
using XpServer;

/// <summary>The manifest of a folder and its md5 cache. Exit 0 = all good.</summary>
static class ManifestTest
{
    static int _fails;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "ok    " : "FAILED") + "  " + what);
        if (!ok) _fails++;
    }

    static J File0(Manifest m, string name)
    {
        foreach (J f in m.Files) if ((string)f["name"] == name) return f;
        return null;
    }

    static int Main()
    {
        const string Abc = "900150983cd24fb0d6963f7d28e17f72";   // md5("abc")
        string dir = Path.Combine(Path.GetTempPath(), "xpctl-manifest-test-" + Guid.NewGuid().ToString("N"));
        string root = Path.Combine(dir, "root"), tsv = Path.Combine(dir, "md5.tsv");
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Data", "empty"));
            Directory.CreateDirectory(Path.Combine(dir, "outside"));
            string a = Path.Combine(root, "a.exe"), b = Path.Combine(root, "Data", "b.dat");
            File.WriteAllText(a, "abc");
            File.WriteAllText(b, "b");
            File.WriteAllText(Path.Combine(dir, "outside", "secret.txt"), "x");
            var old = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(a, old);
            Action<string> err = t => Check(false, "cache error: " + t);

            var m = new Manifest(root, null, new Md5Cache(tsv, err));
            Check(m.Files.Count == 2 && File0(m, "a.exe") != null && File0(m, "Data\\b.dat") != null, "relative names with backslash");
            Check((string)File0(m, "a.exe")["md5"] == Abc && (long)File0(m, "a.exe")["size"] == 3, "md5 and size");
            Check(m.Dirs.Count == 2 && m.Dirs.Contains("Data\\empty"), "folders, also empty ones");

            string cached = File.ReadAllText(tsv);
            Check(cached.Contains("a.exe") && !cached.Contains("b.dat"), "a file written just now is not cached");

            // same size and time, other content: proves that the second run reads the cache, from the file
            File.WriteAllText(a, "xyz");
            File.SetLastWriteTimeUtc(a, old);
            m = new Manifest(root, null, new Md5Cache(tsv, err));
            Check((string)File0(m, "a.exe")["md5"] == Abc, "unchanged size and time: md5 from the cache");
            File.SetLastWriteTimeUtc(a, old.AddSeconds(1));
            m = new Manifest(root, null, new Md5Cache(tsv, err));
            Check((string)File0(m, "a.exe")["md5"] != Abc, "new time: read again");

            m = new Manifest(root, new[] { "A.EXE" }, new Md5Cache(tsv, err));
            Check(File0(m, "a.exe")["md5"] != null && File0(m, "Data\\b.dat")["md5"] == null, "only: md5 just for these names");

            if (Path.DirectorySeparatorChar == '/')     // a symlink needs admin rights on Windows
            {
                Directory.CreateSymbolicLink(Path.Combine(root, "link"), Path.Combine(dir, "outside"));
                m = new Manifest(root, null, new Md5Cache(tsv, err));
                Check(m.Links.Count == 1 && m.Files.Count == 2, "a link is named, not entered");
            }
        }
        finally { Directory.Delete(dir, true); }
        Console.WriteLine(_fails == 0 ? "all good" : _fails + " failed");
        return _fails == 0 ? 0 : 1;
    }
}
