using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Ampaian
{
    /// <summary>One card hanging on the line: an image, a text note or a link.</summary>
    public sealed class LineItem : INotifyPropertyChanged
    {
        static readonly Random Rng = new();

        /// <summary>Card height in DIPs, set by the line window from the Size setting.</summary>
        public static double ThumbHeight { get; set; } = 100;

        public LineItem(string path)
        {
            Path = path;
            Tilt = Rng.NextDouble() * 4 - 2;
            Kind = Notes.KindOf(path);
            if (Kind == ItemKind.Text) NoteText = Notes.ReadText(path);
            else if (Kind == ItemKind.Link) Url = Notes.ReadLink(path);
        }

        public string Path { get; }
        public ItemKind Kind { get; }
        public bool IsNote => Kind != ItemKind.Image;
        /// <summary>What a note is when dropped or pasted: its text, or a link's address.</summary>
        public string PlainText => Kind == ItemKind.Link ? Url?.AbsoluteUri ?? "" : NoteText;
        /// <summary>The copied text, for text notes.</summary>
        public string NoteText { get; } = "";
        /// <summary>The address, for links.</summary>
        public Uri? Url { get; }
        public string FileName => System.IO.Path.GetFileName(Path);

        /// <summary>What the tooltip and the search look at.</summary>
        public string Title => Kind switch
        {
            ItemKind.Text => NoteText.Length > 140 ? NoteText[..140] + "…" : NoteText,
            ItemKind.Link => Url?.AbsoluteUri ?? FileName,
            _ => FileName
        };

        public bool Matches(string query) =>
            FileName.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            (Kind == ItemKind.Text && NoteText.Contains(query, StringComparison.CurrentCultureIgnoreCase)) ||
            (Url != null && Url.AbsoluteUri.Contains(query, StringComparison.CurrentCultureIgnoreCase));

        bool selected;
        /// <summary>Picked with Ctrl- or Shift-click.</summary>
        public bool Selected
        {
            get => selected;
            set { if (selected == value) return; selected = value; Raise(); }
        }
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
            if (IsNote)
            {
                // Drawn with WPF, so it has to happen on the UI thread.
                Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    try
                    {
                        Thumb = Kind == ItemKind.Link && Url != null ? Notes.RenderLink(Url) : Notes.RenderText(NoteText);
                    }
                    catch (Exception ex) { Log.Write("Could not draw note", ex); }
                });
                return;
            }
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
