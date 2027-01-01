using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Playnite.SDK.Models;

namespace PlayniteHome
{
    // "Was spiele ich heute?": ungespielte Spiele, die zu den bisher gespielten passen
    internal partial class HomeView
    {
        private const int SuggestPool = 20; // so viele Spiele sind im Wuerfel
        private const int SuggestWildcards = 2; // davon fallen so viele aus der Rolle

        private class Suggestion
        {
            public Game Game;
            public string Reason;
            public bool Wildcard; // faellt aus der Rolle
            public double Score;
        }

        private readonly Random dice = new Random();
        private List<Suggestion> suggestPool = new List<Suggestion>();
        private Queue<Suggestion> suggestQueue = new Queue<Suggestion>();
        private Suggestion suggested;
        private DispatcherTimer flipTimer;
        private Queue<Suggestion> flipFrames = new Queue<Suggestion>();

        private void InitSuggest()
        {
            flipTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            flipTimer.Tick += (x, e) => Run(FlipStep);
            Find<Button>("SuggestDice").Click += (x, e) => Run(() => NextSuggestion(true));
            Find<Button>("TabFit").Click += (x, e) => Run(() => SelectSuggestTab(false));
            Find<Button>("TabQuick").Click += (x, e) => Run(() => SelectSuggestTab(true));
            // Klick auf Cover oder Text oeffnet die Details, dort wird auch gestartet
            Find<FrameworkElement>("SuggestClick").MouseLeftButtonUp += (x, e) => Run(() =>
            {
                if (suggested != null)
                {
                    ShowDetails(suggested.Game.Id);
                }
            });
        }

        private void SelectSuggestTab(bool quick)
        {
            settings.Options.SuggestQuick = quick;
            if (!editing)
            {
                settings.EndEdit();
            }

            ShowSuggestTab();
        }

        private void ShowSuggestTab()
        {
            var quick = settings.Options.SuggestQuick;
            Find<FrameworkElement>("FitPanel").Visibility = quick ? Visibility.Collapsed : Visibility.Visible;
            Find<FrameworkElement>("QuickPanel").Visibility = quick ? Visibility.Visible : Visibility.Collapsed;
            MarkTab("TabFit", !quick);
            MarkTab("TabQuick", quick);
            ShowDice();
        }

        private void MarkTab(string name, bool active)
        {
            MarkTab(Find<Button>(name), active);
        }

        internal static void MarkTab(Button tab, bool active)
        {
            if (active)
            {
                tab.Background = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
                tab.Foreground = Brushes.Black;
            }
            else
            {
                tab.SetResourceReference(Control.BackgroundProperty, "PhButtonBg");
                tab.SetResourceReference(Control.ForegroundProperty, "PhText");
            }
        }

        // Der Wuerfel gehoert nur zum Reiter "Passend". Versteckt statt entfernt, damit die Kopfzeile gleich hoch bleibt
        private void ShowDice()
        {
            Find<Button>("SuggestDice").Visibility =
                !settings.Options.SuggestQuick && suggestPool.Count > 1 ? Visibility.Visible : Visibility.Hidden;
        }

