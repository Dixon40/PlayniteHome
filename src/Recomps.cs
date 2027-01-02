using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Playnite.SDK.Data;

namespace PlayniteHome
{
    // Nur die benoetigten Felder. Der Katalog wird von Hand gepflegt, darum object: Ein Feld
    // mit unerwartetem Inhalt soll nicht die ganze Liste unlesbar machen
    public class RecompApp
    {
        public object id { get; set; }
        public object name { get; set; }
        public object game { get; set; }
        public object origin { get; set; }
        public object version { get; set; }
        public object released_at { get; set; }
        public object added { get; set; }
        public object releases { get; set; }
        public object systems { get; set; }
        public object assets { get; set; } // Dateien je System
        public object soon { get; set; }
        public object cover { get; set; }
        public object icon { get; set; }
    }

    public class RecompOrigin
    {
        public string id { get; set; }
        public string name { get; set; }
    }

    // Projekte, die nur neuere RecompLauncher verarbeiten koennen, etwa von eigenen Servern statt GitHub
    public class RecompGroup
    {
        public object min { get; set; } // Version des RecompLaunchers
        public List<RecompApp> apps { get; set; }
    }

    public class RecompCatalog
    {
        public List<RecompApp> apps { get; set; }
        public List<RecompGroup> apps_min { get; set; }
        public List<RecompOrigin> origins { get; set; }
    }

    // Die meistgespielten Recomps der Woche, jeden Freitag neu
    public class RecompTrend
    {
        public object ok { get; set; }
        public object first { get; set; }
        public List<RecompTrendEntry> entries { get; set; }
    }

    public class RecompTrendEntry
    {
        public object id { get; set; }
        public object rank { get; set; }
        public object last { get; set; }
        public object move { get; set; }
    }

    // Ein Eintrag der Kachel, so auch auf dem PC gespeichert
    public class RecompItem
    {
        public string Title { get; set; }
        public string Game { get; set; }
        public string Console { get; set; }
        public string Version { get; set; }
        public string Date { get; set; } // yyyy-MM-dd
        public long Rank { get; set; } // nur in der Wochenliste
        public long LastRank { get; set; }
        public string Move { get; set; } // up, down, same, new, re oder leer
        public string Url { get; set; }
        public string Image { get; set; }
    }

    // Die drei Listen statt des ganzen Katalogs, der mehrere MB gross sein kann
    public class RecompLists
    {
        public int Format { get; set; } // aeltere Dateien werden neu geladen
        public string Loaded { get; set; }
        public List<RecompItem> New { get; set; }
        public List<RecompItem> Updates { get; set; }
        public List<RecompItem> Trending { get; set; } // leer, wenn nicht abrufbar

        internal DateTime? LoadedAt
        {
            get { return SharedLists.Date(Loaded); }
        }
    }

    public class RecompCard : GiveawayCard
    {
        public string Info { get; set; }
        public Visibility InfoVisibility { get; set; }
    }

    // Katalog von RecompLauncher: PC-Umsetzungen alter Konsolenspiele
    internal static class RecompService
    {
        public const string Site = "https://recomplauncher.com/";
        private const int Count = 10;
        private const int Format = 3;
        private static string path;

        public static void Init(string folder)
        {
            path = Path.Combine(folder, "recomps.json");
        }

