using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Ampaian
{
    /// <summary>
    /// The line: a sagging cord along the top edge of the screen with cards pegged to it.
    /// Everything moves with small spring simulations run on CompositionTarget.Rendering.
    /// </summary>
    public partial class LineWindow : Window
    {
        const double RopeTop = 4;      // where the cord is tied, at both screen edges
        const double PegY = 8;         // where the cord crosses an item (item coordinates)
        const double Gap = 26;         // space between cards
        const double SideMargin = 56;

        sealed class View
        {
            public required LineItem Item;
            public required ContentPresenter P;
            public readonly RotateTransform Rot = new();
            public double X = double.NaN;
            public double Drop, DropV;     // vertical bounce when hung
            public double Theta, Omega;    // pendulum swing (radians)
            public bool Lifted;            // being dragged off the line
            public bool Leaving;           // taken down: falling off
            public double FallX;
        }

        static readonly Random Rng = new();
        readonly App app = App.Instance;
        readonly DispatcherTimer timer;
        readonly Dictionary<LineItem, View> views = new();
        readonly List<View> leaving = new();

        bool shown, sticky, dragging, menuOpen, rendering;
        DateTime keepUntil = DateTime.MinValue;
        DateTime dwellStart = DateTime.MinValue;
        bool hoverArmed = true;
        DateTime emptySince = DateTime.MinValue;
        Native.POINT dwellPoint;

        // Cord physics
        double sag, sagV, scroll;
        TimeSpan lastFrame;

        Point dragStart;
        LineItem? dragItem;
        DragGhost? ghost;

        public LineWindow()
        {
            InitializeComponent();
            app.Items.CollectionChanged += (_, _) => Sync();
            SourceInitialized += (_, _) => Native.MakeToolWindow(new WindowInteropHelper(this).Handle);
            ApplySize();
            Sync();
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
            timer.Tick += Tick;
            timer.Start();
        }

        double ThumbH => app.Settings.Size switch { LineSize.Small => 72, LineSize.Large => 150, _ => 108 };
        double TargetSag => Math.Clamp(Width * 0.024, 26, 60);

        public void ApplySize()
        {
            LineItem.ThumbHeight = ThumbH;
            foreach (var i in app.Items) i.RefreshSize();
            var wa = SystemParameters.WorkArea;
            Width = wa.Width;
            Left = wa.Left;
            Top = wa.Top;
            Height = RopeTop + TargetSag + 20 + ThumbH + 70;
            EmptyHint.Margin = new Thickness(0, RopeTop + TargetSag + 14, 0, 0);
            if (!shown) Slide.Y = -Height;
        }

        // ---------- Items <-> visuals ----------

        void Sync()
        {
            var template = (DataTemplate)Resources["ItemTemplate"];
            foreach (var item in app.Items)
            {
                if (views.ContainsKey(item)) continue;
                var v = new View { Item = item, P = new ContentPresenter { Content = item, ContentTemplate = template } };
                v.P.RenderTransform = v.Rot;
                if (item.IsNew)
                {
                    item.IsNew = false;
                    v.Drop = -ThumbH - 40;          // drops onto the line from above
                    v.Theta = (Rng.NextDouble() - 0.5) * 0.6;
                    sagV += 90;                      // the cord dips under the new weight
                }
                views[item] = v;
                Stage.Children.Add(v.P);
            }
            foreach (var gone in views.Keys.Where(k => !app.Items.Contains(k)).ToList())
            {
                var v = views[gone];
                views.Remove(gone);
                if (v.Lifted) { Stage.Children.Remove(v.P); continue; }
                // Falls off the line.
                v.Leaving = true;
                v.FallX = (Rng.NextDouble() - 0.5) * 120;
                v.DropV = -120;
                v.Omega += (Rng.NextDouble() - 0.5) * 6;
                leaving.Add(v);
                sagV -= 60;                          // the cord springs up
            }
            foreach (var v in views.Values) v.Omega += (Rng.NextDouble() - 0.5) * 0.8;
            EmptyHint.Visibility = app.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            // Last card taken down while the line was opened by hover: let the cards fall, then go up.
            if (app.Items.Count == 0 && shown && !sticky)
            {
                var t = DateTime.Now.AddMilliseconds(900);
                keepUntil = t;
                emptySince = t;
            }
            if (shown) StartRendering();
        }

        IEnumerable<View> OnLine() => app.Items.Where(views.ContainsKey).Select(i => views[i]).Where(v => !v.Lifted);

        double RopeY(double x, List<View> hanging)
        {
            double w = Math.Max(1, ActualWidth);
            double t = Math.Clamp(x / w, 0, 1);
            double y = RopeTop + sag * 4 * t * (1 - t);
            // Each card pulls the cord down a little where it is pegged.
            double weight = Math.Clamp(sag / Math.Max(1, TargetSag), 0, 1.4) * 5;
            foreach (var v in hanging)
            {
                double d = (x - v.X) / 70;
                y += weight * Math.Exp(-d * d) * (1 - Math.Abs(2 * t - 1) * 0.5);
            }
            return y;
        }

        void StartRendering()
        {
            if (rendering) return;
            rendering = true;
            lastFrame = TimeSpan.Zero;
            CompositionTarget.Rendering += OnRender;
        }

        void StopRendering()
        {
            if (!rendering) return;
            rendering = false;
            CompositionTarget.Rendering -= OnRender;
        }

        void OnRender(object? sender, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime;
            if (lastFrame == TimeSpan.Zero) { lastFrame = now; return; }
            double dt = Math.Clamp((now - lastFrame).TotalSeconds, 0, 1.0 / 30);
            lastFrame = now;
            if (dt <= 0) return;

            UpdateGhost();

            // Cord: under-damped spring towards its resting sag, so it bounces.
            double ropeAcc = 150 * (TargetSag - sag) - 7 * sagV;
            sagV += ropeAcc * dt;
            sag += sagV * dt;

            var hanging = OnLine().ToList();
            double w = ActualWidth;
            double total = hanging.Sum(v => v.Item.DisplayWidth) + Gap * Math.Max(0, hanging.Count - 1);
            double maxScroll = Math.Max(0, total + SideMargin * 2 - w);
            scroll = Math.Clamp(scroll, 0, maxScroll);
            double cursor = total + SideMargin * 2 <= w ? (w - total) / 2 : SideMargin - scroll;

            foreach (var v in hanging)
            {
                double cw = v.Item.DisplayWidth;
                double target = cursor + cw / 2;
                cursor += cw + Gap;
                if (double.IsNaN(v.X)) v.X = target;
                double before = v.X;
                v.X += (target - v.X) * Math.Min(1, dt * 9);
                // Sliding along the cord makes the card swing the other way.
                v.Omega -= (v.X - before) * 0.004;
            }

            foreach (var v in views.Values) Step(v, dt, hanging, ropeAcc);

            for (int i = leaving.Count - 1; i >= 0; i--)
            {
                var v = leaving[i];
                v.DropV += 2200 * dt;
                v.Drop += v.DropV * dt;
                v.X += v.FallX * dt;
                v.Theta += v.Omega * dt;
                v.P.Opacity = Math.Max(0, v.P.Opacity - dt * 2.8);
                Place(v, RopeY(v.X, hanging));
                if (v.P.Opacity <= 0 || v.Drop > Height) { Stage.Children.Remove(v.P); leaving.RemoveAt(i); }
            }

            DrawRope(hanging);

            bool settled = Math.Abs(sagV) < 0.5 && Math.Abs(TargetSag - sag) < 0.3 && leaving.Count == 0 && ghost == null &&
                           views.Values.All(v => Math.Abs(v.Omega) < 0.002 && Math.Abs(v.Theta) < 0.002 && Math.Abs(v.Drop) < 0.3 && Math.Abs(v.DropV) < 1);
            if (settled || !shown && !IsVisible) StopRendering();
        }

        void Step(View v, double dt, List<View> hanging, double ropeAcc)
        {
            // Vertical bounce of the peg.
            v.DropV += (260 * (0 - v.Drop) - 15 * v.DropV) * dt;
            v.Drop += v.DropV * dt;
            // Pendulum: gently damped so cards swing a few times. The cord's bounce feeds the swing.
            double alpha = -36 * v.Theta - 1.9 * v.Omega - ropeAcc * 0.00018 * Math.Sign(v.X - ActualWidth / 2);
            v.Omega += alpha * dt;
            v.Theta += v.Omega * dt;
            // Under the pointer the card settles quickly and holds still, so pin and ✕ are easy to hit.
            if (v.P.IsMouseOver)
            {
                double k = Math.Exp(-14 * dt);
                v.Omega *= k;
                v.Theta *= k;
                v.Drop *= k;
                v.DropV *= k;
            }
            v.P.Opacity += ((v.Lifted ? 0 : 1) - v.P.Opacity) * Math.Min(1, dt * 18);
            if (!double.IsNaN(v.X)) Place(v, RopeY(v.X, hanging));
        }

        void Place(View v, double ropeY)
        {
            double cw = v.Item.DisplayWidth;
            double slope = (RopeY(v.X + 4, new List<View>()) - RopeY(v.X - 4, new List<View>())) / 8;
            v.Rot.CenterX = cw / 2;
            v.Rot.CenterY = PegY;
            v.Rot.Angle = Math.Atan(slope) * 180 / Math.PI * 0.7 + v.Item.Tilt + v.Theta * 180 / Math.PI;
            Canvas.SetLeft(v.P, v.X - cw / 2);
            Canvas.SetTop(v.P, ropeY - PegY + v.Drop);
        }

        void DrawRope(List<View> hanging)
        {
            double w = ActualWidth;
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(new Point(-2, RopeY(0, hanging)), false, false);
                var pts = new List<Point>();
                for (double x = 6; x < w; x += 6) pts.Add(new Point(x, RopeY(x, hanging)));
                pts.Add(new Point(w + 2, RopeY(w, hanging)));
                ctx.PolyLineTo(pts, true, true);
            }
            geo.Freeze();
            Rope.Data = geo;
            RopeShadow.Data = geo;
        }

        // ---------- Show / hide ----------

        public void Reveal(TimeSpan keep)
        {
            emptySince = DateTime.MinValue;   // something new hung: normal hover rules again
            var until = DateTime.Now + keep;
            if (until > keepUntil) keepUntil = until;
            if (shown) return;
            shown = true;
            ApplySize();
            Show();
            // The cord drops in slack and bounces; cards swing.
            sag = 0;
            sagV = 260;
            foreach (var v in views.Values) { v.Omega += (Rng.NextDouble() - 0.5) * 1.3; v.Drop = -12; }
            Slide.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(-Height * 0.6, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            StartRendering();
        }

        public void Conceal()
        {
            if (!shown) return;
            shown = false;
            sticky = false;
            sagV -= 120;
            var a = new DoubleAnimation(Slide.Y, -Height, TimeSpan.FromMilliseconds(240)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseIn, Amplitude = 0.3 } };
            a.Completed += (_, _) => { if (!shown) { Hide(); StopRendering(); } };
            Slide.BeginAnimation(TranslateTransform.YProperty, a);
        }

        public void ToggleFromHotKey()
        {
            if (shown && sticky) { Conceal(); return; }
            sticky = true;
            Reveal(TimeSpan.FromSeconds(2));
            Activate();
            Focus();
        }

        void Tick(object? sender, EventArgs e)
        {
            var now = DateTime.Now;
            bool havePos = Native.GetCursorPos(out var p);
            if (shown)
            {
                // Stay down while the pointer is anywhere over the line's area (the transparent
                // parts too), then go up shortly after it leaves.
                bool emptyNow = app.Items.Count == 0 && !sticky && emptySince != DateTime.MinValue;
                if (!emptyNow && ((havePos && PointerOverLine(p)) || IsMouseOver || dragging || menuOpen))
                {
                    var t = now.AddMilliseconds(450);
                    if (t > keepUntil) keepUntil = t;
                }
                if (!sticky && now > keepUntil) { emptySince = DateTime.MinValue; Conceal(); }
                return;
            }

            if (!havePos) return;
            var screen = System.Windows.Forms.Screen.PrimaryScreen;
            if (screen == null) return;
            var r = screen.Bounds;
            // One reveal per visit: the pointer must leave the top edge before it can trigger again.
            if (p.Y > r.Top + 60) hoverArmed = true;
            // Nothing hanging: hovering the top edge does nothing (shortcut and tray still open it).
            if (!app.Settings.ShowOnHover || !hoverArmed || app.Items.Count == 0) return;
            // Rest the pointer on the top edge of the main screen (away from the corners,
            // where maximised windows keep their window buttons).
            bool atEdge = p.Y <= r.Top + 2 && p.X >= r.Left + 80 && p.X <= r.Right - 160;
            if (!atEdge) { dwellStart = DateTime.MinValue; return; }
            if (dwellStart == DateTime.MinValue || Math.Abs(p.X - dwellPoint.X) > 40)
            {
                dwellStart = now;
                dwellPoint = p;
                return;
            }
            if (now - dwellStart >= TimeSpan.FromMilliseconds(280))
            {
                dwellStart = DateTime.MinValue;
                hoverArmed = false;
                Reveal(TimeSpan.FromSeconds(0.6));
            }
        }

        /// <summary>Is the pointer (in screen pixels) inside the line window's area?</summary>
        bool PointerOverLine(Native.POINT p)
        {
            var m = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
            var tl = m.Transform(new Point(Left, Top));
            var br = m.Transform(new Point(Left + ActualWidth, Top + ActualHeight));
            return p.X >= tl.X && p.X <= br.X && p.Y >= tl.Y && p.Y <= br.Y;
        }

        void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) Conceal();
        }

        void Window_Deactivated(object? sender, EventArgs e)
        {
            if (sticky && !dragging && !menuOpen) Conceal();
        }

        void Window_Wheel(object sender, MouseWheelEventArgs e)
        {
            scroll -= e.Delta;
            StartRendering();
            e.Handled = true;
        }

        // ---------- Item interaction ----------

        static LineItem? ItemOf(object sender) => (sender as FrameworkElement)?.DataContext as LineItem;

        void Item_MouseEnter(object sender, MouseEventArgs e)
        {
            if (ItemOf(sender) is { } item && views.TryGetValue(item, out var v))
            {
                // No nudge on hover: just let the card come to rest.
                StartRendering();
            }
        }

        static bool FromButton(object source)
        {
            var d = source as DependencyObject;
            while (d != null)
            {
                if (d is Button) return true;
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return false;
        }

        void Item_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (FromButton(e.OriginalSource)) return;
            var item = ItemOf(sender);
            if (item == null) return;
            if (e.ClickCount == 2) { app.Open(item); dragItem = null; return; }
            dragStart = e.GetPosition(this);
            dragItem = item;
        }

        Point CursorDip()
        {
            Native.GetCursorPos(out var p);
            var m = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            return m.Transform(new Point(p.X, p.Y));
        }

        void UpdateGhost()
        {
            if (ghost == null) return;
            var c = CursorDip();
            ghost.Follow(c.X, c.Y);
        }

        void Item_MouseMove(object sender, MouseEventArgs e)
        {
            if (dragItem == null || e.LeftButton != MouseButtonState.Pressed) { dragItem = null; return; }
            var pos = e.GetPosition(this);
            if (Math.Abs(pos.X - dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(pos.Y - dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;

            var item = dragItem;
            dragItem = null;
            if (!views.TryGetValue(item, out var view)) return;

            // A pinned card stays on the line and you drag a copy of it.
            // Any other card comes off the line: the cord springs up, neighbours close the gap and swing.
            bool pinned = item.Pinned;
            dragging = true;
            var home = PointToScreenDip(view);
            if (pinned)
            {
                view.Omega += 1.6;
                view.Drop = -6;
            }
            else
            {
                view.Lifted = true;
                sagV -= 70;
                foreach (var o in views.Values) if (o != view) o.Omega += (Rng.NextDouble() - 0.5) * 1.4;
            }
            app.PlaySound(SoundKind.Lift);
            ghost = new DragGhost(item.Thumb, item.DisplayWidth, item.DisplayHeight);
            var c = CursorDip();
            ghost.Start(c.X, c.Y);
            StartRendering();

            var src = (UIElement)sender;
            GiveFeedbackEventHandler feedback = (_, _) => UpdateGhost();
            src.GiveFeedback += feedback;
            DragDropEffects result = DragDropEffects.None;
            try
            {
                var data = new DataObject(DataFormats.FileDrop, new[] { item.Path });
                // Pinned: copy only, so File Explorer can never move the file away.
                var allowed = pinned ? DragDropEffects.Copy : DragDropEffects.Copy | DragDropEffects.Move;
                result = DragDrop.DoDragDrop(src, data, allowed);
            }
            catch (Exception ex) { Log.Write("Drag failed", ex); }
            finally
            {
                src.GiveFeedback -= feedback;
                dragging = false;
            }

            var g = ghost;
            ghost = null;
            bool moved = !System.IO.File.Exists(item.Path);
            bool delivered = result != DragDropEffects.None || moved;

            if (pinned && !moved)
            {
                if (delivered)
                {
                    g.Deliver();
                    view.Omega -= 1.2;          // the original gives a little wave
                }
                else
                {
                    g.ReturnTo(home.X, home.Y, () => { view.Omega += 0.8; StartRendering(); });
                }
            }
            else if (delivered)
            {
                // Delivered: the card flies into the drop target and leaves the line.
                g.Deliver();
                app.TakeDown(item);
            }
            else
            {
                // Cancelled: fly back and re-hang.
                g.ReturnTo(home.X, home.Y, () =>
                {
                    view.Lifted = false;
                    view.P.Opacity = 1;
                    view.Drop = -10;
                    view.Omega += 2.2;
                    sagV += 80;
                    app.PlaySound(SoundKind.Peg);
                    StartRendering();
                });
            }
            StartRendering();
        }

        Point PointToScreenDip(View v) =>
            new(Left + v.X - v.Item.DisplayWidth / 2, Top + Slide.Y + Canvas.GetTop(v.P) + 14);

        void Pin_Click(object sender, RoutedEventArgs e)
        {
            if (ItemOf(sender) is { } item)
            {
                app.TogglePin(item);
                if (views.TryGetValue(item, out var v)) { v.Drop = -8; v.Omega += 0.8; StartRendering(); }
            }
        }

        void Discard_Click(object sender, RoutedEventArgs e)
        {
            if (ItemOf(sender) is { } item) app.Discard(item);
        }

        void Item_RightClick(object sender, MouseButtonEventArgs e)
        {
            if (ItemOf(sender) is not { } item) return;
            var cm = new ContextMenu { PlacementTarget = (UIElement)sender };
            void Add(string text, Action act, bool enabled = true)
            {
                var mi = new MenuItem { Header = text, IsEnabled = enabled };
                mi.Click += (_, _) => act();
                cm.Items.Add(mi);
            }
            int idx = app.Items.IndexOf(item);
            Add("Open", () => app.Open(item));
            Add("Copy", () => app.Copy(item));
            Add("Show in File Explorer", () => app.ShowInExplorer(item));
            Add("Save to Desktop", () => app.SaveToDesktop(item));
            cm.Items.Add(new Separator());
            Add(item.Pinned ? "Unpin" : "Keep on line", () => app.TogglePin(item));
            Add("Take down", () => app.TakeDown(item));
            Add("Take down everything to the left", () => app.TakeDownLeft(item), idx > 0);
            Add("Take down everything to the right", () => app.TakeDownRight(item), idx < app.Items.Count - 1);
            Add("Take everything down", app.TakeDownAll);
            cm.Items.Add(new Separator());
            Add("Move to Recycle Bin", () => app.Recycle(item));
            cm.Opened += (_, _) => menuOpen = true;
            cm.Closed += (_, _) => menuOpen = false;
            cm.IsOpen = true;
            e.Handled = true;
        }
    }
}
