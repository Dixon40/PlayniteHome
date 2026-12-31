using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Playnite.SDK;
using Playnite.SDK.Data;
using Playnite.SDK.Models;

namespace PlayniteHome
{
    // Dateien von "Screenshot Utilities" (eine je Quelle)
    public class ShotGroup
    {
        public bool IgnoreGame { get; set; }
        public List<ShotEntry> Screenshots { get; set; }
    }

    public class ShotEntry
    {
        public string Path { get; set; }
        public string ThumbnailPath { get; set; }
        public string DownloadedPath { get; set; }
        public string DownloadedThumbnailPath { get; set; }
        public object Type { get; set; }
        public int SortOrder { get; set; }
    }

    // Logo, Info-Schildchen und Screenshots in den Spieldetails
    internal sealed class DetailExtras
    {
        private const string ShotAddon = "485d682f-73e9-4d54-b16f-b8dd49e88f90";

        private readonly IPlayniteAPI api;
        private readonly Dictionary<Guid, Task> requests = new Dictionary<Guid, Task>();
        private readonly Image logo;
        private readonly TextBlock title;
        private readonly WrapPanel chips;
        private readonly FrameworkElement card;
        private readonly TextBlock count;
        private readonly StackPanel thumbs;
        private readonly Grid viewer;
        private readonly Image large;
        private readonly TextBlock position;
        private List<ShotEntry> shots = new List<ShotEntry>();
        private int index;
        private int version;
        private int largeVersion;
        private readonly RestGate gate;

        public DetailExtras(IPlayniteAPI api, Image logo, TextBlock title, WrapPanel chips,
            FrameworkElement card, TextBlock count, StackPanel thumbs, Grid viewer, RestGate gate)
        {
            this.gate = gate;
            this.api = api;
            this.logo = logo;
            this.title = title;
            this.chips = chips;
            this.card = card;
            this.count = count;
            this.thumbs = thumbs;
            this.viewer = viewer;

            logo.Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 0, Opacity = 0.6 };