        public static Task<RecompLists> LoadAsync()
        {
            return Task.Run(() =>
            {
                var lists = Build(Serialization.FromJson<RecompCatalog>(SubscriptionSources.Download(Site + "pc-catalog.json")), Trend());
                if (lists.Trending.Count == 0)
                {
                    // Lieber die letzte Wochenliste als keine
                    var stored = Stored();
                    lists.Trending = stored == null ? lists.Trending : stored.Trending;
                }

                lists.Loaded = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                try
                {
                    if (path != null)
                    {
                        File.WriteAllText(path, Serialization.ToJson(lists));
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn(ex, "Recomps nicht speicherbar");
                }

                return lists;
            });
        }

        // Fehlt die Wochenliste, sollen die anderen beiden Reiter trotzdem laden
        private static RecompTrend Trend()
        {
            try
            {
                return Serialization.FromJson<RecompTrend>(SubscriptionSources.Download(Site + "trending.json"));
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Wochenliste der Recomps nicht abrufbar");
                return null;
            }
        }

        // Letzter Stand auf dem PC
        public static RecompLists Stored()
        {
            try
            {
                var lists = path != null && File.Exists(path) ? Serialization.FromJson<RecompLists>(File.ReadAllText(path)) : null;
                return lists == null || lists.Format != Format || lists.LoadedAt == null || lists.New == null || lists.Updates == null || lists.Trending == null ? null : lists;
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Gespeicherte Recomps nicht lesbar");
                return null;
            }
        }

        internal static RecompLists Build(RecompCatalog catalog, RecompTrend trend)
        {
            var consoles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var origin in (catalog == null ? null : catalog.origins) ?? new List<RecompOrigin>())
            {
                if (origin != null && !string.IsNullOrEmpty(origin.id))
                {
                    consoles[origin.id] = origin.name;
                }
            }

            // Nur was schon da ist und unter Windows laeuft
            // Steht ein Projekt in beiden Listen, gilt die Hauptliste. Version 99 heisst: noch nicht freigegeben
            var all = ((catalog == null ? null : catalog.apps) ?? new List<RecompApp>())
                .Concat(((catalog == null ? null : catalog.apps_min) ?? new List<RecompGroup>())
                    .Where(g => g != null && g.apps != null && Number(Text(g.min).Split('.')[0]) < 99).SelectMany(g => g.apps))
                .Where(a => a != null && Text(a.id) != "" && Text(a.name) != "")
                .GroupBy(a => Text(a.id), StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
            var apps = all.Where(a => !IsSoon(a) && OnWindows(a)).ToList();
            if (apps.Count == 0)
            {
                throw new InvalidDataException("RecompLauncher: unerwarteter Inhalt");
            }

            return new RecompLists
            {
                Format = Format,
                New = apps.Where(a => Date(a.added) != null).OrderByDescending(a => Date(a.added)).ThenByDescending(a => Date(a.released_at))
                    .Take(Count).Select(a => Item(a, a.added, consoles)).ToList(),
                // Die allererste Version ist kein Update
                Updates = apps.Where(a => Date(a.released_at) != null && Number(a.releases) != 1).OrderByDescending(a => Date(a.released_at))
                    .Take(Count).Select(a => Item(a, a.released_at, consoles)).ToList(),
                Trending = Chart(all, trend, consoles)
            };
        }

        // Mit den Plaetzen der Webseite; was es nicht fuer Windows gibt, fehlt
        private static List<RecompItem> Chart(List<RecompApp> all, RecompTrend trend, Dictionary<string, string> consoles)
        {
            var items = new List<RecompItem>();
            if (trend == null || trend.entries == null || (trend.ok is bool && !(bool)trend.ok))
            {
                return items;
            }

            var first = trend.first is bool && (bool)trend.first; // noch keine Vorwoche
            foreach (var entry in trend.entries.Where(x => x != null && Number(x.rank) > 0).OrderBy(x => Number(x.rank)))
            {
                var id = Text(entry.id);
                if (id == "")
                {
                    continue;
                }

                var app = all.FirstOrDefault(a => Text(a.id).Equals(id, StringComparison.OrdinalIgnoreCase));
                if (app == null)
                {
                    // Gespielt wird es, also gibt es auch eine Seite dazu. Name und Cover fehlen dann
                    Log.Info("Recomps: Platz " + Number(entry.rank) + " (" + id + ") steht nicht im Katalog");
                    app = new RecompApp { id = id, name = id };
                }
                else if (IsSoon(app) || !OnWindows(app))
                {
                    Log.Info("Recomps: Platz " + Number(entry.rank) + " (" + id + ") ausgelassen, " +
                        (IsSoon(app) ? "noch nicht erschienen" : "nicht fuer Windows: " + string.Join(" ", (app.systems + "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries))));
                    continue;
                }

                var item = Item(app, app.released_at, consoles);
                item.Rank = Number(entry.rank);
                item.LastRank = Number(entry.last);
                item.Move = first ? "" : Text(entry.move);
                items.Add(item);
                if (items.Count == Count)
                {
                    break;
                }
            }

            return items;
        }

        private static RecompItem Item(RecompApp app, object date, Dictionary<string, string> consoles)
        {
            var origin = Text(app.origin);
            string console;
            var day = Date(date);
            var image = Text(app.cover) != "" ? Text(app.cover) : Text(app.icon);
            return new RecompItem
            {
                Title = Text(app.name),
                Game = Text(app.game),
                Console = consoles.TryGetValue(origin, out console) && !string.IsNullOrEmpty(console) ? console : origin.ToUpperInvariant(),
                Version = Text(app.version),
                Date = day == null ? "" : day.Value.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Url = Site + "game/" + Uri.EscapeDataString(Text(app.id)),
                Image = image.StartsWith("https://") ? image : null
            };
        }

        private static bool IsSoon(RecompApp app)
        {
            return app.soon is bool && (bool)app.soon;
        }

        // Steht weder bei den Systemen noch bei den Dateien etwas, zaehlt alles, was schon erschienen ist
        private static bool OnWindows(RecompApp app)
        {
            var list = app.systems as IEnumerable;
            var systems = list == null || app.systems is string ? new List<string> { Text(app.systems) }
                : list.Cast<object>().Where(x => x != null).Select(x => x.ToString()).ToList();
            systems.RemoveAll(x => string.IsNullOrWhiteSpace(x));
            var assets = app.assets == null ? "" : app.assets.ToString(); // JSON-Text
            if (systems.Any(x => x.Equals("windows", StringComparison.OrdinalIgnoreCase)) ||
                assets.IndexOf("\"windows\":", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            return systems.Count == 0 && assets.IndexOf(':') < 0 && Date(app.released_at) != null;
        }

        private static string Text(object value)
        {
            return value is string || value is long || value is int || value is double
                ? Convert.ToString(value, CultureInfo.InvariantCulture).Trim() : "";
        }

        private static long Number(object value)
        {
            long number;
            return long.TryParse(Text(value), NumberStyles.Integer, CultureInfo.InvariantCulture, out number) ? number : 0;
        }

        // Zeitangaben kommen je nach Form schon als DateTime aus dem JSON
        private static DateTime? Date(object value)
        {
            if (value is DateTime)
            {
                var date = (DateTime)value;
                return date.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(date, DateTimeKind.Utc) : date.ToUniversalTime();
            }

            return value is string ? SharedLists.Date((string)value) : null;
        }
    }

    // Kachel "Recomps" mit den Reitern Trending (Schluessel "Top"), Neueste und Updates
    internal partial class HomeView
    {
        private static readonly TimeSpan RecompMaxAge = TimeSpan.FromHours(12);

        private RecompLists recomps;
        private bool recompsLoading;
        private DateTime recompsFailed;
        private string recompsError = "";

        private void InitRecomps()
        {
            Find<Button>("RecompToggle").Click += (x, e) => Run(() =>
            {
                settings.Options.RecompsCollapsed = !settings.Options.RecompsCollapsed;
                settings.EndEdit();
                ShowRecompState();
                LoadRecomps(false); // zugeklappt wird nichts abgerufen
            });
            Find<Button>("RecompRefreshButton").Click += (x, e) => LoadRecomps(true);
            Find<Button>("RecompSourceButton").Click += (x, e) => Run(() => OpenUrl(RecompService.Site));
            var list = Find<ItemsControl>("RecompList");
            list.Tag = 1; // Spalten
            list.SizeChanged += (x, e) =>
            {
                if (e.WidthChanged)
                {
                    list.Tag = e.NewSize.Width >= 620 ? 2 : 1;
                }
            };
            ShowRecompState();
        }

        private void ShowRecompState()
        {
            var collapsed = settings.Options.RecompsCollapsed;
            var visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            Find<FrameworkElement>("RecompCard").Visibility = visibility;
            Find<FrameworkElement>("RecompRefreshButton").Visibility = visibility;
            ((RotateTransform)Find<System.Windows.Shapes.Path>("RecompArrow").RenderTransform).Angle = collapsed ? -90 : 0;
        }

        // Knopf eines Reiters, auch fuer "Abonnements"
        private Button TabButton(string title, bool active, Action click)
        {
            var button = new Button
            {
                Style = (Style)view.Resources["Flat"],
                Content = title,
                Padding = new Thickness(12, 4, 12, 5),
                Margin = new Thickness(0, 0, 6, 6)
            };
            if (active)
            {
                button.Background = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
                button.Foreground = Brushes.Black;
                button.FontWeight = FontWeights.SemiBold;
            }
            else
            {
                button.SetResourceReference(Control.BackgroundProperty, "PhButtonBg");
                button.SetResourceReference(Control.ForegroundProperty, "PhText");
            }

            button.Click += (x, e) => Run(click);
            return button;
        }

        private void ShowRecomps()
        {
            var active = settings.Options.RecompsTab;
            if (active != "Updates" && active != "New")
            {
                active = "Top";
            }

            var bar = Find<WrapPanel>("RecompTabs");
            bar.Children.Clear();
            foreach (var name in new[] { "Top", "New", "Updates" })
            {
                var key = name;
                bar.Children.Add(TabButton(Loc.T("LOCPH_Recomp" + key), key == active, () =>
                {
                    settings.Options.RecompsTab = key;
                    if (!editing)
                    {
                        settings.EndEdit();
                    }

                    ShowRecomps();
                }));
            }

            Find<TextBlock>("RecompStatus").Text = recompsLoading ? Loc.T("LOCPH_Loading")
                : string.Join("  \u00B7  ", new[] { recomps == null ? "" : AsOf(recomps.LoadedAt.Value.ToLocalTime()), recompsError,
                    active == "Top" && recomps != null && recomps.Trending.Count == 0 ? Loc.T("LOCPH_RecompNoTrend") : "" }.Where(t => t != ""));
            var items = recomps == null ? new List<RecompItem>() : active == "New" ? recomps.New : active == "Top" ? recomps.Trending : recomps.Updates;
            Find<ItemsControl>("RecompList").ItemsSource = items.Select(item => ToCard(item, active)).ToList();
        }

        private static RecompCard ToCard(RecompItem item, string tab)
        {
            var date = SharedLists.Date(item.Date);
            var day = date == null ? "" : Loc.Date(date.Value);
            // Oben das Spiel, darunter das Projekt
            var title = string.IsNullOrEmpty(item.Game) ? item.Title : item.Game;
            var info = title == item.Title ? "" : item.Title;
            var card = new RecompCard
            {
                Title = (tab == "Top" ? item.Rank + ". " : "") + title,
                Info = info,
                InfoVisibility = info == "" ? Visibility.Collapsed : Visibility.Visible,
                Shop = item.Console,
                Until = tab == "Top" ? MoveText(item)
                    : tab == "New" ? (day == "" ? "" : Loc.F("LOCPH_Since", day))
                    : string.Join(", ", new[] { item.Version, day }.Where(t => !string.IsNullOrEmpty(t))),
                Url = item.Url
            };
            RemoteImages.Show(card, item.Image);
            return card;
        }

        // Platz gegenueber der Vorwoche
        private static string MoveText(RecompItem item)
        {
            switch (item.Move)
            {
                case "up":
                    return item.LastRank > item.Rank ? "\u25B2 " + (item.LastRank - item.Rank) : "";
                case "down":
                    return item.LastRank > 0 && item.LastRank < item.Rank ? "\u25BC " + (item.Rank - item.LastRank) : "";
                case "same":
                    return Loc.T("LOCPH_RecompSame");
                case "new":
                    return Loc.T("LOCPH_RecompEntry");
                case "re":
                    return Loc.T("LOCPH_RecompAgain");
                default:
                    return "";
            }
        }

        // force: auch neu laden, wenn der Stand noch keine zwoelf Stunden alt ist
        private async void LoadRecomps(bool force)
        {
            if (recompsLoading || !IsSectionVisible("Recomps") || settings.Options.RecompsCollapsed)
            {
                return;
            }

            recomps = recomps ?? RecompService.Stored();
            if (!force && ((recomps != null && DateTime.UtcNow - recomps.LoadedAt.Value < RecompMaxAge) ||
                DateTime.UtcNow - recompsFailed < TimeSpan.FromMinutes(10)))
            {
                Run(ShowRecomps);
                return;
            }

            recompsLoading = true;
            recompsError = "";
            Run(ShowRecomps);
            try
            {
                recomps = await RecompService.LoadAsync();
                Log.Info("Recomps geladen");
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Playnite Home: Recomps nicht abrufbar");
                recompsFailed = DateTime.UtcNow;
                recompsError = Loc.F("LOCPH_Failed", ex.Message);
            }
            finally
            {
                recompsLoading = false;
            }

            Run(ShowRecomps);
        }
    }
}
