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
            public readonly ScaleTransform Zoom = new();
            public double ZoomV = 1;           // current zoom (1 = normal)
            public bool Hidden;                // filtered out by the search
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
        LineItem? hovered;
        LineItem? anchor;          // where a Shift-click range starts
        const double ZoomFactor = 1.28;

        public LineWindow()
        {
            InitializeComponent();
            app.Items.CollectionChanged += (_, _) => Sync();
            SourceInitialized += (_, _) => Native.MakeToolWindow(new WindowInteropHelper(this).Handle);
            // Back from Quick Look: keep the keyboard on the line, so Esc and clicking away still hide it.
            Preview.Closed += () => { if (shown && sticky) { Activate(); Focus(); } };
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
            // Room below the cards for the zoom on hover and the search box.
            Height = RopeTop + TargetSag + 20 + ThumbH * ZoomFactor + 96;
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
                var tg = new TransformGroup();
                tg.Children.Add(v.Zoom);
                tg.Children.Add(v.Rot);
                v.P.RenderTransform = tg;
                if (SearchBox.Visibility == Visibility.Visible && SearchText.Text.Length > 0 && !item.Matches(SearchText.Text))
                    v.Hidden = true;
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
                gone.Selected = false;
                if (hovered == gone) hovered = null;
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
            UpdateSelection();
            if (SearchBox.Visibility == Visibility.Visible) UpdateSearchCount();
            // Last card taken down while the line was opened by hover: let the cards fall, then go up.
            if (app.Items.Count == 0 && shown && !sticky)
            {
                var t = DateTime.Now.AddMilliseconds(900);
                keepUntil = t;
                emptySince = t;
            }
            if (shown) StartRendering();
        }

        IEnumerable<View> OnLine() => app.Items.Where(views.ContainsKey).Select(i => views[i]).Where(v => !v.Lifted && !v.Hidden);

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
                           views.Values.All(v => Math.Abs(v.Omega) < 0.002 && Math.Abs(v.Theta) < 0.002 && Math.Abs(v.Drop) < 0.3 &&
                                                 Math.Abs(v.DropV) < 1 && Math.Abs(v.ZoomV - ZoomTarget(v)) < 0.002 &&
                                                 Math.Abs(v.P.Opacity - OpacityTarget(v)) < 0.01);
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
            v.P.Opacity += (OpacityTarget(v) - v.P.Opacity) * Math.Min(1, dt * 18);
            v.P.IsHitTestVisible = !v.Hidden;
            // Zoom on hover: the card grows from its peg and comes to the front.
            v.ZoomV += (ZoomTarget(v) - v.ZoomV) * Math.Min(1, dt * 14);
            v.Zoom.ScaleX = v.Zoom.ScaleY = v.ZoomV;
            Panel.SetZIndex(v.P, v.ZoomV > 1.01 ? 10 : 0);
            if (!double.IsNaN(v.X)) Place(v, RopeY(v.X, hanging));
        }

        static double OpacityTarget(View v) => v.Lifted || v.Hidden ? 0 : 1;

        double ZoomTarget(View v) =>
            app.Settings.ZoomOnHover && !dragging && !v.Lifted && !v.Hidden && v.Item == hovered ? ZoomFactor : 1;

        void Place(View v, double ropeY)
        {
            double cw = v.Item.DisplayWidth;
            double slope = (RopeY(v.X + 4, new List<View>()) - RopeY(v.X - 4, new List<View>())) / 8;
            v.Rot.CenterX = cw / 2;
            v.Rot.CenterY = PegY;
            v.Zoom.CenterX = cw / 2;
            v.Zoom.CenterY = PegY;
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
            CloseSearch();
            ClearSelection();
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
            var area = app.Settings.HoverArea;
            if (area == HoverArea.Nowhere || !hoverArmed || app.Items.Count == 0) return;
            bool atEdge = p.Y <= r.Top + 2 && InHoverArea(area, p.X, r.Left, r.Right);
            if (!atEdge) { dwellStart = DateTime.MinValue; return; }
            if (dwellStart == DateTime.MinValue || Math.Abs(p.X - dwellPoint.X) > 40)
            {
                dwellStart = now;
                dwellPoint = p;
                return;
            }
            if (now - dwellStart >= HoverWait)
            {
                dwellStart = DateTime.MinValue;
                hoverArmed = false;
                Reveal(TimeSpan.FromSeconds(0.6));
            }
        }

        TimeSpan HoverWait => TimeSpan.FromMilliseconds(app.Settings.HoverDelay switch
        {
            HoverDelay.Short => 120,
            HoverDelay.Long => 650,
            HoverDelay.VeryLong => 1100,
            _ => 300
        });

        /// <summary>Which part of the top edge brings the line down (screen pixels).</summary>
        public static bool InHoverArea(HoverArea area, int x, int left, int right)
        {
            double w = right - left, mid = left + w / 2;
            return area switch
            {
                // Away from the corners, where maximised windows keep their window buttons.
                HoverArea.WholeEdge => x >= left + 80 && x <= right - 160,
                HoverArea.Middle => Math.Abs(x - mid) <= w * 0.25,
                HoverArea.SmallMiddle => Math.Abs(x - mid) <= Math.Max(60, w * 0.08),
                HoverArea.TopLeftCorner => x <= left + 24,
                HoverArea.TopRightCorner => x >= right - 25,
                _ => false
            };
        }

        /// <summary>Is the pointer (in screen pixels) inside the line window's area?</summary>
        bool PointerOverLine(Native.POINT p)
        {
            var m = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
            var tl = m.Transform(new Point(Left, Top));
            var br = m.Transform(new Point(Left + ActualWidth, Top + ActualHeight));
            return p.X >= tl.X && p.X <= br.X && p.Y >= tl.Y && p.Y <= br.Y;
        }

        // ---------- Keyboard ----------

        /// <summary>The cards a command acts on: the selection if the card is part of it, otherwise just the card.</summary>
        List<LineItem> Targets(LineItem? item)
        {
            var sel = app.Items.Where(i => i.Selected).ToList();
            if (item == null) return sel;
            return item.Selected && sel.Count > 1 ? sel : new List<LineItem> { item };
        }

        LineItem? Focused => hovered ?? app.Items.FirstOrDefault(i => i.Selected);

        void Window_KeyDown(object sender, KeyEventArgs e)
        {
            bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            bool typing = SearchText.IsKeyboardFocused;
            switch (e.Key)
            {
                case Key.Escape:
                    if (SearchBox.Visibility == Visibility.Visible) CloseSearch();
                    else if (app.Items.Any(i => i.Selected)) ClearSelection();
                    else Conceal();
                    break;
                case Key.F when ctrl:
                    OpenSearch("");
                    break;
                case Key.Z when ctrl && !typing:
                    app.HangBack();
                    break;
                case Key.A when ctrl && !typing:
                    foreach (var i in app.Items) i.Selected = !views.TryGetValue(i, out var v) || !v.Hidden;
                    UpdateSelection();
                    break;
                case Key.C when ctrl && !typing:
                    if (Targets(Focused) is { Count: > 0 } c) app.Copy(c);
                    break;
                case Key.Space when !typing:
                    if (Focused is { } f) Preview.Show(f);
                    break;
                case Key.Enter when !typing:
                    if (Focused is { } o) app.Open(o);
                    break;
                case Key.Delete when !typing:
                    app.TakeDown(Targets(Focused).Where(i => !i.Pinned));
                    break;
                default:
                    return;
            }
            e.Handled = true;
        }

        void Window_TextInput(object sender, TextCompositionEventArgs e)
        {
            // Just start typing to search the line.
            if (SearchText.IsKeyboardFocused || string.IsNullOrWhiteSpace(e.Text) || char.IsControl(e.Text[0])) return;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) return;
            OpenSearch(e.Text);
            e.Handled = true;
        }

        // ---------- Search ----------

        void OpenSearch(string start)
        {
            if (app.Items.Count == 0) return;
            sticky = true;           // stay down while searching
            SearchBox.Visibility = Visibility.Visible;
            if (start.Length > 0) SearchText.Text = start;
            SearchText.CaretIndex = SearchText.Text.Length;
            Activate();
            SearchText.Focus();
            Keyboard.Focus(SearchText);
            ApplySearch();
        }

        void CloseSearch()
        {
            if (SearchBox.Visibility != Visibility.Visible) return;
            SearchBox.Visibility = Visibility.Collapsed;
            SearchText.Text = "";
            ApplySearch();
            Focus();
        }

        void Search_Changed(object sender, TextChangedEventArgs e) => ApplySearch();

        void Search_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { CloseSearch(); e.Handled = true; }
            else if (e.Key == Key.Enter)
            {
                // Enter previews the first match.
                var first = app.Items.FirstOrDefault(i => views.TryGetValue(i, out var v) && !v.Hidden);
                if (first != null) Preview.Show(first);
                e.Handled = true;
            }
        }

        void ApplySearch()
        {
            var q = SearchBox.Visibility == Visibility.Visible ? SearchText.Text.Trim() : "";
            SearchPlaceholder.Visibility = SearchText.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var v in views.Values) v.Hidden = q.Length > 0 && !v.Item.Matches(q);
            scroll = 0;
            UpdateSearchCount();
            StartRendering();
        }

        void UpdateSearchCount()
        {
            int shownCount = views.Values.Count(v => !v.Hidden);
            SearchCount.Text = SearchText.Text.Trim().Length == 0 ? "" : $"{shownCount} of {app.Items.Count}";
        }

        // ---------- Selection ----------

        void ClearSelection()
        {
            foreach (var i in app.Items) i.Selected = false;
            anchor = null;
            UpdateSelection();
        }

        void UpdateSelection()
        {
            int n = app.Items.Count(i => i.Selected);
            SelectionPill.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
            SelectionText.Text = n == 1 ? "1 selected" : $"{n} selected · drag them together or right-click";
        }

        void SelectionPill_Click(object sender, MouseButtonEventArgs e) => ClearSelection();

        void Window_Deactivated(object? sender, EventArgs e)
        {
            if (sticky && !dragging && !menuOpen && !Preview.IsOpen) Conceal();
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
            if (ItemOf(sender) is { } item && views.ContainsKey(item))
            {
                // No nudge on hover: the card comes to rest (and zooms, if that is on).
                hovered = item;
                StartRendering();
            }
        }

        void Item_MouseLeave(object sender, MouseEventArgs e)
        {
            if (ItemOf(sender) is { } item && hovered == item) hovered = null;
            StartRendering();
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
            var mods = Keyboard.Modifiers;
            if (mods.HasFlag(ModifierKeys.Shift) && anchor != null && app.Items.Contains(anchor))
            {
                // Shift-click: everything between the last clicked card and this one.
                int a = app.Items.IndexOf(anchor), b = app.Items.IndexOf(item);
                for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++)
                    if (!views.TryGetValue(app.Items[i], out var v) || !v.Hidden) app.Items[i].Selected = true;
                UpdateSelection();
            }
            else if (mods.HasFlag(ModifierKeys.Control) || mods.HasFlag(ModifierKeys.Shift))
            {
                item.Selected = !item.Selected;
                anchor = item;
                UpdateSelection();
            }
            else if (!item.Selected)
            {
                ClearSelection();
                anchor = item;
            }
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

            // Dragging a selected card takes the whole selection along.
            var group = Targets(item).Where(views.ContainsKey).ToList();
            // A pinned card stays on the line and you drag a copy of it.
            // Any other card comes off the line: the cord springs up, neighbours close the gap and swing.
            bool pinned = item.Pinned;
            bool anyPinned = group.Any(i => i.Pinned);
            dragging = true;
            var home = PointToScreenDip(view);
            if (pinned)
            {
                view.Omega += 1.6;
                view.Drop = -6;
            }
            foreach (var gi in group.Where(i => !i.Pinned))
            {
                views[gi].Lifted = true;
                sagV -= 70.0 / Math.Max(1, group.Count) + 10;
            }
            foreach (var o in views.Values) if (!o.Lifted && o != view) o.Omega += (Rng.NextDouble() - 0.5) * 1.4;
            app.PlaySound(SoundKind.Lift);
            ghost = new DragGhost(item.Thumb, item.DisplayWidth, item.DisplayHeight);
            var c = CursorDip();
            ghost.Start(c.X, c.Y);
            StartRendering();

            var src = (UIElement)sender;
            GiveFeedbackEventHandler feedback = (_, _) => UpdateGhost();
            src.GiveFeedback += feedback;
            DragDropEffects result = DragDropEffects.None;
            // Notes travel as plain text only. If a file came along, browsers would take the drop as a
            // file upload (Google opens its image search) instead of typing the text into the box.
            var text = group.All(i => i.IsNote)
                ? string.Join(Environment.NewLine, group.Select(i => i.PlainText).Where(t => t.Length > 0)) : "";
            bool escaped = false;
            QueryContinueDragEventHandler watchEscape = (_, q) => escaped |= q.EscapePressed;
            src.QueryContinueDrag += watchEscape;
            try
            {
                var data = new DataObject();
                if (text.Length > 0) data.SetText(text);
                else data.SetData(DataFormats.FileDrop, group.Select(i => i.Path).ToArray());
                // Pinned: copy only, so File Explorer can never move the file away.
                var allowed = text.Length > 0 ? DragDropEffects.Copy | DragDropEffects.Link
                    : anyPinned ? DragDropEffects.Copy : DragDropEffects.Copy | DragDropEffects.Move;
                result = DragDrop.DoDragDrop(src, data, allowed);

                // The desktop and File Explorer don't take plain text, so put the note's file there ourselves.
                if (text.Length > 0 && result == DragDropEffects.None && !escaped && Native.FolderUnderCursor() is { } folder)
                {
                    int saved = 0;
                    foreach (var gi in group) if (app.SaveTo(gi, folder)) saved++;
                    if (saved == group.Count) result = DragDropEffects.Copy;
                }
            }
            catch (Exception ex) { Log.Write("Drag failed", ex); }
            finally
            {
                src.GiveFeedback -= feedback;
                src.QueryContinueDrag -= watchEscape;
                dragging = false;
            }

            var g = ghost;
            ghost = null;
            bool moved = group.Any(i => !System.IO.File.Exists(i.Path));
            bool delivered = result != DragDropEffects.None || moved;
            var lifted = group.Where(i => views.TryGetValue(i, out var lv) && lv.Lifted).ToList();

            if (delivered)
            {
                // Delivered: the card flies into the drop target; unpinned cards leave the line,
                // pinned ones stay (you dragged a copy) and give a little wave.
                g.Deliver();
                foreach (var gi in group.Where(i => i.Pinned && views.ContainsKey(i))) views[gi].Omega -= 1.2;
                app.TakeDown(lifted);
                if (group.Count > 1) ClearSelection();
            }
            else
            {
                // Cancelled: fly back and re-hang.
                g.ReturnTo(home.X, home.Y, () =>
                {
                    foreach (var gi in lifted)
                    {
                        if (!views.TryGetValue(gi, out var lv)) continue;
                        lv.Lifted = false;
                        lv.P.Opacity = 1;
                        lv.Drop = -10;
                        lv.Omega += 2.2;
                    }
                    if (pinned) view.Omega += 0.8;
                    if (lifted.Count > 0) { sagV += 80; app.PlaySound(SoundKind.Peg); }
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
            var targets = Targets(item);
            int n = targets.Count;
            string count = n > 1 ? $" ({n})" : "";
            var cm = new ContextMenu { PlacementTarget = (UIElement)sender };
            void Add(string text, Action act, bool enabled = true)
            {
                var mi = new MenuItem { Header = text, IsEnabled = enabled };
                mi.Click += (_, _) => act();
                cm.Items.Add(mi);
            }
            int idx = app.Items.IndexOf(item);
            if (n == 1)
            {
                Add("Quick Look", () => Preview.Show(item));
                Add(item.Kind == ItemKind.Link ? "Open Link" : "Open", () => app.Open(item));
            }
            Add("Copy" + count, () => app.Copy(targets));
            Add(n > 1 ? "Copy Paths" : "Copy Path", () => app.CopyPaths(targets));
            if (n == 1)
            {
                Add("Show in File Explorer", () => app.ShowInExplorer(item));
                Add("Save to Desktop", () => app.SaveToDesktop(item));
            }
            cm.Items.Add(new Separator());
            bool allPinned = targets.All(i => i.Pinned);
            Add(allPinned ? "Unpin" + count : "Keep on line" + count, () =>
            {
                foreach (var t in targets) if (t.Pinned == allPinned) app.TogglePin(t);
            });
            Add("Take down" + count, () => app.TakeDown(targets.Where(i => !i.Pinned)), targets.Any(i => !i.Pinned));
            Add("Take down everything to the left", () => app.TakeDownLeft(item), idx > 0);
            Add("Take down everything to the right", () => app.TakeDownRight(item), idx < app.Items.Count - 1);
            Add("Take everything down", app.TakeDownAll);
            if (app.TakenDownCount > 0) Add("Hang back", () => app.HangBack());
            cm.Items.Add(new Separator());
            Add((targets.All(i => i.IsNote) ? "Discard" : "Move to Recycle Bin") + count, () =>
            {
                foreach (var t in targets) { if (t.IsNote) app.Discard(t); else app.Recycle(t); }
            });
            cm.Opened += (_, _) => menuOpen = true;
            cm.Closed += (_, _) => menuOpen = false;
            cm.IsOpen = true;
            e.Handled = true;
        }
    }
}
