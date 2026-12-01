using System;
using System.Security.Cryptography;
using System.Text;

namespace XpServer
{
    /// <summary>
    /// Byte-Patch für uxtheme.dll 6.0.2900.5512 (XP SP3), der die Signaturprüfung für Visual Styles abschaltet:
    /// CheckThemeFileSignature (Dateioffset 0x19925, stdcall mit 1 Argument) liefert immer 0 (S_OK).
    /// Reine Byte-Logik ohne Dateizugriff und ohne Win32, damit sie sich testen lässt (server/tests/uxtheme).
    /// Herleitung: themeloom/docs/uxtheme-patch.md.
    /// </summary>
    public static class UxThemePatch
    {
        public const string Version = "6.0.2900.5512";
        public const int Size = 218624;
        public const string OriginalMd5 = "7a2cc3719b255e6b5d74396183b7715b";
        // md5 der gepatchten Datei (Bytes + PE-Checksumme), aus Patch() mit der Originaldatei berechnet
        public const string PatchedMd5 = "86e76eb58d8ada5fc537c1bb58fb112c";
        public const int PatchOffset = 0x19925;
        public const uint PatchedChecksum = 0x455D4;
        public static readonly byte[] OriginalBytes = { 0x8B, 0xFF, 0x55, 0x8B, 0xEC, 0x83, 0xEC, 0x1C };
        // mov eax, 0 ; ret 4
        public static readonly byte[] PatchedBytes = { 0xB8, 0x00, 0x00, 0x00, 0x00, 0xC2, 0x04, 0x00 };

        public const string StateOriginal = "original";
        public const string StatePatched = "gepatcht";
        public const string StateUnknown = "unbekannt";

        public static string Md5(byte[] data)
        {
            using (var h = MD5.Create())
            {
                var sb = new StringBuilder();
                foreach (var b in h.ComputeHash(data)) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>original, gepatcht oder unbekannt: allein nach dem md5 der ganzen Datei.</summary>
        public static string Classify(string md5)
        {
            if (md5 == OriginalMd5) return StateOriginal;
            if (md5 == PatchedMd5) return StatePatched;
            return StateUnknown;
        }

        /// <summary>
        /// PE-Checksumme wie CheckSumMappedFile: 16-Bit-Wörter little endian summieren (das Checksum-Feld zählt
        /// als 0), Überlauf über Bit 16 zurückfalten, am Ende die Dateilänge addieren.
        /// </summary>
        public static uint Checksum(byte[] d)
        {
            int field = ChecksumField(d);
            ulong sum = 0;
            int n = d.Length;
            for (int i = 0; i < n; i += 2)
            {
                if (i == field || i == field + 2) continue;
                uint w = d[i];
                if (i + 1 < n) w |= (uint)d[i + 1] << 8;
                sum += w;
                sum = (sum & 0xFFFF) + (sum >> 16);
            }
            sum = (sum & 0xFFFF) + (sum >> 16);
            sum += (ulong)n;
            return (uint)sum;
        }

        /// <summary>Offset des CheckSum-Felds im optionalen PE-Header (e_lfanew + 0x58).</summary>
        public static int ChecksumField(byte[] d)
        {
            if (d.Length < 0x40) throw new ArgumentException("keine PE-Datei (zu kurz)");
            int pe = BitConverter.ToInt32(d, 0x3C);
            if (pe < 0 || pe + 0x5C > d.Length || d[pe] != (byte)'P' || d[pe + 1] != (byte)'E')
                throw new ArgumentException("keine PE-Datei (PE-Signatur fehlt)");
            return pe + 0x58;
        }

        static bool At(byte[] d, byte[] expect)
        {
            if (d.Length < PatchOffset + expect.Length) return false;
            for (int i = 0; i < expect.Length; i++) if (d[PatchOffset + i] != expect[i]) return false;
            return true;
        }

        /// <summary>
        /// Wendet den Patch auf eine Kopie an (setzt die 8 Bytes und danach die PE-Checksumme). Verlangt die
        /// exakte Originaldatei (Länge, md5, erwartete Bytes am Offset), sonst ArgumentException.
        /// </summary>
        public static byte[] Patch(byte[] original)
        {
            if (original.Length != Size) throw new ArgumentException("falsche Größe " + original.Length + " (erwartet " + Size + ")");
            if (!At(original, OriginalBytes)) throw new ArgumentException("am Offset 0x19925 stehen nicht die erwarteten Originalbytes");
            if (Md5(original) != OriginalMd5) throw new ArgumentException("md5 ist nicht die der uxtheme.dll " + Version);
            return PatchBytes(original);
        }

        /// <summary>Wie Patch, aber ohne md5- und Größenprüfung (nur Bytes am Offset): für den Test mit synthetischen Daten.</summary>
        public static byte[] PatchBytes(byte[] original)
        {
            if (!At(original, OriginalBytes)) throw new ArgumentException("am Offset 0x19925 stehen nicht die erwarteten Originalbytes");
            var d = (byte[])original.Clone();
            Array.Copy(PatchedBytes, 0, d, PatchOffset, PatchedBytes.Length);
            SetChecksum(d);
            return d;
        }

        public static void SetChecksum(byte[] d)
        {
            int field = ChecksumField(d);
            BitConverter.GetBytes(Checksum(d)).CopyTo(d, field);
        }
    }
}
