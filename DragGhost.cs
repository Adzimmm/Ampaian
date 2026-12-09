using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Ampaian
{
    /// <summary>
    /// A click-through floating card that follows the pointer while an item is dragged off the line.
    /// </summary>
    sealed class DragGhost : Window
    {
        const double Pad = 40;
        readonly Border card;
        readonly ScaleTransform scale = new(0.9, 0.9);
        readonly RotateTransform rot = new(-3);
        readonly double cw, ch;
        double lastX = double.NaN;

        public DragGhost(BitmapSource? img, double w, double h)
        {
            cw = w;
            ch = h;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            IsHitTestVisible = false;
            ResizeMode = ResizeMode.NoResize;
            Width = w + Pad * 2;
            Height = h + Pad * 2;

            card = new Border
            {
                Width = w,
                Height = h,
                CornerRadius = new CornerRadius(10),
                Background = img != null ? new ImageBrush(img) { Stretch = Stretch.UniformToFill } : new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2E)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x73, 0, 0, 0)),
                BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 10, Direction = 270, Opacity = 0.45 },
                RenderTransformOrigin = new Point(0.5, 0.1),
                RenderTransform = new TransformGroup { Children = { scale, rot } },
                Opacity = 0.95
            };
            Content = new Grid { Children = { card } };

            SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                const long WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
                long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
                ex |= WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
                Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
            };
        }

        /// <summary>Pointer sits near the top-centre of the card, like holding it by the peg.</summary>
        public void Follow(double x, double y)
        {
            Left = x - Width / 2;
            Top = y - Pad - 12;
            // Lean into the direction of travel, and settle back when still.
            double vx = double.IsNaN(lastX) ? 0 : x - lastX;
            lastX = x;
            double target = Math.Clamp(-3 + vx * 0.9, -16, 12);
            rot.Angle += (target - rot.Angle) * 0.25;
        }

        public void Start(double x, double y)
        {
            Follow(x, y);
            Show();
            var pop = new DoubleAnimation(0.8, 1.04, TimeSpan.FromMilliseconds(260)) { EasingFunction = new BackEase { Amplitude = 0.6, EasingMode = EasingMode.EaseOut } };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
        }

        /// <summary>Dropped somewhere: shrink into the target and fade.</summary>
        public void Deliver()
        {
            var t = TimeSpan.FromMilliseconds(220);
            var shrink = new DoubleAnimation(0.25, t) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, shrink);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, shrink);
            var fade = new DoubleAnimation(0, t);
            fade.Completed += (_, _) => Close();
            card.BeginAnimation(OpacityProperty, fade);
        }

        /// <summary>Cancelled: fly back to the line, then close.</summary>
        public void ReturnTo(double cardLeft, double cardTop, Action done)
        {
            var t = TimeSpan.FromMilliseconds(380);
            var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
            var l = new DoubleAnimation(cardLeft - Pad, t) { EasingFunction = ease };
            var tp = new DoubleAnimation(cardTop - Pad, t) { EasingFunction = ease };
            var s = new DoubleAnimation(1, t) { EasingFunction = ease };
            rot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, t) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, s);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, s);
            tp.Completed += (_, _) => { done(); Close(); };
            BeginAnimation(LeftProperty, l);
            BeginAnimation(TopProperty, tp);
        }
    }
}
