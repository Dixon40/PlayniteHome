using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using Playnite.SDK;
using Playnite.SDK.Data;

namespace PlayniteHome
{
    // Aufbau der Dateien des Addons "HowLongToBeat" (nur die benoetigten Felder), Zeiten in Sekunden
    public class HltbTimes
    {
        public long MainStoryClassic { get; set; }
        public long MainStoryAverage { get; set; }
        public long MainStoryMedian { get; set; }
        public long MainExtraClassic { get; set; }
        public long MainExtraAverage { get; set; }
        public long MainExtraMedian { get; set; }
        public long CompletionistClassic { get; set; }
        public long CompletionistAverage { get; set; }
        public long CompletionistMedian { get; set; }
    }

    public class HltbItem
    {
        public string Url { get; set; }
        public HltbTimes GameHltbData { get; set; }
    }

    public class HltbFile
    {
        public List<HltbItem> Items { get; set; }
    }

    public class HltbEntry
    {
        public long Main { get; set; }
        public long Extra { get; set; }
        public long Full { get; set; }
        public string Url { get; set; }
    }

    // Liest nur die gespeicherten Daten, fragt selbst nichts bei HowLongToBeat ab
    internal static class HltbStore
    {
        private const string AddonId = "e08cd51f-9c9a-4ee3-a094-fde03b55492f";

        private static readonly ConcurrentDictionary<string, Tuple<DateTime, HltbEntry>> cache =
            new ConcurrentDictionary<string, Tuple<DateTime, HltbEntry>>();

        public static string Folder(IPlayniteAPI api)
        {
            return Path.Combine(api.Paths.ExtensionsDataPath, AddonId, "HowLongToBeat");
        }

        // null, wenn es zu dem Spiel keine Zeiten gibt
        public static HltbEntry Get(string folder, Guid gameId)
        {
            var path = Path.Combine(folder, gameId + ".json");
            try
            {
                if (!File.Exists(path))
                {
                    return null;
                }

                var changed = File.GetLastWriteTimeUtc(path);
                Tuple<DateTime, HltbEntry> cached;
                if (cache.TryGetValue(path, out cached) && cached.Item1 == changed)
                {
                    return cached.Item2;
                }

                var entry = Read(File.ReadAllText(path));
                cache[path] = Tuple.Create(changed, entry);
                return entry;
            }
            catch (Exception ex)
            {
                LogManager.GetLogger().Warn(ex, "HowLongToBeat Daten nicht lesbar: " + path);
                return null;
            }
        }

        private static HltbEntry Read(string json)
        {
            var file = Serialization.FromJson<HltbFile>(json);
            if (file == null || file.Items == null || file.Items.Count == 0 || file.Items[0] == null)
            {
                return null;
            }

            var item = file.Items[0];
            var times = item.GameHltbData;
            if (times == null)
            {
                return null;
            }

            var entry = new HltbEntry
            {
                Main = First(times.MainStoryClassic, times.MainStoryAverage, times.MainStoryMedian),
                Extra = First(times.MainExtraClassic, times.MainExtraAverage, times.MainExtraMedian),
                Full = First(times.CompletionistClassic, times.CompletionistAverage, times.CompletionistMedian),
                Url = item.Url
            };
            return entry.Main > 0 || entry.Extra > 0 || entry.Full > 0 ? entry : null;
        }

        private static long First(long a, long b, long c)
        {
            return a > 0 ? a : (b > 0 ? b : c);
        }
    }
}
