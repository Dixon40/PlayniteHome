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
        }

        private static readonly Guid SteamPlugin = new Guid("cb91dfc9-b977-43bf-8e70-55f4e7e9b3b8");
        private const long CacheLimit = 300L * 1024 * 1024;
        private static string folder;
        private static string localRoot;

        private readonly StackPanel host;
        private readonly IPlayniteAPI api;
        private readonly List<MediaElement> players = new List<MediaElement>();
        private int version;

        public DescriptionView(StackPanel host, IPlayniteAPI api)
        {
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
            host.Children.Clear();
        }

        // Groessere Bilder und Videos werden auf diese Breite verkleinert
        public int MaxMediaWidth { get; set; }

        public async void Show(Game game, bool animations)
        {
            try
            {
                Clear();
                var current = version;
                var appId = SteamAppId(game);
                var list = Build(ExpandPlaceholders(game.Description, appId));
                if (list.Count == 0) { appId = null; }

                // Zuerst die Standbilder, danach werden sie durch die Animationen ersetzt
                foreach (var media in list)
                {
                    if (media.Image == null) { continue; }

                    var file = await Fetch(media.Image);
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
                media.Box.Child = new Image { Source = bitmap, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
            }
            catch (Exception ex)
            {
                // z. B. AVIF ohne passenden Windows-Codec
                Log.Error(ex, "Playnite Home");
            }
        }

        private void ShowVideo(Media media, string file)
        {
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
                media.Box.Child = still;
            };

            players.Add(player);
            media.Box.Child = player;
            player.Play();
            if (!host.IsVisible) { player.Pause(); }
        }
    }
}
