using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace Stacks
{
    // Draws a colored folder (used for taskbar icons, the tray menu, settings and popup header).
    static class FolderArt
    {
        public static readonly Color[] Palette =
        {
            Color.FromArgb(0xF4, 0xBE, 0x3C), // classic yellow
            Color.FromArgb(0x3B, 0x82, 0xF6), // blue
            Color.FromArgb(0x14, 0xB8, 0xA6), // teal
            Color.FromArgb(0x22, 0xC5, 0x5E), // green
            Color.FromArgb(0xF9, 0x73, 0x16), // orange
            Color.FromArgb(0xEF, 0x44, 0x44), // red
            Color.FromArgb(0xEC, 0x48, 0x99), // pink
            Color.FromArgb(0x8B, 0x5C, 0xF6), // purple
            Color.FromArgb(0x6B, 0x72, 0x80), // gray
            Color.FromArgb(0x33, 0x3A, 0x45), // graphite
        };

        public static Color Blend(Color a, Color b, float t)
        {
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        public static void Draw(Graphics g, RectangleF r, Color c)
        {
            SmoothingMode oldSm = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float x = r.X, y = r.Y, w = r.Width, h = r.Height;
            float rad = Math.Max(1f, w * 0.07f);

            Color dark = Blend(c, Color.Black, 0.25f);
            Color light = Blend(c, Color.White, 0.22f);

            // back panel + tab
            using (var back = new GraphicsPath())
            {
                back.AddPath(Round(new RectangleF(x + w * 0.05f, y + h * 0.20f, w * 0.90f, h * 0.66f), rad), false);
                back.AddPath(Round(new RectangleF(x + w * 0.05f, y + h * 0.12f, w * 0.38f, h * 0.16f), rad), false);
                using (var br = new SolidBrush(dark)) g.FillPath(br, back);
            }
            // a "paper" peeking out
            using (var paper = Round(new RectangleF(x + w * 0.12f, y + h * 0.24f, w * 0.76f, h * 0.30f), rad * 0.6f))
            using (var br = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
                g.FillPath(br, paper);
            // front panel with gradient
            RectangleF front = new RectangleF(x + w * 0.03f, y + h * 0.32f, w * 0.94f, h * 0.56f);
            using (var fp = Round(front, rad))
            using (var br = new LinearGradientBrush(new RectangleF(front.X, front.Y - 1, front.Width, front.Height + 2), light, c, LinearGradientMode.Vertical))
                g.FillPath(br, fp);
            if (w >= 24)
            {
                using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255), Math.Max(1f, w / 64f)))
                    g.DrawLine(pen, front.X + rad, front.Y + pen.Width, front.Right - rad, front.Y + pen.Width);
            }
            g.SmoothingMode = oldSm;
        }

        static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static Bitmap Bitmap(int size, Color c)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                Draw(g, new RectangleF(0, 0, size, size), c);
            }
            return bmp;
        }

        // Writes a multi-size .ico (PNG-compressed entries).
        public static void SaveIco(string path, Color c)
        {
            int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 256 };
            var pngs = new List<byte[]>();
            foreach (int s in sizes)
            {
                using (Bitmap b = Bitmap(s, c))
                using (var ms = new MemoryStream())
                {
                    b.Save(ms, ImageFormat.Png);
                    pngs.Add(ms.ToArray());
                }
            }
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var w = new BinaryWriter(fs))
            {
                w.Write((short)0);
                w.Write((short)1);
                w.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    byte dim = (byte)(sizes[i] >= 256 ? 0 : sizes[i]);
                    w.Write(dim); w.Write(dim);
                    w.Write((byte)0); w.Write((byte)0);
                    w.Write((short)1); w.Write((short)32);
                    w.Write(pngs[i].Length);
                    w.Write(offset);
                    offset += pngs[i].Length;
                }
                foreach (byte[] p in pngs) w.Write(p);
            }
        }
    }

    // Desktop / taskbar shortcuts for Stacks.
    static class Shortcuts
    {
        static string Desktop { get { return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } }
        static string PinnedDir
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
            }
        }

        public static string SafeName(string n)
        {
            foreach (char ch in Path.GetInvalidFileNameChars()) n = n.Replace(ch, '_');
            return n.Trim().Length == 0 ? "Folder" : n.Trim();
        }

        public static void EnsureIcon(StackConfig c)
        {
            if (!string.IsNullOrEmpty(c.IconFile) && File.Exists(c.IconFile)) return;
            MakeIcon(c);
        }

        static void MakeIcon(StackConfig c)
        {
            Directory.CreateDirectory(Config.IconDir);
            // A new file name each time makes Explorer pick up the new color instead of a cached icon.
            string file = Path.Combine(Config.IconDir, c.Id + "_" + DateTime.UtcNow.Ticks.ToString("x") + ".ico");
            FolderArt.SaveIco(file, c.Color);
            c.IconFile = file;
            Config.Save();
        }

        public static string CreateDesktop(StackConfig c)
        {
            EnsureIcon(c);
            string lnk = Path.Combine(Desktop, SafeName(c.Name) + " Stack.lnk");
            string exe = Application.ExecutablePath;
            ShellLink.Create(lnk, exe, "--show " + c.Id, Path.GetDirectoryName(exe), c.IconFile, 0, "Stack: " + c.Folder, c.AppId);
            return lnk;
        }

        static IEnumerable<string> FindLinks(StackConfig c)
        {
            string needle = "--show " + c.Id;
            foreach (string dir in new string[] { Desktop, PinnedDir })
            {
                string[] files;
                try { files = Directory.GetFiles(dir, "*.lnk"); } catch { continue; }
                foreach (string f in files)
                {
                    string args = ShellLink.ReadArguments(f);
                    if (args != null && args.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0) yield return f;
                }
            }
        }

        // Called when a Stack's color changes: new icon file, and point every shortcut (incl. pinned) at it.
        public static void UpdateIcon(StackConfig c)
        {
            string old = c.IconFile;
            MakeIcon(c);
            foreach (string lnk in new List<string>(FindLinks(c)))
            {
                ShellLink.SetIcon(lnk, c.IconFile, 0);
                Native.SHChangeNotify(0x00002000 /* SHCNE_UPDATEITEM */, 0x0005 /* SHCNF_PATHW */, lnk, IntPtr.Zero);
            }
            Native.SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);
            if (!string.IsNullOrEmpty(old) && old != c.IconFile) { try { File.Delete(old); } catch { } }
        }

        public static void Remove(StackConfig c)
        {
            foreach (string lnk in new List<string>(FindLinks(c)))
            {
                if (lnk.StartsWith(Desktop, StringComparison.OrdinalIgnoreCase)) { try { File.Delete(lnk); } catch { } }
            }
            try
            {
                foreach (string f in Directory.GetFiles(Config.IconDir, c.Id + "_*.ico"))
                    try { File.Delete(f); } catch { }
            }
            catch { }
        }
    }
}
