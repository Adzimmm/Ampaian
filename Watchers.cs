using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Ampaian
{
    /// <summary>Watches one folder; raises Arrived (on a background thread) for each new image.</summary>
    sealed class FolderWatcher : IDisposable
    {
        static readonly ConcurrentDictionary<string, DateTime> Seen = new(StringComparer.OrdinalIgnoreCase);

        public string Folder { get; }
        public bool IsScreenshots { get; }
        readonly FileSystemWatcher fsw;
        public event Action<string, FolderWatcher>? Arrived;

        public FolderWatcher(string folder, bool isScreenshots)
        {
            Folder = folder;
            IsScreenshots = isScreenshots;
            fsw = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
                InternalBufferSize = 64 * 1024
            };
            fsw.Created += (_, e) => Handle(e.FullPath);
            fsw.Renamed += (_, e) => Handle(e.FullPath);
            fsw.Error += (_, e) => Log.Write($"FileSystemWatcher error: {folder}", e.GetException());
            fsw.EnableRaisingEvents = true;
        }

        void Handle(string path)
        {
            if (!ImageUtil.IsImage(path)) return;
            var now = DateTime.Now;
            if (Seen.TryGetValue(path, out var t) && now - t < TimeSpan.FromSeconds(10)) return;
            Seen[path] = now;
            Arrived?.Invoke(path, this);
        }

        public void Dispose()
        {
            fsw.EnableRaisingEvents = false;
            fsw.Dispose();
        }
    }

    /// <summary>Listens for clipboard changes and raises ImageCopied (on the UI thread) for images.</summary>
    sealed class ClipboardWatcher : IDisposable
    {
        readonly MessageWindow window;
        readonly DispatcherTimer debounce;
        readonly DispatcherTimer poll;
        bool listening;
        bool enabled;
        uint lastSeq;
        DateTime ignoreUntil = DateTime.MinValue;

        public event Action<BitmapSource>? ImageCopied;
        public event Action<string[]>? FilesCopied;
        /// <summary>Copied text (or a link, when WantLinks is on and the text is one address).</summary>
        public event Action<string>? TextCopied;

        public bool WantImages { get; set; } = true;
        public bool WantText { get; set; }
        public bool WantLinks { get; set; }

        public ClipboardWatcher(MessageWindow window)
        {
            this.window = window;
            debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            debounce.Tick += (_, _) => { debounce.Stop(); Read(); };
            window.Message += (msg, _) =>
            {
                if (msg != Native.WM_CLIPBOARDUPDATE || !enabled) return;
                debounce.Stop();
                debounce.Start();
            };
            // Safety net: if the clipboard notification never arrives, notice the change anyway.
            poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            poll.Tick += (_, _) =>
            {
                if (enabled && !debounce.IsEnabled && Native.GetClipboardSequenceNumber() != lastSeq) Read();
            };
            lastSeq = Native.GetClipboardSequenceNumber();
        }

        public bool Enabled
        {
            get => enabled;
            set
            {
                if (value == enabled) return;
                enabled = value;
                if (value)
                {
                    lastSeq = Native.GetClipboardSequenceNumber();
                    listening = Native.AddClipboardFormatListener(window.Handle);
                    if (!listening) Log.Write($"AddClipboardFormatListener failed ({System.Runtime.InteropServices.Marshal.GetLastWin32Error()}), using polling");
                    poll.Start();
                }
                else
                {
                    if (listening) Native.RemoveClipboardFormatListener(window.Handle);
                    listening = false;
                    poll.Stop();
                }
            }
        }

        /// <summary>Call before Ampaian writes to the clipboard itself, so the image doesn't hang again.</summary>
        public void IgnoreOwnCopy() => ignoreUntil = DateTime.Now.AddMilliseconds(800);

        void Read()
        {
            uint seq = Native.GetClipboardSequenceNumber();
            if (seq == lastSeq) return;
            lastSeq = seq;
            if (DateTime.Now < ignoreUntil) return;
            IDataObject? data = null;
            for (int i = 0; i < 5 && data == null; i++)
            {
                try { data = Clipboard.GetDataObject(); }
                catch (COMException) { System.Threading.Thread.Sleep(60); }
                catch (ExternalException) { System.Threading.Thread.Sleep(60); }
            }
            if (data == null) { Log.Write("Clipboard: could not open (busy)"); return; }

            string[] formats;
            try { formats = data.GetFormats(false); }
            catch (Exception ex) { Log.Write("Clipboard: could not list formats", ex); return; }
            bool Has(string f) => Array.Exists(formats, x => string.Equals(x, f, StringComparison.OrdinalIgnoreCase));
            Log.Write("Clipboard changed: " + string.Join(", ", formats));

            try
            {
                // Respect apps that ask clipboard monitors to look away (password managers).
                if (Has("ExcludeClipboardContentFromMonitorProcessing")) { Log.Write("Clipboard: excluded by the app"); return; }
                if (Has("CanIncludeInClipboardHistory") &&
                    SafeGet(data, "CanIncludeInClipboardHistory") is MemoryStream flag &&
                    flag.Length >= 4 && BitConverter.ToInt32(flag.ToArray(), 0) == 0) { Log.Write("Clipboard: private content, skipped"); return; }

                bool hasImage = Has("PNG") || Has("image/png") || Has(DataFormats.Dib) || Has("Format17") ||
                                Has(DataFormats.Bitmap) || Has("System.Drawing.Bitmap");
                if (!hasImage)
                {
                    try { hasImage = Clipboard.ContainsImage(); } catch { }
                }

                if (hasImage && WantImages)
                {
                    var img = ReadImage(data, Has);
                    if (img != null)
                    {
                        Log.Write($"Clipboard: image {img.PixelWidth}x{img.PixelHeight}");
                        ImageCopied?.Invoke(img);
                        return;
                    }
                    Log.Write("Clipboard: image formats present but none could be decoded");
                }

                // Image files copied in File Explorer: hang the files themselves.
                if (WantImages && Has(DataFormats.FileDrop) && SafeGet(data, DataFormats.FileDrop) is string[] files)
                {
                    var images = Array.FindAll(files, f => ImageUtil.IsImage(f) && File.Exists(f));
                    if (images.Length > 0)
                    {
                        if (images.Length > 10) Array.Resize(ref images, 10);
                        Log.Write($"Clipboard: {images.Length} image file(s)");
                        FilesCopied?.Invoke(images);
                    }
                    return;
                }

                // Text and links. Files copied in Explorer also carry their names as text: ignored above.
                if ((WantText || WantLinks) && !Has(DataFormats.FileDrop) && (Has(DataFormats.UnicodeText) || Has(DataFormats.Text)) &&
                    SafeGet(data, DataFormats.UnicodeText) is string text && !string.IsNullOrWhiteSpace(text))
                {
                    bool isLink = Notes.AsLink(text) != null;
                    if (isLink ? WantLinks : WantText)
                    {
                        Log.Write(isLink ? "Clipboard: link" : $"Clipboard: text, {text.Length} characters");
                        TextCopied?.Invoke(text);
                    }
                }
            }
            catch (Exception ex) { Log.Write("Failed to read clipboard", ex); }
        }

        static object? SafeGet(IDataObject data, string format)
        {
            try { return data.GetData(format); }
            catch (Exception ex) { Log.Write($"Clipboard: GetData({format}) failed: {ex.Message}"); return null; }
        }

        /// <summary>
        /// Copies the pixels into a plain Bgra32 bitmap that no longer depends on the clipboard,
        /// and fixes images whose alpha channel is all zero (common with DIBs).
        /// </summary>
        static BitmapSource Detach(BitmapSource src)
        {
            var conv = new FormatConvertedBitmap(src, System.Windows.Media.PixelFormats.Bgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight, stride = w * 4;
            var px = new byte[stride * h];
            conv.CopyPixels(px, stride, 0);
            bool anyAlpha = false;
            for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) { anyAlpha = true; break; }
            if (!anyAlpha) for (int i = 3; i < px.Length; i += 4) px[i] = 255;
            var b = BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, px, stride);
            b.Freeze();
            return b;
        }

        static BitmapSource? ReadImage(IDataObject data, Func<string, bool> has)
        {
            var img = ReadImageRaw(data, has);
            if (img == null || img.PixelWidth == 0 || img.PixelHeight == 0) return null;
            try { return Detach(img); }
            catch (Exception ex) { Log.Write("Clipboard: could not copy pixels", ex); return null; }
        }

        static BitmapSource? ReadImageRaw(IDataObject data, Func<string, bool> has)
        {
            // 1) PNG (keeps transparency)
            try
            {
                var pngFormat = has("PNG") ? "PNG" : has("image/png") ? "image/png" : null;
                if (pngFormat != null && SafeGet(data, pngFormat) is Stream png)
                {
                    using var ms = new MemoryStream();
                    png.CopyTo(ms);
                    ms.Position = 0;
                    var dec = new PngBitmapDecoder(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    var f = dec.Frames[0];
                    f.Freeze();
                    return f;
                }
            }
            catch (Exception ex) { Log.Write("Clipboard: PNG decode failed: " + ex.Message); }

            // 2) DIB: build a BMP header ourselves (avoids the Clipboard.GetImage alpha bug)
            try
            {
                if (has(DataFormats.Dib) && SafeGet(data, DataFormats.Dib) is MemoryStream dibStream)
                {
                    var dib = dibStream.ToArray();
                    int headerSize = BitConverter.ToInt32(dib, 0);
                    int bitCount = BitConverter.ToInt16(dib, 14);
                    int compression = BitConverter.ToInt32(dib, 16);
                    int clrUsed = BitConverter.ToInt32(dib, 32);
                    int masks = headerSize == 40 && compression == 3 ? 12 : 0;
                    int palette = bitCount <= 8 ? (clrUsed == 0 ? 1 << bitCount : clrUsed) * 4 : clrUsed * 4;
                    int offset = 14 + headerSize + masks + palette;

                    using var ms = new MemoryStream();
                    using (var w = new BinaryWriter(ms, System.Text.Encoding.ASCII, true))
                    {
                        w.Write((byte)'B'); w.Write((byte)'M');
                        w.Write(14 + dib.Length);
                        w.Write(0);
                        w.Write(offset);
                        w.Write(dib);
                    }
                    ms.Position = 0;
                    var dec = new BmpBitmapDecoder(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    var f = dec.Frames[0];
                    f.Freeze();
                    return f;
                }
            }
            catch (Exception ex) { Log.Write("Clipboard: DIB decode failed: " + ex.Message); }

            // 3) The plain way
            try
            {
                if (Clipboard.ContainsImage())
                {
                    var img = Clipboard.GetImage();
                    if (img != null && img.CanFreeze) img.Freeze();
                    return img;
                }
            }
            catch (Exception ex) { Log.Write("Clipboard: GetImage failed: " + ex.Message); }
            return null;
        }

        public void Dispose() => Enabled = false;
    }
}
