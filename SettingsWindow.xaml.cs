using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Ampaian
{
    /// <summary>Ampaian's settings panel: image folder, shortcut, watched folders and behaviour.</summary>
    public partial class SettingsWindow : Window
    {
        readonly App app = App.Instance;
        readonly ObservableCollection<string> folders;
        bool recording;

        public SettingsWindow()
        {
            InitializeComponent();
            var s = app.Settings;
            VersionText.Text = "v" + App.Version;

            folders = new ObservableCollection<string>(s.ExtraFolders);
            FolderList.ItemsSource = folders;

            HangCopied.IsChecked = s.HangCopiedImages;
            HangText.IsChecked = s.HangCopiedText;
            HangLinks.IsChecked = s.HangCopiedLinks;
            CopyScreenshots.IsChecked = s.CopyScreenshots;
            ZoomOnHover.IsChecked = s.ZoomOnHover;
            DelayShort.IsChecked = s.HoverDelay == HoverDelay.Short;
            DelayMedium.IsChecked = s.HoverDelay == HoverDelay.Medium;
            DelayLong.IsChecked = s.HoverDelay == HoverDelay.Long;
            DelayVeryLong.IsChecked = s.HoverDelay == HoverDelay.VeryLong;
            RefreshChoices();
            WatchScreenshots.IsChecked = s.WatchScreenshots;
            MoveScreenshots.IsChecked = s.MoveScreenshotsIn;
            ShowOnNew.IsChecked = s.ShowOnNew;
            Sounds.IsChecked = s.Sounds;
            OpenAtLogin.IsChecked = app.StartsAtLogin;
            SizeSmall.IsChecked = s.Size == LineSize.Small;
            SizeMedium.IsChecked = s.Size == LineSize.Medium;
            SizeLarge.IsChecked = s.Size == LineSize.Large;
            ScreenshotsPathText.Text = app.ScreenshotsFolder;
            ScreenshotsPathText.ToolTip = app.ScreenshotsFolder;
            UninstallButton.Visibility = app.UninstallerPath != null ? Visibility.Visible : Visibility.Collapsed;

            RefreshSaveFolder();
            RefreshFolders();
            RefreshShortcut();
            BuildSoundRows();

            // Fit small screens (e.g. 1080p at 150%).
            Height = Math.Min(Height, SystemParameters.WorkArea.Height - 20);
        }

        void RefreshSaveFolder()
        {
            SaveFolderText.Text = Settings.ImagesDir;
            SaveFolderText.ToolTip = Settings.ImagesDir;
        }

        void RefreshFolders()
        {
            NoFoldersText.Visibility = folders.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            MoveScreenshots.IsEnabled = WatchScreenshots.IsChecked == true;
            CopyScreenshots.IsEnabled = WatchScreenshots.IsChecked == true;
        }

        // ---------- Window chrome ----------

        void Header_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left) DragMove();
        }

        void Close_Click(object sender, RoutedEventArgs e) => Close();

        // ---------- Storage ----------

        void ChangeSaveFolder_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog
            {
                Title = "Choose where Ampaian saves images",
                InitialDirectory = System.IO.Directory.Exists(Settings.ImagesDir) ? Settings.ImagesDir : null
            };
            if (dlg.ShowDialog(this) != true) return;
            app.Settings.SaveFolder = dlg.FolderName;
            app.ApplySettings();
            RefreshSaveFolder();
        }

        void OpenSaveFolder_Click(object sender, RoutedEventArgs e)
        {
            System.IO.Directory.CreateDirectory(Settings.ImagesDir);
            app.Shell(Settings.ImagesDir);
        }

        // ---------- Toggles ----------

        void Toggle_Click(object sender, RoutedEventArgs e)
        {
            var s = app.Settings;
            s.HangCopiedImages = HangCopied.IsChecked == true;
            s.WatchScreenshots = WatchScreenshots.IsChecked == true;
            s.MoveScreenshotsIn = MoveScreenshots.IsChecked == true;
            s.HangCopiedText = HangText.IsChecked == true;
            s.HangCopiedLinks = HangLinks.IsChecked == true;
            s.CopyScreenshots = CopyScreenshots.IsChecked == true;
            s.ZoomOnHover = ZoomOnHover.IsChecked == true;
            s.ShowOnNew = ShowOnNew.IsChecked == true;
            s.Sounds = Sounds.IsChecked == true;
            RefreshFolders();
            app.ApplySettings();
        }

        void Login_Click(object sender, RoutedEventArgs e)
        {
            app.SetStartAtLogin(OpenAtLogin.IsChecked == true);
            OpenAtLogin.IsChecked = app.StartsAtLogin;
        }

        void Size_Click(object sender, RoutedEventArgs e)
        {
            app.Settings.Size = SizeSmall.IsChecked == true ? LineSize.Small
                              : SizeLarge.IsChecked == true ? LineSize.Large
                              : LineSize.Medium;
            app.ApplySettings();
        }

        // ---------- Hover area, delay, line limits ----------

        static readonly (HoverArea Value, string Text)[] Areas =
        {
            (HoverArea.WholeEdge, "Whole top edge"),
            (HoverArea.Middle, "Middle of the top edge"),
            (HoverArea.SmallMiddle, "Small middle part"),
            (HoverArea.TopLeftCorner, "Top left corner"),
            (HoverArea.TopRightCorner, "Top right corner"),
            (HoverArea.Nowhere, "Nowhere (shortcut only)"),
        };

        static readonly (FullAction Value, string Text)[] FullActions =
        {
            (FullAction.LeaveInFolder, "Leave the oldest in its folder"),
            (FullAction.RecycleOldest, "Move the oldest to the Recycle Bin"),
        };

        void RefreshChoices()
        {
            var s = app.Settings;
            HoverAreaBtn.Content = Chevron(Areas.First(a => a.Value == s.HoverArea).Text);
            WhenFullBtn.Content = Chevron(FullActions.First(a => a.Value == s.WhenFull).Text);
            MaxItemsText.Text = s.MaxItems.ToString();
            foreach (var r in new[] { DelayShort, DelayMedium, DelayLong, DelayVeryLong })
                r.IsEnabled = s.HoverArea != HoverArea.Nowhere;
        }

        static StackPanel Chevron(string text) => new()
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = "\uE70D", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 9,
                                Margin = new Thickness(8, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7 }
            }
        };

        /// <summary>A small dark menu of choices under a button, with the current one ticked.</summary>
        void ShowChoices<T>(Button owner, (T Value, string Text)[] choices, T current, Action<T> pick)
        {
            var cm = new ContextMenu { PlacementTarget = owner, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            foreach (var (value, text) in choices)
            {
                var mi = new MenuItem { Header = text, IsCheckable = true, IsChecked = Equals(value, current) };
                mi.Click += (_, _) => { pick(value); RefreshChoices(); app.ApplySettings(); };
                cm.Items.Add(mi);
            }
            cm.IsOpen = true;
        }

        void HoverArea_Click(object sender, RoutedEventArgs e) =>
            ShowChoices(HoverAreaBtn, Areas, app.Settings.HoverArea, v => app.Settings.HoverArea = v);

        void WhenFull_Click(object sender, RoutedEventArgs e) =>
            ShowChoices(WhenFullBtn, FullActions, app.Settings.WhenFull, v => app.Settings.WhenFull = v);

        void Delay_Click(object sender, RoutedEventArgs e)
        {
            app.Settings.HoverDelay = DelayShort.IsChecked == true ? HoverDelay.Short
                                    : DelayLong.IsChecked == true ? HoverDelay.Long
                                    : DelayVeryLong.IsChecked == true ? HoverDelay.VeryLong
                                    : HoverDelay.Medium;
            app.ApplySettings();
        }

        void ChangeMax(int direction)
        {
            int n = app.Settings.MaxItems;
            int step = (direction > 0 ? n >= 10 : n > 10) ? 5 : 1;
            app.Settings.MaxItems = Math.Clamp(n + direction * step, 1, 100);
            RefreshChoices();
            app.ApplySettings();
        }

        void MaxLess_Click(object sender, RoutedEventArgs e) => ChangeMax(-1);
        void MaxMore_Click(object sender, RoutedEventArgs e) => ChangeMax(1);

        // ---------- Watched folders ----------

        void AddFolder_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a folder to watch" };
            if (dlg.ShowDialog(this) != true) return;
            var f = dlg.FolderName;
            if (folders.Any(x => string.Equals(x, f, StringComparison.OrdinalIgnoreCase))) return;
            folders.Add(f);
            app.Settings.ExtraFolders = folders.ToList();
            RefreshFolders();
            app.ApplySettings();
        }

        void RemoveFolder_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is not string f) return;
            folders.Remove(f);
            app.Settings.ExtraFolders = folders.ToList();
            RefreshFolders();
            app.ApplySettings();
        }

        // ---------- Shortcut recorder ----------

        void RefreshShortcut(string? message = null, bool error = false)
        {
            ShortcutKeys.Children.Clear();
            if (recording)
            {
                ShortcutKeys.Children.Add(new TextBlock { Text = "Press keys…", Foreground = (Brush)FindResource("AccentHoverBrush"), FontSize = 13 });
                ShortcutButton.Tag = "recording";
            }
            else
            {
                ShortcutButton.Tag = null;
                var spec = app.Settings.HotKey;
                if (string.IsNullOrWhiteSpace(spec))
                    ShortcutKeys.Children.Add(new TextBlock { Text = "None", Foreground = (Brush)FindResource("SubtleTextBrush"), FontSize = 13 });
                else
                    foreach (var part in spec.Split('+'))
                        ShortcutKeys.Children.Add(new Border
                        {
                            Style = (Style)FindResource("KeyCap"),
                            Child = new TextBlock { Text = part.Trim(), FontSize = 12.5, FontWeight = FontWeights.SemiBold }
                        });
            }
            ShortcutHint.Text = message ?? (recording
                ? "Escape cancels. Backspace removes the shortcut."
                : "Click the shortcut, then press a new one.");
            ShortcutHint.Foreground = error ? new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x7A)) : (Brush)FindResource("SubtleTextBrush");
        }

        void Shortcut_Click(object sender, RoutedEventArgs e)
        {
            recording = !recording;
            RefreshShortcut();
        }

        void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (!recording) return;
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;

            if (key == Key.Escape) { recording = false; RefreshShortcut(); return; }
            if (key == Key.Back || key == Key.Delete)
            {
                recording = false;
                app.TrySetHotKey("");
                RefreshShortcut("Shortcut removed. Use the tray icon to show the line.");
                return;
            }
            // Wait for the main key; modifiers alone don't count.
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
                or Key.LWin or Key.RWin) return;

            var mods = Keyboard.Modifiers;
            var parts = new List<string>();
            if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
            if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
            if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
            if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
            bool isFunctionKey = key >= Key.F1 && key <= Key.F24;
            if (parts.Count == 0 && !isFunctionKey)
            {
                RefreshShortcut("Add Ctrl, Alt, Shift or Win so normal typing isn't affected.", true);
                return;
            }
            parts.Add(key.ToString());
            var spec = string.Join("+", parts);
            recording = false;
            if (app.TrySetHotKey(spec)) RefreshShortcut($"Saved. Press {spec} anywhere to show the line.");
            else RefreshShortcut($"{spec} is already used by another app. Try another.", true);
        }

        // ---------- Sounds ----------

        static readonly (SoundKind Kind, string Title, string BuiltIn)[] SoundInfo =
        {
            (SoundKind.Capture, "Something hangs", "Camera shutter"),
            (SoundKind.Lift, "Pick up a card", "Paper slide"),
            (SoundKind.Peg, "Card goes back on the line", "Wooden peg"),
            (SoundKind.Toss, "Discard", "Paper toss"),
        };

        void BuildSoundRows()
        {
            SoundRows.Children.Clear();
            foreach (var (kind, title, builtIn) in SoundInfo)
            {
                SoundRows.Children.Add(new Border { Style = (Style)FindResource("Divider") });
                var row = new Grid { Style = (Style)FindResource("Row") };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var custom = app.CustomSound(kind);
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(new TextBlock { Text = title, Style = (Style)FindResource("RowTitle") });
                text.Children.Add(new TextBlock
                {
                    Text = custom != null ? "Custom: " + System.IO.Path.GetFileName(custom) : "Built-in: " + builtIn,
                    ToolTip = custom,
                    Style = (Style)FindResource("RowSub"),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextWrapping = TextWrapping.NoWrap
                });
                row.Children.Add(text);

                var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(buttons, 1);
                if (custom != null)
                {
                    var reset = new Button { Content = "Use built-in", Style = (Style)FindResource("LinkBtn"), Margin = new Thickness(0, 0, 12, 0) };
                    reset.Click += (_, _) => { app.Settings.CustomSounds.Remove(kind.ToString()); app.Settings.Save(); BuildSoundRows(); };
                    buttons.Children.Add(reset);
                }
                var choose = new Button { Content = "Choose…", Style = (Style)FindResource("Btn"), Margin = new Thickness(0, 0, 8, 0) };
                choose.Click += (_, _) => ChooseSound(kind);
                buttons.Children.Add(choose);
                var play = new Button { Content = "\uE768", Style = (Style)FindResource("PlayBtn"), ToolTip = "Play" };
                play.Click += (_, _) => app.PlaySound(kind, preview: true);
                buttons.Children.Add(play);
                row.Children.Add(buttons);
                SoundRows.Children.Add(row);
            }
        }

        void ChooseSound(SoundKind kind)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Choose a sound",
                Filter = "Sounds|*.wav;*.mp3;*.m4a;*.wma;*.aac|All files|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            app.Settings.CustomSounds[kind.ToString()] = dlg.FileName;
            app.Settings.Save();
            BuildSoundRows();
            app.PlaySound(kind, preview: true);
        }

        // ---------- Uninstall ----------

        void Uninstall_Click(object sender, RoutedEventArgs e)
        {
            var path = app.UninstallerPath;
            if (path == null) return;
            app.Shell(path);
        }
    }
}
