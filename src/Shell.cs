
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

        public static string FriendlyDate(DateTime d)
        {
            if (d == DateTime.MinValue) return "";
            DateTime today = DateTime.Today;
            if (d.Date == today) return "Today " + d.ToString("t");
            if (d.Date == today.AddDays(-1)) return "Yesterday " + d.ToString("t");
            if (d.Year == today.Year) return d.ToString("M");
            return d.ToString("d");
        }

        public static string FriendlySize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            double v = bytes / 1024.0;
            string[] units = { "KB", "MB", "GB", "TB" };
            int u = 0;
            while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
            return (v < 10 ? v.ToString("0.0") : v.ToString("0")) + " " + units[u];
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
                // OneDrive online-only: RECALL_ON_DATA_ACCESS / RECALL_ON_OPEN / OFFLINE
                it.CloudOnly = ((int)a & (0x400000 | 0x40000 | 0x1000)) != 0;
                var file = fi as FileInfo;
                if (file != null) { try { it.Size = file.Length; } catch { } }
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
        public static Bitmap Get(string path, int size) { return Get(path, size, 0); }

        public static Bitmap Get(string path, int size, int flags)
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
                hr = f.GetImage(sz, flags, out hbm);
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

        public static string ReadArguments(string lnkPath)
        {
            var link = (Native.IShellLinkW)new Native.CShellLink();
            try
            {
                ((IPersistFile)link).Load(lnkPath, 0 /* STGM_READ */);
                var sb = new StringBuilder(2048);
                link.GetArguments(sb, sb.Capacity);
                return sb.ToString();
            }
            catch { return null; }
            finally { Marshal.ReleaseComObject(link); }
        }

        public static string ReadPath(string lnkPath)
        {
            var link = (Native.IShellLinkW)new Native.CShellLink();
            try
            {
                ((IPersistFile)link).Load(lnkPath, 0);
                var sb = new StringBuilder(1024);
                link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0x4 /* SLGP_RAWPATH */);
                return Environment.ExpandEnvironmentVariables(sb.ToString());
            }
            catch { return null; }
            finally { Marshal.ReleaseComObject(link); }
        }

        public static void SetTarget(string lnkPath, string exe, string workDir)
        {
            var link = (Native.IShellLinkW)new Native.CShellLink();
            try
            {
                var pf = (IPersistFile)link;
                pf.Load(lnkPath, 2);
                link.SetPath(exe);
                link.SetWorkingDirectory(workDir);
                pf.Save(lnkPath, true);
            }
            catch { }
            finally { Marshal.ReleaseComObject(link); }
        }

        public static void SetIcon(string lnkPath, string iconFile, int index)
        {
            var link = (Native.IShellLinkW)new Native.CShellLink();
            try
            {
                var pf = (IPersistFile)link;
                pf.Load(lnkPath, 2 /* STGM_READWRITE */);
                link.SetIconLocation(iconFile, index);
                pf.Save(lnkPath, true);
            }
            catch { }
            finally { Marshal.ReleaseComObject(link); }
        }
    }

    // The modern Windows "Select folder" dialog (address bar, Quick access, fast with OneDrive).
    static class FolderPicker
    {
        public static string Pick(IWin32Window owner, string title, string startFolder)
        {
            Native.IFileDialog dlg = null;
            try
            {
                dlg = (Native.IFileDialog)new Native.FileOpenDialogRCW();
                uint opts;
                dlg.GetOptions(out opts);
                dlg.SetOptions(opts | 0x20 /* FOS_PICKFOLDERS */ | 0x40 /* FOS_FORCEFILESYSTEM */ | 0x800 /* FOS_PATHMUSTEXIST */);
                dlg.SetTitle(title);
                dlg.SetOkButtonLabel("Add as Stack");
                if (!string.IsNullOrEmpty(startFolder) && Directory.Exists(startFolder))
                {
                    Guid iid = typeof(Native.IShellItem).GUID;
                    object o;
                    if (Native.SHCreateItemFromParsingName(startFolder, IntPtr.Zero, ref iid, out o) == 0 && o != null)
                        dlg.SetFolder((Native.IShellItem)o);
                }
                int hr = dlg.Show(owner == null ? IntPtr.Zero : owner.Handle);
                if (hr != 0) return null; // cancelled
                Native.IShellItem item;
                dlg.GetResult(out item);
                string path;
                item.GetDisplayName(0x80058000 /* SIGDN_FILESYSPATH */, out path);
                return path;
            }
            catch
            {
                using (var fb = new FolderBrowserDialog())
                {
                    fb.Description = title;
                    if (!string.IsNullOrEmpty(startFolder) && Directory.Exists(startFolder)) fb.SelectedPath = startFolder;
                    return fb.ShowDialog(owner) == DialogResult.OK ? fb.SelectedPath : null;
                }
            }
            finally { if (dlg != null) Marshal.ReleaseComObject(dlg); }
        }
    }

    static class Native
    {
        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        public class FileOpenDialogRCW { }

        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint cFileTypes, IntPtr rgFilterSpec);
            void SetFileTypeIndex(uint iFileType);
            void GetFileTypeIndex(out uint piFileType);
            void Advise(IntPtr pfde, out uint pdwCookie);
            void Unadvise(uint dwCookie);
            void SetOptions(uint fos);
            void GetOptions(out uint pfos);
            void SetDefaultFolder(IShellItem psi);
            void SetFolder(IShellItem psi);
            void GetFolder(out IShellItem ppsi);
            void GetCurrentSelection(out IShellItem ppsi);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string pszName);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string pszText);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string pszLabel);
            void GetResult(out IShellItem ppsi);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
            void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
            void Compare(IShellItem psi, uint hint, out int piOrder);
        }

        [DllImport("shell32.dll", SetLastError = true)]
        public static extern int SetCurrentProcessExplicitAppUserModelID([MarshalAs(UnmanagedType.LPWStr)] string appId);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessageTimeout(IntPtr hWnd, int msg, IntPtr wParam, ref COPYDATASTRUCT lParam,
            int flags, int timeout, out IntPtr result);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern int GetDeviceCaps(IntPtr hdc, int index);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern uint ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, uint count);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern void SHChangeNotify(int eventId, uint flags, string item1, IntPtr item2);
        [DllImport("shell32.dll")]
        public static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

        [StructLayout(LayoutKind.Sequential)]
        public struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }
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
