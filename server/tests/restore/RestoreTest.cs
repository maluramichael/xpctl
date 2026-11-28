using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using XpServer;

/// <summary>
/// Zurückholen eines Spielstand-Ordners aus einem Zip (Core/Restore.cs), mit dem echten Zip-Schreiber.
/// Fälle: geänderte Datei, später dazugekommene Datei (muss weg), gelöschte Datei in einem Unterordner
/// (kommt wieder), schreibgeschützte Datei, Probelauf ändert nichts, unsichere Namen werden abgelehnt.
/// Dazu die Aufräumregel der Sicherung (Core/SaveZips.cs): höchstens 50 Zips pro Spiel.
/// Exit 0 = alles gut.
/// </summary>
static class RestoreTest
{
    static int _fails;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "ok    " : "FEHLER") + "  " + what);
        if (!ok) _fails++;
    }

    static byte[] B(string s) { return Encoding.UTF8.GetBytes(s); }

    static byte[] MakeZip(params (string name, byte[] data)[] files)
    {
        using (var ms = new MemoryStream())
        {
            var w = new Zip.Writer(ms);
            foreach (var f in files) w.Add(f.name, f.data, new DateTime(2026, 11, 27, 21, 0, 0));
            w.Add(Restore.InfoName, B("{\"game\": \"d2\"}"), DateTime.Now);
            w.Finish();
            return ms.ToArray();
        }
    }

    static int Main()
    {
        string dir = Path.Combine(Path.GetTempPath(), "xpctl-restore-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            // Stand im Zip: zwei Charaktere oben, einer im Unterordner, eine große komprimierbare Datei
            var big = B(new string('x', 50000));
            var zip = MakeZip(("Held.d2s", B("held v1")), ("Magier.d2s", B("magier v1")), ("Europe/Bote.d2s", B("bote v1")), ("big.bin", big));
            byte[] info;
            var files = Restore.Load(zip, out info);
            Check(files.Count == 4 && info != null && Encoding.UTF8.GetString(info).Contains("d2"), "Load: 4 Dateien und info.json getrennt");

            // heutiger Ordner: Held geändert, Magier schreibgeschützt und geändert, Bote gelöscht, Neu.d2s dazu
            Directory.CreateDirectory(Path.Combine(dir, "Europe"));
            File.WriteAllBytes(Path.Combine(dir, "Held.d2s"), B("held v2, weiter gespielt"));
            File.WriteAllBytes(Path.Combine(dir, "Magier.d2s"), B("magier v2"));
            File.SetAttributes(Path.Combine(dir, "Magier.d2s"), FileAttributes.ReadOnly);
            File.WriteAllBytes(Path.Combine(dir, "Neu.d2s"), B("später angelegt"));
            File.WriteAllBytes(Path.Combine(dir, "big.bin"), big);

            var dry = Restore.Apply(dir, files, null, true);
            Check(dry.Written.Count == 3 && dry.Removed.Count == 1 && dry.Same.Count == 1, "Probelauf: 3 schreiben, 1 löschen, 1 gleich");
            Check(File.ReadAllText(Path.Combine(dir, "Held.d2s")) == "held v2, weiter gespielt" && File.Exists(Path.Combine(dir, "Neu.d2s")),
                "Probelauf ändert nichts");
            Check(Restore.Verify(dir, files).Count == 4, "Verify meldet vorher 4 Abweichungen");

            var t = new DateTime(2026, 11, 20, 18, 30, 15);
            var res = Restore.Apply(dir, files, new Dictionary<string, DateTime> { { "Held.d2s", t } });
            Check(res.Removed.Count == 1 && res.Removed[0] == "Neu.d2s" && !File.Exists(Path.Combine(dir, "Neu.d2s")), "später angelegte Datei gelöscht");
            Check(File.ReadAllText(Path.Combine(dir, "Europe", "Bote.d2s")) == "bote v1", "gelöschte Datei im Unterordner wieder da");
            Check(File.ReadAllText(Path.Combine(dir, "Magier.d2s")) == "magier v1", "schreibgeschützte Datei ersetzt");
            Check(File.GetLastWriteTime(Path.Combine(dir, "Held.d2s")) == t, "Änderungszeit aus info.json gesetzt");
            Check(res.Same.Count == 1 && res.Same[0] == "big.bin", "gleiche Datei nicht angefasst");
            Check(Restore.Verify(dir, files).Count == 0, "Verify: Ordner Byte für Byte gleich dem Zip");
            Check(Directory.GetFiles(dir, "*.xpctl-restore", SearchOption.AllDirectories).Length == 0, "keine Zwischendateien übrig");

            var again = Restore.Apply(dir, files, null);
            Check(again.Written.Count == 0 && again.Removed.Count == 0 && again.Same.Count == 4, "zweiter Lauf ändert nichts");

            var left = Restore.Load(MakeZip(("Held.d2s", B("held")), ("Held.d2s.xpctl-restore", B("halb"))), out info);
            Check(left.Count == 1 && left[0].Name == "Held.d2s", "liegengebliebene Zwischendatei im Zip wird übersprungen");

            foreach (var evil in new[] { "../x.d2s", "/etc/x", "C:/x", "a//b", "Europe/./x" })
            {
                bool refused = false;
                try { Restore.Load(MakeZip((evil, B("böse"))), out info); } catch (IOException) { refused = true; }
                Check(refused, "unsicherer Name abgelehnt: " + evil);
            }
            var broken = (byte[])zip.Clone();
            broken[40] ^= 0xFF;                    // im ersten Dateiinhalt
            bool bad = false;
            try { Restore.Load(broken, out info); } catch (IOException) { bad = true; }
            Check(bad, "kaputtes Zip abgelehnt (CRC)");
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
                Directory.Delete(dir, true);
            }
        }
        // Aufräumregel: neueste 50 je Spiel bleiben, fremde Dateien und andere Spiele zählen nicht
        var names = new List<string> { "d2_2026-11-27_21-34-30.zip.part", "d2-notiz.zip", "d2x_2026-01-01_00-00-00.zip", "nfsu_2026-01-01_00-00-00.zip" };
        for (int i = 0; i < 53; i++) names.Add("d2_2026-" + (1 + i / 28).ToString("00") + "-" + (1 + i % 28).ToString("00") + "_12-00-00.zip");
        names.Reverse();                           // Reihenfolge vom Dateisystem ist beliebig
        var prune = SaveZips.ToPrune(names, "d2", SaveZips.Keep);
        Check(SaveZips.Keep == 50, "Keep ist 50");
        Check(prune.Count == 3 && prune[0] == "d2_2026-01-01_12-00-00.zip" && prune[2] == "d2_2026-01-03_12-00-00.zip", "die 3 ältesten d2-Zips weg, sonst nichts");
        Check(SaveZips.ToPrune(names, "nfsu", 50).Count == 0, "anderes Spiel: unter der Grenze, nichts weg");
        Check(SaveZips.Of(names, "d2").Count == 53 && !SaveZips.Is("d2_2026-11-27_21-34-30.zip.part", "d2"), ".part und fremde Namen zählen nicht");

        // große Dateien in Stücken (XP über SMB scheitert an einem ReadFile/WriteFile über 130 MB)
        var large = new byte[Zip.Chunk * 3 + 12345];
        new Random(7).NextBytes(large);
        string bigPath = Path.Combine(Path.GetTempPath(), "xpctl-chunk-test.bin");
        try
        {
            using (var fs = new FileStream(bigPath, FileMode.Create)) Zip.WriteChunked(fs, large);
            var back = Zip.ReadFile(bigPath);
            Check(back.Length == large.Length && Zip.Crc32(back) == Zip.Crc32(large), "ReadFile/WriteChunked über mehrere Stücke gleich");
            using (var ms = new MemoryStream())
            {
                var w = new Zip.Writer(ms);
                w.Add("big.bin", large, DateTime.Now);
                w.Finish();
                var z = ms.ToArray();
                Check(Zip.Crc32(Zip.Read(z, Zip.List(z)[0])) == Zip.Crc32(large), "Zip mit Eintrag über mehrere Stücke lesbar");
            }
        }
        finally { if (File.Exists(bigPath)) File.Delete(bigPath); }

        Console.WriteLine(_fails == 0 ? "alles gut" : _fails + " Fehler");
        return _fails == 0 ? 0 : 1;
    }
}
