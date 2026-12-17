using System;
using WF = System.Windows.Forms;
using SD = System.Drawing;

namespace Ampaian
{
    /// <summary>The icon next to the clock, and its menu.</summary>
    sealed class Tray : IDisposable
    {
        readonly App app;
        readonly WF.NotifyIcon icon;
        readonly WF.ContextMenuStrip menu;

        public Tray(App app)
        {
            this.app = app;
            menu = new WF.ContextMenuStrip
            {
                Renderer = new DarkRenderer(),
                ShowImageMargin = false,
                Font = new SD.Font("Segoe UI", 9.5f),
                Padding = new WF.Padding(4)
            };
            menu.Opening += (_, _) => Build();
            Build();
            icon = new WF.NotifyIcon
            {
                Icon = LoadIcon(),
                Text = "Ampaian",
                Visible = true,
                ContextMenuStrip = menu
            };
            icon.MouseClick += (_, e) => { if (e.Button == WF.MouseButtons.Left) app.ToggleLine(); };
            icon.MouseDoubleClick += (_, e) => { if (e.Button == WF.MouseButtons.Left) app.ShowSettings(); };
        }

        public void Balloon(string title, string text) =>
            icon.ShowBalloonTip(4000, title, text, WF.ToolTipIcon.None);

        void Build()
        {
            var s = app.Settings;
            menu.Items.Clear();

            var show = Item("Show line", app.ToggleLine);
            show.ShortcutKeyDisplayString = app.HotKeyText;
            show.Font = new SD.Font(menu.Font, SD.FontStyle.Bold);
            menu.Items.Add(show);
            menu.Items.Add(Item("Settings…", app.ShowSettings));
            menu.Items.Add(new WF.ToolStripSeparator());

            // Hang what you copy: images, text, links.
            var copyMenu = new WF.ToolStripMenuItem("Hang what you copy") { Padding = new WF.Padding(6, 5, 6, 5) };
            copyMenu.DropDown.Renderer = menu.Renderer;
            copyMenu.DropDown.Font = menu.Font;
            ((WF.ToolStripDropDownMenu)copyMenu.DropDown).ShowImageMargin = false;
            void Toggle(string text, Func<bool> get, Action<bool> set)
            {
                var mi = Item(text, () => { set(!get()); app.ApplySettings(); });
                mi.Checked = get();
                copyMenu.DropDownItems.Add(mi);
            }
            Toggle("Images", () => s.HangCopiedImages, v => s.HangCopiedImages = v);
            Toggle("Text", () => s.HangCopiedText, v => s.HangCopiedText = v);
            Toggle("Links", () => s.HangCopiedLinks, v => s.HangCopiedLinks = v);
            copyMenu.Checked = s.HangsAnyCopy;
            menu.Items.Add(copyMenu);

            var down = Item(app.Items.Count == 0 ? "The line is empty" : $"Take everything down ({app.Items.Count})", app.TakeDownAll);
            down.Enabled = app.Items.Count > 0;
            menu.Items.Add(down);
            int back = app.TakenDownCount;
            if (back > 0)
            {
                menu.Items.Add(Item("Hang back", () => app.HangBack()));
                if (back > 1) menu.Items.Add(Item($"Hang everything back ({back})", app.HangEverythingBack));
            }
            menu.Items.Add(Item("Open image folder", () =>
            {
                System.IO.Directory.CreateDirectory(Settings.ImagesDir);
                app.Shell(Settings.ImagesDir);
            }));
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add(Item("Quit Ampaian", () => app.Shutdown()));
        }

        static WF.ToolStripMenuItem Item(string text, Action onClick)
        {
            var mi = new WF.ToolStripMenuItem(text) { Padding = new WF.Padding(6, 5, 6, 5) };
            mi.Click += (_, _) => onClick();
            return mi;
        }

        static SD.Icon LoadIcon()
        {
            try
            {
                var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/ampaian.ico"));
                if (res != null)
                    using (res.Stream)
                        return new SD.Icon(res.Stream, WF.SystemInformation.SmallIconSize);
            }
            catch (Exception ex) { Log.Write("Tray icon load failed", ex); }
            return SD.SystemIcons.Application;
        }

        public void Dispose()
        {
            icon.Visible = false;
            icon.Dispose();
            menu.Dispose();
        }

        /// <summary>Dark, rounded-feeling menu that matches the rest of Ampaian.</summary>
        sealed class DarkRenderer : WF.ToolStripProfessionalRenderer
        {
            static readonly SD.Color Back = SD.Color.FromArgb(29, 29, 34);
            static readonly SD.Color Hover = SD.Color.FromArgb(110, 91, 255);
            static readonly SD.Color Text = SD.Color.FromArgb(243, 243, 246);
            static readonly SD.Color Muted = SD.Color.FromArgb(120, 120, 135);
            static readonly SD.Color Line = SD.Color.FromArgb(52, 52, 60);

            public DarkRenderer() : base(new Colors()) { RoundedEdges = true; }

            protected override void OnRenderToolStripBackground(WF.ToolStripRenderEventArgs e)
            {
                using var b = new SD.SolidBrush(Back);
                e.Graphics.FillRectangle(b, e.AffectedBounds);
            }

            protected override void OnRenderToolStripBorder(WF.ToolStripRenderEventArgs e)
            {
                using var p = new SD.Pen(Line);
                var r = e.AffectedBounds;
                e.Graphics.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
            }

            protected override void OnRenderMenuItemBackground(WF.ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return;
                var g = e.Graphics;
                g.SmoothingMode = SD.Drawing2D.SmoothingMode.AntiAlias;
                var r = new SD.Rectangle(3, 1, e.Item.Width - 6, e.Item.Height - 2);
                using var path = Rounded(r, 5);
                using var b = new SD.SolidBrush(Hover);
                g.FillPath(b, path);
            }

            protected override void OnRenderItemText(WF.ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = !e.Item.Enabled ? Muted : e.Item.Selected ? SD.Color.White : Text;
                if (e.Item is WF.ToolStripMenuItem { Checked: true } && e.Text is { } t && !t.StartsWith("✓"))
                {
                    // Draw a check mark in front of checked items (image margin is hidden).
                    e.Text = "✓  " + e.Text;
                }
                base.OnRenderItemText(e);
            }

            protected override void OnRenderItemCheck(WF.ToolStripItemImageRenderEventArgs e) { }

            protected override void OnRenderSeparator(WF.ToolStripSeparatorRenderEventArgs e)
            {
                using var p = new SD.Pen(Line);
                int y = e.Item.Height / 2;
                e.Graphics.DrawLine(p, 8, y, e.Item.Width - 8, y);
            }

            static SD.Drawing2D.GraphicsPath Rounded(SD.Rectangle r, int radius)
            {
                var p = new SD.Drawing2D.GraphicsPath();
                int d = radius * 2;
                p.AddArc(r.X, r.Y, d, d, 180, 90);
                p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                p.CloseFigure();
                return p;
            }

            sealed class Colors : WF.ProfessionalColorTable
            {
                public override SD.Color ToolStripDropDownBackground => Back;
                public override SD.Color MenuBorder => Line;
                public override SD.Color MenuItemBorder => SD.Color.Transparent;
                public override SD.Color MenuItemSelected => Hover;
                public override SD.Color SeparatorDark => Line;
                public override SD.Color SeparatorLight => Line;
                public override SD.Color ImageMarginGradientBegin => Back;
                public override SD.Color ImageMarginGradientMiddle => Back;
                public override SD.Color ImageMarginGradientEnd => Back;
            }
        }
    }
}
