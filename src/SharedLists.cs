using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Playnite.SDK.Data;

namespace PlayniteHome
{
    public class SharedGame
    {
        public string title { get; set; }
        public string shop { get; set; }
        public string added { get; set; }
        public string until { get; set; }
        public string url { get; set; }
        public string image { get; set; }
    }

    public class SharedList
    {
        public string @checked { get; set; }
        public List<SharedGame> games { get; set; }
    }

    public class SharedFile
    {
        public Dictionary<string, SharedList> lists { get; set; }
    }

    // Eine geladene Liste und von wann sie ist
    internal class ListResult
    {
        public List<SubscriptionGame> Games;
        public DateTime AsOf;
    }

    // Listen, die ein Skript auf GitHub alle drei Stunden sammelt (.github/scripts/lists.py).
    // Reihenfolge: Datei auf GitHub, sonst die Quelle direkt, sonst der letzte Stand auf dem PC
    internal static class SharedLists
    {
        private const string Url = "https://raw.githubusercontent.com/Dixon40/PlayniteHome/data/lists.json";

        // Das Skript schreibt mindestens zweimal am Tag. Ist die Liste aelter, laeuft es nicht mehr
        private static readonly TimeSpan MaxAge = TimeSpan.FromHours(36);

        private static readonly object sync = new object();
        private static string path;
        private static SharedFile file;
        private static DateTime fetched;
        private static DateTime failed;

        public static void Init(string folder)
        {
            path = Path.Combine(folder, "lists.json");
        }

        public static Task<ListResult> LoadAsync(string key, bool force, Func<List<SubscriptionGame>> direct)
        {
            return Task.Run(() =>
            {
                try
                {
                    Fetch(force);
                    var list = Read(key);
                    if (list != null && DateTime.Now - list.AsOf < MaxAge)
                    {
                        return list;
                    }

                    Log.Info("Liste " + key + " auf GitHub fehlt oder ist zu alt, frage die Quelle direkt");
                }
                catch (Exception ex)
                {
                    Log.Warn(ex, "Listen auf GitHub nicht abrufbar, frage die Quelle direkt");
                }

                try
                {
                    return new ListResult { Games = direct(), AsOf = DateTime.Now };
                }
                catch (Exception ex)
                {
                    var stored = Stored(key);
                    if (stored == null)
                    {
                        throw;
                    }

                    Log.Warn(ex, "Quelle " + key + " nicht abrufbar, zeige den letzten Stand");
                    return stored;
                }
            });
        }

        // Letzter Stand auf dem PC, fuer die Anzeige bis die neue Liste da ist
        public static ListResult Stored(string key)
        {
            try
            {
                lock (sync)
                {
                    if (file == null && path != null && File.Exists(path))
                    {
                        file = Serialization.FromJson<SharedFile>(File.ReadAllText(path));
                    }
                }

                return Read(key);
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Gespeicherte Listen nicht lesbar");
                return null;
            }
        }

        private static void Fetch(bool force)
        {
            // Beide Kacheln laden gleichzeitig: Die zweite wartet und nimmt dieselbe Datei
            lock (sync)
            {
                if (DateTime.UtcNow - fetched < TimeSpan.FromMinutes(force ? 0.5 : 10))
                {
                    return;
                }

                if (!force && DateTime.UtcNow - failed < TimeSpan.FromMinutes(2))
                {
                    throw new IOException("GitHub war eben nicht erreichbar");
                }

                try
                {
                    var json = SubscriptionSources.Download(Url);
                    var data = Serialization.FromJson<SharedFile>(json);
                    if (data == null || data.lists == null)
                    {
                        throw new InvalidDataException("Listen auf GitHub: unerwarteter Inhalt");
                    }

                    file = data;
                    fetched = DateTime.UtcNow;
                    Save(json);
                }
                catch
                {
                    failed = DateTime.UtcNow;
                    throw;
                }
            }
        }

        private static void Save(string json)
        {
            try
            {
                if (path != null)
                {
                    File.WriteAllText(path, json);
                }
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Listen nicht speicherbar");
            }
        }

        private static ListResult Read(string key)
        {
            SharedFile current;
            lock (sync)
            {
                current = file;
            }

            SharedList list;
            if (current == null || current.lists == null || !current.lists.TryGetValue(key, out list) ||
                list == null || list.games == null)
            {
                return null;
            }

            var asOf = Date(list.@checked);
            if (asOf == null)
            {
                return null;
            }

            return new ListResult
            {
                AsOf = asOf.Value.ToLocalTime(),
                Games = list.games.Where(g => g != null && !string.IsNullOrEmpty(g.title)).Select(g => new SubscriptionGame
                {
                    Title = g.title,
                    Level = g.shop ?? "PC Game Pass",
                    Since = Date(g.added),
                    Until = Date(g.until),
                    Url = g.url,
                    Image = g.image != null && g.image.StartsWith("https://") ? g.image : null
                }).Where(g => g.Until == null || g.Until > DateTime.UtcNow).ToList() // inzwischen abgelaufen
            };
        }

        internal static DateTime? Date(string text)
        {
            DateTime date;
            return DateTime.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out date) ? date : (DateTime?)null;
        }
    }
}
