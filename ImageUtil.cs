using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media.Imaging;

namespace Ampaian
{
    static class ImageUtil
    {
        static readonly string[] Exts = { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".heic" };

        public static bool IsImage(string path)
        {
            var name = Path.GetFileName(path);
            if (name.StartsWith("~") || name.StartsWith(".")) return false;
            return Exts.Contains(Path.GetExtension(path).ToLowerInvariant());
        }

        public static FileStream Open(string path) =>
            new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        public static (int W, int H)? Dimensions(string path)
        {
            try
            {
                using var fs = Open(path);
                var frame = BitmapFrame.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile,
                    BitmapCacheOption.None);
                return (frame.PixelWidth, frame.PixelHeight);
            }
            catch { return null; }
        }

        public static BitmapSource? LoadThumb(string path, int maxHeight)
        {
            try
            {
                int h = Dimensions(path)?.H ?? int.MaxValue;
                using var fs = Open(path);
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (h > maxHeight) bi.DecodePixelHeight = maxHeight;
                bi.StreamSource = fs;
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        public static BitmapSource? LoadFull(string path)
        {
            try
            {
                using var fs = Open(path);
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.StreamSource = fs;
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        public static void SavePng(BitmapSource bmp, string path)
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            var tmp = path + ".part";
            using (var fs = File.Create(tmp)) enc.Save(fs);
            File.Move(tmp, path, true);
        }

        public static string UniquePath(string dir, string baseName, string ext)
        {
            var p = Path.Combine(dir, baseName + ext);
            int i = 2;
            while (File.Exists(p)) p = Path.Combine(dir, $"{baseName} ({i++}){ext}");
            return p;
        }

        /// <summary>Tunggu sampai app lain habis tulis fail.</summary>
        public static bool WaitReady(string path, int tries = 40)
        {
            for (int i = 0; i < tries; i++)
            {
                try
                {
                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    if (fs.Length > 0) return true;
                }
                catch (FileNotFoundException) { return false; }
                catch (DirectoryNotFoundException) { return false; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                Thread.Sleep(150);
            }
            return false;
        }

        public static bool SamePath(string a, string b) =>
            string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

        public static bool IsInside(string path, string folder)
        {
            try
            {
                var dir = Path.GetFullPath(Path.GetDirectoryName(path) ?? "").TrimEnd('\\');
                return string.Equals(dir, Path.GetFullPath(folder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
    }
}
