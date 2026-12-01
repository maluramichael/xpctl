using System;
using System.IO;
using XpServer;

/// <summary>
/// Byte-Patch und PE-Checksumme der uxtheme.dll (Core/UxThemePatch.cs).
/// Mit synthetischen Bytes immer; mit der echten Microsoft-Datei nur, wenn sie unter
/// ~/development/projects/themeloom-fixtures/uxtheme-5512.dll liegt (die Datei kommt nie ins Repo).
/// Exit 0 = alles gut.
/// </summary>
static class UxThemeTest
{
    static int _fails;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "ok    " : "FEHLER") + "  " + what);
        if (!ok) _fails++;
    }

    static bool Throws(Action a)
    {
        try { a(); return false; } catch (ArgumentException) { return true; }
    }

    /// <summary>Kleine PE-Attrappe: MZ, e_lfanew=0x80, PE-Signatur, Rest Muster; Originalbytes am Patchoffset.</summary>
    static byte[] Synthetic(int size)
    {
        var d = new byte[size];
        for (int i = 0; i < size; i++) d[i] = (byte)(i * 31 + 7);
        d[0] = (byte)'M'; d[1] = (byte)'Z';
        BitConverter.GetBytes(0x80).CopyTo(d, 0x3C);
        d[0x80] = (byte)'P'; d[0x81] = (byte)'E'; d[0x82] = 0; d[0x83] = 0;
        Array.Copy(UxThemePatch.OriginalBytes, 0, d, UxThemePatch.PatchOffset, 8);
        UxThemePatch.SetChecksum(d);
        return d;
    }

    static int Main()
    {
        // Synthetisch: Patch ändert genau 8 Bytes plus das Checksum-Feld, Checksumme ist selbstkonsistent
        var orig = Synthetic(UxThemePatch.Size);
        var p = UxThemePatch.PatchBytes(orig);
        int field = UxThemePatch.ChecksumField(p);
        int diff = 0;
        for (int i = 0; i < orig.Length; i++)
            if (orig[i] != p[i] && !(i >= field && i < field + 4) && !(i >= UxThemePatch.PatchOffset && i < UxThemePatch.PatchOffset + 8)) diff++;
        Check(diff == 0, "synthetisch: außer Patchbytes und Checksum-Feld bleibt alles gleich");
        bool bytesOk = true;
        for (int i = 0; i < 8; i++) if (p[UxThemePatch.PatchOffset + i] != UxThemePatch.PatchedBytes[i]) bytesOk = false;
        Check(bytesOk, "synthetisch: die 8 Patchbytes stehen am Offset 0x19925");
        Check(BitConverter.ToUInt32(p, field) == UxThemePatch.Checksum(p), "synthetisch: gespeicherte Checksumme = berechnete");
        Check(orig[0x1000] == p[0x1000] && BitConverter.ToUInt32(orig, field) == UxThemePatch.Checksum(orig), "synthetisch: Original bleibt unverändert");
        Check(UxThemePatch.Checksum(p) != UxThemePatch.Checksum(orig), "synthetisch: Checksumme ändert sich durch den Patch");
        // ungerade Länge: letztes Byte zählt als Wort
        var odd = new byte[0x200 + 1]; odd[0] = (byte)'M'; odd[1] = (byte)'Z';
        BitConverter.GetBytes(0x80).CopyTo(odd, 0x3C); odd[0x80] = (byte)'P'; odd[0x81] = (byte)'E'; odd[0x200] = 0xFF;
        Check(UxThemePatch.Checksum(odd) == 0xA31D, "synthetisch: ungerade Länge (0x" + UxThemePatch.Checksum(odd).ToString("X") + ")");

        // Ablehnungen
        Check(Throws(() => UxThemePatch.PatchBytes(new byte[1000])), "falsche Bytes am Offset: abgelehnt");
        Check(Throws(() => UxThemePatch.Patch(orig)), "Patch(): synthetische Datei hat falsche md5, abgelehnt");
        Check(Throws(() => UxThemePatch.ChecksumField(new byte[100])), "keine PE-Datei: abgelehnt");
        Check(UxThemePatch.Classify(UxThemePatch.OriginalMd5) == "original" && UxThemePatch.Classify("00") == "unbekannt", "Classify: original und unbekannt");

        // Echte Datei, falls vorhanden
        string fx = Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? Environment.GetEnvironmentVariable("USERPROFILE") ?? "",
            "development", "projects", "themeloom-fixtures", "uxtheme-5512.dll");
        if (File.Exists(fx))
        {
            var real = File.ReadAllBytes(fx);
            Check(UxThemePatch.Md5(real) == UxThemePatch.OriginalMd5, "echt: md5 ist das Original 7a2cc371...");
            Check(UxThemePatch.Checksum(real) == 0x4533D && BitConverter.ToUInt32(real, UxThemePatch.ChecksumField(real)) == 0x4533D,
                "echt: Checksumme des Originals = 0x4533D (Header stimmt)");
            var rp = UxThemePatch.Patch(real);
            Check(UxThemePatch.Checksum(rp) == 0x455D4 && BitConverter.ToUInt32(rp, UxThemePatch.ChecksumField(rp)) == 0x455D4, "echt: Checksumme nach Patch = 0x455D4");
            Check(rp.Length == real.Length, "echt: Länge bleibt");
            int changed = 0;
            for (int i = 0; i < real.Length; i++) if (real[i] != rp[i]) changed++;
            Check(changed <= 8 + 4, "echt: höchstens 12 geänderte Bytes (8 Patch + Checksum), tatsächlich " + changed);
            Check(UxThemePatch.Md5(rp) == UxThemePatch.PatchedMd5, "echt: md5 des Ergebnisses = PatchedMd5 (" + UxThemePatch.Md5(rp) + ")");
            Check(UxThemePatch.Classify(UxThemePatch.Md5(rp)) == "gepatcht", "echt: Classify erkennt gepatcht");
            Check(Throws(() => UxThemePatch.Patch(rp)), "echt: zweiter Patch auf gepatchte Datei wird abgelehnt (Idempotenz liegt im Op)");
        }
        else Console.WriteLine("hinweis  echte uxtheme-5512.dll nicht vorhanden, Test mit echter Datei übersprungen");

        Console.WriteLine(_fails == 0 ? "ALLES OK" : _fails + " FEHLER");
        return _fails == 0 ? 0 : 1;
    }
}
