using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;

namespace Stacks
{
    class StackConfig
    {
        public string Id;
        public string Name;
        public string Folder;
        public bool SortByDate;
        public Color Color = FolderArt.Palette[0];
        public int Columns = 6;      // popup width
        public int Rows = 4;         // popup height (rows before scrolling)
        public bool Shrink = true;   // shrink the popup when there are only a few items
        public int IconSize = 64;    // 48 / 64 / 96
        public string View = "grid"; // grid / list / auto
        public bool HoverOpen = true;        // with "popup": hovering over a folder opens it, no click needed
        public string FolderClick = "popup"; // popup (new popup to the right) / browse (inside this popup) / explorer
        public string IconFile;      // generated colored folder .ico used by the shortcuts
        public string Emblem = "";   // symbol drawn on the folder (see FolderArt.Emblems)
        public string CustomImage;   // the user's own icon, saved as a PNG in the icons folder

        public string AppId { get { return "Stacks.Stack." + Id; } }

        // Settings for a popup showing a subfolder of this Stack.
        public StackConfig CloneFor(string folder)
        {
            var c = (StackConfig)MemberwiseClone();
            c.Folder = folder;
            c.Name = Util.DisplayName(folder);
            c.Emblem = FolderArt.GuessEmblem(c.Name);
            c.CustomImage = null;
            c.IconFile = null;
            return c;
        }
        public override string ToString() { return Name; }
    }

    // Settings live in %AppData%\Stacks\config.ini
    static class Config
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Stacks");
        public static readonly string FilePath = Path.Combine(Dir, "config.ini");
        public static readonly string IconDir = Path.Combine(Dir, "icons");

        public static List<StackConfig> Stacks = new List<StackConfig>();
        public static bool Welcomed;
        static int defaultsVersion;

        public static void Load()
        {
            Stacks = new List<StackConfig>();
            if (!File.Exists(FilePath)) return;
            StackConfig cur = null;
            foreach (string raw in File.ReadAllLines(FilePath, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";")) continue;
                if (line.StartsWith("["))
                {
                    cur = null;
                    if (line.StartsWith("[stack:", StringComparison.OrdinalIgnoreCase) && line.EndsWith("]"))
                    {
                        cur = new StackConfig();
                        cur.Id = line.Substring(7, line.Length - 8);
                        Stacks.Add(cur);
                    }
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim().ToLowerInvariant();
                string v = line.Substring(eq + 1).Trim();
                if (cur == null)
                {
                    if (k == "welcomed") Welcomed = v == "1";
                    if (k == "defaults") defaultsVersion = ParseInt(v, 0);
                    continue;
                }
                switch (k)
                {
                    case "name": cur.Name = v; break;
                    case "folder": cur.Folder = v; break;
                    case "sort": cur.SortByDate = v == "date"; break;
                    case "color": try { cur.Color = ColorTranslator.FromHtml(v); } catch { } break;
                    case "columns": cur.Columns = Clamp(ParseInt(v, 6), 1, 20); break;
                    case "rows": cur.Rows = Clamp(ParseInt(v, 4), 1, 20); break;
                    case "shrink": cur.Shrink = v != "0"; break;
                    case "iconsize": cur.IconSize = Clamp(ParseInt(v, 64), 32, 128); break;
                    case "iconfile": cur.IconFile = v; break;
                    case "hoveropen": cur.HoverOpen = v != "0"; break;
                    case "folderclick": cur.FolderClick = (v == "browse" || v == "explorer") ? v : "popup"; break;
                    case "view": cur.View = (v == "list" || v == "auto") ? v : "grid"; break;
                    case "emblem": cur.Emblem = v; break;
                    case "customimage": cur.CustomImage = v; break;
                }
            }
            Stacks.RemoveAll(delegate (StackConfig c) { return string.IsNullOrEmpty(c.Id) || string.IsNullOrEmpty(c.Folder); });
            foreach (StackConfig c in Stacks) if (string.IsNullOrEmpty(c.Name)) c.Name = Util.DisplayName(c.Folder);
            if (defaultsVersion < 2)
            {
                // v2.2.11: folders now open in a new popup to the right by default
                foreach (StackConfig c in Stacks) c.FolderClick = "popup";
                defaultsVersion = 2;
                Save();
            }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var sb = new StringBuilder();
                sb.AppendLine("; Stacks settings. Edit with Stacks > Settings.");
                sb.AppendLine("[general]");
                sb.AppendLine("welcomed=" + (Welcomed ? "1" : "0"));
                sb.AppendLine("defaults=" + defaultsVersion);
                foreach (StackConfig c in Stacks)
                {
                    sb.AppendLine();
                    sb.AppendLine("[stack:" + c.Id + "]");
                    sb.AppendLine("name=" + c.Name);
                    sb.AppendLine("folder=" + c.Folder);
                    sb.AppendLine("sort=" + (c.SortByDate ? "date" : "name"));
                    sb.AppendLine("color=#" + c.Color.R.ToString("X2") + c.Color.G.ToString("X2") + c.Color.B.ToString("X2"));
                    sb.AppendLine("columns=" + c.Columns);
                    sb.AppendLine("rows=" + c.Rows);
                    sb.AppendLine("shrink=" + (c.Shrink ? "1" : "0"));
                    sb.AppendLine("iconsize=" + c.IconSize);
                    sb.AppendLine("view=" + c.View);
                    sb.AppendLine("folderclick=" + c.FolderClick);
                    sb.AppendLine("hoveropen=" + (c.HoverOpen ? "1" : "0"));
                    if (!string.IsNullOrEmpty(c.IconFile)) sb.AppendLine("iconfile=" + c.IconFile);
                    if (!string.IsNullOrEmpty(c.Emblem)) sb.AppendLine("emblem=" + c.Emblem);
                    if (!string.IsNullOrEmpty(c.CustomImage)) sb.AppendLine("customimage=" + c.CustomImage);
                }
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch { }
        }

        public static StackConfig Find(string id)
        {
            foreach (StackConfig c in Stacks) if (string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        public static StackConfig FindByFolder(string folder)
        {
            string f = Norm(folder);
            foreach (StackConfig c in Stacks) if (Norm(c.Folder) == f) return c;
            return null;
        }

        public static StackConfig Add(string folder)
        {
            try { folder = Path.GetFullPath(folder); } catch { }
            var c = new StackConfig();
            c.Id = Guid.NewGuid().ToString("N").Substring(0, 8);
            c.Folder = folder;
            c.Name = Util.DisplayName(folder);
            c.Color = FolderArt.Palette[Stacks.Count % FolderArt.Palette.Length];
            c.SortByDate = string.Equals(c.Name, "Downloads", StringComparison.OrdinalIgnoreCase);
            c.Emblem = FolderArt.GuessEmblem(c.Name);
            Stacks.Add(c);
            return c;
        }

        static string Norm(string p)
        {
            try { p = Path.GetFullPath(p); } catch { }
            return p.TrimEnd('\\').ToLowerInvariant();
        }

        static int ParseInt(string s, int def) { int v; return int.TryParse(s, out v) ? v : def; }
        public static int Clamp(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }
    }
}
