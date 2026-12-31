using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml;
using Playnite.SDK.Data;

namespace PlayniteHome
{
    // Ein Spiel aus einem Abo
    public class SubscriptionGame
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Level { get; set; } // zweite Zeile, z. B. "EA Play Pro"
        public string Url { get; set; }
        public string Image { get; set; }
        public DateTime? Since { get; set; }
        public DateTime? Until { get; set; }
        public DateTime? Released { get; set; }
    }

    public class EaPage
    {
        public int totalItems { get; set; }
        public List<Dictionary<string, object>> items { get; set; }
    }

    public class UbisoftPage
    {
        public int nbHits { get; set; }
        public List<Dictionary<string, object>> hits { get; set; }
    }

    // Quellen fuer die Kachel "Abonnements", alle ohne API-Schluessel des Nutzers.
    // Keine davon ist offiziell dokumentiert
    internal static class SubscriptionSources
    {
        private class Client : WebClient
        {
            public int Timeout = 30000;

            protected override WebRequest GetWebRequest(Uri address)
            {
                var request = base.GetWebRequest(address);
                var http = request as HttpWebRequest;
                if (http != null)
                {
                    http.Timeout = Timeout;
                    http.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                }

                return request;
            }
        }

        // Austauschbar, damit sich das Auswerten ohne Internet pruefen laesst
        internal static Func<string, string> Download = Request;

        public static byte[] DownloadData(Uri uri)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var client = new Client { Timeout = 10000 }) // danach folgt ein neuer Versuch
            {
                client.Headers[HttpRequestHeader.UserAgent] = "PlayniteHome/0.61";
                return client.DownloadData(uri);
            }
        }

        private static string Request(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var client = new Client())
            {
                if (url.StartsWith("https://raw.githubusercontent.com/"))
                {
                    client.Timeout = 10000; // dort gibt es einen Ausweichweg
                }

                client.Encoding = Encoding.UTF8;
                client.Headers[HttpRequestHeader.UserAgent] = "PlayniteHome/0.61";
                return client.DownloadString(url);
            }
        }

        // Name der Liste in der Datei auf GitHub. EA und Ubisoft fragt jeder selbst ab
        public static string SharedKey(string key, string culture)
        {
            return key == "Prime" ? "prime"
                : key != "GamePass" ? null
                : culture.StartsWith("de", StringComparison.OrdinalIgnoreCase) ? "gamepass-de" : "gamepass-en";
        }

        public static Task<ListResult> LoadAsync(string key, string culture, bool force)
        {
            var shared = SharedKey(key, culture);
            if (shared != null)
            {
                return SharedLists.LoadAsync(shared, force, () => key == "Prime" ? LoadPrime() : LoadGamePass(culture));
            }

            return Task.Run(() => new ListResult
            {
                Games = key == "Ea" ? LoadEa(culture) : LoadUbisoft(culture),
                AsOf = DateTime.Now
            });
        }

        private static List<SubscriptionGame> LoadGamePass(string culture)
        {
            return GamePassService.LoadAsync(culture).GetAwaiter().GetResult().Select(g => new SubscriptionGame
            {
                Title = g.Title,
                Level = "PC Game Pass",
                Since = g.Added,
                Url = g.Url,
                Image = g.Image
            }).ToList();
        }

        // Zuerst, was neu dazugekommen ist, danach nach Erscheinungsdatum
        private static List<SubscriptionGame> Newest(IEnumerable<SubscriptionGame> games)
        {
            return games.OrderByDescending(g => g.Since ?? DateTime.MinValue)
                .ThenByDescending(g => g.Released ?? DateTime.MinValue).ToList();
        }

        private static string Text(Dictionary<string, object> item, string name)
        {
            object value;
            return item.TryGetValue(name, out value) && value != null ? value.ToString() : "";
        }

        private static DateTime? Date(Dictionary<string, object> item, string name)
        {
            object value;
            if (!item.TryGetValue(name, out value) || value == null)
            {
                return null;
            }

            if (value is DateTime)
            {
                return (DateTime)value;
            }

            DateTime date;
            return DateTime.TryParse(value.ToString(), CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out date) ? date : (DateTime?)null;
        }

        // ---- EA Play und EA Play Pro (Schnittstelle der EA-Webseite) ----

        private static List<SubscriptionGame> LoadEa(string culture)
        {
            var language = culture.Substring(0, 2).ToLowerInvariant();
            try
            {
                return LoadEa(culture, language);
            }
            catch (WebException ex)
            {
                if (language == "en")
                {
                    throw;
                }

                Log.Warn(ex, "EA Play auf " + language + " nicht abrufbar, nehme die englische Liste");
                return LoadEa(culture, "en");
            }
        }

        private static List<SubscriptionGame> LoadEa(string culture, string language)
        {
            var result = new Dictionary<string, SubscriptionGame>();
            // Pro enthaelt auch alles aus EA Play; die kleinere Stufe zaehlt
            foreach (var level in new[] { "ea-play", "ea-play-pro" })
            {
                foreach (var item in EaItems(level, language))
                {
                    var slug = Text(item, "slug");
                    var title = Text(item, "title");
                    var id = Text(item, "franchiseSlug") + "/" + slug;
                    if (slug == "" || title == "" || result.ContainsKey(id))
                    {
                        continue;
                    }

                    result[id] = new SubscriptionGame
                    {
                        Id = id,
                        Title = title,
                        Level = level == "ea-play" ? "EA Play" : "EA Play Pro",
                        Released = Date(item, "releaseDate"),
                        Url = "https://www.ea.com/" + culture.ToLowerInvariant() + "/games/" + id.TrimStart('/'),
                        Image = EaImage(item)
                    };
                }
            }

            var games = result.Values.ToList();
            KnownSubscriptions.Mark("ea", games);
            return Newest(games);
        }

        private static List<Dictionary<string, object>> EaItems(string level, string language)
        {
            var all = new List<Dictionary<string, object>>();
            for (var page = 0; page < 20; page++)
            {
                var data = Serialization.FromJson<EaPage>(Download(
                    "https://drop-api.ea.com/game/list/subscription?subscriptionLevel=" + level +
                    "&limit=20&offset=" + all.Count + "&locale=" + language)); // mehr als 20 lehnt EA mit Fehler 400 ab
                if (data == null || data.items == null)
                {
                    throw new InvalidDataException("EA: " + Loc.T("LOCPH_SubsUnexpected"));
                }

                all.AddRange(data.items);
                if (data.items.Count == 0 || all.Count >= data.totalItems)
                {
                    break;
                }
            }

            return all;
        }

        // Das Bild steht je nach Spiel unter verschiedenen Namen; Logos taugen nicht als Vorschau
        private static string EaImage(Dictionary<string, object> item)
        {
            return Regex.Matches(Serialization.ToJson(item).Replace("\\/", "/").Replace("\\u0026", "&"),
                    "\"(https://[^\"\\s]+?\\.(?:jpe?g|png)[^\"\\s]*)\"", RegexOptions.IgnoreCase)
                .Cast<Match>().Select(m => m.Groups[1].Value)
                .Where(url => url.IndexOf("logo", StringComparison.OrdinalIgnoreCase) < 0)
                .OrderByDescending(url => url.IndexOf("16x9", StringComparison.OrdinalIgnoreCase) >= 0)
                .FirstOrDefault();
        }

        // ---- Ubisoft+ (Suche im Ubisoft Store) ----

        private static List<SubscriptionGame> LoadUbisoft(string culture)
        {
            if (!culture.StartsWith("de", StringComparison.OrdinalIgnoreCase))
            {
                return LoadUbisoft("us", "en_US", "release_date");
            }

            try
            {
                return LoadUbisoft("de", "de_DE", "best_sellers");
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Ubisoft+ fuer Deutschland nicht abrufbar, nehme die US-Liste");
                return LoadUbisoft("us", "en_US", "release_date");
            }
        }

        private static List<SubscriptionGame> LoadUbisoft(string country, string language, string order)
        {
            // Den oeffentlichen Suchschluessel nennt die Seite selbst, er kann sich also aendern
            var page = Download("https://store.ubisoft.com/" + country + "/ubisoftplus/games?lang=" + language);
            var key = Regex.Match(page, "algolia[-_]?api[-_]?key[\"'\\s]*[=:]\\s*[\"']([a-f0-9]{32})[\"']", RegexOptions.IgnoreCase);
            var app = Regex.Match(page, "algolia[-_]?app[-_]?id[\"'\\s]*[=:]\\s*[\"']([A-Z0-9]{10})[\"']", RegexOptions.IgnoreCase);
            if (!key.Success || !app.Success)
            {
                throw new InvalidDataException("Ubisoft: " + Loc.T("LOCPH_SubsUnexpected"));
            }

            var data = Serialization.FromJson<UbisoftPage>(Download(
                "https://" + app.Groups[1].Value.ToLowerInvariant() + "-dsn.algolia.net/1/indexes/production__" + country +
                "_ubisoft__products__" + language + "__" + order + "?query=&hitsPerPage=1000&facetFilters=" +
                Uri.EscapeDataString("[[\"partOfUbisoftPlus:true\"]]") +
                "&x-algolia-api-key=" + key.Groups[1].Value + "&x-algolia-application-id=" + app.Groups[1].Value));
            if (data == null || data.hits == null || data.hits.Count == 0)
            {
                throw new InvalidDataException("Ubisoft: " + Loc.T("LOCPH_SubsUnexpected"));
            }

            var games = new Dictionary<string, SubscriptionGame>(StringComparer.OrdinalIgnoreCase);
            foreach (var hit in data.hits)
            {
                var id = Text(hit, "id");
                var title = Text(hit, "title");
                var platform = Text(hit, "Platform");
                var released = Date(hit, "release_date");
                if (id == "" || title == "" ||
                    Text(hit, "product_type").IndexOf("DLC", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (platform != "" && platform.IndexOf("PC", StringComparison.Ordinal) < 0) ||
                    Text(hit, "preorder").Equals("true", StringComparison.OrdinalIgnoreCase) ||
                    released > DateTime.UtcNow)
                {
                    continue;
                }

                var offers = Text(hit, "partofSubscriptionOffer");
                var level = offers.Contains("Classics") ? "Ubisoft+ Classics" : offers.Contains("Premium") ? "Ubisoft+ Premium" : "Ubisoft+";

                // Mehrere Editionen eines Spiels nur einmal zeigen
                SubscriptionGame known;
                if (games.TryGetValue(title, out known))
                {
                    if (level == "Ubisoft+ Classics")
                    {
                        known.Level = level;
                    }

                    continue;
                }

                var link = Text(hit, "link");
                var image = Text(hit, "image_link");
                games[title] = new SubscriptionGame
                {
                    Id = title.ToLowerInvariant(),
                    Title = title,
                    Level = level,
                    Released = released,
                    Url = link.StartsWith("https://store.ubisoft.com/")
                        ? link : "https://store.ubisoft.com/" + country + "/game/" + Uri.EscapeDataString(id) + ".html",
                    Image = image.StartsWith("https://") ? image : null
                };
            }

            var list = games.Values.ToList();
            KnownSubscriptions.Mark("ubisoft-" + country, list);
            return Newest(list);
        }

        // ---- Prime Gaming: Spiele zum Behalten, kein Luna-Streaming (Feed von LootScraper) ----

        private static List<SubscriptionGame> LoadPrime()
        {
            var document = new XmlDocument { XmlResolver = null };
            document.LoadXml(Download("https://feed.eikowagenknecht.com/lootscraper_amazon_game.xml").TrimStart('\uFEFF'));

            var games = new List<SubscriptionGame>();
            foreach (XmlNode entry in document.SelectNodes("/*[local-name()='feed']/*[local-name()='entry']"))
            {
                var title = entry.SelectSingleNode("*[local-name()='title']");
                var link = entry.SelectSingleNode("*[local-name()='link']/@href");
                var content = entry.SelectSingleNode("*[local-name()='content']");
                if (title == null || link == null || content == null)
                {
                    continue;
                }

                var until = PrimeDate(content.InnerText, "to");
                if (until < DateTime.UtcNow)
                {
                    continue;
                }

                // Amazon liefert sonst WebP, das Windows nicht ueberall anzeigen kann
                var image = content.SelectSingleNode(".//*[local-name()='img']/@src");
                var url = link.Value;
                games.Add(new SubscriptionGame
                {
                    Title = Regex.Replace(title.InnerText.Trim(), @"^Amazon Prime \([^)]*\) - ", ""),
                    Level = PrimeShop(url),
                    Since = PrimeDate(content.InnerText, "from"),
                    Until = until,
                    Url = url,
                    Image = image == null || !image.Value.StartsWith("https://") ? null
                        : Regex.Replace(image.Value, @"\._[^/]*_\.jpg", "._SX200_.jpg")
                });
            }

            return games.OrderByDescending(g => g.Since ?? DateTime.MinValue).ToList();
        }

        // Wo das Spiel danach liegt, steht nur im Link: /claims/unrailed-epic/dp/...
        private static string PrimeShop(string url)
        {
            var match = Regex.Match(url, @"/claims/[^/?]*-(epic|gog|aga|legacy)(?:[/?]|$)", RegexOptions.IgnoreCase);
            switch (match.Groups[1].Value.ToLowerInvariant())
            {
                case "epic": return "Epic Games Store";
                case "gog": return "GOG";
                case "aga": return "Amazon Games";
                case "legacy": return "Legacy Games";
                default: return "Prime Gaming";
            }
        }

        private static DateTime? PrimeDate(string text, string name)
        {
            var match = Regex.Match(text, "Offer valid " + name + @":\s*(\d{4}-\d\d-\d\d \d\d:\d\d)");
            DateTime date;
            return match.Success && DateTime.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out date) ? date : (DateTime?)null;
        }
    }

    // EA und Ubisoft nennen kein Aufnahmedatum. Deshalb steht in subscriptions.json, welche Spiele
    // schon bekannt sind und seit wann. Beim ersten Abruf gibt es noch kein Datum
    internal static class KnownSubscriptions
    {
        private static readonly object sync = new object();
        private static string path;

        public static void Init(string folder)
        {
            path = Path.Combine(folder, "subscriptions.json");
        }

        public static void Mark(string source, List<SubscriptionGame> games)
        {
            if (path == null || games.Count == 0)
            {
                return;
            }

            lock (sync)
            {
                try
                {
                    var all = File.Exists(path)
                        ? Serialization.FromJson<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(path)) : null;
                    all = all ?? new Dictionary<string, Dictionary<string, string>>();
                    Dictionary<string, string> known;
                    var first = !all.TryGetValue(source, out known) || known == null;
                    known = known ?? new Dictionary<string, string>();

                    var today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    var next = new Dictionary<string, string>();
                    foreach (var game in games)
                    {
                        string since;
                        if (!known.TryGetValue(game.Id, out since))
                        {
                            since = first ? "" : today;
                        }

                        next[game.Id] = since;
                        DateTime date;
                        if (DateTime.TryParseExact(since, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                        {
                            game.Since = date;
                        }
                    }

                    // Fehlt ploetzlich viel, war die Antwort wohl unvollstaendig: nichts vergessen
                    if (games.Count < known.Count * 0.7)
                    {
                        foreach (var old in known.Where(x => !next.ContainsKey(x.Key)))
                        {
                            next[old.Key] = old.Value;
                        }
                    }

                    all[source] = next;
                    File.WriteAllText(path, Serialization.ToJson(all));
                }
                catch (Exception ex)
                {
                    Log.Warn(ex, "Bekannte Abo-Spiele nicht lesbar oder nicht speicherbar");
                }
            }
        }
    }
}
