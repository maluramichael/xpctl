using System;
using System.Globalization;
using System.IO;

namespace XpServer
{
    /// <summary>The lock of `xpctl.py lock`: a folder with owner.txt ("name start minutes"). The client takes and releases it,
    /// the server only removes one whose time is up, so a killed client leaves none behind (v37). Tested by tests/jobs.</summary>
    public static class LockFolder
    {
        public const string Dir = @"C:\xpctl\lock";
        const double NoOwnerMinutes = 10;   // a client that died between mkdir and owner.txt

        /// <summary>When the lock runs out (UTC), null if there is none. Counts from the time of the file, not from the start
        /// written in it: that one comes from the clock of the client.</summary>
        public static DateTime? Until(string dir)
        {
            if (!Directory.Exists(dir)) return null;
            string f = Path.Combine(dir, "owner.txt");
            if (File.Exists(f))
            {
                var parts = File.ReadAllText(f).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                double min;
                if (parts.Length >= 3 && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out min) && min >= 0 && min < 1e6)
                    return File.GetLastWriteTimeUtc(f).AddMinutes(min);
            }
            return Directory.GetLastWriteTimeUtc(dir).AddMinutes(NoOwnerMinutes);
        }

        /// <summary>Removes the lock if its time is up. True if it did.</summary>
        public static bool Sweep(string dir, DateTime nowUtc)
        {
            var until = Until(dir);
            if (until == null || nowUtc < until.Value) return false;
            Directory.Delete(dir, true);
            return true;
        }
    }
}
