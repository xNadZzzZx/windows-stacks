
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
    // ------------------------------------------------------------------ data
    class StackItem
    {
        public string Path;
        public string Name;
        public bool IsDir;
        public DateTime Date;
        public Bitmap Icon;
        public long Size;
        public bool CloudOnly;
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

        public readonly StackConfig Config;
        public bool ClosedByDeactivate;
        readonly Theme theme = Theme.Current();
        readonly Color hoverColor;
        readonly Stack<string> history = new Stack<string>();
        string currentDir;
        List<StackItem> items = new List<StackItem>();
        bool folderMissing;
        volatile int generation;

        // layout (pixels, DPI-scaled)
        float s = 1f;
        int pad, header, cellW, cellH, iconSize, cols = 1, scrollY;
        int gridCellW, gridCellH, rowH, listIcon;
        bool listMode;
        Font metaFont;

        Font titleFont, itemFont, linkFont, linkFontHover, backFont;
        Rectangle backRect, linkRect, menuRect;
        int hot = -1;
        bool hotBack, hotLink, hotMenu;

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

        public StackForm(StackConfig cfg, Point anchorPoint)
        {
            Config = cfg;
            hoverColor = FolderArt.Blend(theme.Hover, cfg.Color, 0.22f);

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            DoubleBuffered = true;
            BackColor = theme.Back;
            Text = cfg.Name;

            using (Graphics g = CreateGraphics()) s = g.DpiX / 96f;
            titleFont = new Font("Segoe UI Semibold", 10.5f);
            itemFont = new Font("Segoe UI", 9f);
            linkFont = new Font("Segoe UI", 9f);
            linkFontHover = new Font("Segoe UI", 9f, FontStyle.Underline);
            backFont = new Font("Segoe UI", 15f);

            pad = S(12);
            header = S(44);
            iconSize = S(cfg.IconSize);
            gridCellW = iconSize + S(40);
            gridCellH = S(8) + iconSize + S(6) + itemFont.Height * 2 + S(10);
            cellW = gridCellW;
            cellH = gridCellH;
            metaFont = new Font("Segoe UI", 8.25f);
            rowH = Math.Max(S(34), itemFont.Height + S(14));
            listIcon = S(24);

            anchor = anchorPoint;
            Screen scr = Screen.FromPoint(anchor);
            work = scr.WorkingArea;
            Rectangle b = scr.Bounds;
            if (work.Bottom < b.Bottom) edge = Edge.Bottom;
            else if (work.Top > b.Top) edge = Edge.Top;
            else if (work.Left > b.Left) edge = Edge.Left;
            else if (work.Right < b.Right) edge = Edge.Right;
            else edge = Edge.Bottom;

            Navigate(cfg.Folder, false);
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
                if (fg != Handle && fg != foregroundAtStart) CloseNow();
            };
            focusTimer.Start();
        }

        protected override void OnActivated(EventArgs e) { base.OnActivated(e); everActivated = true; }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (SuppressClose || closing) return;
            ClosedByDeactivate = true;
            CloseNow();
        }

        public void CloseQuietly() { CloseNow(); }

        void CloseNow()
        {
            if (closing) return;
            closing = true;
            generation++;
            if (focusTimer != null) focusTimer.Stop();
            Close();
        }

        // ---------------------------------------------------------- navigation & layout
        void Navigate(string dir, bool push)
        {
            if (push && currentDir != null) history.Push(currentDir);
            currentDir = dir;
            generation++;
            folderMissing = !Directory.Exists(dir);
            items = Util.LoadItems(dir, Config.SortByDate);
            hot = -1;
            scrollY = 0;
            Text = history.Count == 0 ? Config.Name : Util.DisplayName(dir);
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
            int maxH = (int)(work.Height * 0.9);
            int w, h;

            listMode = Config.View == "list" ||
                       (Config.View == "auto" && n > Config.Columns * Config.Rows);

            if (listMode)
            {
                // List ("details") view: one row per item with name, date and size.
                cols = 1;
                cellH = rowH;
                w = Math.Min(S(240 + Config.Columns * 45), work.Width - gap * 2);
                cellW = w - pad * 2;
                int maxRowsFit = Math.Max(1, (maxH - header - pad) / cellH);
                int limit = Math.Min(Config.Rows * 3, maxRowsFit);
                int visRows = Config.Shrink ? Math.Min(Math.Max(1, n), limit) : limit;
                h = header + pad + visRows * cellH;
                if (n > visRows && visRows < maxRowsFit) h += cellH / 2;
            }
            else
            {
                cellW = gridCellW;
                cellH = gridCellH;
                int maxColsFit = Math.Max(1, (work.Width - gap * 2 - pad * 2) / cellW);
                int want = Config.Columns;
                if (Config.Shrink) want = Math.Min(want, Math.Max(Math.Min(3, want), n));
                cols = Math.Max(1, Math.Min(want, maxColsFit));
                int rows = Math.Max(1, (n + cols - 1) / cols);

                int maxRowsFit = Math.Max(1, (maxH - header - pad) / cellH);
                int limit = Math.Min(Config.Rows, maxRowsFit);
                int visRows = Config.Shrink ? Math.Min(rows, limit) : limit;
                w = pad * 2 + cols * cellW;
                h = header + pad + visRows * cellH;
                if (rows > visRows && visRows < maxRowsFit) h += cellH / 3; // peek at the next row so it's obvious you can scroll
            }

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
            int size = listMode ? S(32) : iconSize;
            var t = new Thread(delegate ()
            {
                foreach (StackItem it in list)
                {
                    if (gen != generation) return;
                    // For OneDrive "online-only" files ask for the plain icon, so nothing gets downloaded.
                    Bitmap bmp = ShellImage.Get(it.Path, size, it.CloudOnly ? 0x4 /* SIIGBF_ICONONLY */ : 0);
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

            int fs = S(22);
            StackArt.Draw(g, new RectangleF(x, (header - fs) / 2f, fs, fs), Config);
            x += fs + S(8);

            const string linkText = "Open in Explorer";
            Size ls = TextRenderer.MeasureText(linkText, linkFont);
            linkRect = new Rectangle(W - pad - ls.Width, (header - ls.Height) / 2, ls.Width, ls.Height);
            TextRenderer.DrawText(g, linkText, hotLink ? linkFontHover : linkFont, linkRect, theme.Link,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

            // "•••" button: sort and view options (like the Mac's Dock folder menu)
            menuRect = new Rectangle(linkRect.Left - S(42), (header - S(30)) / 2, S(32), S(30));
            if (hotMenu) using (var br = new SolidBrush(theme.Hover)) using (var p = RoundRect(menuRect, S(6))) g.FillPath(br, p);
            using (var dot = new SolidBrush(theme.SubText))
            {
                float d = S(3.4f), cy = menuRect.Y + menuRect.Height / 2f - d / 2f, cx = menuRect.X + menuRect.Width / 2f;
                for (int k = -1; k <= 1; k++) g.FillEllipse(dot, cx + k * S(6.5f) - d / 2f, cy, d, d);
            }

            Rectangle titleRect = new Rectangle(x, 0, Math.Max(10, menuRect.Left - x - S(6)), header);
            TextRenderer.DrawText(g, Text, titleFont, titleRect, theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            using (var pen = new Pen(theme.Separator)) g.DrawLine(pen, pad, header - 1, W - pad, header - 1);

            // grid
            Rectangle grid = new Rectangle(0, header, W, H - header);
            g.SetClip(grid);
            if (items.Count == 0)
            {
                TextRenderer.DrawText(g, folderMissing ? "Folder not found:\n" + currentDir : "This folder is empty", itemFont, grid, theme.SubText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            if (listMode) PaintList(g, H);
            else PaintGrid(g, H);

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

        void PaintGrid(Graphics g, int H)
        {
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
                    using (var br = new SolidBrush(hoverColor)) using (var p = RoundRect(hr, S(8))) g.FillPath(br, p);
                }

                Rectangle iconBox = new Rectangle(c.X + (c.Width - iconSize) / 2, c.Y + S(8), iconSize, iconSize);
                DrawIcon(g, it, iconBox, true);

                Rectangle tr = new Rectangle(c.X + S(4), iconBox.Bottom + S(6), c.Width - S(8), itemFont.Height * 2 + 2);
                TextRenderer.DrawText(g, it.Name, itemFont, tr, theme.Text, textFlags);
            }
        }

        void PaintList(Graphics g, int H)
        {
            var nameFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            var metaFlags = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            for (int i = 0; i < items.Count; i++)
            {
                Rectangle c = CellRect(i);
                if (c.Bottom < header || c.Top > H) continue;
                StackItem it = items[i];

                if (i == hot)
                {
                    Rectangle hr = Rectangle.Inflate(c, 0, -S(1));
                    using (var br = new SolidBrush(hoverColor)) using (var p = RoundRect(hr, S(6))) g.FillPath(br, p);
                }

                Rectangle iconBox = new Rectangle(c.X + S(8), c.Y + (c.Height - listIcon) / 2, listIcon, listIcon);
                DrawIcon(g, it, iconBox, false);

                int right = c.Right - S(8);
                if (it.IsDir)
                {
                    Rectangle chev = new Rectangle(right - S(12), c.Y, S(12), c.Height);
                    TextRenderer.DrawText(g, "\u203A", titleFont, chev, theme.SubText, metaFlags);
                    right = chev.Left - S(6);
                }
                string meta = Util.FriendlyDate(it.Date) + "   " + (it.IsDir ? "Folder" : Util.FriendlySize(it.Size));
                int mw = TextRenderer.MeasureText(meta, metaFont).Width;
                mw = Math.Min(mw, c.Width / 2);
                Rectangle mr = new Rectangle(right - mw, c.Y, mw, c.Height);
                TextRenderer.DrawText(g, meta, metaFont, mr, theme.SubText, metaFlags | TextFormatFlags.EndEllipsis);

                int nx = iconBox.Right + S(10);
                Rectangle nr = new Rectangle(nx, c.Y, Math.Max(10, mr.Left - nx - S(10)), c.Height);
                TextRenderer.DrawText(g, it.Name, itemFont, nr, theme.Text, nameFlags);
            }
        }

        void DrawIcon(Graphics g, StackItem it, Rectangle box, bool bottomAlign)
        {
            if (it.Icon == null) return;
            float k = Math.Min((float)box.Width / it.Icon.Width, (float)box.Height / it.Icon.Height);
            int iw = (int)(it.Icon.Width * k), ih = (int)(it.Icon.Height * k);
            int iy = bottomAlign ? box.Bottom - ih : box.Y + (box.Height - ih) / 2;
            g.DrawImage(it.Icon, new Rectangle(box.X + (box.Width - iw) / 2, iy, iw, ih));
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
            bool hb = backRect.Contains(e.Location), hl = linkRect.Contains(e.Location), hm = menuRect.Contains(e.Location);
            if (h != hot || hb != hotBack || hl != hotLink || hm != hotMenu)
            {
                hot = h; hotBack = hb; hotLink = hl; hotMenu = hm;
                Cursor = (hb || hl || hm) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hot = -1; hotBack = false; hotLink = false; hotMenu = false;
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
                if (menuRect.Contains(e.Location)) { ShowViewMenu(new Point(menuRect.Left, menuRect.Bottom)); return; }
                int i = HitItem(e.Location);
                if (i >= 0 && i == downIndex) OpenItem(items[i], (ModifierKeys & Keys.Control) != 0);
                downIndex = -1;
            }
            else if (e.Button == MouseButtons.Right)
            {
                int i = HitItem(e.Location);
                if (i >= 0) ShowContextMenu(items[i], e.Location);
                else ShowViewMenu(e.Location);
            }
            else if (e.Button == MouseButtons.XButton1) GoBack();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int old = scrollY;
            int step = listMode ? cellH * 3 : cellH / 2;
            scrollY = Math.Max(0, Math.Min(MaxScroll, scrollY - e.Delta * step / 120));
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
                case Keys.Escape: CloseNow(); return true;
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
            CloseNow();
        }

        void OpenInExplorer(string dir)
        {
            try { Process.Start("explorer.exe", Util.QuoteArg(dir)); } catch { }
            CloseNow();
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
            if (result != DragDropEffects.None) CloseNow();
            else if (Native.GetForegroundWindow() != Handle) CloseNow();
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
                CloseNow();
            });
            menu.Items.Add("Copy path", null, delegate { try { Clipboard.SetText(it.Path); } catch { } });
            foreach (ToolStripItem ti in menu.Items) { ti.ForeColor = theme.Text; ti.Padding = new Padding(S(4), S(3), S(4), S(3)); }
            ShowMenu(menu, at);
        }

        // Sort / view options for this Stack, like the Mac's right-click menu on a Dock folder.
        void ShowViewMenu(Point at)
        {
            var menu = new ContextMenuStrip();
            menu.Renderer = new ThemedRenderer(theme);
            menu.ShowImageMargin = false;
            menu.ShowCheckMargin = true;
            menu.BackColor = theme.Back;
            menu.ForeColor = theme.Text;
            menu.Font = itemFont;

            MenuHeader(menu, "Sort by");
            MenuCheck(menu, "Name", !Config.SortByDate, delegate { Config.SortByDate = false; ApplyViewChange(); });
            MenuCheck(menu, "Date added (newest first)", Config.SortByDate, delegate { Config.SortByDate = true; ApplyViewChange(); });
            menu.Items.Add(new ToolStripSeparator());
            MenuHeader(menu, "View content as");
            MenuCheck(menu, "Grid", Config.View == "grid", delegate { Config.View = "grid"; ApplyViewChange(); });
            MenuCheck(menu, "List (details)", Config.View == "list", delegate { Config.View = "list"; ApplyViewChange(); });
            MenuCheck(menu, "Automatic", Config.View == "auto", delegate { Config.View = "auto"; ApplyViewChange(); });
            menu.Items.Add(new ToolStripSeparator());
            var opts = new ToolStripMenuItem("Stack settings…");
            opts.ForeColor = theme.Text;
            string id = Config.Id;
            opts.Click += delegate { CloseNow(); TrayApp.Instance.OpenSettings(); TrayApp.Instance.SelectInSettings(id); };
            menu.Items.Add(opts);
            var show = new ToolStripMenuItem("Show in File Explorer");
            show.ForeColor = theme.Text;
            show.Click += delegate { OpenInExplorer(currentDir); };
            menu.Items.Add(show);
            foreach (ToolStripItem ti in menu.Items) if (!(ti is ToolStripSeparator)) ti.Padding = new Padding(S(2), S(2), S(4), S(2));
            ShowMenu(menu, at);
        }

        static void MenuHeader(ContextMenuStrip m, string text)
        {
            var h = new ToolStripMenuItem(text);
            h.Enabled = false;
            m.Items.Add(h);
        }

        void MenuCheck(ContextMenuStrip m, string text, bool isChecked, EventHandler onClick)
        {
            var item = new ToolStripMenuItem(text);
            item.Checked = isChecked;
            item.ForeColor = theme.Text;
            item.Click += onClick;
            m.Items.Add(item);
        }

        void ApplyViewChange()
        {
            global::Stacks.Config.Save();
            Navigate(currentDir, false); // reload with the new sort order / view
        }

        void ShowMenu(ContextMenuStrip menu, Point at)
        {
            SuppressClose = true;
            menu.Closed += delegate
            {
                var t = new System.Windows.Forms.Timer();
                t.Interval = 150;
                t.Tick += delegate
                {
                    t.Stop(); t.Dispose();
                    SuppressClose = false;
                    if (!closing && Native.GetForegroundWindow() != Handle) CloseNow();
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
                titleFont.Dispose(); itemFont.Dispose(); metaFont.Dispose(); linkFont.Dispose(); linkFontHover.Dispose(); backFont.Dispose();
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
            e.TextColor = e.Item.Enabled ? t.Text : t.SubText;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            using (var b = new SolidBrush(t.Back)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            TextRenderer.DrawText(e.Graphics, "\u2713", e.Item.Font, e.ImageRectangle, t.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var p = new Pen(t.Separator)) e.Graphics.DrawLine(p, 4, y, e.Item.Width - 4, y);
        }
    }

}
