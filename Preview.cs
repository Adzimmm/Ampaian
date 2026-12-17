using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Ampaian
{
    /// <summary>
    /// A large look at one card (Space, or Quick Look in the menu): the image fitted to the screen,
    /// with Actual Size to see it pixel for pixel; a note's full text; a link's address.
    /// Space, Esc or a click outside closes it.
    /// </summary>
    static class Preview
    {
        static Window? current;
        public static bool IsOpen => current != null;
        /// <summary>Raised after the preview closes, so the line can take the keyboard back.</summary>
        public static event Action? Closed;

        public static void Show(LineItem item)
        {
            current?.Close();
            var app = App.Instance;
            var wa = SystemParameters.WorkArea;
            double maxW = wa.Width * 0.82, maxH = wa.Height * 0.82 - 56;

            var w = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Topmost = true,
                ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Title = item.FileName
            };

            var card = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromArgb(0xF7, 0x18, 0x18, 0x1C)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(24),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 8, Direction = 270, Opacity = 0.55 }
            };
            var root = new DockPanel();
            card.Child = root;

            // Title bar
            var bar = new DockPanel { Margin = new Thickness(14, 10, 10, 8), LastChildFill = true };
            DockPanel.SetDock(bar, Dock.Top);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(buttons, Dock.Right);
            bar.Children.Add(buttons);
            bar.Children.Add(new TextBlock
            {
                Text = item.Kind == ItemKind.Link && item.Url != null ? Notes.Host(item.Url) : item.FileName,
                Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 12, 0)
            });
            root.Children.Add(bar);

            Button Btn(string text, Action onClick)
            {
                var b = new Button { Content = text, Margin = new Thickness(6, 0, 0, 0) };
                if (Application.Current.TryFindResource("Btn") is Style st) b.Style = st;
                b.Click += (_, _) => onClick();
                buttons.Children.Add(b);
                return b;
            }

            FrameworkElement body;
            if (item.Kind == ItemKind.Image)
            {
                var src = ImageUtil.LoadFull(item.Path);
                if (src == null) { app.ForgetIfMissing(item); return; }
                double scale = Math.Min(1, Math.Min(maxW / src.Width, maxH / src.Height));
                var img = new Image { Source = src, Stretch = Stretch.Uniform, Width = src.Width * scale, Height = src.Height * scale };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                var scroller = new ScrollViewer
                {
                    Content = img,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    MaxWidth = maxW, MaxHeight = maxH
                };
                bool actual = false;
                if (scale < 1)
                {
                    Button? sizeBtn = null;
                    sizeBtn = Btn("Actual Size", () =>
                    {
                        actual = !actual;
                        img.Width = actual ? src.PixelWidth / DpiScale(w) : src.Width * scale;
                        img.Height = actual ? src.PixelHeight / DpiScale(w) : src.Height * scale;
                        scroller.Width = actual ? maxW : double.NaN;
                        scroller.Height = actual ? maxH : double.NaN;
                        sizeBtn!.Content = actual ? "Fit to Screen" : "Actual Size";
                        w.Dispatcher.BeginInvoke(() => Center(w));
                    });
                }
                body = scroller;
                Btn("Open", () => { app.Open(item); w.Close(); });
            }
            else if (item.Kind == ItemKind.Text)
            {
                body = new TextBox
                {
                    Text = item.NoteText,
                    IsReadOnly = true,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xFB, 0xEE)),
                    Foreground = new SolidColorBrush(Color.FromRgb(0x2B, 0x2A, 0x33)),
                    BorderThickness = new Thickness(0),
                    FontSize = 14,
                    Padding = new Thickness(16),
                    Width = Math.Min(640, maxW),
                    MaxHeight = Math.Min(560, maxH)
                };
                Btn("Copy", () => app.Copy(item));
            }
            else
            {
                var url = item.Url?.AbsoluteUri ?? "";
                body = new StackPanel
                {
                    Width = Math.Min(560, maxW),
                    Children =
                    {
                        new Image { Source = item.Thumb, Height = 170, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 0, 12) },
                        new TextBox
                        {
                            Text = url, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                            Background = Brushes.Transparent, Foreground = new SolidColorBrush(Color.FromArgb(0xD0, 0xFF, 0xFF, 0xFF)),
                            BorderThickness = new Thickness(0), FontSize = 13
                        }
                    }
                };
                body.Margin = new Thickness(16, 0, 16, 16);
                Btn("Copy", () => app.Copy(item));
                Btn("Open Link", () => { app.Open(item); w.Close(); });
            }
            if (item.Kind != ItemKind.Link) body.Margin = new Thickness(10, 0, 10, 10);
            Btn("Close", () => w.Close());
            root.Children.Add(body);

            w.Content = card;
            w.KeyDown += (_, e) =>
            {
                if (e.Key is Key.Escape or Key.Space && !(e.OriginalSource is TextBox { IsKeyboardFocused: true } && e.Key == Key.Space))
                {
                    w.Close();
                    e.Handled = true;
                }
            };
            w.Deactivated += (_, _) => { if (current == w) w.Close(); };
            w.Closed += (_, _) => { if (current == w) { current = null; Closed?.Invoke(); } };
            w.Loaded += (_, _) =>
            {
                Center(w);
                card.Opacity = 0;
                card.RenderTransformOrigin = new Point(0.5, 0.5);
                var sc = new ScaleTransform(0.94, 0.94);
                card.RenderTransform = sc;
                var d = TimeSpan.FromMilliseconds(160);
                card.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, d));
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, d) { EasingFunction = ease });
                sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, d) { EasingFunction = ease });
            };
            current = w;
            w.Show();
            w.Activate();
        }

        static double DpiScale(Visual v) => VisualTreeHelper.GetDpi(v).DpiScaleX;

        static void Center(Window w)
        {
            var wa = SystemParameters.WorkArea;
            w.Left = wa.Left + (wa.Width - w.ActualWidth) / 2;
            w.Top = wa.Top + (wa.Height - w.ActualHeight) / 2;
        }
    }
}
