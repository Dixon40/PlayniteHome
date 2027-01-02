using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using Playnite.SDK;
using Playnite.SDK.Data;

namespace PlayniteHome
{
    public class Giveaway
    {
        public string title { get; set; }
        public string thumbnail { get; set; }
        public string platforms { get; set; }
        public string end_date { get; set; }
        public string open_giveaway_url { get; set; }
        public string description { get; set; }
        public string instructions { get; set; }
    }

    public class GiveawayCard : INotifyPropertyChanged
    {
        private object image;

        public event PropertyChangedEventHandler PropertyChanged;

        public string Title { get; set; }
        public string Shop { get; set; }
        public string Until { get; set; }

        // Steht hinter dem Store in derselben Zeile
        public string UntilText
        {
            get { return string.IsNullOrEmpty(Until) ? "" : string.IsNullOrEmpty(Shop) ? Until : "  \u00B7  " + Until; }
        }

        public string Url { get; set; }

        internal string ImageUrl { get; set; }

        // Kommt nach, sobald das Bild geladen ist
        public object Image
        {
            get { return image; }
            set
            {
                image = value;
                var changed = PropertyChanged;
                if (changed != null)
                {
                    changed(this, new PropertyChangedEventArgs("Image"));
                }
            }
        }
    }

    // Kostenlose Spiele (Daten von GamerPower.com)
    internal static class GiveawayService
    {
        private const string Url =
            "https://www.gamerpower.com/api/filter?platform=steam.epic-games-store.gog.drm-free&type=game&sort-by=date";

        public static Task<ListResult> LoadAsync(bool force)
        {
            return SharedLists.LoadAsync("free", force, () => LoadDirect().Select(x => new SubscriptionGame
            {
                Title = x.title,
                Level = Shops(x),
                Until = SharedLists.Date(x.end_date),
                Url = x.open_giveaway_url,
                Image = x.thumbnail
            }).ToList());
        }

