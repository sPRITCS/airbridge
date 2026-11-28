// Icons.cs: the logo as bitmaps, for the tray icon and the .exe icon.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using Microsoft.Win32;

namespace AirBridge
{
    static class Icons
    {
        static readonly Color Live = Color.FromArgb(0x3D, 0xD6, 0x8C);
        static readonly Color Seeking = Color.FromArgb(0xF2, 0xB5, 0x4A);
        static readonly Dictionary<string, Icon> cache = new Dictionary<string, Icon>();

        // Tray icon: the figure in the taskbar's text colour, the rings in the state colour.
        public static Icon For(BridgeState state)
        {
            bool lightTaskbar = TaskbarIsLight();
            string key = state + (lightTaskbar ? "-light" : "-dark");
            Icon icon;
            if (cache.TryGetValue(key, out icon)) return icon;

            Color ink = lightTaskbar ? Color.FromArgb(0x1A, 0x1A, 0x1A) : Color.White;
            Color rings = state == BridgeState.Playing ? Live : state == BridgeState.Searching ? Seeking : ink;
            bool dim = state == BridgeState.Off || state == BridgeState.NoPhone;

            using (var solid = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            using (var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            {
                // Draw solid, then fade as a whole, so overlapping parts don't show seams.
                using (var g = Graphics.FromImage(solid))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    DrawLogo(g, new RectangleF(0.5f, 0.5f, 31, 31), ink, rings);
                }
                using (var g = Graphics.FromImage(bmp))
                using (var fade = new ImageAttributes())
                {
                    fade.SetColorMatrix(new ColorMatrix { Matrix33 = dim ? 0.5f : 1f });
                    g.Clear(Color.Transparent);
                    g.DrawImage(solid, new Rectangle(0, 0, 32, 32), 0, 0, 32, 32, GraphicsUnit.Pixel, fade);
                }
                IntPtr handle = bmp.GetHicon();
                icon = (Icon)Icon.FromHandle(handle).Clone();
                User32.DestroyIcon(handle);
            }
            cache[key] = icon;
            return icon;
        }

        static bool TaskbarIsLight()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = key == null ? null : key.GetValue("SystemUsesLightTheme");
                    return v is int && (int)v == 1;
                }
            }
            catch
            {
                return false;
            }
        }

        // Draws the mark into a square box.
        public static void DrawLogo(Graphics g, RectangleF box, Color figure, Color rings)
        {
            var saved = g.Save();
            float scale = box.Width / (float)LogoGeometry.Size;
            g.TranslateTransform(box.X + box.Width / 2, box.Y + box.Height / 2);
            g.ScaleTransform(scale, scale);

            DrawArc(g, LogoGeometry.Outer, rings);
            DrawArc(g, LogoGeometry.Middle, rings);
            DrawArc(g, LogoGeometry.Halo, rings);
            DrawArc(g, LogoGeometry.Arms, figure);
            using (var brush = new SolidBrush(figure))
            {
                float r = (float)LogoGeometry.HeadRadius;
                g.FillEllipse(brush, -r, -r, 2 * r, 2 * r);
                Fill(g, brush, LogoGeometry.Torso, 0);
                Fill(g, brush, LogoGeometry.LeftLeg, (float)LogoGeometry.LegRound);
                Fill(g, brush, LogoGeometry.RightLeg, (float)LogoGeometry.LegRound);
            }
            g.Restore(saved);
        }

        static void DrawArc(Graphics g, LogoGeometry.Arc arc, Color color)
        {
            float r = (float)arc.Radius;
            using (var pen = new Pen(color, (float)arc.Thickness))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawArc(pen, -r, -r, 2 * r, 2 * r, (float)arc.Start, (float)arc.Sweep);
            }
        }

        static void Fill(Graphics g, Brush brush, System.Windows.Rect r, float round)
        {
            if (round <= 0)
            {
                g.FillRectangle(brush, (float)r.X, (float)r.Y, (float)r.Width, (float)r.Height);
                return;
            }
            FillRounded(g, brush, (float)r.X, (float)r.Y, (float)r.Width, (float)r.Height, round);
        }

        static void FillRounded(Graphics g, Brush brush, float x, float y, float w, float h, float r)
        {
            using (var path = new GraphicsPath())
            {
                float d = r * 2;
                path.AddArc(x, y, d, d, 180, 90);
                path.AddArc(x + w - d, y, d, d, 270, 90);
                path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
                path.AddArc(x, y + h - d, d, d, 90, 90);
                path.CloseFigure();
                g.FillPath(brush, path);
            }
        }

        // The app icon: the black mark on a white rounded tile, like the original artwork.
        static Bitmap DrawAppIcon(int size)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float s = size - 1;
                using (var white = new SolidBrush(Color.White)) FillRounded(g, white, 0, 0, s, s, s * 0.22f);
                float pad = size * 0.15f;
                var ink = Color.FromArgb(0x1A, 0x1A, 0x1A);
                DrawLogo(g, new RectangleF(pad, pad, size - 2 * pad, size - 2 * pad), ink, ink);
            }
            return bmp;
        }

        // Writes a multi-size .ico (PNG-compressed images) for the .exe file itself.
        public static void WriteIcoFile(string path)
        {
            int[] sizes = { 16, 24, 32, 48, 64, 256 };
            var images = new List<byte[]>();
            foreach (int s in sizes)
            {
                using (var bmp = DrawAppIcon(s))
                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    images.Add(ms.ToArray());
                }
            }
            using (var file = new BinaryWriter(File.Create(path)))
            {
                file.Write((short)0);
                file.Write((short)1);
                file.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    file.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    file.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    file.Write((byte)0);
                    file.Write((byte)0);
                    file.Write((short)1);
                    file.Write((short)32);
                    file.Write(images[i].Length);
                    file.Write(offset);
                    offset += images[i].Length;
                }
                foreach (var image in images) file.Write(image);
            }
        }
    }
}
