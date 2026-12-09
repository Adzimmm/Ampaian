using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Ampaian
{
    /// <summary>One image hanging on the line.</summary>
    public sealed class LineItem : INotifyPropertyChanged
    {
        static readonly Random Rng = new();

        /// <summary>Card height in DIPs, set by the line window from the Size setting.</summary>
        public static double ThumbHeight { get; set; } = 100;

        public LineItem(string path)
        {
            Path = path;
            Tilt = Rng.NextDouble() * 4 - 2;
        }

        public string Path { get; }
        public string FileName => System.IO.Path.GetFileName(Path);
        public double Tilt { get; }
        public bool IsNew { get; set; }

        bool pinned;
        public bool Pinned
        {
            get => pinned;
            set { if (pinned == value) return; pinned = value; Raise(); }
        }

        BitmapSource? thumb;
        public BitmapSource? Thumb
        {
            get => thumb;
            private set { thumb = value; Raise(); RefreshSize(); }
        }

        double Aspect => thumb != null && thumb.PixelHeight > 0 ? (double)thumb.PixelWidth / thumb.PixelHeight : 1.5;

        public double DisplayHeight => ThumbHeight;
        public double DisplayWidth => Math.Clamp(ThumbHeight * Aspect, ThumbHeight * 0.55, ThumbHeight * 2.2);

        public void RefreshSize()
        {
            Raise(nameof(DisplayWidth));
            Raise(nameof(DisplayHeight));
        }

        public void LoadThumb()
        {
            var p = Path;
            Task.Run(() => ImageUtil.LoadThumb(p, 320)).ContinueWith(t =>
            {
                var img = t.Result;
                if (img != null) Application.Current?.Dispatcher.BeginInvoke(() => Thumb = img);
            });
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
