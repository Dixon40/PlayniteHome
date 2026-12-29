using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Playnite.SDK;
using Playnite.SDK.Data;

namespace PlayniteHome
{
    public class AchievementRow
    {
        public string GameId { get; set; }
        public string Name { get; set; }
        public string IconPath { get; set; }
        public string Description { get; set; }
        public long Unlocked { get; set; }
        public string UnlockTime { get; set; }
        public string Percent { get; set; }
    }

    internal class Unlock
    {
        public Guid GameId;
        public string Name;
        public string IconPath;
        public string Description;
        public bool Unlocked;
        public DateTime? Time;
        public double? Percent;
    }

    // Liest die Datenbank von Playnite Achievements, ausschliesslich lesend.
    internal static class AchievementStore
    {
        public const string Query = @"
SELECT COALESCE(g.PlayniteGameId, p.CacheKey) AS GameId,
       COALESCE(m.DisplayName, d.DisplayName, d.ApiName) AS Name,
       COALESCE(m.UnlockedIconPath, d.UnlockedIconPath) AS IconPath,
       COALESCE(m.Description, d.Description) AS Description,
       COALESCE(a.Unlocked, 0) AS Unlocked,
       a.UnlockTimeUtc AS UnlockTime,
       CAST(COALESCE(m.GlobalPercentUnlocked, d.GlobalPercentUnlocked) AS TEXT) AS Percent
FROM UserGameProgress p
JOIN Users u ON u.Id = p.UserId AND u.IsCurrentUser = 1
JOIN Games g ON g.Id = p.GameId
JOIN PlatformDefinitions d ON d.GameId = g.Id
LEFT JOIN AchievementMetadataLayer m ON m.AchievementDefinitionId = d.Id
LEFT JOIN UserAchievements a ON a.AchievementDefinitionId = d.Id AND a.UserGameProgressId = p.Id";

        public static string DataFolder(IPlayniteAPI api)
        {
            return Path.Combine(api.Paths.ExtensionsDataPath, "e6aad2c9-6e06-4d8d-ac55-ac3b252b5f7b");
        }

        // null = Playnite Achievements hat noch keine Datenbank
        public static List<Unlock> Load(IPlayniteAPI api)
        {
            var path = Path.Combine(DataFolder(api), "achievement_cache.db");
            if (!File.Exists(path))
            {
                return null;
            }

            using (var db = SQLite.OpenDatabase(path, SqliteOpenFlags.ReadOnly))
            {
                var result = new List<Unlock>();
                foreach (var row in db.Query<AchievementRow>(Query))
                {
                    Guid id;
                    if (!Guid.TryParse(row.GameId, out id))
                    {
                        continue;
                    }

                    DateTime time;
                    double percent;
                    result.Add(new Unlock
                    {
                        GameId = id,
                        Name = row.Name,
                        IconPath = row.IconPath,
                        Description = row.Description,
                        Unlocked = row.Unlocked != 0,
                        Time = DateTime.TryParse(row.UnlockTime, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out time)
                            ? (DateTime?)time.ToLocalTime() : null,
                        Percent = double.TryParse(row.Percent, NumberStyles.Float, CultureInfo.InvariantCulture, out percent)
                            ? (double?)percent : null
                    });
                }

                return result;
            }
        }
    }
}
