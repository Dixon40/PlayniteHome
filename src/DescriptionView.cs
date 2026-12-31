using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Playnite.SDK;
using Playnite.SDK.Data;
using Playnite.SDK.Models;

namespace PlayniteHome
{
    public class SteamAppInfo
    {
        public bool success { get; set; }
        public SteamAppData data { get; set; }
    }

    public class SteamAppData
    {
        public string about_the_game { get; set; }
    }

    // Beschreibung mit Grafiken und Animationen (Video-Clips von Steam)
    internal sealed class DescriptionView
    {
        private sealed class Media
        {
            public string Image;
            public string Video;
            public Border Box;

            // Fuer den Ruhemodus: was gerade gezeigt wird
            public string ImageFile;
            public string VideoFile;
        }

        private static readonly Guid SteamPlugin = new Guid("cb91dfc9-b977-43bf-8e70-55f4e7e9b3b8");
        private const long CacheLimit = 300L * 1024 * 1024;
        private static string folder;
        private static string localRoot;

        private readonly StackPanel host;
        private readonly IPlayniteAPI api;
        private readonly List<MediaElement> players = new List<MediaElement>();
        private readonly HashSet<Border> mediaBoxes = new HashSet<Border>();
        private readonly RestGate gate;
        private List<Media> shown = new List<Media>();
        private bool animate;
        private int version;

        public DescriptionView(StackPanel host, IPlayniteAPI api, RestGate gate)
        {
            this.gate = gate;
            this.host = host;
            this.api = api;
            // Lokale Bilder nur aus dem Playnite-Datenordner
            localRoot = Path.GetFullPath(api.Paths.ConfigurationPath).TrimEnd('\\') + "\\";
            host.IsVisibleChanged += (s, e) =>
            {
                foreach (var player in players)
                {
                    if (host.IsVisible) { player.Play(); }
                    else { player.Pause(); }
                }
            };
        }

