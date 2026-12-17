using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ampaian
{
    public enum ItemKind { Image, Text, Link }

    /// <summary>
    /// Copied text and links hang as cards too. Each one is a small file in %AppData%\Ampaian\Notes
    /// (.txt for text, an Internet shortcut .url for links), so dragging one out drops a real file.
    /// </summary>
    static class Notes
    {
        public const int MaxChars = 20000;

        public static ItemKind KindOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".txt" => ItemKind.Text,
            ".url" => ItemKind.Link,
            _ => ItemKind.Image
        };

        /// <summary>A copied string is a link when it is one web address and nothing else.</summary>
        public static Uri? AsLink(string text)
        {
            var t = text.Trim();
            if (t.Length > 2048 || t.Any(char.IsWhiteSpace)) return null;
            if (!t.Contains("://") && t.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) t = "https://" + t;
            return Uri.TryCreate(t, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps)
                ? u : null;
        }

        public static string SaveText(string text)
        {
            Directory.CreateDirectory(Settings.NotesDir);
            if (text.Length > MaxChars) text = text[..MaxChars];
            var first = FirstWords(text, 6);
            var name = Safe(first.Length > 0 ? first : "Note");
            var path = ImageUtil.UniquePath(Settings.NotesDir, name, ".txt");
            File.WriteAllText(path, text, new UTF8Encoding(true));
            return path;
        }

        public static string SaveLink(Uri url)
        {
            Directory.CreateDirectory(Settings.NotesDir);
            var path = ImageUtil.UniquePath(Settings.NotesDir, Safe(Host(url)), ".url");
            File.WriteAllText(path, "[InternetShortcut]\r\nURL=" + url.AbsoluteUri + "\r\n");
            return path;
        }

        public static string ReadText(string path)
        {
            try
            {
                using var fs = ImageUtil.Open(path);
                using var r = new StreamReader(fs, Encoding.UTF8, true);
                var buf = new char[MaxChars];
                int n = r.ReadBlock(buf, 0, buf.Length);
                return new string(buf, 0, n);
            }
            catch { return ""; }
        }

        public static Uri? ReadLink(string path)
        {
            var line = ReadText(path).Split('\n').Select(l => l.Trim())
                .FirstOrDefault(l => l.StartsWith("URL=", StringComparison.OrdinalIgnoreCase));
            return line != null && Uri.TryCreate(line[4..], UriKind.Absolute, out var u) ? u : null;
        }

        public static string Host(Uri u) => u.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.Host[4..] : u.Host;

        static string FirstWords(string text, int count)
        {
            var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(count);
            var s = string.Join(" ", words);
            return s.Length > 48 ? s[..48] : s;
        }

        static string Safe(string name)
        {
            var bad = Path.GetInvalidFileNameChars();
            var s = new string(name.Select(c => bad.Contains(c) ? ' ' : c).ToArray()).Trim().TrimEnd('.');
            return s.Length == 0 ? "Note" : s;
        }

        // ---------- Card pictures ----------

        static readonly Typeface Body = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        static readonly Typeface Bold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        static readonly Typeface Icons = new(new FontFamily("Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        const double Scale = 2.0;    // render at 2x so cards stay sharp on high-DPI screens

        static FormattedText Text(string s, Typeface face, double size, Brush brush, double maxW, double maxH = 0)
        {
            var ft = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, size, brush, Scale)
            {
                MaxTextWidth = maxW,
                Trimming = TextTrimming.CharacterEllipsis
            };
            if (maxH > 0) ft.MaxTextHeight = maxH;
            return ft;
        }

        static BitmapSource Render(double w, double h, Action<DrawingContext> draw)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) draw(dc);
            var rtb = new RenderTargetBitmap((int)(w * Scale), (int)(h * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        /// <summary>A sheet of paper with the copied text on it. Must run on the UI thread.</summary>
        public static BitmapSource RenderText(string text)
        {
            const double w = 220, h = 190, pad = 16;
            var body = text.Replace("\r\n", "\n").Replace('\t', ' ').Trim();
            if (body.Length > 600) body = body[..600];
            return Render(w, h, dc =>
            {
                var paper = new LinearGradientBrush(Color.FromRgb(0xFF, 0xFB, 0xEE), Color.FromRgb(0xF6, 0xEC, 0xCF), 90);
                dc.DrawRectangle(paper, null, new Rect(0, 0, w, h));
                // Faint ruled lines, like a notepad page.
                var rule = new Pen(new SolidColorBrush(Color.FromArgb(0x26, 0x5A, 0x7A, 0xB0)), 0.8);
                for (double y = pad + 20; y < h - 6; y += 19.5) dc.DrawLine(rule, new Point(0, y), new Point(w, y));
                var ink = new SolidColorBrush(Color.FromRgb(0x2B, 0x2A, 0x33));
                var ft = Text(body.Length == 0 ? " " : body, Body, 13, ink, w - pad * 2, h - pad * 2);
                ft.LineHeight = 19.5;
                dc.DrawText(ft, new Point(pad, pad + 2));
            });
        }

        /// <summary>A card with the site's name and the address. Must run on the UI thread.</summary>
        public static BitmapSource RenderLink(Uri url)
        {
            const double w = 260, h = 150, pad = 16;
            var host = Host(url);
            var rest = Uri.UnescapeDataString(url.PathAndQuery + url.Fragment).TrimEnd('/');
            return Render(w, h, dc =>
            {
                var bg = new LinearGradientBrush(Color.FromRgb(0x26, 0x24, 0x3A), Color.FromRgb(0x16, 0x16, 0x1E), 90);
                dc.DrawRectangle(bg, null, new Rect(0, 0, w, h));
                // Site badge: a coloured disc with the site's first letter.
                var hue = host.Aggregate(7, (acc, ch) => (acc * 31 + ch) & 0x7FFFFFFF) % 360;   // stable per site
                var badge = new SolidColorBrush(FromHsl(hue, 0.62, 0.58));
                dc.DrawEllipse(badge, null, new Point(pad + 16, pad + 16), 16, 16);
                var letter = Text(host.Length > 0 ? char.ToUpperInvariant(host[0]).ToString() : "?", Bold, 16, Brushes.White, 40);
                dc.DrawText(letter, new Point(pad + 16 - letter.Width / 2, pad + 16 - letter.Height / 2));
                var hostText = Text(host, Bold, 15, Brushes.White, w - pad * 2 - 44, 22);
                dc.DrawText(hostText, new Point(pad + 42, pad + 6));
                var pathText = Text(rest.Length == 0 ? url.AbsoluteUri : rest, Body, 12,
                    new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)), w - pad * 2, 52);
                dc.DrawText(pathText, new Point(pad, pad + 46));
                var globe = Text("", Icons, 12, new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0xFF, 0xFF)), 20);
                dc.DrawText(globe, new Point(pad, h - pad - 13));
                var open = Text("Double-click to open", Body, 11, new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)), w - pad * 2 - 20);
                dc.DrawText(open, new Point(pad + 19, h - pad - 14));
            });
        }

        static Color FromHsl(double h, double s, double l)
        {
            double c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = l - c / 2;
            (double r, double g, double b) = h switch
            {
                < 60 => (c, x, 0d), < 120 => (x, c, 0d), < 180 => (0d, c, x),
                < 240 => (0d, x, c), < 300 => (x, 0d, c), _ => (c, 0d, x)
            };
            return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
        }
    }
}
