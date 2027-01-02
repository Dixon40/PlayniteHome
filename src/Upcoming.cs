using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Playnite.SDK.Data;

namespace PlayniteHome
{
    // Antwort der Steam-Suche: JSON mit fertigem HTML darin
    public class SteamSearchPage
    {
        public string results_html { get; set; }
    }

    // Ein kommendes Spiel, so auch auf dem PC gespeichert
    public class UpcomingItem
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Date { get; set; } // yyyy-MM-dd
        public string Image { get; set; }

        internal DateTime Day
        {
            get { return DateTime.ParseExact(Date, "yyyy-MM-dd", CultureInfo.InvariantCulture); }
        }
    }

    // Beide Listen in der Reihenfolge von Steam, mit Vorrat fuer inzwischen erschienene Spiele
    public class UpcomingLists
    {
        public string Loaded { get; set; }
        public List<UpcomingItem> Wanted { get; set; }
        public List<UpcomingItem> Soon { get; set; }

        internal DateTime? LoadedAt
        {
            get { return SharedLists.Date(Loaded); }
        }
    }

    // Kommende PC-Spiele aus der Steam-Suche
    internal static class UpcomingService
    {
        public const string Site = "https://store.steampowered.com/search/?category1=998&os=win&filter=";
        private const string Query = "https://store.steampowered.com/search/results/?query&start=0&category1=998&os=win&ignore_preferences=1&infinite=1&l=english&cc=us";
        private const int Keep = 30;
        private static readonly string[] formats = { "MMM d, yyyy", "MMMM d, yyyy", "d MMM, yyyy", "d MMMM, yyyy", "d MMM yyyy", "d MMMM yyyy" };
        private static string path;

        public static void Init(string folder)
        {
            path = Path.Combine(folder, "upcoming.json");
        }

        public static Task<UpcomingLists> LoadAsync()
        {
            return Task.Run(() =>
            {
                // Viele gewuenschte Spiele haben noch kein festes Datum, darum mehr davon holen
                var lists = new UpcomingLists
                {
                    Wanted = Read("popularwishlist", 100),
                    Soon = Read("popularcomingsoon", 50),
                    Loaded = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)
                };
                try
                {
                    if (path != null)
                    {
                        File.WriteAllText(path, Serialization.ToJson(lists));
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn(ex, "Kommende Spiele nicht speicherbar");
                }

                return lists;
            });
        }

        // Letzter Stand auf dem PC
        public static UpcomingLists Stored()
        {
            try
            {
                var lists = path != null && File.Exists(path) ? Serialization.FromJson<UpcomingLists>(File.ReadAllText(path)) : null;
                return lists == null || lists.LoadedAt == null || lists.Wanted == null || lists.Soon == null ? null : lists;
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Gespeicherte kommende Spiele nicht lesbar");
                return null;
            }
        }

        private static List<UpcomingItem> Read(string filter, int count)
        {
            var page = Serialization.FromJson<SteamSearchPage>(SubscriptionSources.Download(Query + "&filter=" + filter + "&count=" + count));
            return Parse(page == null ? null : page.results_html);
        }

        // Nur Spiele mit festem Tag
        internal static List<UpcomingItem> Parse(string html)
        {
            var rows = Regex.Matches(html ?? "", "<a\\s[^>]*search_result_row.*?</a>", RegexOptions.Singleline).Cast<Match>().Select(m => m.Value).ToList();
            if (rows.Count == 0)
            {
                throw new InvalidDataException("Steam: unerwarteter Inhalt");
            }

            var items = new List<UpcomingItem>();
            foreach (var row in rows)
            {
                var id = Part(row, "data-ds-appid=\"(\\d+)\"");
                var title = Part(row, "<span class=\"title\">(.*?)</span>");
                var image = Part(row, "<img[^>]*?\\ssrc=\"([^\"]+)\"");
                DateTime day;
                if (id == "" || title == "" || IsAdult(row) || items.Any(x => x.Id == id) ||
                    !DateTime.TryParseExact(Part(row, "class=\"[^\"]*search_released[^\"]*\"[^>]*>(.*?)</div>"), formats,
                        CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out day))
                {
                    continue;
                }

                items.Add(new UpcomingItem
                {
                    Id = id,
                    Title = title,
                    Date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    Image = image.StartsWith("https://") ? image : null
                });
                if (items.Count == Keep)
                {
                    break;
                }
            }

            return items;
        }

        // Von Steam als "nur fuer Erwachsene" (3) oder "haeufige Nacktheit" (4) gekennzeichnet
        private static bool IsAdult(string row)
        {
            return Part(row, "data-ds-descids=\"\\[([\\d,\\s]*)\\]\"").Split(',').Any(x => x.Trim() == "3" || x.Trim() == "4");
        }

        private static string Part(string text, string pattern)
        {
            var match = Regex.Match(text, pattern, RegexOptions.Singleline);
            return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value).Trim() : "";
        }
    }

    // Kachel "Demnaechst" mit den Reitern Meistgewuenscht und Bald
    internal partial class HomeView
    {
        private static readonly TimeSpan UpcomingMaxAge = TimeSpan.FromHours(12);

        private UpcomingLists upcoming;
        private bool upcomingLoading;
        private DateTime upcomingFailed;
        private string upcomingError = "";

        private bool UpcomingSoon
        {
            get { return settings.Options.UpcomingTab == "Soon"; }
        }

        private void InitUpcoming()
        {
            Find<Button>("UpcomingToggle").Click += (x, e) => Run(() =>
            {
                settings.Options.UpcomingCollapsed = !settings.Options.UpcomingCollapsed;
                settings.EndEdit();
                ShowUpcomingState();
                LoadUpcoming(false); // zugeklappt wird nichts abgerufen
            });
            Find<Button>("UpcomingRefreshButton").Click += (x, e) => LoadUpcoming(true);
            Find<Button>("UpcomingSourceButton").Click += (x, e) => Run(() =>
                OpenUrl(UpcomingService.Site + (UpcomingSoon ? "popularcomingsoon" : "popularwishlist")));
            var list = Find<ItemsControl>("UpcomingList");
            list.Tag = 1; // Spalten
            list.SizeChanged += (x, e) =>
            {
                if (e.WidthChanged)
                {
                    list.Tag = e.NewSize.Width >= 620 ? 2 : 1;
                }
            };
            ShowUpcomingState();
        }

        private void ShowUpcomingState()
        {
            var collapsed = settings.Options.UpcomingCollapsed;
            var visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            Find<FrameworkElement>("UpcomingCard").Visibility = visibility;
            Find<FrameworkElement>("UpcomingRefreshButton").Visibility = visibility;
            ((RotateTransform)Find<System.Windows.Shapes.Path>("UpcomingArrow").RenderTransform).Angle = collapsed ? -90 : 0;
        }

        private void ShowUpcoming()
        {
            var bar = Find<WrapPanel>("UpcomingTabs");
            bar.Children.Clear();
            foreach (var name in new[] { "Wanted", "Soon" })
            {
                var key = name;
                bar.Children.Add(TabButton(Loc.T("LOCPH_Upcoming" + key), (key == "Soon") == UpcomingSoon, () =>
                {
                    settings.Options.UpcomingTab = key;
                    if (!editing)
                    {
                        settings.EndEdit();
                    }

                    ShowUpcoming();
                }));
            }

            Find<TextBlock>("UpcomingStatus").Text = upcomingLoading ? Loc.T("LOCPH_Loading")
                : string.Join("  \u00B7  ", new[] { upcoming == null ? "" : AsOf(upcoming.LoadedAt.Value.ToLocalTime()), upcomingError }.Where(t => t != ""));
            var items = upcoming == null ? new List<UpcomingItem>() : UpcomingSoon ? upcoming.Soon : upcoming.Wanted;
            // Erst die zehn beliebtesten, dann nach Datum
            Find<ItemsControl>("UpcomingList").ItemsSource = items.Where(x => x.Day >= DateTime.Today).Take(10).OrderBy(x => x.Day)
                .Select(x => ToCard(x)).ToList();
        }

        private static GiveawayCard ToCard(UpcomingItem item)
        {
            var days = (item.Day - DateTime.Today).Days;
            var card = new GiveawayCard
            {
                Title = item.Title,
                Shop = Loc.Date(item.Day),
                Until = days == 0 ? Loc.T("LOCPH_Today") : days == 1 ? Loc.T("LOCPH_Tomorrow") : Loc.F("LOCPH_InDays", days),
                Url = "https://store.steampowered.com/app/" + item.Id + "/"
            };
            RemoteImages.Show(card, item.Image);
            return card;
        }

        // force: auch neu laden, wenn der Stand noch keine zwoelf Stunden alt ist
        private async void LoadUpcoming(bool force)
        {
            if (upcomingLoading || !IsSectionVisible("Upcoming") || settings.Options.UpcomingCollapsed)
            {
                return;
            }

            upcoming = upcoming ?? UpcomingService.Stored();
            if (!force && ((upcoming != null && DateTime.UtcNow - upcoming.LoadedAt.Value < UpcomingMaxAge) ||
                DateTime.UtcNow - upcomingFailed < TimeSpan.FromMinutes(10)))
            {
                Run(ShowUpcoming);
                return;
            }

            upcomingLoading = true;
            upcomingError = "";
            Run(ShowUpcoming);
            try
            {
                upcoming = await UpcomingService.LoadAsync();
                Log.Info("Kommende Spiele geladen: " + upcoming.Wanted.Count + " und " + upcoming.Soon.Count + " mit festem Datum");
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Playnite Home: Kommende Spiele nicht abrufbar");
                upcomingFailed = DateTime.UtcNow;
                upcomingError = Loc.F("LOCPH_Failed", ex.Message);
            }
            finally
            {
                upcomingLoading = false;
            }

            Run(ShowUpcoming);
        }
    }
}
