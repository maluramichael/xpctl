using System;

namespace XpServer
{
    /// <summary>
    /// Asks the DLL in the game for one frame without F10. The DLL only knows "the screenshot key went down", so the
    /// server swaps the key code in the shared memory for one that no keyboard has, presses that and swaps it back.
    /// No Windows calls in here: tested by server/tests/framerequest.
    /// </summary>
    public static class FrameRequest
    {
        /// <summary>Virtual key code without a meaning ("unassigned" in winuser.h), so a game has no binding for it.</summary>
        public const int Key = 0xE8;

        /// <summary>
        /// True as soon as the shot counter moved. arm(true) puts Key into the shared memory, arm(false) the user's key back.
        /// The key stays down while waiting: the DLL reacts to the edge, so a slow frame cannot miss it and nothing fires twice.
        /// </summary>
        public static bool Run(Func<int> seq, Action<bool> arm, Action<bool> key, Action<int> sleep, int timeoutMs)
        {
            const int step = 10;
            int before = seq();
            try
            {
                arm(true);
                key(true);
                for (int waited = 0; waited < timeoutMs; waited += step)
                {
                    if (seq() != before) return true;
                    sleep(step);
                }
                return seq() != before;
            }
            finally
            {
                try { key(false); } finally { arm(false); }
            }
        }

        /// <summary>
        /// Before the next request: waits until the game drew a frame after the key went up. Without that the DLL still
        /// takes the key for pressed and sees no new edge. frames is the counter the game publishes every 250 ms.
        /// </summary>
        public static void Settle(Func<int> frames, int atRelease, Action<int> sleep, int timeoutMs)
        {
            const int step = 10;
            for (int waited = 0; waited < timeoutMs && frames() == atRelease; waited += step) sleep(step);
            sleep(step);    // the counter is written shortly before the DLL looks at the key
        }

        /// <summary>
        /// Where the frame sits on the screen (l, t, r, b), so that image points can be turned into click points.
        /// A frame as large as the screen is fullscreen: the window may then still have any old size (DirectDraw).
        /// </summary>
        public static int[] Place(int w, int h, int screenW, int screenH, int[] client)
        {
            if (w == screenW && h == screenH || client == null || client[2] <= client[0] || client[3] <= client[1])
                return new[] { 0, 0, screenW, screenH };
            return client;
        }
    }
}