        public static void Init(string dataPath)
        {
            folder = Path.Combine(dataPath, "mediacache");
            try
            {
                if (!Directory.Exists(folder)) { return; }

                long size = 0;
                foreach (var file in new DirectoryInfo(folder).GetFiles().OrderByDescending(f => f.LastWriteTimeUtc))
                {
                    size += file.Length;
                    if (size > CacheLimit || file.Extension == ".tmp") { file.Delete(); }
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Playnite Home");
            }
        }

        public void Clear()
        {
            version++;
            foreach (var player in players) { player.Close(); }
            players.Clear();
            shown = new List<Media>();
            host.Children.Clear();
        }

        // Bilder, GIFs und Videos freigeben. Die Felder behalten ihre Hoehe, damit nichts verrutscht
        public void Rest()
        {
            foreach (var player in players) { player.Close(); }
            players.Clear();
            foreach (var media in shown)
            {
                if (media.Box.Child == null) { continue; }

                media.Box.MinHeight = media.Box.ActualHeight;
                media.Box.MinWidth = media.Box.ActualWidth;
                media.Box.Child = null;
            }
        }

        public void Wake()
        {
            foreach (var media in shown)
            {
                ShowImage(media, media.ImageFile, animate);
                if (media.VideoFile == null) { FreeSize(media.Box); }
                else { ShowVideo(media, media.VideoFile); }
            }
        }

        private static void FreeSize(Border box)
        {
            box.ClearValue(FrameworkElement.MinHeightProperty);
            box.ClearValue(FrameworkElement.MinWidthProperty);
        }

        // Groessere Bilder und Videos werden auf diese Breite verkleinert
        public int MaxMediaWidth { get; set; }

        // Darstellung aus dem Menue: zusaetzliche Schriftgroesse (0 bis 6) und
        // Ausrichtung (0 = wie in der Beschreibung, 1 = Medien mittig, 2 = alles mittig)
        private int fontStep;
        private int alignMode;

        // Aendert nur die Anzeige. Nichts wird neu geladen, Videos laufen weiter
        public void SetLook(int step, int align)
        {
            fontStep = Math.Max(0, Math.Min(6, step));
            alignMode = Math.Max(0, Math.Min(2, align));
            ApplyLook();
        }

        private void ApplyLook()
        {
            foreach (FrameworkElement element in host.Children)
            {
                var text = element as TextBlock;
                if (text != null)
                {
                    // Der urspruengliche Wert wird im Tag gemerkt
                    if (!(text.Tag is TextAlignment)) { text.Tag = text.TextAlignment; }

                    // Eingerueckte Aufzaehlungen bleiben, wie sie sind
                    text.TextAlignment = alignMode == 2 && text.Margin.Left == 0 ? TextAlignment.Center : (TextAlignment)text.Tag;

                    text.ClearValue(TextBlock.FontSizeProperty);
                    if (fontStep > 0) { text.FontSize = text.FontSize + fontStep; }
                    Resize(text.Inlines);
                    continue;
                }

                // Nur Bilder und Videos, keine Trennlinien oder Abstaende
                var box = element as Border;
                if (box == null || !mediaBoxes.Contains(box)) { continue; }

                if (!(box.Tag is HorizontalAlignment)) { box.Tag = box.HorizontalAlignment; }
                box.HorizontalAlignment = alignMode > 0 ? HorizontalAlignment.Center : (HorizontalAlignment)box.Tag;
            }
        }

        // Ueberschriften haben eine feste Groesse und wachsen deshalb einzeln mit
        private void Resize(InlineCollection inlines)
        {
            foreach (var inline in inlines)
            {
                var span = inline as Span;
                if (span != null)
                {
                    Resize(span.Inlines);
                    continue;
                }

                var run = inline as Run;
                if (run == null) { continue; }

                if (!(run.Tag is double))
                {
                    var local = run.ReadLocalValue(TextElement.FontSizeProperty);
                    if (!(local is double)) { continue; }

                    run.Tag = local;
                }

                run.FontSize = (double)run.Tag + fontStep;
            }
        }

        public async void Show(Game game, bool animations)
        {
            try
            {
                Clear();
                var current = version;
                var appId = SteamAppId(game);
                var list = Build(ExpandPlaceholders(game.Description, appId));
                shown = list;
                animate = animations;
                if (list.Count == 0) { appId = null; }
                ApplyLook();

                // Zuerst die Standbilder, danach werden sie durch die Animationen ersetzt
                foreach (var media in list)
                {
                    if (media.Image == null) { continue; }

                    var file = await Fetch(media.Image);
                    await gate.Awake;
                    if (current != version) { return; }
                    ShowImage(media, file, animations);
                }

                if (!animations) { return; }

                if (appId != null)
                {
                    var language = api.ApplicationSettings.Language;
                    var german = language != null && language.StartsWith("de", StringComparison.OrdinalIgnoreCase);
                    var videos = await Task.Run(() => SteamVideos(appId, german ? "german" : "english"));
                    if (current != version) { return; }

                    foreach (var media in list.Where(m => m.Video == null))
                    {
                        string video;
                        if (videos.TryGetValue(Key(media.Image), out video)) { media.Video = video; }
                    }
                }

                foreach (var media in list)
                {
                    if (media.Video == null) { continue; }

                    var file = await Fetch(media.Video);
                    await gate.Awake;
                    if (current != version) { return; }
                    ShowVideo(media, file);
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Playnite Home");
            }
        }

        // Manche Beschreibungen enthalten "{STEAM_APP_IMAGE}/extras/x.gif" statt einer Adresse,
        // teils als blossen Text ohne <img>
        private static string ExpandPlaceholders(string html, string appId)
        {
            if (html == null || appId == null) { return html; }

            var root = "https://cdn.akamai.steamstatic.com/steam/apps/" + appId;
            html = Regex.Replace(html, @"(?<![""'=])\{STEAM_APP_IMAGE\}(/[^\s<""']+)", "<img src=\"" + root + "$1\">");
            return html.Replace("{STEAM_APP_IMAGE}", root);
        }

        // Text und Medien in der urspruenglichen Reihenfolge
        private List<Media> Build(string html)
        {
            var list = new List<Media>();
            mediaBoxes.Clear();
            HtmlBlocks.Build(html ?? "", host, (tag, video) =>
            {
                var media = new Media { Box = new Border { Margin = new Thickness(0, 8, 0, 8), HorizontalAlignment = HorizontalAlignment.Left } };
                if (video)
                {
                    media.Image = Url(tag, "poster", null);
                    media.Video = Url(tag, "src", ".mp4");
                }
                else
                {
                    media.Image = Url(tag, "src", null);
                }

                if (media.Image == null && media.Video == null) { return null; }

                int width;
                if (!int.TryParse(HtmlBlocks.Attribute(tag, "width"), out width) || width <= 0) { width = int.MaxValue; }
                media.Box.MaxWidth = Math.Min(width, Math.Max(300, MaxMediaWidth));

                list.Add(media);
                mediaBoxes.Add(media.Box);
                return media.Box;
            });

            if (host.Children.Count == 0)
            {
                host.Children.Add(new TextBlock { Text = Loc.T("LOCPH_NoDescription"), TextWrapping = TextWrapping.Wrap });
            }

            return list;
        }

        private static string Url(string tag, string attribute, string extension)
        {
            foreach (var url in HtmlBlocks.Attributes(tag, attribute).Select(x => x.StartsWith("//") ? "https:" + x : x))
            {
                Uri uri;
                if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) { continue; }
                if (uri.IsFile ? !IsLocalData(uri) : uri.Scheme != "http" && uri.Scheme != "https") { continue; }
                if (extension != null && !uri.AbsolutePath.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) { continue; }

                return url;
            }

            return null;
        }

        private static bool IsLocalData(Uri uri)
        {
            return !uri.IsUnc && Path.GetFullPath(uri.LocalPath).StartsWith(localRoot, StringComparison.OrdinalIgnoreCase);
        }

        // "abc.poster.avif", "abc.mp4" und "abc.gif" gehoeren zusammen
        private static string Key(string url)
        {
            var path = new Uri(url).AbsolutePath;
            var name = path.Substring(path.LastIndexOf('/') + 1);
            var dot = name.IndexOf('.');
            return (dot > 0 ? name.Substring(0, dot) : name).ToLowerInvariant();
        }

        private static string SteamAppId(Game game)
        {
            int number;
            if (game.PluginId == SteamPlugin && int.TryParse(game.GameId, out number)) { return game.GameId; }

            // Auch Spiele aus anderen Quellen, deren Beschreibung von Steam stammt
            var match = Regex.Match(game.Description ?? "", @"steamstatic\.com/[^""'\s]*?/apps/(\d+)/", RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value : null;
        }

        private static Dictionary<string, string> SteamVideos(string appId, string language)
        {
            var videos = new Dictionary<string, string>();
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                string json;
                using (var client = new WebClient { Encoding = Encoding.UTF8 })
                {
                    json = client.DownloadString("https://store.steampowered.com/api/appdetails?appids=" + appId + "&l=" + language);
                }

                var apps = Serialization.FromJson<Dictionary<string, SteamAppInfo>>(json);
                SteamAppInfo app;
                if (apps == null || !apps.TryGetValue(appId, out app) || !app.success || app.data == null) { return videos; }

                foreach (Match match in Regex.Matches(app.data.about_the_game ?? "", @"<video\b.*?</video>",
                    RegexOptions.IgnoreCase | RegexOptions.Singleline))
                {
                    var video = Url(match.Value, "src", ".mp4");
                    if (video != null) { videos[Key(video)] = video; }
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Playnite Home");
            }

            return videos;
        }

        // Laedt eine Datei in den Zwischenspeicher, null wenn das nicht geht
        internal static Task<string> Fetch(string url)
        {
            return Task.Run(() =>
            {
                try
                {
                    var source = new Uri(url);
                    if (source.IsFile) { return File.Exists(source.LocalPath) ? source.LocalPath : null; }

                    string name;
                    using (var sha = SHA1.Create())
                    {
                        name = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(url))).Replace("-", "");
                    }

                    var extension = Path.GetExtension(new Uri(url).AbsolutePath);
                    var file = Path.Combine(folder, name + extension);
                    if (File.Exists(file)) { return file; }

                    Directory.CreateDirectory(folder);
                    var temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    using (var client = new WebClient())
                    {
                        client.DownloadFile(url, temp);
                    }

                    if (File.Exists(file)) { File.Delete(temp); }
                    else { File.Move(temp, file); }

                    return file;
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Playnite Home");
                    return null;
                }
            });
        }