            // Grossansicht
            var shade = new Border { Background = new SolidColorBrush(Color.FromArgb(0xEC, 0, 0, 0)) };
            shade.MouseLeftButtonUp += (s, e) => CloseViewer();
            large = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(70, 50, 70, 40) };
            position = new TextBlock
            {
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 12)
            };
            viewer.Children.Add(shade);
            viewer.Children.Add(large);
            viewer.Children.Add(position);
            viewer.Children.Add(ViewerButton("\u2039", HorizontalAlignment.Left, VerticalAlignment.Center, () => Step(-1)));
            viewer.Children.Add(ViewerButton("\u203A", HorizontalAlignment.Right, VerticalAlignment.Center, () => Step(1)));
            viewer.Children.Add(ViewerButton("\u2715", HorizontalAlignment.Right, VerticalAlignment.Top, CloseViewer));
        }

        private Button ViewerButton(string text, HorizontalAlignment horizontal, VerticalAlignment vertical, Action click)
        {
            var button = new Button
            {
                Content = text,
                FontSize = 23.5,
                Width = 44,
                Height = 44,
                Margin = new Thickness(14),
                HorizontalAlignment = horizontal,
                VerticalAlignment = vertical,
                Background = new SolidColorBrush(Color.FromArgb(0x50, 255, 255, 255)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(button, true);
            button.Click += (s, e) => click();
            return button;
        }

        public void Show(Game game, HomeOptions options)
        {
            Clear();
            try
            {
                ShowLogo(game, options.DetailLogo);
                if (options.DetailChips) { ShowChips(game); }
                if (options.DetailShots) { ShowShots(game); }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Playnite Home");
            }
        }

        public void Clear()
        {
            version++;
            CloseViewer();
            logo.Source = null;
            logo.Visibility = Visibility.Collapsed;
            title.Visibility = Visibility.Visible;
            chips.Children.Clear();
            thumbs.Children.Clear();
            shots = new List<ShotEntry>();
            card.Visibility = Visibility.Collapsed;
        }

        // Logo von "Extra Metadata Loader", sonst bleibt der Titel
        private void ShowLogo(Game game, bool enabled)
        {
            if (!enabled) { return; }

            var file = Path.Combine(api.Paths.ConfigurationPath, "ExtraMetadata", "games", game.Id.ToString(), "Logo.png");
            var image = File.Exists(file) ? Load(file, 0) : null;
            if (image == null) { return; }

            logo.Source = image;
            logo.ToolTip = game.Name;
            logo.Visibility = Visibility.Visible;
            title.Visibility = Visibility.Collapsed;
        }

        private void ShowChips(Game game)
        {
            if (game.Genres != null)
            {
                foreach (var genre in game.Genres.Take(3)) { AddChip(genre.Name); }
            }

            if (game.ReleaseDate != null) { AddChip(game.ReleaseDate.Value.Year.ToString()); }

            if (game.Developers != null && game.Developers.Count > 0) { AddChip(game.Developers[0].Name); }

            if (game.CriticScore != null) { AddChip(Loc.F("LOCPH_ChipCritic", game.CriticScore.Value)); }

            if (game.CommunityScore != null) { AddChip(Loc.F("LOCPH_ChipUser", game.CommunityScore.Value)); }
        }

        private void AddChip(string text)
        {
            var chip = new Border
            {
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(0, 0, 6, 6),
                Child = new TextBlock { Text = text, FontSize = 13.5 }
            };
            chip.SetResourceReference(Border.BackgroundProperty, "PhButtonBg");
            chips.Children.Add(chip);
        }

        private async void ShowShots(Game game)
        {
            try
            {
                var current = version;
                var list = ReadShots(game);
                if (list.Count == 0)
                {
                    var request = FetchShots(game);
                    if (request == null) { return; }

                    if (!request.IsCompleted)
                    {
                        count.Text = "\u2026";
                        card.Visibility = Visibility.Visible;
                    }

                    await request;
                    if (current != version) { return; }

                    list = ReadShots(game);
                    if (list.Count == 0)
                    {
                        card.Visibility = Visibility.Collapsed;
                        return;
                    }
                }

                shots = list.Take(40).ToList();
                count.Text = shots.Count.ToString();
                card.Visibility = Visibility.Visible;

                var frames = new List<Border>();
                for (var i = 0; i < shots.Count; i++)
                {
                    var number = i;
                    var frame = new Border { Height = 84, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 4, 8), Cursor = Cursors.Hand };
                    frame.SetResourceReference(Border.BackgroundProperty, "PhIconBg");
                    frame.MouseLeftButtonUp += (s, e) => Open(number);
                    frame.MouseEnter += (s, e) => frame.Opacity = 0.75;
                    frame.MouseLeave += (s, e) => frame.Opacity = 1;
                    System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(frame, true);
                    frames.Add(frame);
                    thumbs.Children.Add(frame);
                }

                for (var i = 0; i < frames.Count; i++)
                {
                    var shot = shots[i];
                    var source = First(shot.DownloadedThumbnailPath, shot.ThumbnailPath, shot.DownloadedPath, shot.Path);
                    var file = source == null ? null : await DescriptionView.Fetch(source);
                    await gate.Awake;
                    if (current != version) { return; }

                    var image = file == null ? null : Load(file, 240);
                    if (image != null) { frames[i].Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill }; }
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Playnite Home");
            }
        }

        private List<ShotEntry> ReadShots(Game game)
        {
            var list = new List<ShotEntry>();
            var folder = Path.Combine(api.Paths.ExtensionsDataPath, ShotAddon, game.Id.ToString());
            if (!Directory.Exists(folder)) { return list; }

            foreach (var file in Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories))
            {
                try
                {
                    var group = Serialization.FromJson<ShotGroup>(AddonFile.Read(file));
                    if (group == null || group.IgnoreGame || group.Screenshots == null) { continue; }

                    list.AddRange(group.Screenshots.Where(IsScreenshot).OrderBy(x => x.SortOrder));
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Playnite Home");
                }
            }

            return list;
        }

        // Screenshot Utilities ruft Bilder sonst nur beim Anklicken in der Bibliothek ab.
        // Je Spiel nur ein Versuch pro Playnite-Start.
        private Task FetchShots(Game game)
        {
            Task request;
            if (requests.TryGetValue(game.Id, out request)) { return request; }

            var addon = api.Addons.Plugins.FirstOrDefault(p => p.Id == new Guid(ShotAddon));
            if (addon == null) { return null; }

            var method = addon.GetType().GetMethod("GetScreenshotsAsync", new[] { typeof(Game), typeof(Guid) });
            if (method == null)
            {
                Log.Warn("Screenshot Utilities: Funktion zum Abrufen nicht gefunden");
                return null;
            }

            request = Task.Run(async () =>
            {
                try
                {
                    var task = method.Invoke(addon, new object[] { game, Guid.Empty }) as Task;
                    if (task != null) { await task; }
                }
                catch (Exception ex)
                {
                    Log.Warn(ex, "Screenshots konnten nicht abgerufen werden: " + game.Name);
                }
            });
            requests[game.Id] = request;
            return request;
        }

        // Keine Videos, Cover, Logos usw.
        private static bool IsScreenshot(ShotEntry shot)
        {
            var type = Convert.ToString(shot.Type);
            // 0/1 Screenshot, 21 Werbebild, 22 selbst aufgenommen
            var allowed = new[] { "", "0", "1", "21", "22", "Unknown", "Screenshot", "Promoshot", "SelfmadeScreenshot" };
            if (!allowed.Contains(type)) { return false; }

            var path = First(shot.DownloadedPath, shot.Path);
            if (path == null) { return false; }

            var lower = path.ToLowerInvariant();
            return !lower.Contains(".mp4") && !lower.Contains(".webm") && !lower.Contains(".m3u8");
        }

        private static string First(params string[] values)
        {
            return values.FirstOrDefault(x => !string.IsNullOrEmpty(x));
        }

        private static BitmapImage Load(string file, int height)
        {
            try
            {
                var bitmap = new BitmapImage();
                using (var stream = File.OpenRead(file))
                {
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    if (height > 0) { bitmap.DecodePixelHeight = height; }
                    bitmap.StreamSource = stream;
                    bitmap.EndInit();
                }

                bitmap.Freeze();
                ImageSourceInfo.Remember(bitmap, () => Load(file, height));
                return bitmap;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Playnite Home");
                return null;
            }
        }

        private void Open(int number)
        {
            if (shots.Count == 0) { return; }

            index = number;
            viewer.Visibility = Visibility.Visible;
            ShowLarge();
        }

        private void Step(int direction)
        {
            if (shots.Count == 0) { return; }

            index = (index + direction + shots.Count) % shots.Count;
            ShowLarge();
        }

        private async void ShowLarge()
        {
            try
            {
                var current = ++largeVersion;
                position.Text = (index + 1) + " / " + shots.Count;
                large.Source = null;
                var source = First(shots[index].DownloadedPath, shots[index].Path);
                var file = source == null ? null : await DescriptionView.Fetch(source);
                if (current != largeVersion || file == null) { return; }

                large.Source = Load(file, 0);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Playnite Home");
            }
        }

        private void CloseViewer()
        {
            largeVersion++;
            viewer.Visibility = Visibility.Collapsed;
            large.Source = null;
        }

        // true = Taste gehoert zur Grossansicht
        public bool HandleKey(Key key)
        {
            if (viewer.Visibility != Visibility.Visible) { return false; }

            if (key == Key.Escape) { CloseViewer(); }
            else if (key == Key.Left) { Step(-1); }
            else if (key == Key.Right) { Step(1); }
            else { return false; }

            return true;
        }
    }
}