        private void LoadSuggestions(List<Game> games)
        {
            if (!IsSectionVisible("Suggest"))
            {
                return;
            }

            ShowSuggestTab();

            // Geschmack: je laenger gespielt, desto mehr zaehlen Genre, Entwickler und Reihe
            var played = games.Where(g => g.Playtime > 0 || g.Favorite)
                .Select(g => new { Game = g, Weight = Math.Sqrt(g.Playtime / 3600.0) + (g.Favorite ? 3 : 0) })
                .OrderByDescending(x => x.Weight).ToList();
            var genres = new Dictionary<Guid, double>();
            var developers = new Dictionary<Guid, double>();
            var series = new Dictionary<Guid, double>();
            foreach (var item in played)
            {
                AddWeight(genres, item.Game.GenreIds, item.Weight);
                AddWeight(developers, item.Game.DeveloperIds, item.Weight);
                AddWeight(series, item.Game.SeriesIds, item.Weight);
            }

            // Seltene Genres sagen mehr ueber den Geschmack als "Action", das fast ueberall steht
            var genreCount = games.SelectMany(g => g.GenreIds ?? new List<Guid>())
                .GroupBy(id => id).ToDictionary(x => x.Key, x => x.Count());
            var rarity = genreCount.ToDictionary(x => x.Key, x => Math.Log(1.0 + (double)games.Count / x.Value));

            var installedOnly = settings.Options.SuggestInstalledOnly;
            suggestPool = games
                .Where(g => g.Playtime == 0 && !IsDone(g) && (!installedOnly || g.IsInstalled))
                .Select(g => new Suggestion
                {
                    Game = g,
                    Score = Match(genres, g.GenreIds, rarity) + Match(developers, g.DeveloperIds) + 1.5 * Match(series, g.SeriesIds)
                })
                .OrderByDescending(x => x.Score).ThenBy(x => dice.Next())
                .ToList();

            // Aus der Rolle: nichts gemeinsam mit den gespielten Spielen. Gibt es das nicht,
            // dann die mit der geringsten Aehnlichkeit. Ohne Genre-Angaben laesst sich das nicht sagen.
            var strange = new List<Suggestion>();
            if (played.Count > 0)
            {
                var described = suggestPool.Where(x => x.Game.GenreIds != null && x.Game.GenreIds.Count > 0).ToList();
                strange = described.Where(x => x.Score <= 0).OrderBy(x => dice.Next()).Take(SuggestWildcards).ToList();
                foreach (var item in strange)
                {
                    item.Reason = Loc.T("LOCPH_SuggestStranger");
                }

                if (strange.Count < SuggestWildcards && described.Count > SuggestPool)
                {
                    var other = described.Where(x => x.Score > 0).OrderBy(x => x.Score).ThenBy(x => dice.Next())
                        .Take(SuggestWildcards - strange.Count).ToList();
                    foreach (var item in other)
                    {
                        item.Reason = Loc.T("LOCPH_SuggestDifferent");
                    }

                    strange.AddRange(other);
                }

                foreach (var item in strange)
                {
                    item.Wildcard = true;
                }
            }

            // Installierte haben feste Plaetze, sonst verschwinden sie unter den vielen anderen
            var places = SuggestPool - strange.Count;
            var fitting = suggestPool.Where(x => !x.Wildcard).ToList();
            var installed = fitting.Where(x => x.Game.IsInstalled).Take(SuggestPool / 2).ToList();
            var others = fitting.Where(x => !x.Game.IsInstalled).Take(places - installed.Count);
            suggestPool = installed.Concat(others).ToList();

            var used = new Dictionary<Guid, int>(); // wie oft ein Spiel schon in der Begruendung steht
            var playedGames = played.Select(x => x.Game).ToList();
            foreach (var suggestion in suggestPool)
            {
                suggestion.Reason = Reason(suggestion.Game, playedGames, genres, developers, series, rarity, used);
            }

            suggestPool.AddRange(strange);

            suggestQueue = new Queue<Suggestion>();
            flipTimer.Stop();
            flipFrames.Clear();

            // Der angezeigte Vorschlag bleibt, solange er noch passt
            var keep = suggested == null ? null : suggestPool.FirstOrDefault(x => x.Game.Id == suggested.Game.Id);
            if (keep != null)
            {
                suggested = keep;
                ShowSuggestion();
            }
            else
            {
                suggested = null;
                NextSuggestion(false);
            }
        }

        // Reihum in zufaelliger Folge, damit sich nichts wiederholt, bis alle dran waren
        private void NextSuggestion(bool animate)
        {
            if (flipTimer.IsEnabled)
            {
                return;
            }

            if (suggestQueue.Count == 0)
            {
                suggestQueue = new Queue<Suggestion>(suggestPool
                    .Where(x => suggested == null || x.Game.Id != suggested.Game.Id)
                    .OrderBy(x => dice.Next()));
            }

            if (suggestQueue.Count == 0)
            {
                ShowSuggestion();
                return;
            }

            var target = suggestQueue.Dequeue();
            if (!animate)
            {
                suggested = target;
                ShowSuggestion();
                return;
            }

            // Kurz durch ein paar andere blaettern, dann beim Vorschlag stehen bleiben
            flipFrames = new Queue<Suggestion>(suggestPool
                .Where(x => x != target && x != suggested)
                .OrderBy(x => dice.Next()).Take(3));
            flipFrames.Enqueue(target);
            FlipStep();
            flipTimer.Start();
        }

