using System;
using System.Threading;

namespace XpServer
{
    /// <summary>Every two seconds: end jobs over their limit, then remove a lock whose time is up. In this order, so that
    /// nobody gets the machine while a forgotten program still runs.</summary>
    public static class Expiry
    {
        public static void Start()
        {
            new Thread(() =>
            {
                string last = null;
                while (true)
                {
                    Thread.Sleep(2000);
                    try
                    {
                        Jobs.EndExpired();
                        if (LockFolder.Sweep(LockFolder.Dir, DateTime.UtcNow)) Log.Write("Sperre abgelaufen, entfernt", LogKind.System);
                        last = null;
                    }
                    catch (Exception e)
                    {
                        if (e.Message != last) Log.Write("Ablauf: " + e.Message, LogKind.Error);
                        last = e.Message;
                    }
                }
            }) { IsBackground = true, Name = "expiry" }.Start();
        }
    }
}
