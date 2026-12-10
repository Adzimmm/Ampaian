using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Ampaian
{
    enum HangSource { Clipboard, Folder, File }

    public enum SoundKind { Capture, Lift, Toss, Peg }

    public partial class App : Application
    {
        public static App Instance => (App)Current;

        public Settings Settings { get; private set; } = new();
        public ObservableCollection<LineItem> Items { get; } = new();
        public string ScreenshotsFolder { get; private set; } = "";
        public string HotKeyText => string.IsNullOrWhiteSpace(Settings.HotKey) ? "" : Settings.HotKey;

        public static string Version => "3.0.4";

        Mutex? singleInstance;
        EventWaitHandle? showSignal;
        SettingsWindow? settingsWindow;
        MessageWindow? messages;
        ClipboardWatcher? clipboard;
        HotKey? hotKey;
        Tray? tray;
        LineWindow? line;
        readonly List<FolderWatcher> watchers = new();

        sealed record Recent(string Path, HangSource Src, int W, int H, DateTime At);
        readonly List<Recent> recent = new();

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            singleInstance = new Mutex(true, @"Local\Ampaian.SingleInstance", out bool first);
            if (!first)
            {
                // Already running: ask that copy to open its Settings, then leave.
                try { EventWaitHandle.OpenExisting(@"Local\Ampaian.Show").Set(); } catch { }
                Shutdown();
                return;
            }
            showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Ampaian.Show");
            var signal = showSignal;
            new Thread(() =>
            {
                while (true)
                {
                    try { signal.WaitOne(); } catch { return; }
                    Dispatcher.BeginInvoke(ShowSettings);
                }
            }) { IsBackground = true, Name = "Ampaian.ShowListener" }.Start();

            DispatcherUnhandledException += (_, ev) => { Log.Write("Unexpected error", ev.Exception); ev.Handled = true; };
            AppDomain.CurrentDomain.UnhandledException += (_, ev) => Log.Write("Fatal error", ev.ExceptionObject as Exception);

            Settings = Settings.Load();
            ScreenshotsFolder = Native.KnownFolder(Native.FOLDERID_Screenshots)
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");

            foreach (var s in Settings.Items)
            {
                if (!File.Exists(s.Path)) continue;
                var it = new LineItem(s.Path) { Pinned = s.Pinned };
                Items.Add(it);
                it.LoadThumb();
            }
            Items.CollectionChanged += (_, _) => Persist();

            messages = new MessageWindow();
            clipboard = new ClipboardWatcher(messages);
            clipboard.ImageCopied += OnClipboardImage;
            clipboard.FilesCopied += OnClipboardFiles;
            hotKey = new HotKey(messages.Handle);
            messages.Message += (msg, _) => { if (msg == Native.WM_HOTKEY) line?.ToggleFromHotKey(); };

            line = new LineWindow();
            tray = new Tray(this);

            ApplySettings();
            if (hotKey != null && !hotKey.Register(Settings.HotKey))
                tray.Balloon("Shortcut unavailable", $"{Settings.HotKey} is already used by another app. Pick another one in Settings.");

            if (!Settings.Welcomed)
            {
                Settings.Welcomed = true;
                Settings.Save();
                tray.Balloon("Ampaian is ready",
                    $"Take a screenshot (Win+Shift+S) or copy an image and it will hang on the line at the top of your screen. Press {HotKeyText} to show the line.");
                ShowSettings();
            }
            else if (e.Args.Any(a => a.Equals("--settings", StringComparison.OrdinalIgnoreCase)))
            {
                ShowSettings();
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            Persist();
            foreach (var w in watchers) w.Dispose();
            clipboard?.Dispose();
            hotKey?.Dispose();
            messages?.Dispose();
            tray?.Dispose();
            singleInstance?.Dispose();
            showSignal?.Dispose();
            base.OnExit(e);
        }

        // ---------- Settings ----------

        public void ShowSettings()
        {
            if (settingsWindow == null)
            {
                settingsWindow = new SettingsWindow();
                settingsWindow.Closed += (_, _) => settingsWindow = null;
                settingsWindow.Show();
            }
            if (settingsWindow.WindowState == WindowState.Minimized) settingsWindow.WindowState = WindowState.Normal;
            settingsWindow.Activate();
        }

        /// <summary>Registers a new global shortcut. Returns false (and keeps the old one) if it is taken.</summary>
        public bool TrySetHotKey(string spec)
        {
            if (hotKey == null) return false;
            if (!hotKey.Register(spec))
            {
                hotKey.Register(Settings.HotKey);
                return false;
            }
            Settings.HotKey = spec;
            Settings.Save();
            return true;
        }

        public string? UninstallerPath
        {
            get
            {
                var dir = Path.GetDirectoryName(Environment.ProcessPath ?? "");
                if (string.IsNullOrEmpty(dir)) return null;
                var p = Path.Combine(dir, "Uninstall Ampaian.exe");
                return File.Exists(p) ? p : null;
            }
        }

        public void ApplySettings()
        {
            if (clipboard != null) clipboard.Enabled = Settings.HangCopiedImages;
            try { Directory.CreateDirectory(Settings.ImagesDir); }
            catch (Exception ex) { Log.Write("Cannot create image folder", ex); }
            RebuildWatchers();
            line?.ApplySize();
            Settings.Save();
        }

        void RebuildWatchers()
        {
            foreach (var w in watchers) w.Dispose();
            watchers.Clear();

            if (Settings.WatchScreenshots)
            {
                try
                {
                    Directory.CreateDirectory(ScreenshotsFolder);
                    Add(new FolderWatcher(ScreenshotsFolder, true));
                }
                catch (Exception ex) { Log.Write("Cannot watch Screenshots folder", ex); }
            }
            foreach (var f in Settings.ExtraFolders.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (Settings.WatchScreenshots && string.Equals(f, ScreenshotsFolder, StringComparison.OrdinalIgnoreCase)) continue;
                try { if (Directory.Exists(f)) Add(new FolderWatcher(f, false)); }
                catch (Exception ex) { Log.Write($"Cannot watch {f}", ex); }
            }

            void Add(FolderWatcher w)
            {
                w.Arrived += OnFileArrived;
                watchers.Add(w);
            }
        }

        public void SetStartAtLogin(bool on)
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                if (on) key.SetValue("Ampaian", $"\"{Environment.ProcessPath}\"");
                else key.DeleteValue("Ampaian", false);
            }
            catch (Exception ex)
            {
                Log.Write("Failed to change startup", ex);
                tray?.Balloon("Ampaian", "Could not change the login setting.");
            }
        }

        public bool StartsAtLogin
        {
            get
            {
                try
                {
                    using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                    return key?.GetValue("Ampaian") != null;
                }
                catch { return false; }
            }
        }

        // ---------- Incoming images ----------

        void OnFileArrived(string path, FolderWatcher w)
        {
            Task.Run(() =>
            {
                if (!ImageUtil.WaitReady(path)) return;
                var final = path;
                if (w.IsScreenshots && Settings.MoveScreenshotsIn)
                {
                    try
                    {
                        Directory.CreateDirectory(Settings.ImagesDir);
                        final = ImageUtil.UniquePath(Settings.ImagesDir, Path.GetFileNameWithoutExtension(path), Path.GetExtension(path));
                        File.Move(path, final);
                    }
                    catch (Exception ex) { Log.Write("Failed to move screenshot", ex); final = path; }
                }
                var dim = ImageUtil.Dimensions(final);
                if (dim == null) return;
                Dispatcher.BeginInvoke(() => Hang(final, HangSource.Folder, dim.Value.W, dim.Value.H));
            });
        }

        void OnClipboardImage(BitmapSource img)
        {
            int w = img.PixelWidth, h = img.PixelHeight;
            PruneRecent();
            // Snipping Tool and Win+PrtScn save a file AND copy to the clipboard: avoid hanging it twice.
            if (recent.Any(r => r.Src == HangSource.Folder && r.W == w && r.H == h))
            {
                Log.Write("Clipboard image matches a screenshot just hung, skipped");
                return;
            }
            try
            {
                // Saved right here on the UI thread: simple and reliable (a few ms for a screenshot).
                Directory.CreateDirectory(Settings.ImagesDir);
                var path = ImageUtil.UniquePath(Settings.ImagesDir, $"Copied {DateTime.Now:yyyy-MM-dd} at {DateTime.Now:HH.mm.ss}", ".png");
                ImageUtil.SavePng(img, path);
                Log.Write($"Saved copied image: {path}");
                Hang(path, HangSource.Clipboard, w, h);
            }
            catch (Exception ex)
            {
                Log.Write("Failed to save clipboard image", ex);
                tray?.Balloon("Couldn't save the copied image", ex.Message);
            }
        }

        void OnClipboardFiles(string[] files)
        {
            foreach (var f in files)
            {
                var dim = ImageUtil.Dimensions(f);
                if (dim == null) { Log.Write($"Not a readable image: {f}"); continue; }
                Hang(f, HangSource.File, dim.Value.W, dim.Value.H);
            }
        }

        void PruneRecent()
        {
            var now = DateTime.Now;
            recent.RemoveAll(r => now - r.At > TimeSpan.FromSeconds(6));
        }

        void Hang(string path, HangSource src, int w, int h)
        {
            PruneRecent();
            if (Items.Any(i => ImageUtil.SamePath(i.Path, path)))
            {
                if (Settings.ShowOnNew) line?.Reveal(TimeSpan.FromSeconds(2.5));
                return;
            }

            if (src == HangSource.Folder)
            {
                // If the clipboard copy is already hanging, swap it for the real file.
                var twin = recent.FirstOrDefault(r => r.Src == HangSource.Clipboard && r.W == w && r.H == h);
                if (twin != null)
                {
                    var old = Items.FirstOrDefault(i => ImageUtil.SamePath(i.Path, twin.Path));
                    if (old != null) Items.Remove(old);
                    TryDelete(twin.Path);
                    recent.Remove(twin);
                }
            }
            else if (recent.Any(r => r.Src == HangSource.Folder && r.W == w && r.H == h))
            {
                TryDelete(path);
                return;
            }

            recent.Add(new Recent(path, src, w, h, DateTime.Now));
            var item = new LineItem(path) { IsNew = true };
            Items.Insert(0, item);
            item.LoadThumb();
            TrimLine();
            PlaySound(SoundKind.Capture);
            if (Settings.ShowOnNew) line?.Reveal(TimeSpan.FromSeconds(3.5));
        }

        void TrimLine()
        {
            while (Items.Count > Math.Max(1, Settings.MaxItems))
            {
                var last = Items.LastOrDefault(i => !i.Pinned);
                if (last == null) break;
                Items.Remove(last);
            }
        }

        // ---------- Actions ----------

        public void Persist()
        {
            Settings.Items = Items.Select(i => new SavedItem { Path = i.Path, Pinned = i.Pinned }).ToList();
            Settings.Save();
        }

        public void TogglePin(LineItem item)
        {
            item.Pinned = !item.Pinned;
            Persist();
        }

        public void TakeDown(LineItem item) => Items.Remove(item);

        public void TakeDownWhere(Func<LineItem, int, bool> pred)
        {
            var list = Items.Select((it, idx) => (it, idx)).Where(p => !p.it.Pinned && pred(p.it, p.idx)).Select(p => p.it).ToList();
            foreach (var it in list) Items.Remove(it);
        }

        public void TakeDownLeft(LineItem item) { int i = Items.IndexOf(item); TakeDownWhere((_, idx) => idx < i); }
        public void TakeDownRight(LineItem item) { int i = Items.IndexOf(item); TakeDownWhere((_, idx) => idx > i); }
        public void TakeDownAll() => TakeDownWhere((_, _) => true);

        /// <summary>The ✕ button: Recycle Bin for files in the image/Screenshots folders, otherwise just take it down.</summary>
        public void Discard(LineItem item)
        {
            Items.Remove(item);
            if (ImageUtil.IsInside(item.Path, Settings.ImagesDir) || ImageUtil.IsInside(item.Path, ScreenshotsFolder))
            {
                Native.Recycle(item.Path);
                PlaySound(SoundKind.Toss);
            }
        }

        public void Recycle(LineItem item)
        {
            Items.Remove(item);
            Native.Recycle(item.Path);
            PlaySound(SoundKind.Toss);
        }

        public void Open(LineItem item) => Shell(item.Path);

        public void ShowInExplorer(LineItem item)
        {
            try { Process.Start("explorer.exe", $"/select,\"{item.Path}\""); }
            catch (Exception ex) { Log.Write("Explorer failed", ex); }
        }

        public void Copy(LineItem item)
        {
            try
            {
                var data = new DataObject();
                data.SetFileDropList(new System.Collections.Specialized.StringCollection { item.Path });
                var img = ImageUtil.LoadFull(item.Path);
                if (img != null)
                {
                    data.SetImage(img);
                    var ms = new MemoryStream();
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(img));
                    enc.Save(ms);
                    ms.Position = 0;
                    data.SetData("PNG", ms);
                }
                clipboard?.IgnoreOwnCopy();
                Clipboard.SetDataObject(data, true);
            }
            catch (Exception ex) { Log.Write("Copy failed", ex); }
        }

        public void SaveToDesktop(LineItem item)
        {
            try
            {
                var desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                var dest = ImageUtil.UniquePath(desk, Path.GetFileNameWithoutExtension(item.Path), Path.GetExtension(item.Path));
                File.Copy(item.Path, dest);
            }
            catch (Exception ex) { Log.Write("Save to Desktop failed", ex); }
        }

        public void ForgetIfMissing(LineItem item)
        {
            if (!File.Exists(item.Path)) Items.Remove(item);
        }

        public void ToggleLine() => line?.ToggleFromHotKey();

        public void Shell(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Write($"Failed to open {target}", ex); }
        }

        static readonly Dictionary<SoundKind, SoundPlayer> Players = new();
        readonly Dictionary<SoundKind, System.Windows.Media.MediaPlayer> customPlayers = new();

        public string? CustomSound(SoundKind kind) =>
            Settings.CustomSounds.TryGetValue(kind.ToString(), out var p) && File.Exists(p) ? p : null;

        /// <summary>Plays a sound: the user's own file if they chose one, otherwise the built-in one.</summary>
        public void PlaySound(SoundKind kind, bool preview = false)
        {
            if (!preview && !Settings.Sounds) return;
            try
            {
                var custom = CustomSound(kind);
                if (custom != null)
                {
                    if (!customPlayers.TryGetValue(kind, out var mp))
                        customPlayers[kind] = mp = new System.Windows.Media.MediaPlayer();
                    mp.Open(new Uri(custom));
                    mp.Volume = 1;
                    mp.Play();
                    return;
                }
                if (!Players.TryGetValue(kind, out var player))
                {
                    var res = GetResourceStream(new Uri($"pack://application:,,,/Assets/sounds/{kind.ToString().ToLowerInvariant()}.wav"));
                    if (res == null) return;
                    var ms = new MemoryStream();
                    using (res.Stream) res.Stream.CopyTo(ms);
                    ms.Position = 0;
                    player = new SoundPlayer(ms);
                    player.Load();
                    Players[kind] = player;
                }
                player.Play();
            }
            catch (Exception ex) { Log.Write($"Sound {kind} failed", ex); }
        }

        static void TryDelete(string path)
        {
            try { if (ImageUtil.IsInside(path, Settings.ImagesDir)) File.Delete(path); } catch { }
        }
    }
}
