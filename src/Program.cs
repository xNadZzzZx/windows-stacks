// Stacks for Windows - macOS-style folder Stacks for the Windows 11 taskbar.
// One copy of Stacks.exe stays running in the notification area (tray). Pinned Stack
// shortcuts start a tiny second copy that just tells the running one which Stack to show.

using System;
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

            IntPtr hwnd = Ipc.FindResident();
            if (hwnd != IntPtr.Zero)
            {
                Ipc.Send(hwnd, cmd);
                return 0;
            }
            if (cmd == "exit") return 0; // --quit with nothing running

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
                if (Is(x, "--quit")) return "exit";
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
}
