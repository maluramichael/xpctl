using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace XpServer.Ui
{
    public enum Mark { None, Up, Ring, Tick, Cross, Dash }

    /// <summary>Farben und Schriften. XP hat kein Segoe UI/Consolas: Tahoma und Lucida Console.</summary>
    public static class Theme
    {
        // Look C, docs/design/look
        public static readonly Color Bg = Color.FromArgb(20, 22, 27);           // window, rows
        public static readonly Color Row2 = Color.FromArgb(25, 28, 35);         // every second row
        public static readonly Color Panel = Color.FromArgb(26, 29, 36);        // number line, scroll bar
        public static readonly Color Panel2 = Color.FromArgb(34, 38, 47);       // title bar, column headers, status bar
        public static readonly Color Deep = Color.FromArgb(13, 15, 19);         // graph, text fields
        public static readonly Color Button = Color.FromArgb(42, 47, 58);
        public static readonly Color Edge = Color.FromArgb(74, 81, 98);         // border of buttons and text fields
        public static readonly Color Border = Color.FromArgb(58, 64, 77);
        public static readonly Color Grid = Color.FromArgb(38, 43, 53);
        public static readonly Color Selected = Color.FromArgb(36, 80, 63);
        public static readonly Color Text = Color.FromArgb(222, 226, 233);
        public static readonly Color Dim = Color.FromArgb(163, 173, 189);
        public static readonly Color Faint = Color.FromArgb(118, 127, 143);
        public static readonly Color ErrorText = Color.FromArgb(255, 122, 122);
        public static readonly Color Accent = Color.FromArgb(61, 220, 151);    // grün-türkis
        public static readonly Color Amber = Color.FromArgb(245, 165, 36);
        public static readonly Color Red = Color.FromArgb(255, 93, 93);
        public static readonly Color Blue = Color.FromArgb(90, 169, 255);
        public static readonly Color Violet = Color.FromArgb(180, 140, 255);
        public static readonly Color Pink = Color.FromArgb(255, 121, 198);

        public static readonly Font Ui = new Font("Tahoma", 8.25f);
        public static readonly Font UiBold = new Font("Tahoma", 8.25f, FontStyle.Bold);
        public static readonly Font Title = new Font("Tahoma", 11f, FontStyle.Bold);
        public static readonly Font Big = new Font("Tahoma", 15f, FontStyle.Bold);
        public static readonly Font Small = new Font("Tahoma", 7f);
        public static readonly Font Mono = new Font("Lucida Console", 8.25f);

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = rad * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        /// <summary>A sign of 9x9 pixels, each with a shape of its own, so that the colour is not all there is.</summary>
        public static void DrawMark(Graphics g, Mark m, int x, int y, Color c)
        {
            using (var b = new SolidBrush(c))
                switch (m)
                {
                    case Mark.Up: for (int i = 0; i < 5; i++) g.FillRectangle(b, x + 4 - i, y + 2 + i, 1 + 2 * i, 1); break;
                    case Mark.Ring:
                        g.FillRectangle(b, x + 2, y + 1, 5, 1); g.FillRectangle(b, x + 2, y + 7, 5, 1);
                        g.FillRectangle(b, x + 1, y + 2, 1, 5); g.FillRectangle(b, x + 7, y + 2, 1, 5);
                        break;
                    case Mark.Tick:
                        for (int i = 0; i < 3; i++) g.FillRectangle(b, x + 1 + i, y + 3 + i, 1, 3);
                        for (int i = 0; i < 4; i++) g.FillRectangle(b, x + 4 + i, y + 4 - i, 1, 3);
                        break;
                    case Mark.Cross: for (int i = 0; i < 6; i++) { g.FillRectangle(b, x + 1 + i, y + 1 + i, 2, 1); g.FillRectangle(b, x + 6 - i, y + 1 + i, 2, 1); } break;
                    case Mark.Dash: g.FillRectangle(b, x + 1, y + 4, 6, 1); break;
                }
        }

        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static Color Alpha(Color c, int a) { return Color.FromArgb(a, c); }

        /// <summary>Farbe für eine Op im Log.</summary>
        public static Color OpColor(string op)
        {
            switch (op)
            {
                case "run": case "start": case "job": case "kill": case "install": case "uninstall": case "update": return Amber;
                case "put": case "get": case "copy": case "rm": case "ls": case "cat": case "hash": case "ver": case "manifest": return Blue;
                case "ui": case "shot": case "wait": case "click": case "press": case "settext": case "key":
                case "type": case "focus": case "close": return Violet;
                case "mount": case "unmount": case "eject": case "ripiso": case "ripcd": case "toc": case "vol": case "disc": return Pink;
                default: return Accent;
            }
        }
    }
}
