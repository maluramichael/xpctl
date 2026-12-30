using System;
using XpServer;

/// <summary>The request for a frame (Core/FrameRequest.cs) against a stand-in for the DLL in the game. Exit 0 = all good.</summary>
static class FrameRequestTest
{
    static int _fails;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "ok    " : "FAILED") + "  " + what);
        if (!ok) _fails++;
    }

    /// <summary>Does what onFrame in native/xpfps/frame.cpp does: a shot on the edge of the configured key.</summary>
    sealed class Game
    {
        public int Frames, Published, Seq = 7, KeyCode = 0x79, Shots, Time, FrameMs = 50, DelayFrames;
        bool _pressed, _down;
        int _pending = -1;

        public void Arm(bool on) { KeyCode = on ? FrameRequest.Key : 0x79; }
        public void Key(bool down) { _pressed = down; }

        public void Sleep(int ms)
        {
            for (int i = 0; i < ms; i++)
                if (++Time % FrameMs == 0) Frame();
        }

        void Frame()
        {
            Frames++;
            if (Time % 250 < FrameMs) Published = Frames;
            if (_pending >= 0 && _pending-- == 0) { Seq++; Shots++; }
            bool now = _pressed && KeyCode == FrameRequest.Key;
            if (now && !_down) { if (DelayFrames == 0) { Seq++; Shots++; } else _pending = DelayFrames - 1; }
            _down = now;
        }

        public bool Released { get { return !_pressed && KeyCode == 0x79; } }
        public bool Ask(int timeout) { return FrameRequest.Run(() => Seq, Arm, Key, Sleep, timeout); }
    }

    static int Main()
    {
        var g = new Game();
        Check(g.Ask(1000) && g.Shots == 1 && g.Released, "one request, one frame, F10 back in place");
        g.Sleep(200);
        Check(g.Ask(1000) && g.Shots == 2, "the next request works too, nothing fired in between");

        g = new Game();
        Check(g.Ask(1000) && !g.Ask(300), "back to back the DLL sees no new key press (why Settle exists)");
        g = new Game();
        bool all = true;
        for (int i = 0; i < 5; i++)
        {
            all &= g.Ask(1000);
            FrameRequest.Settle(() => g.Published, g.Published, g.Sleep, 1000);
        }
        Check(all && g.Shots == 5, "with Settle in between five in a row work");

        g = new Game { DelayFrames = 1 };
        Check(g.Ask(1000) && g.Shots == 1, "Direct3D 8: the frame comes one frame later");

        g = new Game { FrameMs = 700 };
        Check(g.Ask(3000) && g.Shots == 1, "a slow frame does not miss the key");

        g = new Game { FrameMs = 100000 };
        Check(!g.Ask(300) && g.Time == 300 && g.Released, "no frame: ends on time, key up, F10 back in place");

        bool thrown = false;
        g = new Game();
        try { FrameRequest.Run(() => g.Seq, g.Arm, g.Key, ms => { throw new InvalidOperationException(); }, 100); }
        catch (InvalidOperationException) { thrown = true; }
        Check(thrown && g.Released, "an error in between leaves no key pressed");

        var old = new[] { 40, 40, 840, 640 };
        Check(string.Join(",", FrameRequest.Place(640, 480, 640, 480, old)) == "0,0,640,480", "fullscreen: the old window size does not count");
        Check(string.Join(",", FrameRequest.Place(800, 600, 1024, 768, old)) == "40,40,840,640", "window: its client area");
        Check(string.Join(",", FrameRequest.Place(800, 600, 1024, 768, new[] { 0, 0, 0, 0 })) == "0,0,1024,768", "minimised window: the screen");
        return _fails == 0 ? 0 : 1;
    }
}
