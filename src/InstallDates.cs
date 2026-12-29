using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Playnite.SDK.Data;
using Playnite.SDK.Models;

namespace PlayniteHome
{
    // Merkt sich, wann Spiele installiert wurden: ueber die Meldung von Playnite oder am Wechsel
    // von "nicht installiert" zu "installiert". Im Datenordner des Addons liegen dafuer
    // installdates.json (Zeitpunkte) und notinstalled.json (zuletzt nicht installierte Spiele)
    internal static class InstallDates
    {
        private static readonly object sync = new object();
        private static string datesPath;
        private static string missingPath;
        private static Dictionary<string, DateTime> dates = new Dictionary<string, DateTime>();
        private static HashSet<string> missing = new HashSet<string>();

        public static void Init(string folder)
        {
            datesPath = Path.Combine(folder, "installdates.json");
            missingPath = Path.Combine(folder, "notinstalled.json");
            dates = Load<Dictionary<string, DateTime>>(datesPath) ?? new Dictionary<string, DateTime>();
            missing = new HashSet<string>(Load<List<string>>(missingPath) ?? new List<string>());
        }

        private static T Load<T>(string path) where T : class
        {
            try
            {
                return File.Exists(path) ? Serialization.FromJson<T>(File.ReadAllText(path)) : null;
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Installationsdaten nicht lesbar: " + path);
                return null;
            }
        }

        public static DateTime? Get(Guid id)
        {
            lock (sync)
            {
                DateTime date;
                return dates.TryGetValue(id.ToString(), out date) ? date.ToLocalTime() : (DateTime?)null;
            }
        }

        public static void Set(Guid id)
        {
            lock (sync)
            {
                dates[id.ToString()] = DateTime.UtcNow;
                missing.Remove(id.ToString());
                Save(true, true);
            }
        }

        public static void Remove(Guid id)
        {
            lock (sync)
            {
                var removed = dates.Remove(id.ToString());
                var added = missing.Add(id.ToString());
                Save(removed, added);
            }
        }

        // Gleicht den Zustand ab, auch wenn ausserhalb von Playnite (z.B. im Steam-Client)
        // installiert oder deinstalliert wurde. complete = die Liste ist die ganze Bibliothek
        public static void Sync(IEnumerable<Game> games, bool complete)
        {
            lock (sync)
            {
                var datesChanged = false;
                var missingChanged = false;
                var known = new HashSet<string>();
                foreach (var game in games)
                {
                    var key = game.Id.ToString();
                    known.Add(key);
                    if (!game.IsInstalled)
                    {
                        datesChanged |= dates.Remove(key);
                        missingChanged |= missing.Add(key);
                    }
                    else if (missing.Remove(key))
                    {
                        // War vorher nicht installiert: gerade erst installiert
                        dates[key] = DateTime.UtcNow;
                        datesChanged = true;
                        missingChanged = true;
                    }
                }

                // Geloeschte Spiele vergessen
                if (complete && known.Count > 0)
                {
                    foreach (var key in dates.Keys.Where(k => !known.Contains(k)).ToList())
                    {
                        dates.Remove(key);
                        datesChanged = true;
                    }

                    missingChanged |= missing.RemoveWhere(k => !known.Contains(k)) > 0;
                }

                Save(datesChanged, missingChanged);
            }
        }

        private static void Save(bool saveDates, bool saveMissing)
        {
            try
            {
                if (saveDates || saveMissing)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(datesPath));
                }

                if (saveDates)
                {
                    File.WriteAllText(datesPath, Serialization.ToJson(dates));
                }

                if (saveMissing)
                {
                    File.WriteAllText(missingPath, Serialization.ToJson(missing.ToList()));
                }
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Installationsdaten nicht gespeichert");
            }
        }
    }
}