        private static void ShowImage(Media media, string file, bool animations)
        {
            media.ImageFile = file;
            if (file == null) { return; }

            try
            {
                if (animations && file.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
                {
                    media.Box.Child = new GifImage(file);
                    return;
                }

                var bitmap = new BitmapImage();
                using (var stream = File.OpenRead(file))
                {
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.StreamSource = stream;
                    bitmap.EndInit();
                }

                bitmap.Freeze();
                BitmapSource picture = bitmap;
                if (file.EndsWith(".avif", StringComparison.OrdinalIgnoreCase))
                {
                    picture = WithAlpha(bitmap, file);
                }

                media.Box.Child = new Image { Source = picture, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
            }
            catch (Exception ex)
            {
                // z. B. AVIF ohne passenden Windows-Codec
                Log.Error(ex, "Playnite Home");
            }
        }

        // Windows zeigt transparente Stellen von AVIF-Bildern weiss: Transparenz nachtragen
        private static BitmapSource WithAlpha(BitmapSource color, string file)
        {
            try
            {
                var patched = AvifContainer.AlphaAsPrimary(File.ReadAllBytes(file));
                if (patched == null) { return color; }

                BitmapSource alpha;
                using (var stream = new MemoryStream(patched))
                {
                    alpha = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                }

                if (alpha.PixelWidth != color.PixelWidth || alpha.PixelHeight != color.PixelHeight) { return color; }

                var width = color.PixelWidth;
                var height = color.PixelHeight;
                var stride = width * 4;
                var pixels = new byte[stride * height];
                var mask = new byte[stride * height];
                new FormatConvertedBitmap(color, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, stride, 0);
                new FormatConvertedBitmap(alpha, PixelFormats.Bgra32, null, 0).CopyPixels(mask, stride, 0);

                // Hat der Decoder die Transparenz schon geliefert, bleibt sie unveraendert
                for (var i = 3; i < pixels.Length; i += 4)
                {
                    if (pixels[i] != 255) { return color; }
                }

                for (var i = 0; i < pixels.Length; i += 4)
                {
                    pixels[i + 3] = mask[i + 1];
                }

                var result = BitmapSource.Create(width, height, color.DpiX, color.DpiY, PixelFormats.Bgra32, null, pixels, stride);
                result.Freeze();
                return result;
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Transparenz nicht lesbar: " + file);
                return color;
            }
        }

        private void ShowVideo(Media media, string file)
        {
            media.VideoFile = file;
            if (file == null) { return; }

            var still = media.Box.Child;
            var player = new MediaElement
            {
                LoadedBehavior = MediaState.Manual,
                UnloadedBehavior = MediaState.Manual,
                IsMuted = true,
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                Source = new Uri(file)
            };
            player.MediaOpened += (s, e) => FreeSize(media.Box);
            player.MediaEnded += (s, e) =>
            {
                player.Position = TimeSpan.FromMilliseconds(1);
                player.Play();
            };
            player.MediaFailed += (s, e) =>
            {
                Log.Error(e.ErrorException, "Playnite Home");
                players.Remove(player);
                player.Close();
                media.VideoFile = null;
                media.Box.Child = still;
                FreeSize(media.Box);
            };

            players.Add(player);
            media.Box.Child = player;
            player.Play();
            if (!host.IsVisible) { player.Pause(); }
        }
    }
}