        private void FlipStep()
        {
            if (flipFrames.Count == 0)
            {
                flipTimer.Stop();
                return;
            }

            suggested = flipFrames.Dequeue();
            ShowSuggestion();

            var last = flipFrames.Count == 0;
            var duration = TimeSpan.FromMilliseconds(last ? 240 : 95);
            var page = Find<FrameworkElement>("SuggestPage");
            var slide = new DoubleAnimation(last ? 60 : 110, 0, duration);
            if (last)
            {
                flipTimer.Stop();
                slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            }

            page.RenderTransform.BeginAnimation(TranslateTransform.XProperty, slide);
            page.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.25, 1, duration));
        }

        private void ShowSuggestion()
        {
            var status = Find<TextBlock>("SuggestStatus");
            var body = Find<FrameworkElement>("SuggestBody");
            status.Visibility = suggested == null ? Visibility.Visible : Visibility.Collapsed;
            body.Visibility = suggested == null ? Visibility.Collapsed : Visibility.Visible;
            ShowDice();
            if (suggested == null)
            {
                status.Text = Loc.T(settings.Options.SuggestInstalledOnly ? "LOCPH_SuggestNoneInstalled" : "LOCPH_SuggestNone");
                return;
            }

            var game = suggested.Game;
            var cover = LoadImage(game.CoverImage, 240);
            Find<Border>("SuggestCover").Background = cover == null
                ? null
                : new ImageBrush(cover) { Stretch = Stretch.UniformToFill };
            Find<TextBlock>("SuggestName").Text = game.Name;

            var facts = Loc.T(game.IsInstalled ? "LOCPH_NextInstalled" : "LOCPH_NextNotInstalled");
            var entry = HltbStore.Get(HltbStore.Folder(api), game.Id);
            if (entry != null && entry.Main > 0)
            {
                facts += " · " + Loc.F("LOCPH_HltbHours", Hours(entry.Main));
            }

            Find<TextBlock>("SuggestFacts").Text = facts;
            Find<TextBlock>("SuggestReason").Text = suggested.Reason ?? Loc.T("LOCPH_SuggestRandom");
        }

        private static void AddWeight(Dictionary<Guid, double> weights, List<Guid> ids, double weight)
        {
            foreach (var id in ids ?? new List<Guid>())
            {
                double sum;
                weights.TryGetValue(id, out sum);
                weights[id] = sum + weight;
            }
        }

        // Was passt am besten: die Reihe, sonst der Entwickler, sonst das aussagekraeftigste Genre.
        // Unter den gespielten Spielen mit diesem Merkmal wird abgewechselt.
        private string Reason(Game game, List<Game> played, Dictionary<Guid, double> genres,
            Dictionary<Guid, double> developers, Dictionary<Guid, double> series,
            Dictionary<Guid, double> rarity, Dictionary<Guid, int> used)
        {
            var id = Best(game.SeriesIds, series, null);
            if (id != Guid.Empty)
            {
                var item = api.Database.Series.Get(id);
                var like = Pick(played, x => x.SeriesIds, id, used);
                if (item != null && like != null)
                {
                    return Loc.F("LOCPH_SuggestSeries", like.Name);
                }
            }

            id = Best(game.DeveloperIds, developers, null);
            if (id != Guid.Empty)
            {
                var item = api.Database.Companies.Get(id);
                var like = Pick(played, x => x.DeveloperIds, id, used);
                if (item != null && like != null)
                {
                    return Loc.F("LOCPH_SuggestDeveloper", item.Name, like.Name);
                }
            }

            id = Best(game.GenreIds, genres, rarity);
            if (id != Guid.Empty)
            {
                var item = api.Database.Genres.Get(id);
                var like = Pick(played, x => x.GenreIds, id, used);
                if (item != null && like != null)
                {
                    return Loc.F("LOCPH_SuggestBecause", item.Name, like.Name);
                }
            }

            return null;
        }

        private static Guid Best(List<Guid> ids, Dictionary<Guid, double> weights, Dictionary<Guid, double> rarity)
        {
            return (ids ?? new List<Guid>())
                .Where(id => weights.ContainsKey(id) && weights[id] > 0)
                .OrderByDescending(id => weights[id] * (rarity == null ? 1 : Math.Pow(rarity[id], 2)))
                .FirstOrDefault();
        }

        // Von den fuenf wichtigsten Spielen mit dem Merkmal das bisher seltenste
        private static Game Pick(List<Game> played, Func<Game, List<Guid>> ids, Guid id, Dictionary<Guid, int> used)
        {
            var game = played.Where(x => ids(x) != null && ids(x).Contains(id)).Take(5)
                .OrderBy(x => used.ContainsKey(x.Id) ? used[x.Id] : 0).FirstOrDefault();
            if (game != null)
            {
                used[game.Id] = (used.ContainsKey(game.Id) ? used[game.Id] : 0) + 1;
            }

            return game;
        }

        // 0 bis 1: wie wichtig sind die Eintraege des Spiels im Vergleich zum Spitzenreiter.
        // Mit rarity zaehlen seltene Eintraege mehr.
        private static double Match(Dictionary<Guid, double> weights, List<Guid> ids, Dictionary<Guid, double> rarity = null)
        {
            if (ids == null || ids.Count == 0 || weights.Count == 0)
            {
                return 0;
            }

            var top = weights.Values.Max();
            if (top <= 0)
            {
                return 0;
            }

            var factor = ids.Sum(id => rarity == null ? 1 : rarity[id]);
            return ids.Sum(id => weights.ContainsKey(id) ? weights[id] / top * (rarity == null ? 1 : rarity[id]) : 0) / factor;
        }

        private static int Shared(List<Guid> first, List<Guid> second)
        {
            return first == null || second == null ? 0 : first.Intersect(second).Count();
        }
    }
}
