// Stacks for Windows - a macOS-style "Stack" (grid popup) for any folder.
// Pin a Stack shortcut to the taskbar; clicking it pops up a grid of the folder's contents.
//
// Written in C# 5 so it compiles with the csc.exe that ships with every Windows 11 install
// (see build.bat). No installs or downloads needed.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Stacks
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string folder = null;
            bool byDate = false;
            bool create = false;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "--sort", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    byDate = string.Equals(args[++i], "date", StringComparison.OrdinalIgnoreCase);
                else if (string.Equals(a, "--create", StringComparison.OrdinalIgnoreCase))
                    create = true;
                else
                    folder = a.Trim().TrimEnd('"');
            }

            if (folder == null || create)
            {
                Setup.Run(folder);
                return 0;
            }

            try { folder = Path.GetFullPath(folder); } catch { }
            if (!Directory.Exists(folder))
            {
                MessageBox.Show("This Stack's folder no longer exists:\n\n" + folder, "Stacks",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }

            string id = Util.StackId(folder);
            try { Native.SetCurrentProcessExplicitAppUserModelID(Util.AppId(id)); } catch { }

            // Clicking the pinned icon while the popup is open closes it (toggle, like macOS).
            if (Toggle.JustClosed(id)) return 0;

            bool createdNew;
            using (var mutex = new Mutex(true, "Local\\Stacks." + id, out createdNew))
            {
                if (!createdNew) return 0;
                Application.Run(new StackForm(folder, byDate, id));
            }
            return 0;
        }
    }

    // ------------------------------------------------------------------ setup / shortcut creation
    static class Setup
    {
        public static void Run(string folder)
        {
            if (folder == null)
            {
                using (var dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "Choose a folder to turn into a Stack";
                    dlg.ShowNewFolderButton = false;
                    string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                    if (Directory.Exists(downloads)) dlg.SelectedPath = downloads;
                    if (dlg.ShowDialog() != DialogResult.OK) return;
                    folder = dlg.SelectedPath;
                }
            }
            try { folder = Path.GetFullPath(folder); } catch { }
            if (!Directory.Exists(folder))
            {
                MessageBox.Show("Folder not found:\n" + folder, "Stacks", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            DialogResult sort = MessageBox.Show(
                "How should this Stack be sorted?\n\n" +
                "Yes  =  Newest first (great for Downloads)\n" +
                "No   =  Alphabetical (folders first)",
                "Stacks", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (sort == DialogResult.Cancel) return;
            bool byDate = sort == DialogResult.Yes;

            string name = Util.DisplayName(folder).TrimEnd('\\', ':');
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string lnk = Path.Combine(desktop, name + " Stack.lnk");

            string iconFile; int iconIndex;
            Util.FolderIconLocation(folder, out iconFile, out iconIndex);

            string exe = Application.ExecutablePath;
            string arguments = Util.QuoteArg(folder) + (byDate ? " --sort date" : "");
            try
            {
                ShellLink.Create(lnk, exe, arguments, Path.GetDirectoryName(exe), iconFile, iconIndex,
                    "Stack: " + folder, Util.AppId(Util.StackId(folder)));
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not create the shortcut:\n" + ex.Message, "Stacks", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            MessageBox.Show(
                "Created \"" + name + " Stack\" on your desktop.\n\n" +
                "To put it on the taskbar, either:\n" +
                "  • drag the shortcut onto the taskbar, or\n" +
                "  • right-click it → Show more options → Pin to taskbar.\n\n" +
                "Once it's pinned you can delete the desktop shortcut.\n" +
                "Run Stacks.exe again any time to make another Stack.",
                "Stacks", MessageBoxButtons.OK, MessageBoxIcon.Information);
            try { Process.Start("explorer.exe", "/select," + Util.QuoteArg(lnk)); } catch { }
        }
    }

    // ------------------------------------------------------------------ toggle helper
    static class Toggle
    {
        static string FilePath(string id) { return Path.Combine(Path.GetTempPath(), "Stacks." + id + ".closed"); }

        public static bool JustClosed(string id)
        {
            try
            {
                string p = FilePath(id);
                if (!File.Exists(p)) return false;
                long t = long.Parse(File.ReadAllText(p));
                File.Delete(p);
                return (DateTime.UtcNow.Ticks - t) < TimeSpan.FromMilliseconds(700).Ticks;
            }
            catch { return false; }
        }

        public static void MarkClosed(string id)
        {
            try { File.WriteAllText(FilePath(id), DateTime.UtcNow.Ticks.ToString()); } catch { }
        }
    }

    // ------------------------------------------------------------------ data
    class StackItem
    {
        public string Path;
        public string Name;
        public bool IsDir;
        public DateTime Date;
        public Bitmap Icon;
    }

    class Theme
    {
        public Color Back, Hover, Text, SubText, Separator, Link, Border;

        public static Theme Current()
        {
            bool dark = false;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    if (v is int) dark = (int)v == 0;
                }
            }
            catch { }
            var t = new Theme();
            if (dark)
            {
                t.Back = Color.FromArgb(44, 44, 44); t.Hover = Color.FromArgb(64, 64, 64);
                t.Text = Color.FromArgb(255, 255, 255); t.SubText = Color.FromArgb(190, 190, 190);
                t.Separator = Color.FromArgb(62, 62, 62); t.Link = Color.FromArgb(96, 205, 255);
                t.Border = Color.FromArgb(80, 80, 80);
            }
            else
            {
                t.Back = Color.FromArgb(249, 249, 249); t.Hover = Color.FromArgb(229, 229, 229);
                t.Text = Color.FromArgb(26, 26, 26); t.SubText = Color.FromArgb(96, 96, 96);
                t.Separator = Color.FromArgb(225, 225, 225); t.Link = Color.FromArgb(0, 95, 184);
                t.Border = Color.FromArgb(205, 205, 205);
            }
            return t;
        }
    }

    // ------------------------------------------------------------------ the popup
    class StackForm : Form
    {
        enum Edge { Bottom, Top, Left, Right }

        readonly string id;
        readonly bool byDate;
        readonly Theme theme = Theme.Current();
        readonly Stack<string> history = new Stack<string>();
        string currentDir;
        List<StackItem> items = new List<StackItem>();
        volatile int generation;

        // layout (pixels, DPI-scaled)
        float s = 1f;
        int pad, header, cellW, cellH, iconSize, cols = 1, scrollY;
        const int MaxCols = 6;

        Font titleFont, itemFont, linkFont, linkFontHover, backFont;
        Rectangle backRect, linkRect;
        int hot = -1;
        bool hotBack, hotLink;

        Point anchor;
        Rectangle work;
        Edge edge;

        int downIndex = -1;
        Point downPoint;
        bool dragStarted;
        bool closing;
        bool everActivated;
        IntPtr foregroundAtStart;
        public bool SuppressClose;
        System.Windows.Forms.Timer focusTimer;

        public StackForm(string folder, bool byDate, string id)
        {
            this.id = id;
            this.byDate = byDate;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            DoubleBuffered = true;
            BackColor = theme.Back;
            Text = Util.DisplayName(folder);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            using (Graphics g = CreateGraphics()) s = g.DpiX / 96f;
            titleFont = new Font("Segoe UI Semibold", 10.5f);
            itemFont = new Font("Segoe UI", 9f);
            linkFont = new Font("Segoe UI", 9f);
            linkFontHover = new Font("Segoe UI", 9f, FontStyle.Underline);
            backFont = new Font("Segoe UI", 15f);

            pad = S(12);
            header = S(44);
            iconSize = S(64);
            cellW = S(104);
            cellH = S(8) + iconSize + S(6) + itemFont.Height * 2 + S(10);

            anchor = Cursor.Position;
            Screen scr = Screen.FromPoint(anchor);
            work = scr.WorkingArea;
            Rectangle b = scr.Bounds;
            if (work.Bottom < b.Bottom) edge = Edge.Bottom;
            else if (work.Top > b.Top) edge = Edge.Top;
            else if (work.Left > b.Left) edge = Edge.Left;
            else if (work.Right < b.Right) edge = Edge.Right;
            else edge = Edge.Bottom;

            Navigate(folder, false);
        }

        int S(float v) { return (int)Math.Round(v * s); }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW: keep out of Alt+Tab
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int round = 2; // DWMWCP_ROUND (Windows 11 rounded corners)
                Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
                int border = theme.Border.R | (theme.Border.G << 8) | (theme.Border.B << 16);
                Native.DwmSetWindowAttribute(Handle, 34, ref border, 4);
            }
            catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            foregroundAtStart = Native.GetForegroundWindow();
            Activate();
            Native.SetForegroundWindow(Handle);

            focusTimer = new System.Windows.Forms.Timer();
            focusTimer.Interval = 250;
            focusTimer.Tick += delegate
            {
                // Safety net in case we never got focus: close once the user moves on to another window.
                if (everActivated || SuppressClose || closing) return;
                IntPtr fg = Native.GetForegroundWindow();
                if (fg != Handle && fg != foregroundAtStart) CloseNow(false);
            };
            focusTimer.Start();
        }

        protected override void OnActivated(EventArgs e) { base.OnActivated(e); everActivated = true; }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (SuppressClose || closing) return;
            Toggle.MarkClosed(id);
            CloseNow(false);
        }

        void CloseNow(bool mark)
        {
            if (closing) return;
            closing = true;
            generation++;
            if (mark) Toggle.MarkClosed(id);
            if (focusTimer != null) focusTimer.Stop();
            Close();
        }

        // ---------------------------------------------------------- navigation & layout
        void Navigate(string dir, bool push)
        {
            if (push && currentDir != null) history.Push(currentDir);
            currentDir = dir;
            generation++;
            items = Util.LoadItems(dir, byDate);
            hot = -1;
            scrollY = 0;
            Text = Util.DisplayName(dir);
            LayoutAndPosition();
            Invalidate();
            StartIconLoad(items, generation);
        }

        void GoBack()
        {
            if (history.Count == 0) return;
            string prev = history.Pop();
            Navigate(prev, false);
        }

        void LayoutAndPosition()
        {
            int n = items.Count;
            int gap = S(8);
            int maxColsFit = Math.Max(1, (work.Width - gap * 2 - pad * 2) / cellW);
            cols = Math.Min(Math.Min(MaxCols, maxColsFit), Math.Max(3, n));
            cols = Math.Max(1, cols);
            int rows = Math.Max(1, (n + cols - 1) / cols);

            int maxH = (int)(work.Height * 0.8);
            int maxRows = Math.Max(1, (maxH - header - pad) / cellH);
            int visRows = Math.Min(rows, maxRows);
            int w = pad * 2 + cols * cellW;
            int h = header + pad + visRows * cellH;
            if (rows > maxRows) h += cellH / 3; // peek at the next row so it's obvious you can scroll

            int x, y;
            switch (edge)
            {
                case Edge.Top: x = anchor.X - w / 2; y = work.Top + gap; break;
                case Edge.Left: x = work.Left + gap; y = anchor.Y - h / 2; break;
                case Edge.Right: x = work.Right - w - gap; y = anchor.Y - h / 2; break;
                default: x = anchor.X - w / 2; y = work.Bottom - h - gap; break;
            }
            x = Math.Max(work.Left + gap, Math.Min(x, work.Right - w - gap));
            y = Math.Max(work.Top + gap, Math.Min(y, work.Bottom - h - gap));
            Bounds = new Rectangle(x, y, w, h);
        }

        int ContentHeight { get { return ((items.Count + cols - 1) / cols) * cellH + pad; } }
        int GridHeight { get { return ClientSize.Height - header; } }
        int MaxScroll { get { return Math.Max(0, ContentHeight - GridHeight); } }

        Rectangle CellRect(int i)
        {
            int col = i % cols, row = i / cols;
            return new Rectangle(pad + col * cellW, header + pad / 2 + row * cellH - scrollY, cellW, cellH);
        }

        int HitItem(Point p)
        {
            if (p.Y < header) return -1;
            int x = p.X - pad, y = p.Y - header - pad / 2 + scrollY;
            if (x < 0 || y < 0) return -1;
            int col = x / cellW, row = y / cellH;
            if (col >= cols) return -1;
            int i = row * cols + col;
            return i < items.Count ? i : -1;
        }

        void EnsureVisible(int i)
        {
            if (i < 0) return;
            int top = (i / cols) * cellH;
            if (top < scrollY) scrollY = top;
            else if (top + cellH + pad > scrollY + GridHeight) scrollY = top + cellH + pad - GridHeight;
            scrollY = Math.Max(0, Math.Min(scrollY, MaxScroll));
        }

        // ---------------------------------------------------------- icons (loaded in background)
        void StartIconLoad(List<StackItem> list, int gen)
        {
            int size = iconSize;
            var t = new Thread(delegate ()
            {
                foreach (StackItem it in list)
                {
                    if (gen != generation) return;
                    Bitmap bmp = ShellImage.Get(it.Path, size);
                    if (bmp == null) continue;
                    StackItem item = it;
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            if (gen == generation && !IsDisposed) { item.Icon = bmp; Invalidate(); }
                            else bmp.Dispose();
                        });
                    }
                    catch { bmp.Dispose(); return; }
                }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        // ---------------------------------------------------------- painting
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            int W = ClientSize.Width, H = ClientSize.Height;

            // header
            int x = pad;
            if (history.Count > 0)
            {
                backRect = new Rectangle(pad - S(4), (header - S(32)) / 2, S(32), S(32));
                if (hotBack) using (var br = new SolidBrush(theme.Hover)) using (var p = RoundRect(backRect, S(6))) g.FillPath(br, p);
                TextRenderer.DrawText(g, "‹", backFont, new Rectangle(backRect.X, backRect.Y - S(2), backRect.Width, backRect.Height),
                    theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                x = backRect.Right + S(4);
            }
            else backRect = Rectangle.Empty;

            const string linkText = "Open in Explorer";
            Size ls = TextRenderer.MeasureText(linkText, linkFont);
            linkRect = new Rectangle(W - pad - ls.Width, (header - ls.Height) / 2, ls.Width, ls.Height);
            TextRenderer.DrawText(g, linkText, hotLink ? linkFontHover : linkFont, linkRect, theme.Link,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

            Rectangle titleRect = new Rectangle(x, 0, Math.Max(10, linkRect.Left - x - S(8)), header);
            TextRenderer.DrawText(g, Text, titleFont, titleRect, theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            using (var pen = new Pen(theme.Separator)) g.DrawLine(pen, pad, header - 1, W - pad, header - 1);

            // grid
            Rectangle grid = new Rectangle(0, header, W, H - header);
            g.SetClip(grid);
            if (items.Count == 0)
            {
                TextRenderer.DrawText(g, "This folder is empty", itemFont, grid, theme.SubText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            var textFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak |
                            TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
            for (int i = 0; i < items.Count; i++)
            {
                Rectangle c = CellRect(i);
                if (c.Bottom < header || c.Top > H) continue;
                StackItem it = items[i];

                if (i == hot)
                {
                    Rectangle hr = Rectangle.Inflate(c, -S(3), -S(2));
                    using (var br = new SolidBrush(theme.Hover)) using (var p = RoundRect(hr, S(8))) g.FillPath(br, p);
                }

                Rectangle iconBox = new Rectangle(c.X + (c.Width - iconSize) / 2, c.Y + S(8), iconSize, iconSize);
                if (it.Icon != null)
                {
                    float k = Math.Min((float)iconSize / it.Icon.Width, (float)iconSize / it.Icon.Height);
                    int iw = (int)(it.Icon.Width * k), ih = (int)(it.Icon.Height * k);
                    g.DrawImage(it.Icon, new Rectangle(iconBox.X + (iconSize - iw) / 2, iconBox.Bottom - ih, iw, ih));
                }

                Rectangle tr = new Rectangle(c.X + S(4), iconBox.Bottom + S(6), c.Width - S(8), itemFont.Height * 2 + 2);
                TextRenderer.DrawText(g, it.Name, itemFont, tr, theme.Text, textFlags);
            }

            // scroll indicator
            if (MaxScroll > 0)
            {
                int gh = GridHeight;
                int barH = Math.Max(S(24), gh * gh / ContentHeight);
                int barY = header + (int)((gh - barH) * (scrollY / (float)MaxScroll));
                Rectangle bar = new Rectangle(W - S(6), barY + S(2), S(3), barH - S(4));
                using (var br = new SolidBrush(Color.FromArgb(120, theme.SubText))) using (var p = RoundRect(bar, S(1))) g.FillPath(br, p);
            }
            g.ResetClip();
        }

        static GraphicsPath RoundRect(Rectangle r, int rad)
        {
            var p = new GraphicsPath();
            int d = Math.Max(1, rad * 2);
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ---------------------------------------------------------- mouse
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (e.Button == MouseButtons.Left && downIndex >= 0 && !dragStarted)
            {
                Size ds = SystemInformation.DragSize;
                if (Math.Abs(e.X - downPoint.X) > ds.Width || Math.Abs(e.Y - downPoint.Y) > ds.Height)
                {
                    dragStarted = true;
                    StartDrag(items[downIndex]);
                    return;
                }
            }

            int h = HitItem(e.Location);
            bool hb = backRect.Contains(e.Location), hl = linkRect.Contains(e.Location);
            if (h != hot || hb != hotBack || hl != hotLink)
            {
                hot = h; hotBack = hb; hotLink = hl;
                Cursor = (hb || hl) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hot = -1; hotBack = false; hotLink = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            downIndex = e.Button == MouseButtons.Left ? HitItem(e.Location) : -1;
            downPoint = e.Location;
            dragStarted = false;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left)
            {
                if (dragStarted) { dragStarted = false; downIndex = -1; return; }
                if (backRect.Contains(e.Location)) { GoBack(); return; }
                if (linkRect.Contains(e.Location)) { OpenInExplorer(currentDir); return; }
                int i = HitItem(e.Location);
                if (i >= 0 && i == downIndex) OpenItem(items[i], (ModifierKeys & Keys.Control) != 0);
                downIndex = -1;
            }
            else if (e.Button == MouseButtons.Right)
            {
                int i = HitItem(e.Location);
                if (i >= 0) ShowContextMenu(items[i], e.Location);
            }
            else if (e.Button == MouseButtons.XButton1) GoBack();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int old = scrollY;
            scrollY = Math.Max(0, Math.Min(MaxScroll, scrollY - e.Delta * (cellH / 2) / 120));
            if (scrollY != old)
            {
                hot = HitItem(e.Location);
                Invalidate();
            }
        }

        // ---------------------------------------------------------- keyboard
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Escape: CloseNow(false); return true;
                case Keys.Back:
                case Keys.Alt | Keys.Left: GoBack(); return true;
                case Keys.Left: MoveHot(-1); return true;
                case Keys.Right: MoveHot(1); return true;
                case Keys.Up: MoveHot(-cols); return true;
                case Keys.Down: MoveHot(cols); return true;
                case Keys.Enter: if (hot >= 0) OpenItem(items[hot], false); return true;
                case Keys.Control | Keys.Enter: if (hot >= 0) OpenItem(items[hot], true); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void MoveHot(int delta)
        {
            if (items.Count == 0) return;
            int n = hot < 0 ? 0 : hot + delta;
            if (n < 0 || n >= items.Count) n = Math.Max(0, Math.Min(items.Count - 1, n));
            hot = n;
            EnsureVisible(hot);
            Invalidate();
        }

        // ---------------------------------------------------------- actions
        void OpenItem(StackItem it, bool ctrl)
        {
            if (it.IsDir && !ctrl) { Navigate(it.Path, true); return; }
            if (it.IsDir) { OpenInExplorer(it.Path); return; }
            try
            {
                var psi = new ProcessStartInfo(it.Path);
                psi.UseShellExecute = true;
                psi.WorkingDirectory = Path.GetDirectoryName(it.Path);
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                SuppressClose = true;
                MessageBox.Show(this, ex.Message, "Stacks", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                SuppressClose = false;
            }
            CloseNow(false);
        }

        void OpenInExplorer(string dir)
        {
            try { Process.Start("explorer.exe", Util.QuoteArg(dir)); } catch { }
            CloseNow(false);
        }

        void StartDrag(StackItem it)
        {
            SuppressClose = true;
            DragDropEffects result = DragDropEffects.None;
            try
            {
                var data = new DataObject(DataFormats.FileDrop, new string[] { it.Path });
                result = DoDragDrop(data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
            }
            catch { }
            finally { SuppressClose = false; }
            if (result != DragDropEffects.None) CloseNow(false);
            else if (Native.GetForegroundWindow() != Handle) CloseNow(false);
        }

        void ShowContextMenu(StackItem it, Point at)
        {
            var menu = new ContextMenuStrip();
            menu.Renderer = new ThemedRenderer(theme);
            menu.ShowImageMargin = false;
            menu.BackColor = theme.Back;
            menu.ForeColor = theme.Text;
            menu.Font = itemFont;

            menu.Items.Add("Open", null, delegate { OpenItem(it, false); });
            if (it.IsDir) menu.Items.Add("Open in File Explorer", null, delegate { OpenInExplorer(it.Path); });
            menu.Items.Add("Show in File Explorer", null, delegate
            {
                try { Process.Start("explorer.exe", "/select," + Util.QuoteArg(it.Path)); } catch { }
                CloseNow(false);
            });
            menu.Items.Add("Copy path", null, delegate { try { Clipboard.SetText(it.Path); } catch { } });
            foreach (ToolStripItem ti in menu.Items) { ti.ForeColor = theme.Text; ti.Padding = new Padding(S(4), S(3), S(4), S(3)); }

            SuppressClose = true;
            menu.Closed += delegate
            {
                var t = new System.Windows.Forms.Timer();
                t.Interval = 150;
                t.Tick += delegate
                {
                    t.Stop(); t.Dispose();
                    SuppressClose = false;
                    if (!closing && Native.GetForegroundWindow() != Handle) CloseNow(false);
                };
                t.Start();
            };
            menu.Show(this, at);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var it in items) if (it.Icon != null) it.Icon.Dispose();
                titleFont.Dispose(); itemFont.Dispose(); linkFont.Dispose(); linkFontHover.Dispose(); backFont.Dispose();
                if (focusTimer != null) focusTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    class ThemedRenderer : ToolStripProfessionalRenderer
    {
        readonly Theme t;
        public ThemedRenderer(Theme t) { this.t = t; RoundedEdges = false; }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var b = new SolidBrush(t.Back)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            Rectangle r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            using (var p = new Pen(t.Border)) e.Graphics.DrawRectangle(p, r);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Color c = e.Item.Selected ? t.Hover : t.Back;
            using (var b = new SolidBrush(c)) e.Graphics.FillRectangle(b, new Rectangle(2, 0, e.Item.Width - 4, e.Item.Height));
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = t.Text;
            base.OnRenderItemText(e);
        }
    }

    // ------------------------------------------------------------------ helpers
    static class Util
    {
        public static string StackId(string folder)
        {
            using (var md5 = MD5.Create())
            {
                byte[] h = md5.ComputeHash(Encoding.UTF8.GetBytes(folder.TrimEnd('\\').ToLowerInvariant()));
                var sb = new StringBuilder();
                for (int i = 0; i < 6; i++) sb.Append(h[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static string AppId(string id) { return "Stacks.Folder." + id; }

        public static string DisplayName(string dir)
        {
            try
            {
                string n = new DirectoryInfo(dir).Name;
                return string.IsNullOrEmpty(n) ? dir : n;
            }
            catch { return dir; }
        }

        // Quote a path for a command line; a trailing backslash must be doubled before the closing quote.
        public static string QuoteArg(string p)
        {
            if (p.EndsWith("\\")) p += "\\";
            return "\"" + p + "\"";
        }

        public static List<StackItem> LoadItems(string dir, bool byDate)
        {
            var list = new List<StackItem>();
            FileSystemInfo[] infos;
            try { infos = new DirectoryInfo(dir).GetFileSystemInfos(); }
            catch { infos = new FileSystemInfo[0]; }

            foreach (FileSystemInfo fi in infos)
            {
                FileAttributes a;
                try { a = fi.Attributes; } catch { continue; }
                if ((a & FileAttributes.Hidden) != 0 || (a & FileAttributes.System) != 0) continue;

                var it = new StackItem();
                it.Path = fi.FullName;
                it.IsDir = (a & FileAttributes.Directory) != 0;
                string name = fi.Name;
                string ext = Path.GetExtension(name).ToLowerInvariant();
                if (!it.IsDir && (ext == ".lnk" || ext == ".url")) name = Path.GetFileNameWithoutExtension(name);
                it.Name = name;
                try
                {
                    // Creation time = when a file arrived in this folder (e.g. when it was downloaded).
                    DateTime c = fi.CreationTime, w = fi.LastWriteTime;
                    it.Date = c > w ? c : w;
                }
                catch { it.Date = DateTime.MinValue; }
                list.Add(it);
            }

            if (byDate) list.Sort(delegate (StackItem x, StackItem y) { return y.Date.CompareTo(x.Date); });
            else list.Sort(delegate (StackItem x, StackItem y)
            {
                if (x.IsDir != y.IsDir) return x.IsDir ? -1 : 1;
                return Native.StrCmpLogicalW(x.Name, y.Name);
            });
            return list;
        }

        public static void FolderIconLocation(string folder, out string file, out int index)
        {
            file = Environment.ExpandEnvironmentVariables(@"%SystemRoot%\System32\imageres.dll");
            index = 3; // standard folder icon
            try
            {
                var info = new Native.SHFILEINFO();
                IntPtr r = Native.SHGetFileInfo(folder, 0, ref info, (uint)Marshal.SizeOf(info), 0x1000 /* SHGFI_ICONLOCATION */);
                if (r != IntPtr.Zero && !string.IsNullOrEmpty(info.szDisplayName))
                {
                    file = info.szDisplayName;
                    index = info.iIcon;
                }
            }
            catch { }
        }
    }

    // Gets a file's icon or thumbnail (photos/videos/PDFs show previews) at a given size, with transparency.
    static class ShellImage
    {
        public static Bitmap Get(string path, int size)
        {
            object o = null;
            IntPtr hbm = IntPtr.Zero;
            try
            {
                Guid iid = typeof(Native.IShellItemImageFactory).GUID;
                int hr = Native.SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out o);
                if (hr != 0 || o == null) return null;
                var f = (Native.IShellItemImageFactory)o;
                Native.SIZE sz; sz.cx = size; sz.cy = size;
                hr = f.GetImage(sz, 0 /* SIIGBF_RESIZETOFIT */, out hbm);
                if (hr != 0 || hbm == IntPtr.Zero) return null;
                return FromHBitmap(hbm);
            }
            catch { return null; }
            finally
            {
                if (hbm != IntPtr.Zero) Native.DeleteObject(hbm);
                if (o != null) Marshal.ReleaseComObject(o);
            }
        }

        static Bitmap FromHBitmap(IntPtr hbm)
        {
            var ds = new Native.DIBSECTION();
            int n = Native.GetObject(hbm, Marshal.SizeOf(typeof(Native.DIBSECTION)), ref ds);
            if (n == 0 || ds.dsBm.bmBits == IntPtr.Zero || ds.dsBm.bmBitsPixel != 32)
                return Image.FromHbitmap(hbm);

            int w = ds.dsBm.bmWidth, h = ds.dsBm.bmHeight, stride = ds.dsBm.bmWidthBytes;
            bool bottomUp = ds.dsBmih.biHeight > 0;
            byte[] px = new byte[stride * h];
            Marshal.Copy(ds.dsBm.bmBits, px, 0, px.Length);

            bool anyAlpha = false;
            for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) { anyAlpha = true; break; }
            if (!anyAlpha) for (int i = 3; i < px.Length; i += 4) px[i] = 255;

            var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try
            {
                for (int y = 0; y < h; y++)
                {
                    int src = (bottomUp ? (h - 1 - y) : y) * stride;
                    Marshal.Copy(px, src, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), w * 4);
                }
            }
            finally { bmp.UnlockBits(bd); }
            return bmp;
        }
    }

    // Creates a .lnk with its own AppUserModelID so several Stacks can be pinned side by side.
    static class ShellLink
    {
        public static void Create(string lnkPath, string target, string args, string workDir,
                                  string iconFile, int iconIndex, string description, string appId)
        {
            var link = (Native.IShellLinkW)new Native.CShellLink();
            try
            {
                link.SetPath(target);
                link.SetArguments(args);
                link.SetWorkingDirectory(workDir);
                link.SetIconLocation(iconFile, iconIndex);
                link.SetDescription(description);

                var store = (Native.IPropertyStore)link;
                var key = new Native.PROPERTYKEY();
                key.fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"); // PKEY_AppUserModel_ID
                key.pid = 5;
                var pv = new Native.PROPVARIANT();
                pv.vt = 31; // VT_LPWSTR
                pv.p = Marshal.StringToCoTaskMemUni(appId);
                try { store.SetValue(ref key, ref pv); store.Commit(); }
                finally { Marshal.FreeCoTaskMem(pv.p); }

                ((IPersistFile)link).Save(lnkPath, true);
            }
            finally { Marshal.ReleaseComObject(link); }
        }
    }

    static class Native
    {
        [DllImport("shell32.dll", SetLastError = true)]
        public static extern int SetCurrentProcessExplicitAppUserModelID([MarshalAs(UnmanagedType.LPWStr)] string appId);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        public static extern int StrCmpLogicalW(string a, string b);

        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);

        [DllImport("gdi32.dll", EntryPoint = "GetObjectW")]
        public static extern int GetObject(IntPtr h, int c, ref DIBSECTION pv);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out object ppv);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SHGetFileInfo(string path, uint attrs, ref SHFILEINFO psfi, uint cb, uint flags);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE { public int cx; public int cy; }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAP
        {
            public int bmType, bmWidth, bmHeight, bmWidthBytes;
            public ushort bmPlanes, bmBitsPixel;
            public IntPtr bmBits;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth, biHeight;
            public ushort biPlanes, biBitCount;
            public uint biCompression, biSizeImage;
            public int biXPelsPerMeter, biYPelsPerMeter;
            public uint biClrUsed, biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DIBSECTION
        {
            public BITMAP dsBm;
            public BITMAPINFOHEADER dsBmih;
            public uint dsBitfields0, dsBitfields1, dsBitfields2;
            public IntPtr dshSection;
            public uint dsOffset;
        }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm);
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        public class CShellLink { }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            void Resolve(IntPtr hwnd, uint fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROPERTYKEY { public Guid fmtid; public uint pid; }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROPVARIANT
        {
            public ushort vt, r1, r2, r3;
            public IntPtr p;
            public IntPtr p2;
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IPropertyStore
        {
            void GetCount(out uint cProps);
            void GetAt(uint iProp, out PROPERTYKEY pkey);
            void GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
            void SetValue(ref PROPERTYKEY key, ref PROPVARIANT pv);
            void Commit();
        }
    }
}
