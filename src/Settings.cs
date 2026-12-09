using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace Stacks
{
    class SettingsForm : Form
    {
        readonly float s;
        readonly ListBox list;
        readonly Button addBtn, removeBtn, browseBtn, customColorBtn, previewBtn, desktopBtn, closeBtn;
        readonly TextBox nameBox, folderBox;
        readonly RadioButton sortName, sortDate;
        readonly Swatch[] swatches;
        readonly NumericUpDown colsBox, rowsBox;
        readonly CheckBox shrinkBox, startupBox;
        readonly ComboBox iconSizeBox;
        readonly FolderPreview preview;
        readonly Label hintLabel, emptyLabel;
        readonly Panel editor;
        readonly Font smallFont;
        bool loading;

        static readonly int[] IconSizes = { 48, 64, 96 };

        StackConfig Current { get { return list.SelectedItem as StackConfig; } }

        public SettingsForm()
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = SystemFonts.MessageBoxFont;
            Text = "Stacks Settings";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(700, 478);
            Icon = AppIcon.Large();
            using (Graphics g = CreateGraphics()) s = g.DpiX / 96f;
            smallFont = new Font(Font.FontFamily, 8f);

            // ---- left: list of Stacks
            list = new ListBox();
            list.Bounds = new Rectangle(12, 12, 232, 382);
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = (int)(46 * s);
            list.IntegralHeight = false;
            list.DrawItem += DrawListItem;
            list.SelectedIndexChanged += delegate { LoadSelected(); };
            Controls.Add(list);

            addBtn = MakeButton(this, "Add Stack…", 12, 402, 112, 30);
            addBtn.Click += delegate { AddStack(null); };
            removeBtn = MakeButton(this, "Remove", 132, 402, 112, 30);
            removeBtn.Click += delegate { RemoveCurrent(); };

            // ---- right: editor for the selected Stack
            editor = new Panel();
            editor.Bounds = new Rectangle(258, 8, 434, 426);
            Controls.Add(editor);

            emptyLabel = new Label();
            emptyLabel.Text = "No Stacks yet.\n\nClick \"Add Stack…\" and choose a folder\n(Downloads is a great first one).";
            emptyLabel.TextAlign = ContentAlignment.MiddleCenter;
            emptyLabel.Bounds = new Rectangle(258, 8, 434, 426);
            emptyLabel.ForeColor = SystemColors.GrayText;
            Controls.Add(emptyLabel);

            int L = 96; // left edge of the input column
            MakeLabel(editor, "Name", 0, 7);
            nameBox = new TextBox();
            nameBox.Bounds = new Rectangle(L, 4, 222, 24);
            nameBox.TextChanged += delegate
            {
                if (loading || Current == null || nameBox.Text.Trim().Length == 0) return;
                Current.Name = nameBox.Text.Trim();
                Changed(false);
            };
            editor.Controls.Add(nameBox);

            MakeLabel(editor, "Folder", 0, 39);
            folderBox = new TextBox();
            folderBox.Bounds = new Rectangle(L, 36, 222, 24);
            folderBox.ReadOnly = true;
            editor.Controls.Add(folderBox);
            browseBtn = MakeButton(editor, "Change folder…", L, 64, 120, 26);
            browseBtn.Click += delegate { ChangeFolder(); };

            preview = new FolderPreview();
            preview.Bounds = new Rectangle(334, 0, 96, 96);
            editor.Controls.Add(preview);

            MakeLabel(editor, "Sort", 0, 106);
            sortName = new RadioButton();
            sortName.Text = "Alphabetical (folders first)";
            sortName.Bounds = new Rectangle(L, 103, 320, 22);
            sortDate = new RadioButton();
            sortDate.Text = "Newest first";
            sortDate.Bounds = new Rectangle(L, 126, 320, 22);
            EventHandler sortChanged = delegate
            {
                if (loading || Current == null) return;
                Current.SortByDate = sortDate.Checked;
                Changed(false);
            };
            sortName.CheckedChanged += sortChanged;
            sortDate.CheckedChanged += sortChanged;
            editor.Controls.Add(sortName);
            editor.Controls.Add(sortDate);

            MakeLabel(editor, "Color", 0, 163);
            swatches = new Swatch[FolderArt.Palette.Length];
            for (int i = 0; i < swatches.Length; i++)
            {
                var sw = new Swatch();
                sw.Value = FolderArt.Palette[i];
                sw.Bounds = new Rectangle(L + i * 30, 158, 26, 26);
                sw.Click += delegate (object o, EventArgs e) { SetColor(((Swatch)o).Value); };
                swatches[i] = sw;
                editor.Controls.Add(sw);
            }
            customColorBtn = MakeButton(editor, "Custom color…", L, 190, 120, 26);
            customColorBtn.Click += delegate
            {
                if (Current == null) return;
                using (var dlg = new ColorDialog())
                {
                    dlg.FullOpen = true;
                    dlg.Color = Current.Color;
                    if (dlg.ShowDialog(this) == DialogResult.OK) SetColor(dlg.Color);
                }
            };

            MakeLabel(editor, "Width", 0, 235);
            colsBox = MakeNumber(editor, L, 232, 1, 12);
            MakeLabel(editor, "columns", L + 66, 235);
            MakeLabel(editor, "Height", 0, 267);
            rowsBox = MakeNumber(editor, L, 264, 1, 10);
            MakeLabel(editor, "rows before it scrolls", L + 66, 267);
            colsBox.ValueChanged += delegate { if (!loading && Current != null) { Current.Columns = (int)colsBox.Value; Changed(false); } };
            rowsBox.ValueChanged += delegate { if (!loading && Current != null) { Current.Rows = (int)rowsBox.Value; Changed(false); } };

            shrinkBox = new CheckBox();
            shrinkBox.Text = "Shrink the popup when the folder has only a few items";
            shrinkBox.Bounds = new Rectangle(L, 293, 336, 22);
            shrinkBox.CheckedChanged += delegate { if (!loading && Current != null) { Current.Shrink = shrinkBox.Checked; Changed(false); } };
            editor.Controls.Add(shrinkBox);

            MakeLabel(editor, "Icon size", 0, 327);
            iconSizeBox = new ComboBox();
            iconSizeBox.DropDownStyle = ComboBoxStyle.DropDownList;
            iconSizeBox.Items.AddRange(new object[] { "Small", "Medium", "Large" });
            iconSizeBox.Bounds = new Rectangle(L, 323, 120, 24);
            iconSizeBox.SelectedIndexChanged += delegate
            {
                if (loading || Current == null || iconSizeBox.SelectedIndex < 0) return;
                Current.IconSize = IconSizes[iconSizeBox.SelectedIndex];
                Changed(false);
            };
            editor.Controls.Add(iconSizeBox);

            previewBtn = MakeButton(editor, "Preview popup", L, 362, 124, 30);
            previewBtn.Click += delegate { if (Current != null) TrayApp.Instance.ShowStack(Current.Id); };
            desktopBtn = MakeButton(editor, "Add shortcut to desktop", L + 132, 362, 176, 30);
            desktopBtn.Click += delegate { MakeDesktopShortcut(Current); };

            hintLabel = new Label();
            hintLabel.Bounds = new Rectangle(L, 398, 336, 28);
            hintLabel.Font = smallFont;
            hintLabel.ForeColor = SystemColors.GrayText;
            hintLabel.Text = "Tip: drag the desktop shortcut onto the taskbar to pin this Stack.";
            editor.Controls.Add(hintLabel);

            // ---- bottom
            startupBox = new CheckBox();
            startupBox.Text = "Start Stacks with Windows (it lives in the hidden icons by the clock)";
            startupBox.Bounds = new Rectangle(12, 446, 470, 22);
            startupBox.Checked = Startup.Enabled;
            startupBox.CheckedChanged += delegate { Startup.Enabled = startupBox.Checked; };
            Controls.Add(startupBox);

            closeBtn = MakeButton(this, "Close", 598, 442, 90, 30);
            closeBtn.Click += delegate { Close(); };
            CancelButton = closeBtn;

            ResumeLayout(false);
            PerformLayout();

            ReloadList(null);
        }

        // ---------------------------------------------------------- helpers to build the UI
        static Button MakeButton(Control parent, string text, int x, int y, int w, int h)
        {
            var b = new Button();
            b.Text = text;
            b.Bounds = new Rectangle(x, y, w, h);
            b.UseVisualStyleBackColor = true;
            parent.Controls.Add(b);
            return b;
        }

        static Label MakeLabel(Control parent, string text, int x, int y)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Location = new Point(x, y);
            parent.Controls.Add(l);
            return l;
        }

        static NumericUpDown MakeNumber(Control parent, int x, int y, int min, int max)
        {
            var n = new NumericUpDown();
            n.Bounds = new Rectangle(x, y, 58, 24);
            n.Minimum = min;
            n.Maximum = max;
            parent.Controls.Add(n);
            return n;
        }

        // ---------------------------------------------------------- list
        void ReloadList(StackConfig select)
        {
            loading = true;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (StackConfig c in Config.Stacks) list.Items.Add(c);
            list.EndUpdate();
            loading = false;
            if (select != null && list.Items.Contains(select)) list.SelectedItem = select;
            else if (list.Items.Count > 0) list.SelectedIndex = 0;
            LoadSelected();
        }

        void DrawListItem(object sender, DrawItemEventArgs e)
        {
            e.DrawBackground();
            if (e.Index < 0 || e.Index >= list.Items.Count) return;
            var c = (StackConfig)list.Items[e.Index];
            Graphics g = e.Graphics;
            int pad = (int)(7 * s), ic = (int)(32 * s);
            FolderArt.Draw(g, new RectangleF(e.Bounds.X + pad, e.Bounds.Y + (e.Bounds.Height - ic) / 2f, ic, ic), c.Color);
            bool sel = (e.State & DrawItemState.Selected) != 0;
            Color fg = sel ? SystemColors.HighlightText : SystemColors.ControlText;
            Color sub = sel ? SystemColors.HighlightText : SystemColors.GrayText;
            int tx = e.Bounds.X + pad * 2 + ic;
            int tw = e.Bounds.Right - tx - pad;
            int half = e.Bounds.Height / 2;
            TextRenderer.DrawText(g, c.Name, list.Font, new Rectangle(tx, e.Bounds.Y + 2, tw, half), fg,
                TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            TextRenderer.DrawText(g, c.Folder, smallFont, new Rectangle(tx, e.Bounds.Y + half, tw, half - 2), sub,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.PathEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        void LoadSelected()
        {
            StackConfig c = Current;
            bool has = c != null;
            editor.Visible = has;
            emptyLabel.Visible = !has;
            removeBtn.Enabled = has;
            if (!has) return;

            loading = true;
            nameBox.Text = c.Name;
            folderBox.Text = c.Folder;
            sortName.Checked = !c.SortByDate;
            sortDate.Checked = c.SortByDate;
            colsBox.Value = Config.Clamp(c.Columns, 1, 12);
            rowsBox.Value = Config.Clamp(c.Rows, 1, 10);
            shrinkBox.Checked = c.Shrink;
            int idx = 1;
            for (int i = 0; i < IconSizes.Length; i++) if (Math.Abs(IconSizes[i] - c.IconSize) < Math.Abs(IconSizes[idx] - c.IconSize)) idx = i;
            iconSizeBox.SelectedIndex = idx;
            preview.Value = c.Color;
            UpdateSwatches(c.Color);
            hintLabel.Text = "Tip: drag the desktop shortcut onto the taskbar to pin this Stack.";
            loading = false;
        }

        void Changed(bool iconChanged)
        {
            Config.Save();
            list.Invalidate();
            if (iconChanged && Current != null)
            {
                try { Shortcuts.UpdateIcon(Current); } catch { }
            }
        }

        // ---------------------------------------------------------- actions
        void SetColor(Color c)
        {
            if (Current == null) return;
            Current.Color = Color.FromArgb(c.R, c.G, c.B);
            preview.Value = Current.Color;
            UpdateSwatches(Current.Color);
            Changed(true);
        }

        void UpdateSwatches(Color c)
        {
            foreach (Swatch sw in swatches)
            {
                bool sel = sw.Value.R == c.R && sw.Value.G == c.G && sw.Value.B == c.B;
                if (sw.Selected != sel) { sw.Selected = sel; sw.Invalidate(); }
            }
        }

        string PickFolder(string start)
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Choose a folder for this Stack";
                dlg.ShowNewFolderButton = false;
                if (!string.IsNullOrEmpty(start) && Directory.Exists(start)) dlg.SelectedPath = start;
                return dlg.ShowDialog(this) == DialogResult.OK ? dlg.SelectedPath : null;
            }
        }

        public void AddStack(string folder)
        {
            if (folder == null)
            {
                string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                folder = PickFolder(downloads);
                if (folder == null) return;
            }
            if (!Directory.Exists(folder))
            {
                MessageBox.Show(this, "Folder not found:\n" + folder, "Stacks", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            StackConfig existing = Config.FindByFolder(folder);
            if (existing != null)
            {
                ReloadList(existing);
                return;
            }
            StackConfig c = Config.Add(folder);
            Config.Save();
            ReloadList(c);
            MakeDesktopShortcut(c);
        }

        void ChangeFolder()
        {
            StackConfig c = Current;
            if (c == null) return;
            string f = PickFolder(c.Folder);
            if (f == null) return;
            bool nameWasDefault = c.Name == Util.DisplayName(c.Folder);
            c.Folder = f;
            if (nameWasDefault) c.Name = Util.DisplayName(f);
            Config.Save();
            LoadSelected();
            list.Invalidate();
        }

        void MakeDesktopShortcut(StackConfig c)
        {
            if (c == null) return;
            try
            {
                string lnk = Shortcuts.CreateDesktop(c);
                hintLabel.Text = "Added \"" + Path.GetFileNameWithoutExtension(lnk) + "\" to your desktop. Drag it onto the taskbar to pin it, then you can delete the desktop copy.";
                try { Process.Start("explorer.exe", "/select," + Util.QuoteArg(lnk)); } catch { }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not create the shortcut:\n" + ex.Message, "Stacks", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void RemoveCurrent()
        {
            StackConfig c = Current;
            if (c == null) return;
            if (MessageBox.Show(this,
                    "Remove the \"" + c.Name + "\" Stack?\n\nThe folder and its files are not touched.\n" +
                    "If it's pinned to the taskbar, right-click it there and choose Unpin.",
                    "Stacks", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Shortcuts.Remove(c);
            Config.Stacks.Remove(c);
            Config.Save();
            ReloadList(null);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) smallFont.Dispose();
            base.Dispose(disposing);
        }
    }

    // Round color button.
    class Swatch : Control
    {
        public Color Value { get; set; }
        public bool Selected { get; set; }

        public Swatch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int inset = Math.Max(3, Width / 7);
            using (var br = new SolidBrush(Value))
                g.FillEllipse(br, inset, inset, Width - inset * 2 - 1, Height - inset * 2 - 1);
            if (Selected)
            {
                using (var pen = new Pen(SystemColors.ControlText, Math.Max(1.5f, Width / 14f)))
                    g.DrawEllipse(pen, 1, 1, Width - 3, Height - 3);
            }
        }
    }

    class FolderPreview : Control
    {
        Color value = FolderArt.Palette[0];
        public Color Value { get { return value; } set { this.value = value; Invalidate(); } }

        public FolderPreview()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            FolderArt.Draw(e.Graphics, new RectangleF(2, 2, Width - 4, Height - 4), value);
        }
    }
}
