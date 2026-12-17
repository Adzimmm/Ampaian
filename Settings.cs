using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ampaian
{
    public enum LineSize { Small, Medium, Large }

    /// <summary>Where resting the pointer on the top edge brings the line down.</summary>
    public enum HoverArea { WholeEdge, Middle, SmallMiddle, TopLeftCorner, TopRightCorner, Nowhere }

    public enum HoverDelay { Short, Medium, Long, VeryLong }

    /// <summary>What happens to the oldest card when the line is full.</summary>
    public enum FullAction { LeaveInFolder, RecycleOldest }

    public sealed class SavedItem
    {
        public string Path { get; set; } = "";
        public bool Pinned { get; set; }
    }

    /// <summary>All settings live in %AppData%\Ampaian\settings.json.</summary>
    public sealed class Settings
    {
        public bool HangCopiedImages { get; set; } = true;
        /// <summary>Copied text hangs as a note.</summary>
        public bool HangCopiedText { get; set; } = false;
        /// <summary>Copied links hang as a card with their site.</summary>
        public bool HangCopiedLinks { get; set; } = false;
        /// <summary>Each new screenshot also goes to the clipboard as it hangs.</summary>
        public bool CopyScreenshots { get; set; } = false;
        public HoverArea HoverArea { get; set; } = HoverArea.WholeEdge;
        public HoverDelay HoverDelay { get; set; } = HoverDelay.Medium;
        public bool ZoomOnHover { get; set; } = true;
        public FullAction WhenFull { get; set; } = FullAction.LeaveInFolder;
        public bool WatchScreenshots { get; set; } = true;
        public bool MoveScreenshotsIn { get; set; } = false;
        public List<string> ExtraFolders { get; set; } = new();
        public LineSize Size { get; set; } = LineSize.Medium;
        public bool Sounds { get; set; } = true;
        public bool ShowOnHover { get; set; } = true;
        public bool ShowOnNew { get; set; } = true;
        public string HotKey { get; set; } = "Ctrl+Alt+P";
        public int MaxItems { get; set; } = 30;
        public bool Welcomed { get; set; }
        /// <summary>Where copied images and moved screenshots are saved. Empty = Pictures\Ampaian.</summary>
        public string SaveFolder { get; set; } = "";
        /// <summary>The last image folder the installer chose, so a reinstall can change it.</summary>
        public string InstallerSaveFolderSeen { get; set; } = "";
        /// <summary>Optional custom sound files, by sound name (Capture, Lift, Toss, Peg).</summary>
        public Dictionary<string, string> CustomSounds { get; set; } = new();
        public List<SavedItem> Items { get; set; } = new();

        public static string DataDir =>
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Ampaian");

        static Settings? active;

        /// <summary>Copied text and links are kept here as small files.</summary>
        public static string NotesDir => System.IO.Path.Combine(DataDir, "Notes");

        [JsonIgnore] public bool HangsAnyCopy => HangCopiedImages || HangCopiedText || HangCopiedLinks;

        public static string DefaultSaveFolder =>
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Ampaian");

        /// <summary>The folder images are saved to right now.</summary>
        public static string ImagesDir =>
            string.IsNullOrWhiteSpace(active?.SaveFolder) ? DefaultSaveFolder : active!.SaveFolder;

        static string FilePath => System.IO.Path.Combine(DataDir, "settings.json");

        static readonly JsonSerializerOptions Opts = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        public static Settings Load()
        {
            Settings s = new();
            try
            {
                if (File.Exists(FilePath))
                    s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Opts) ?? new Settings();
            }
            catch (Exception ex) { Log.Write("Failed to read settings", ex); }

            // The installer records the image folder the user picked.
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Ampaian");
                if (key?.GetValue("SaveFolder") is string chosen && chosen.Length > 0 &&
                    !string.Equals(chosen, s.InstallerSaveFolderSeen, StringComparison.OrdinalIgnoreCase))
                {
                    s.SaveFolder = chosen;
                    s.InstallerSaveFolderSeen = chosen;
                }
            }
            catch { }

            // Older versions had a single on/off switch for hovering.
            if (!s.ShowOnHover && s.HoverArea != HoverArea.Nowhere) { s.HoverArea = HoverArea.Nowhere; s.ShowOnHover = true; }
            s.MaxItems = Math.Clamp(s.MaxItems, 1, 100);

            active = s;
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(this, Opts));
                File.Move(tmp, FilePath, true);
            }
            catch (Exception ex) { Log.Write("Failed to save settings", ex); }
        }
    }

    public static class Log
    {
        static readonly object Gate = new();

        public static void Write(string msg, Exception? ex = null)
        {
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Settings.DataDir);
                    File.AppendAllText(System.IO.Path.Combine(Settings.DataDir, "log.txt"),
                        $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {msg}{(ex != null ? "\n" + ex : "")}\n");
                }
            }
            catch { }
        }
    }
}
