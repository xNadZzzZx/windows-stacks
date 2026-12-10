using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Stacks
{
    // The resident part: tray icon + menu, receives "show this Stack" requests, owns the popup.
    class TrayApp : ApplicationContext
    {
        public static TrayApp Instance;

        readonly NotifyIcon tray;
        readonly Control invoker;
        readonly IpcWindow ipc;
        StackForm popup;
        SettingsForm settings;
        string lastClosedId;
        DateTime lastClosedAt;

        public TrayApp(string firstCommand)
        {
            Instance = this;
            Config.Load();
            // Only touch settings the user turned on, and only if the program has moved.
            Startup.RefreshPathIfEnabled();
            ExplorerMenu.RefreshPathIfEnabled();
            try { Shortcuts.RepairTargets(); } catch { }

            invoker = new Control();
            invoker.CreateControl();
            ipc = new IpcWindow(delegate (string c)
            {
                invoker.BeginInvoke((MethodInvoker)delegate { Handle(c); });
            });

            tray = new NotifyIcon();
            tray.Icon = AppIcon.Small();
            tray.Text = "Stacks " + AppInfo.Version;
            var menu = new ContextMenuStrip();
            menu.Opening += delegate (object s, System.ComponentModel.CancelEventArgs e)
            {
                RebuildMenu(menu);
                e.Cancel = false;
            };
            tray.ContextMenuStrip = menu;
            tray.MouseUp += delegate (object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                MethodInfo mi = typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
                if (mi != null) mi.Invoke(tray, null);
            };
            tray.Visible = true;

            if (!Config.Welcomed)
            {
                tray.ShowBalloonTip(6000, "Stacks is running",
                    "It lives in the hidden icons (^) next to the clock. Click it for your Stacks and settings.", ToolTipIcon.None);
                Config.Welcomed = true;
                Config.Save();
            }

            invoker.BeginInvoke((MethodInvoker)delegate { Handle(firstCommand); });
        }

        void Handle(string cmd)
        {
            if (string.IsNullOrEmpty(cmd)) return;
            string[] p = cmd.Split(new char[] { '|' }, 3);
            switch (p[0])
            {
                case "show":
                    if (p.Length > 1) ShowStack(p[1]);
                    break;
                case "showfolder":
                    if (p.Length > 2)
                    {
                        StackConfig c = Config.FindByFolder(p[2]);
                        if (c != null) { ShowStack(c.Id); break; }
                        // A folder dropped onto Stacks.exe: add it as a new Stack.
                        OpenSettings();
                        settings.AddStack(p[2]);
                    }
                    break;
                case "add":
                    OpenSettings();
                    settings.AddStack(p.Length > 1 && p[1].Length > 0 ? p[1] : null);
                    break;
                case "settings":
                    OpenSettings();
                    break;
                case "exit":
                    Exit();
                    break;
            }
        }

        public void ShowStack(string id)
        {
            StackConfig cfg = Config.Find(id);
            if (cfg == null)
            {
                MessageBox.Show("This Stack was removed.\n\nIf it's still pinned, right-click it on the taskbar and choose Unpin.",
                    "Stacks", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (popup != null && !popup.IsDisposed)
            {
                bool same = popup.Config.Id == id;
                popup.CloseQuietly();
                popup = null;
                if (same) return; // clicking the same Stack again closes it
            }
            // The taskbar click that launched us also made the open popup lose focus and close itself.
            if (lastClosedId == id && (DateTime.UtcNow - lastClosedAt).TotalMilliseconds < 600) return;

            var f = new StackForm(cfg, Cursor.Position);
            f.FormClosed += delegate
            {
                if (f.ClosedByDeactivate) { lastClosedId = cfg.Id; lastClosedAt = DateTime.UtcNow; }
                if (popup == f) popup = null;
                f.Dispose();
            };
            popup = f;
            f.Show();
        }

        public void OpenSettings()
        {
            if (settings == null || settings.IsDisposed)
            {
                settings = new SettingsForm();
                settings.Show();
            }
            if (settings.WindowState == FormWindowState.Minimized) settings.WindowState = FormWindowState.Normal;
            settings.Activate();
            Native.SetForegroundWindow(settings.Handle);
        }

        public void SelectInSettings(string id)
        {
            if (settings != null && !settings.IsDisposed) settings.SelectStack(id);
        }

        void RebuildMenu(ContextMenuStrip m)
        {
            foreach (ToolStripItem old in m.Items) if (old.Image != null) old.Image.Dispose();
            m.Items.Clear();
            int sz = (int)(16 * AppIcon.Scale);
            var title = new ToolStripMenuItem("Stacks  " + AppInfo.Version);
            title.Enabled = false;
            m.Items.Add(title);
            m.Items.Add(new ToolStripSeparator());
            if (Config.Stacks.Count == 0)
            {
                var none = new ToolStripMenuItem("No Stacks yet");
                none.Enabled = false;
                m.Items.Add(none);
            }
            foreach (StackConfig c in Config.Stacks)
            {
                string id = c.Id;
                var item = new ToolStripMenuItem(c.Name, StackArt.Bitmap(sz, c));
                item.Click += delegate { ShowStack(id); };
                m.Items.Add(item);
            }
            m.Items.Add(new ToolStripSeparator());
            var add = new ToolStripMenuItem("Add a Stack…");
            add.Click += delegate { OpenSettings(); settings.AddStack(null); };
            m.Items.Add(add);
            var set = new ToolStripMenuItem("Settings…");
            set.Font = new Font(set.Font, FontStyle.Bold);
            set.Click += delegate { OpenSettings(); };
            m.Items.Add(set);
            m.Items.Add(new ToolStripSeparator());
            var exit = new ToolStripMenuItem("Exit Stacks");
            exit.Click += delegate { Exit(); };
            m.Items.Add(exit);
        }

        void Exit()
        {
            tray.Visible = false;
            if (popup != null && !popup.IsDisposed) popup.CloseQuietly();
            if (settings != null && !settings.IsDisposed) settings.Close();
            ipc.DestroyHandle();
            tray.Dispose();
            ExitThread();
        }
    }

    // Hidden message-only window that other copies of Stacks.exe talk to.
    class IpcWindow : NativeWindow
    {
        public const string Caption = "Stacks.Resident.IPC.v2";
        readonly Action<string> handler;

        public IpcWindow(Action<string> handler)
        {
            this.handler = handler;
            var cp = new CreateParams();
            cp.Caption = Caption;
            cp.Parent = new IntPtr(-3); // HWND_MESSAGE
            CreateHandle(cp);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x004A) // WM_COPYDATA
            {
                try
                {
                    var cds = (Native.COPYDATASTRUCT)Marshal.PtrToStructure(m.LParam, typeof(Native.COPYDATASTRUCT));
                    string s = Marshal.PtrToStringUni(cds.lpData);
                    handler(s);
                }
                catch { }
                m.Result = new IntPtr(1);
                return;
            }
            base.WndProc(ref m);
        }
    }

    static class Ipc
    {
        public static IntPtr FindResident()
        {
            return Native.FindWindowEx(new IntPtr(-3), IntPtr.Zero, null, IpcWindow.Caption);
        }

        public static void Send(IntPtr hwnd, string cmd)
        {
            uint pid;
            Native.GetWindowThreadProcessId(hwnd, out pid);
            Native.AllowSetForegroundWindow((int)pid); // let the tray copy bring its popup to the front
            IntPtr p = Marshal.StringToHGlobalUni(cmd);
            try
            {
                var cds = new Native.COPYDATASTRUCT();
                cds.dwData = new IntPtr(1);
                cds.cbData = (cmd.Length + 1) * 2;
                cds.lpData = p;
                IntPtr result;
                Native.SendMessageTimeout(hwnd, 0x004A, IntPtr.Zero, ref cds, 0x0002 /* SMTO_ABORTIFHUNG */, 5000, out result);
            }
            finally { Marshal.FreeHGlobal(p); }
        }
    }

    static class Startup
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "Stacks";

        static string Wanted { get { return "\"" + Application.ExecutablePath + "\" --tray"; } }

        public static void RefreshPathIfEnabled()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Key))
                {
                    object v = k == null ? null : k.GetValue(Name);
                    if (v == null || string.Equals(v as string, Wanted, StringComparison.OrdinalIgnoreCase)) return;
                }
                Enabled = true;
            }
            catch { }
        }

        public static bool Enabled
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(Key))
                        return k != null && k.GetValue(Name) != null;
                }
                catch { return false; }
            }
            set
            {
                try
                {
                    using (var k = Registry.CurrentUser.CreateSubKey(Key))
                    {
                        if (value) k.SetValue(Name, Wanted);
                        else k.DeleteValue(Name, false);
                    }
                }
                catch { }
            }
        }
    }

    // "Make a Stack" in File Explorer's right-click menu for folders (per-user, no admin needed).
    static class ExplorerMenu
    {
        const string Key = @"Software\Classes\Directory\shell\MakeStack";

        static string Wanted { get { return "\"" + Application.ExecutablePath + "\" --create \"%1\""; } }

        public static void RefreshPathIfEnabled()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Key + @"\command"))
                {
                    if (k == null) return;
                    if (string.Equals(k.GetValue("") as string, Wanted, StringComparison.OrdinalIgnoreCase)) return;
                }
                Enabled = true;
            }
            catch { }
        }

        public static bool Enabled
        {
            get
            {
                try { using (var k = Registry.CurrentUser.OpenSubKey(Key)) return k != null; }
                catch { return false; }
            }
            set
            {
                try
                {
                    if (value)
                    {
                        string exe = Application.ExecutablePath;
                        using (var k = Registry.CurrentUser.CreateSubKey(Key))
                        {
                            k.SetValue("", "Make a Stack");
                            k.SetValue("Icon", "\"" + exe + "\",0");
                        }
                        using (var k = Registry.CurrentUser.CreateSubKey(Key + @"\command"))
                            k.SetValue("", Wanted);
                    }
                    else Registry.CurrentUser.DeleteSubKeyTree(Key, false);
                }
                catch { }
            }
        }
    }

    static class AppIcon
    {
        static float scale = -1;
        public static float Scale
        {
            get
            {
                if (scale < 0)
                {
                    using (var bmp = new Bitmap(1, 1))
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        IntPtr hdc = Native.GetDC(IntPtr.Zero);
                        int dpi = Native.GetDeviceCaps(hdc, 88 /* LOGPIXELSX */);
                        Native.ReleaseDC(IntPtr.Zero, hdc);
                        scale = dpi > 0 ? dpi / 96f : 1f;
                    }
                }
                return scale;
            }
        }

        public static Icon Small() { return Load(false); }
        public static Icon Large() { return Load(true); }

        static Icon Load(bool large)
        {
            var big = new IntPtr[1];
            var small = new IntPtr[1];
            try
            {
                Native.ExtractIconEx(Application.ExecutablePath, 0, big, small, 1);
                IntPtr h = large ? big[0] : small[0];
                if (h != IntPtr.Zero)
                {
                    using (Icon tmp = Icon.FromHandle(h)) return (Icon)tmp.Clone();
                }
            }
            catch { }
            finally
            {
                if (big[0] != IntPtr.Zero) Native.DestroyIcon(big[0]);
                if (small[0] != IntPtr.Zero) Native.DestroyIcon(small[0]);
            }
            return (Icon)SystemIcons.Application.Clone();
        }
    }
}
