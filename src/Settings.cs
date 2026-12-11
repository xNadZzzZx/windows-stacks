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
        readonly TextBox nameBox, folderBox, hexBox;
        readonly RadioButton sortName, sortDate;
        readonly Swatch[] swatches;
        readonly NumericUpDown colsBox, rowsBox;
        readonly CheckBox shrinkBox, startupBox, menuBox, hoverBox;
        readonly ComboBox iconSizeBox, emblemBox, viewBox, folderClickBox;
        readonly Button ownIconBtn, folderIconBtn;
        readonly FolderPreview preview;
        readonly Label hintLabel, emptyLabel;
        readonly Panel editor;
        readonly Font smallFont;
        bool loading;

        static readonly int[] IconSizes = { 32, 48, 64, 96, 128 };
        static readonly string[] ViewKeys = { "grid", "list", "auto" };
        static readonly string[] FolderClickKeys = { "popup", "browse", "explorer" };

        public void SelectStack(string id)
        {
            StackConfig c = Config.Find(id);
            if (c != null) ReloadList(c);
        }

        StackConfig Current { get { return list.SelectedItem as StackConfig; } }

        public SettingsForm()
        {
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None; // we scale every position ourselves (see R/D below)
            Font = SystemFonts.MessageBoxFont;
            Text = "Stacks Settings  \u00b7  version " + AppInfo.Version;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            using (Graphics g = CreateGraphics()) s = g.DpiX / 96f;
            ClientSize = new Size(D(700), D(574));
            Icon = AppIcon.Large();
            smallFont = new Font(Font.FontFamily, 8f);

            // ---- left: list of Stacks
            list = new ListBox();
            list.Bounds = R(12, 12, 232, 424);
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = (int)(46 * s);
            list.IntegralHeight = false;
            list.DrawItem += DrawListItem;
            list.SelectedIndexChanged += delegate { LoadSelected(); };
            Controls.Add(list);

            addBtn = MakeButton(this, "Add Stack…", 12, 444, 112, 30);
            addBtn.Click += delegate { AddStack(null); };
            removeBtn = MakeButton(this, "Remove", 132, 444, 112, 30);
            removeBtn.Click += delegate { RemoveCurrent(); };
            var dropHint = new Label();
            dropHint.Text = "Tip: drag folders here, or right-click a folder \u2192 Make a Stack.";
            dropHint.Font = smallFont;
            dropHint.ForeColor = SystemColors.GrayText;
            dropHint.Bounds = R(12, 478, 236, 32);
            Controls.Add(dropHint);

            // ---- right: editor for the selected Stack
            editor = new Panel();
            editor.Bounds = R(258, 8, 434, 494);
            Controls.Add(editor);

            emptyLabel = new Label();
            emptyLabel.Text = "No Stacks yet.\n\nClick \"Add Stack…\" or drag a folder here\n(Downloads is a great first one).";
            emptyLabel.TextAlign = ContentAlignment.MiddleCenter;
            emptyLabel.Bounds = R(258, 8, 434, 494);
            emptyLabel.ForeColor = SystemColors.GrayText;
            Controls.Add(emptyLabel);

            int L = 96; // left edge of the input column
            MakeLabel(editor, "Name", 0, 7);
            nameBox = new TextBox();
            nameBox.Bounds = R(L, 4, 222, 24);
            nameBox.TextChanged += delegate
            {
                if (loading || Current == null || nameBox.Text.Trim().Length == 0) return;
                Current.Name = nameBox.Text.Trim();
                Changed(false);
            };
            editor.Controls.Add(nameBox);

            MakeLabel(editor, "Folder", 0, 39);
            folderBox = new TextBox();
            folderBox.Bounds = R(L, 36, 222, 24);
            folderBox.ReadOnly = true;
            editor.Controls.Add(folderBox);
            browseBtn = MakeButton(editor, "Change folder…", L, 64, 120, 26);
            browseBtn.Click += delegate { ChangeFolder(); };

            preview = new FolderPreview();
            preview.Bounds = R(334, 0, 96, 96);
            editor.Controls.Add(preview);

            MakeLabel(editor, "Sort", 0, 106);
            sortName = new RadioButton();
            sortName.Text = "Alphabetical (folders first)";
            sortName.Bounds = R(L, 103, 190, 22);
            sortDate = new RadioButton();
            sortDate.Text = "Newest first";
            sortDate.Bounds = R(L, 126, 190, 22);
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

            MakeLabel(editor, "View as", L + 200, 104);
            viewBox = new ComboBox();
            viewBox.DropDownStyle = ComboBoxStyle.DropDownList;
            viewBox.Items.AddRange(new object[] { "Grid", "List (details)", "Automatic" });
            viewBox.Bounds = R(L + 200, 123, 130, 24);
            viewBox.SelectedIndexChanged += delegate
            {
                if (loading || Current == null || viewBox.SelectedIndex < 0) return;
                Current.View = ViewKeys[viewBox.SelectedIndex];
                Changed(false);
            };
            editor.Controls.Add(viewBox);

            MakeLabel(editor, "Color", 0, 163);
            swatches = new Swatch[FolderArt.Palette.Length];
            for (int i = 0; i < swatches.Length; i++)
            {
                var sw = new Swatch();
                sw.Value = FolderArt.Palette[i];
                sw.Bounds = R(L + i * 30, 158, 26, 26);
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

            hexBox = new TextBox();
            hexBox.Bounds = R(L + 128, 191, 86, 24);
            hexBox.CharacterCasing = CharacterCasing.Upper;
            hexBox.MaxLength = 7;
            hexBox.KeyDown += delegate (object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { ApplyHex(); e.SuppressKeyPress = true; }
            };
            hexBox.Leave += delegate { ApplyHex(); };
            editor.Controls.Add(hexBox);
            MakeLabel(editor, "color code", L + 220, 194);

            MakeLabel(editor, "Icon", 0, 229);
            emblemBox = new ComboBox();
            emblemBox.DropDownStyle = ComboBoxStyle.DropDownList;
            emblemBox.DrawMode = DrawMode.OwnerDrawFixed;
            emblemBox.ItemHeight = D(22);
            emblemBox.MaxDropDownItems = 14;
            foreach (string[] em in FolderArt.Emblems) emblemBox.Items.Add(em[1]);
            emblemBox.Bounds = R(L, 225, 120, 26);
            emblemBox.DrawItem += DrawEmblemItem;
            emblemBox.SelectedIndexChanged += delegate
            {
                if (loading || Current == null || emblemBox.SelectedIndex < 0) return;
                Current.Emblem = FolderArt.Emblems[emblemBox.SelectedIndex][0];
                ClearCustomImage(Current);
                preview.Invalidate();
                Changed(true);
            };
            editor.Controls.Add(emblemBox);
            ownIconBtn = MakeButton(editor, "Use my own icon…", L + 128, 224, 124, 28);
            ownIconBtn.Click += delegate { ChooseOwnIcon(); };
            folderIconBtn = MakeButton(editor, "Reset", L + 258, 224, 70, 28);
            folderIconBtn.Click += delegate
            {
                if (Current == null) return;
                ClearCustomImage(Current);
                preview.Invalidate();
                LoadSelected();
                Changed(true);
            };

            MakeLabel(editor, "Width", 0, 269);
            colsBox = MakeNumber(editor, L, 266, 1, 20);
            MakeLabel(editor, "columns", L + 66, 269);
            MakeLabel(editor, "Height", 0, 301);
            rowsBox = MakeNumber(editor, L, 298, 1, 20);
            MakeLabel(editor, "rows before it scrolls", L + 66, 301);
            colsBox.ValueChanged += delegate { if (!loading && Current != null) { Current.Columns = (int)colsBox.Value; Changed(false); } };
            rowsBox.ValueChanged += delegate { if (!loading && Current != null) { Current.Rows = (int)rowsBox.Value; Changed(false); } };

            shrinkBox = new CheckBox();
            shrinkBox.Text = "Shrink the popup when the folder has only a few items";
            shrinkBox.Bounds = R(L, 327, 336, 22);
            shrinkBox.CheckedChanged += delegate { if (!loading && Current != null) { Current.Shrink = shrinkBox.Checked; Changed(false); } };
            editor.Controls.Add(shrinkBox);

            MakeLabel(editor, "Icon size", 0, 361);
            iconSizeBox = new ComboBox();
            iconSizeBox.DropDownStyle = ComboBoxStyle.DropDownList;
            iconSizeBox.Items.AddRange(new object[] { "Tiny", "Small", "Medium", "Large", "Extra large" });
            iconSizeBox.Bounds = R(L, 357, 120, 24);
            iconSizeBox.SelectedIndexChanged += delegate
            {
                if (loading || Current == null || iconSizeBox.SelectedIndex < 0) return;
                Current.IconSize = IconSizes[iconSizeBox.SelectedIndex];
                Changed(false);
            };
            editor.Controls.Add(iconSizeBox);
            var zoomHint = MakeLabel(editor, "or Ctrl + mouse wheel in the popup", L + 128, 361);
            zoomHint.ForeColor = SystemColors.GrayText;

            MakeLabel(editor, "Folders", 0, 395);
            folderClickBox = new ComboBox();
            folderClickBox.DropDownStyle = ComboBoxStyle.DropDownList;
            folderClickBox.Items.AddRange(new object[] { "Open in a new popup to the right", "Open inside the same popup", "Open in File Explorer" });
            folderClickBox.Bounds = R(L, 391, 214, 24);
            folderClickBox.SelectedIndexChanged += delegate
            {
                if (loading || Current == null || folderClickBox.SelectedIndex < 0) return;
                Current.FolderClick = FolderClickKeys[folderClickBox.SelectedIndex];
                hoverBox.Enabled = Current.FolderClick == "popup";
                Changed(false);
            };
            editor.Controls.Add(folderClickBox);
            hoverBox = new CheckBox();
            hoverBox.Text = "Open on hover";
            hoverBox.Bounds = R(L + 222, 392, 116, 22);
            hoverBox.CheckedChanged += delegate { if (!loading && Current != null) { Current.HoverOpen = hoverBox.Checked; Changed(false); } };
            editor.Controls.Add(hoverBox);

            previewBtn = MakeButton(editor, "Preview popup", L, 430, 124, 30);
            previewBtn.Click += delegate { if (Current != null) TrayApp.Instance.ShowStack(Current.Id); };
            desktopBtn = MakeButton(editor, "Add shortcut to desktop", L + 132, 430, 176, 30);
            desktopBtn.Click += delegate { MakeDesktopShortcut(Current); };

            hintLabel = new Label();
            hintLabel.Bounds = R(L, 466, 336, 28);
            hintLabel.Font = smallFont;
            hintLabel.ForeColor = SystemColors.GrayText;
            hintLabel.Text = "Tip: drag the desktop shortcut onto the taskbar to pin this Stack.";
            editor.Controls.Add(hintLabel);

            // ---- bottom
            startupBox = new CheckBox();
            startupBox.Text = "Start Stacks with Windows (it lives in the hidden icons by the clock)";
            startupBox.Bounds = R(12, 520, 560, 22);
            startupBox.Checked = Startup.Enabled;
            startupBox.CheckedChanged += delegate { Startup.Enabled = startupBox.Checked; };
            Controls.Add(startupBox);

            menuBox = new CheckBox();
            menuBox.Text = "Show \"Make a Stack\" when right-clicking a folder in File Explorer";
            menuBox.Bounds = R(12, 544, 560, 22);
            menuBox.Checked = ExplorerMenu.Enabled;
            menuBox.CheckedChanged += delegate { ExplorerMenu.Enabled = menuBox.Checked; };
            Controls.Add(menuBox);

            closeBtn = MakeButton(this, "Close", 598, 530, 90, 30);
            closeBtn.Click += delegate { Close(); };
            CancelButton = closeBtn;

            EnableDrop(this);

            // keep the whole window on screen
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            if (Width > wa.Width || Height > wa.Height)
            {
                AutoScroll = true;
                Size = new Size(Math.Min(Width, wa.Width), Math.Min(Height, wa.Height));
            }

            ResumeLayout(false);
            PerformLayout();

            ReloadList(null);
        }

        // ---------------------------------------------------------- helpers to build the UI
        int D(int v) { return (int)Math.Round(v * s); }
        Rectangle R(int x, int y, int w, int h) { return new Rectangle(D(x), D(y), D(w), D(h)); }

        // ---------------------------------------------------------- drag & drop folders to add Stacks
        void EnableDrop(Control c)
        {
            c.AllowDrop = true;
            c.DragEnter += OnDragEnter;
            c.DragOver += OnDragEnter;
            c.DragDrop += OnDragDrop;
            foreach (Control child in c.Controls)
                if (!(child is TextBox) && !(child is NumericUpDown) && !(child is ComboBox)) EnableDrop(child);
        }

        static string[] DroppedFolders(IDataObject data)
        {
            if (data == null || !data.GetDataPresent(DataFormats.FileDrop)) return new string[0];
            var paths = data.GetData(DataFormats.FileDrop) as string[];
            if (paths == null) return new string[0];
            var dirs = new System.Collections.Generic.List<string>();
            foreach (string p in paths) if (Directory.Exists(p)) dirs.Add(p);
            return dirs.ToArray();
        }

        void OnDragEnter(object sender, DragEventArgs e)
        {
            e.Effect = DroppedFolders(e.Data).Length > 0 ? DragDropEffects.Link : DragDropEffects.None;
        }

        void OnDragDrop(object sender, DragEventArgs e)
        {
            string[] dirs = DroppedFolders(e.Data);
            if (dirs.Length == 0) return;
            // finish the drop first so Explorer isn't left waiting
            BeginInvoke((MethodInvoker)delegate
            {
                Activate();
                foreach (string d in dirs) AddStack(d, dirs.Length == 1);
            });
        }
        Button MakeButton(Control parent, string text, int x, int y, int w, int h)
        {
            var b = new Button();
            b.Text = text;
            b.Bounds = R(x, y, w, h);
            b.UseVisualStyleBackColor = true;
            parent.Controls.Add(b);
            return b;
        }

        Label MakeLabel(Control parent, string text, int x, int y)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Location = new Point(D(x), D(y));
            parent.Controls.Add(l);
            return l;
        }

        NumericUpDown MakeNumber(Control parent, int x, int y, int min, int max)
        {
            var n = new NumericUpDown();
            n.Bounds = R(x, y, 58, 24);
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
            StackArt.Draw(g, new RectangleF(e.Bounds.X + pad, e.Bounds.Y + (e.Bounds.Height - ic) / 2f, ic, ic), c);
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
            colsBox.Value = Config.Clamp(c.Columns, 1, 20);
            rowsBox.Value = Config.Clamp(c.Rows, 1, 20);
            shrinkBox.Checked = c.Shrink;
            int idx = 1;
            for (int i = 0; i < IconSizes.Length; i++) if (Math.Abs(IconSizes[i] - c.IconSize) < Math.Abs(IconSizes[idx] - c.IconSize)) idx = i;
            iconSizeBox.SelectedIndex = idx;
            viewBox.SelectedIndex = Math.Max(0, Array.IndexOf(ViewKeys, c.View ?? "grid"));
            folderClickBox.SelectedIndex = Math.Max(0, Array.IndexOf(FolderClickKeys, c.FolderClick ?? "popup"));
            hoverBox.Checked = c.HoverOpen;
            hoverBox.Enabled = c.FolderClick == "popup";
            preview.Value = c;
            UpdateSwatches(c.Color);
            hexBox.Text = Hex(c.Color);
            int ei = 0;
            for (int i = 0; i < FolderArt.Emblems.Length; i++) if (FolderArt.Emblems[i][0] == (c.Emblem ?? "")) ei = i;
            emblemBox.SelectedIndex = ei;
            bool custom = !string.IsNullOrEmpty(c.CustomImage);
            emblemBox.Enabled = !custom;
            folderIconBtn.Enabled = custom;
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
            preview.Invalidate();
            UpdateSwatches(Current.Color);
            loading = true;
            hexBox.Text = Hex(Current.Color);
            loading = false;
            if (!string.IsNullOrEmpty(Current.CustomImage)) { ClearCustomImage(Current); LoadSelected(); }
            preview.Invalidate();
            Changed(true);
        }

        static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        void ApplyHex()
        {
            if (loading || Current == null) return;
            string t = hexBox.Text.Trim().TrimStart('#');
            int v;
            if (t.Length == 3) t = new string(new char[] { t[0], t[0], t[1], t[1], t[2], t[2] });
            if (t.Length == 6 && int.TryParse(t, System.Globalization.NumberStyles.HexNumber, null, out v))
            {
                Color c = Color.FromArgb((v >> 16) & 255, (v >> 8) & 255, v & 255);
                if (c.ToArgb() != Current.Color.ToArgb()) SetColor(c);
                else hexBox.Text = Hex(c);
            }
            else hexBox.Text = Hex(Current.Color); // invalid: put the current color back
        }

        void DrawEmblemItem(object sender, DrawItemEventArgs e)
        {
            e.DrawBackground();
            if (e.Index < 0) return;
            Color col = Current != null ? Current.Color : FolderArt.Palette[0];
            int ic = e.Bounds.Height - D(2);
            FolderArt.Draw(e.Graphics, new RectangleF(e.Bounds.X + D(2), e.Bounds.Y + D(1), ic, ic), col, FolderArt.Emblems[e.Index][0]);
            Rectangle tr = new Rectangle(e.Bounds.X + ic + D(8), e.Bounds.Y, e.Bounds.Width - ic - D(8), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, FolderArt.Emblems[e.Index][1], e.Font, tr,
                (e.State & DrawItemState.Selected) != 0 ? SystemColors.HighlightText : SystemColors.ControlText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        void ChooseOwnIcon()
        {
            StackConfig c = Current;
            if (c == null) return;
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Choose an icon or picture for this Stack";
                dlg.Filter = "Icons and pictures|*.ico;*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.exe;*.dll|All files|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string old = c.CustomImage;
                    c.CustomImage = StackArt.ImportCustom(c, dlg.FileName);
                    DeleteImage(old);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not use that file as an icon:\n" + ex.Message, "Stacks", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
            LoadSelected();
            preview.Invalidate();
            Changed(true);
        }

        static void ClearCustomImage(StackConfig c)
        {
            if (string.IsNullOrEmpty(c.CustomImage)) return;
            string old = c.CustomImage;
            c.CustomImage = null;
            DeleteImage(old);
        }

        static void DeleteImage(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            StackArt.Forget(path);
            try { File.Delete(path); } catch { }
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
            return FolderPicker.Pick(this, "Choose a folder for this Stack", start);
        }

        public void AddStack(string folder) { AddStack(folder, true); }

        public void AddStack(string folder, bool showInExplorer)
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
            MakeDesktopShortcut(c, showInExplorer);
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

        void MakeDesktopShortcut(StackConfig c) { MakeDesktopShortcut(c, true); }

        void MakeDesktopShortcut(StackConfig c, bool showInExplorer)
        {
            if (c == null) return;
            try
            {
                string lnk = Shortcuts.CreateDesktop(c);
                hintLabel.Text = "Added \"" + Path.GetFileNameWithoutExtension(lnk) + "\" to your desktop. Drag it onto the taskbar to pin it, then you can delete the desktop copy.";
                if (showInExplorer) { try { Process.Start("explorer.exe", "/select," + Util.QuoteArg(lnk)); } catch { } }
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

        // Pick up changes made from the popup (resizing, ••• menu) when coming back to this window.
        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (Current != null) LoadSelected();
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
        StackConfig value;
        public StackConfig Value { get { return value; } set { this.value = value; Invalidate(); } }

        public FolderPreview()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (value == null) return;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            StackArt.Draw(e.Graphics, new RectangleF(2, 2, Width - 4, Height - 4), value);
        }
    }
}
