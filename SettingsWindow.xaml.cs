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
            WatchScreenshots.IsChecked = s.WatchScreenshots;
            MoveScreenshots.IsChecked = s.MoveScreenshotsIn;
            ShowOnHover.IsChecked = s.ShowOnHover;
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
            s.ShowOnHover = ShowOnHover.IsChecked == true;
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
