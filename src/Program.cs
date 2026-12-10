// Stacks for Windows - macOS-style folder Stacks for the Windows 11 taskbar.
// One copy of Stacks.exe stays running in the notification area (tray). Pinned Stack
// shortcuts start a tiny second copy that just tells the running one which Stack to show.

using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Stacks
{
    static class Program
    {
        public const string ResidentAppId = "Stacks.App";

        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string cmd = ParseArgs(args);

            // Double-clicked a downloaded copy? Offer to install/update it in a fast local folder.
            if (args.Length == 0 && !Installer.IsInstalledCopy())
            {
                DialogResult r = MessageBox.Show(
                    "Install Stacks " + AppInfo.Version + " on this PC?\n\n" +
                    "It will be copied to:\n" + Installer.InstallPath + "\n\n" +
                    "Running from a local folder (not OneDrive or Downloads) keeps Stacks fast. " +
                    "Your Stacks and pinned shortcuts move over automatically.\n\n" +
                    "To update later, just download the new version and run it.",
                    "Install Stacks", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) return 0;
                if (r == DialogResult.Yes && Installer.Install()) return 0;
            }

            IntPtr hwnd = Ipc.FindResident();
            if (hwnd != IntPtr.Zero)
            {
                Ipc.Send(hwnd, cmd);
                return 0;
            }

            using (var mutex = new Mutex(false, "Local\\Stacks.Resident.v2"))
            {
                bool owned;
                try { owned = mutex.WaitOne(0); } catch (AbandonedMutexException) { owned = true; }
                if (!owned)
                {
                    // Another copy is starting (hand over to it) or shutting down (take over from it).
                    for (int i = 0; i < 60 && !owned; i++)
                    {
                        hwnd = Ipc.FindResident();
                        if (hwnd != IntPtr.Zero) { Ipc.Send(hwnd, cmd); return 0; }
                        try { owned = mutex.WaitOne(100); } catch (AbandonedMutexException) { owned = true; }
                    }
                    if (!owned) return 0;
                }
                try
                {
                    try { Native.SetCurrentProcessExplicitAppUserModelID(ResidentAppId); } catch { }
                    Application.Run(new TrayApp(cmd));
                }
                finally { try { mutex.ReleaseMutex(); } catch { } }
            }
            return 0;
        }

        static string ParseArgs(string[] a)
        {
            if (a.Length == 0) return "settings";
            string folder = null;
            bool date = false;
            for (int i = 0; i < a.Length; i++)
            {
                string x = a[i];
                if (Is(x, "--show") && i + 1 < a.Length) return "show|" + a[i + 1];
                if (Is(x, "--tray")) return "tray";
                if (Is(x, "--settings")) return "settings";
                if (Is(x, "--create")) return "add|" + (i + 1 < a.Length ? a[i + 1].Trim().TrimEnd('"') : "");
                if (Is(x, "--sort") && i + 1 < a.Length) { date = Is(a[++i], "date"); continue; }
                folder = x.Trim().TrimEnd('"');
            }
            // Shortcuts made by version 1 pass a folder path directly.
            if (folder != null) return "showfolder|" + (date ? "1" : "0") + "|" + folder;
            return "settings";
        }

        static bool Is(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    }

    static class Installer
    {
        public static readonly string InstallDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Stacks");
        public static readonly string InstallPath = Path.Combine(InstallDir, "Stacks.exe");

        public static bool IsInstalledCopy()
        {
            try { return string.Equals(Path.GetFullPath(Application.ExecutablePath), Path.GetFullPath(InstallPath), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        public static bool Install()
        {
            // Ask the running copy (if any) to quit so its file can be replaced.
            IntPtr hwnd = Ipc.FindResident();
            if (hwnd != IntPtr.Zero)
            {
                Ipc.Send(hwnd, "exit");
                for (int i = 0; i < 50 && Ipc.FindResident() != IntPtr.Zero; i++) Thread.Sleep(100);
            }
            Exception last = null;
            try { Directory.CreateDirectory(InstallDir); } catch (Exception ex) { last = ex; }
            for (int i = 0; i < 20; i++)
            {
                try { File.Copy(Application.ExecutablePath, InstallPath, true); last = null; break; }
                catch (Exception ex) { last = ex; Thread.Sleep(250); }
            }
            if (last != null)
            {
                MessageBox.Show("Could not install Stacks:\n" + last.Message + "\n\nStacks will run from where it is instead.",
                    "Stacks", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            try { Process.Start(InstallPath, "--settings"); } catch { return false; }
            return true;
        }
    }
}
