using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using Playnite.SDK;
using Playnite.SDK.Data;

namespace PlayniteHome
{
    // Antwort von GitHub, nur die benoetigten Felder
    public class GitHubAsset
    {
        public string name { get; set; }
        public string browser_download_url { get; set; }
    }

    public class GitHubRelease
    {
        public string tag_name { get; set; }
        public List<GitHubAsset> assets { get; set; }
    }

    internal class UpdateInfo
    {
        public Version Latest;
        public string Url; // null, wenn keine neuere Version vorliegt
    }

    internal static class UpdateService
    {
        private const string LatestUrl = "https://api.github.com/repos/Dixon40/PlayniteHome/releases/latest";
        private const string DownloadPrefix = "https://github.com/Dixon40/PlayniteHome/releases/download/";

        private static WebClient CreateClient()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var client = new WebClient { Encoding = Encoding.UTF8 };
            client.Headers[HttpRequestHeader.UserAgent] = "PlayniteHome";
            return client;
        }

        private static GitHubRelease cached;
        private static DateTime cachedAt;

        // Die Startseite nutzt eine Stunde lang die letzte Antwort, GitHub begrenzt die Anfragen
        private static GitHubRelease Latest(bool fresh)
        {
            var release = cached;
            if (!fresh && release != null && DateTime.UtcNow - cachedAt < TimeSpan.FromHours(1))
            {
                return release;
            }

            using (var client = CreateClient())
            {
                release = Serialization.FromJson<GitHubRelease>(client.DownloadString(LatestUrl));
            }

            cachedAt = DateTime.UtcNow;
            cached = release;
            return release;
        }

        public static UpdateInfo Check(Version installed, bool fresh)
        {
            var release = Latest(fresh);
            var latest = new Version(release.tag_name.TrimStart('v', 'V'));
            var info = new UpdateInfo { Latest = latest };
            if (latest > installed && release.assets != null)
            {
                var asset = release.assets.FirstOrDefault(a => a.name != null &&
                        a.name.EndsWith(".pext", StringComparison.OrdinalIgnoreCase) &&
                        a.browser_download_url != null &&
                        a.browser_download_url.StartsWith(DownloadPrefix, StringComparison.OrdinalIgnoreCase));
                info.Url = asset == null ? null : asset.browser_download_url;
            }

            return info;
        }

        public static string Download(UpdateInfo info)
        {
            var path = Path.Combine(Path.GetTempPath(), "PlayniteHome-" + info.Latest + ".pext");
            using (var client = CreateClient())
            {
                client.DownloadFile(info.Url, path);
            }

            return path;
        }

        // Playnite fragt selbst nach, installiert und bietet den Neustart an
        public static void Install(IPlayniteAPI api, string path)
        {
            var exe = Path.Combine(api.Paths.ApplicationPath, "Playnite.DesktopApp.exe");
            Process.Start(exe, "--installext \"" + path + "\"");
        }
    }
}