        private static List<Giveaway> LoadDirect()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var client = new WebClient())
            {
                client.Encoding = Encoding.UTF8;
                client.Headers[HttpRequestHeader.UserAgent] = "PlayniteHome/0.5";
                var json = client.DownloadString(Url).Trim();

                // Ohne Angebote kommt ein Statusobjekt statt einer Liste
                if (!json.StartsWith("["))
                {
                    return new List<Giveaway>();
                }

                return Serialization.FromJson<List<Giveaway>>(json)
                    .Where(x => !IsMobile(x) && (IsKnownShop(x) || IsIndieGala(x)))
                    .ToList();
            }
        }

        private static bool Contains(string text, string part)
        {
            return text != null && text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Reine Handyspiele, z. B. die Mobile-Aktionen im Epic Games Store
        private static bool IsMobile(Giveaway x)
        {
            if (Contains(x.title, "(Android") || Contains(x.title, "(iOS") || Contains(x.title, "(Mobile"))
            {
                return true;
            }

            return (Contains(x.platforms, "Android") || Contains(x.platforms, "iOS")) && !Contains(x.platforms, "PC");
        }

        private static bool IsKnownShop(Giveaway x)
        {
            return Contains(x.platforms, "Steam") || Contains(x.platforms, "Epic Games Store") || Contains(x.platforms, "GOG");
        }

        // GamerPower fuehrt IndieGala nicht als Plattform, sondern unter DRM-Free mit dem Namen im Text
        private static bool IsIndieGala(Giveaway x)
        {
            return Contains(x.title, "IndieGala") || Contains(x.description, "IndieGala") ||
                Contains(x.instructions, "IndieGala");
        }

        public static string Shops(Giveaway x)
        {
            if (IsIndieGala(x))
            {
                return "IndieGala";
            }

            var text = x.platforms ?? "";
            var shops = new[] { "Steam", "Epic Games Store", "GOG" }
                .Where(s => text.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            return shops.Count > 0 ? string.Join(", ", shops) : text;
        }

        public static string Until(DateTime? date)
        {
            return date != null ? Loc.F("LOCPH_Until", Loc.Date(date.Value)) : Loc.T("LOCPH_NoEndDate");
        }
    }

    public class GamePassEntry
    {
        public string id { get; set; }
    }

    public class GamePassImage
    {
        public string URI { get; set; }
    }

    public class GamePassPass
    {
        public DateTime? EntryDateUTC { get; set; }
    }

    public class GamePassProduct
    {
        public string StoreId { get; set; }
        public string ProductTitle { get; set; }
        public string ProductType { get; set; }
        public GamePassImage ImageHero { get; set; }
        public GamePassImage ImageTile { get; set; }
        public Dictionary<string, GamePassPass> PassMetadataByPassProductId { get; set; }
    }

    public class GamePassResponse
    {
        public Dictionary<string, GamePassProduct> Products { get; set; }
    }

    public class GamePassGame
    {
        public string Title { get; set; }
        public DateTime? Added { get; set; }
        public string Image { get; set; }
        public string Url { get; set; }
    }

    // Neu im PC Game Pass (oeffentlicher, aber nicht dokumentierter Katalog von Microsoft)
    internal static class GamePassService
    {
        private const string PcPass = "CFQ7TTC0KGQ8";

        private const string ListUrl =
            "https://catalog.gamepass.com/sigls/v3?id=06323672-b8c8-43cc-b0de-32d5a9834749" +
            "&market=DE&platformContext=pc&subscriptionContext=cfq7ttc0kgq8";

        private const string ProductsUrl = "https://catalog.gamepass.com/products?market=DE&hydration=";

        private const string FallbackLanguage = "de-DE";

        public static Task<List<GamePassGame>> LoadAsync(string culture)
        {
            return Task.Run(() =>
            {
                try
                {
                    return Load(culture, culture);
                }
                catch (Exception ex)
                {
                    if (culture == FallbackLanguage)
                    {
                        throw;
                    }

                    // Lieber deutsche Titel als gar keine Liste; die Ursache steht in extensions.log
                    Log.Warn(ex, "Game Pass Abfrage in " + culture + " fehlgeschlagen");
                    return Load(FallbackLanguage, culture);
                }
            });
        }

        // language: Sprache der Katalogabfrage, culture: Sprache der verlinkten Xbox-Seite
        private static List<GamePassGame> Load(string language, string culture)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

            // Der erste Eintrag beschreibt die Liste und hat keine id
            var ids = Serialization.FromJson<List<GamePassEntry>>(Request(ListUrl + "&language=" + language.ToLowerInvariant(), null))
                .Where(e => !string.IsNullOrEmpty(e.id) && e.id.All(char.IsLetterOrDigit))
                .Select(e => e.id).Take(40).ToList();
            if (ids.Count == 0)
            {
                return new List<GamePassGame>();
            }

            var body = "{\"Products\":[\"" + string.Join("\",\"", ids) + "\"]}";
            // Titel, Art und Bilder stehen in der einen Antwort, das Aufnahmedatum in der anderen
            var details = Products("MobileDetailsForConsole&language=" + language, body);
            var dates = Products("RemoteHighSapphire0&language=" + language, body);

            var result = new List<GamePassGame>();
            foreach (var id in ids)
            {
                GamePassProduct product;
                if (!details.TryGetValue(id, out product) || product.ProductType != "Game")
                {
                    continue; // Add-ons und Season Passes auslassen
                }

                var image = product.ImageHero ?? product.ImageTile;
                result.Add(new GamePassGame
                {
                    Title = product.ProductTitle,
                    Added = Added(dates, id),
                    Image = image == null || image.URI == null || !image.URI.StartsWith("https://")
                        ? null : image.URI + "?w=200",
                    Url = "https://www.xbox.com/" + culture + "/games/store/x/" + id
                });
            }

            return result.OrderByDescending(g => g.Added ?? DateTime.MinValue).ToList();
        }

        private static DateTime? Added(Dictionary<string, GamePassProduct> products, string id)
        {
            GamePassProduct product;
            GamePassPass pass;
            return products.TryGetValue(id, out product) && product.PassMetadataByPassProductId != null &&
                product.PassMetadataByPassProductId.TryGetValue(PcPass, out pass)
                ? pass.EntryDateUTC
                : null;
        }

        private static Dictionary<string, GamePassProduct> Products(string hydration, string body)
        {
            var response = Serialization.FromJson<GamePassResponse>(Request(ProductsUrl + hydration, body));
            return response.Products ?? new Dictionary<string, GamePassProduct>();
        }

        private static string Request(string url, string body)
        {
            using (var client = new WebClient())
            {
                client.Encoding = Encoding.UTF8;
                client.Headers[HttpRequestHeader.UserAgent] = "PlayniteHome/0.28";
                if (body == null)
                {
                    return client.DownloadString(url);
                }

                client.Headers[HttpRequestHeader.ContentType] = "application/json";
                return client.UploadString(url, body);
            }
        }
    }
}
