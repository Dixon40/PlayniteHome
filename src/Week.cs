using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Playnite.SDK;
using Playnite.SDK.Data;
using Playnite.SDK.Models;

namespace PlayniteHome
{
    // Aufbau der Dateien des Addons "GameActivity" (nur die benoetigten Felder)
    public class ActivityItem
    {
        public DateTime DateSession { get; set; }
        public long ElapsedSeconds { get; set; }
    }

    public class ActivityFile
    {
        public List<ActivityItem> Items { get; set; }
    }

    internal class PlaySession
    {
        public Guid GameId;
        public DateTime Day; // Ortszeit, ohne Uhrzeit
        public long Seconds;
    }

    // Liest nur die gespeicherten Sitzungen, veraendert nichts
    internal static class ActivityStore
    {
        internal const string AddonId = "afbb1a0d-04a1-4d0c-9afa-c6e42ca855b4";

        private static readonly ConcurrentDictionary<string, Tuple<DateTime, List<PlaySession>>> cache =
            new ConcurrentDictionary<string, Tuple<DateTime, List<PlaySession>>>();

        public static string Folder(IPlayniteAPI api)
        {
            return Path.Combine(api.Paths.ExtensionsDataPath, AddonId, "GameActivity");
        }

        public static List<PlaySession> Read(string folder)
        {
            var result = new List<PlaySession>();
            foreach (var path in Directory.GetFiles(folder, "*.json"))
            {
                Guid id;
                if (!Guid.TryParse(Path.GetFileNameWithoutExtension(path), out id))
                {
                    continue;
                }

                try
                {
                    var changed = File.GetLastWriteTimeUtc(path);
                    Tuple<DateTime, List<PlaySession>> cached;
                    if (!cache.TryGetValue(path, out cached) || cached.Item1 != changed)
                    {
                        var file = Serialization.FromJson<ActivityFile>(File.ReadAllText(path));
                        var items = file == null || file.Items == null ? new List<ActivityItem>() : file.Items;
                        cached = Tuple.Create(changed, items
                            .Where(x => x != null && x.ElapsedSeconds > 0)
                            .Select(x => new PlaySession { GameId = id, Day = x.DateSession.ToLocalTime().Date, Seconds = x.ElapsedSeconds })
                            .ToList());
                        cache[path] = cached;
                    }

                    result.AddRange(cached.Item2);
                }
                catch (Exception ex)
                {
                    Log.Warn(ex, "GameActivity Daten nicht lesbar: " + path);
                }
            }

            return result;
        }
    }

    // "Deine Woche": Spielzeit, Vergleich, Balken je Tag, Spiel der Woche, Spielserie
    internal partial class HomeView
    {
        private int weekRequest;

        private async void LoadWeek(List<Game> games)
        {
            if (!IsSectionVisible("Week"))
            {
                return;
            }

            var request = ++weekRequest;
            try
            {
                var folder = ActivityStore.Folder(api);
                var sessions = await System.Threading.Tasks.Task.Run(() =>
                    Directory.Exists(folder) ? ActivityStore.Read(folder) : null);
                if (request == weekRequest)
                {
                    ShowWeek(games, sessions);
                }
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Playnite Home: Wochenrueckblick nicht ladbar");
            }
        }

        private void ShowWeek(List<Game> games, List<PlaySession> sessions)
        {
            var status = Find<TextBlock>("WeekStatus");
            var body = Find<FrameworkElement>("WeekBody");
            status.Visibility = sessions == null ? Visibility.Visible : Visibility.Collapsed;
            body.Visibility = sessions == null ? Visibility.Collapsed : Visibility.Visible;
            Find<TextBlock>("WeekRange").Text = "";
            if (sessions == null)
            {
                status.Text = Loc.T("LOCPH_WeekNoAddon");
                return;
            }

            // Nur Spiele, die noch sichtbar in der Bibliothek sind
            var known = games.ToDictionary(g => g.Id);
            sessions = sessions.Where(s => known.ContainsKey(s.GameId)).ToList();

            var today = DateTime.Today;
            var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
            var week = sessions.Where(s => s.Day >= monday && s.Day <= today).ToList();
            var total = week.Sum(s => s.Seconds);
            // Vergleich mit demselben Zeitraum der Vorwoche, sonst sieht jeder Montag schlecht aus
            var before = sessions.Where(s => s.Day >= monday.AddDays(-7) && s.Day <= today.AddDays(-7)).Sum(s => s.Seconds);

            Find<TextBlock>("WeekRange").Text = Loc.F("LOCPH_WeekRange", monday, monday.AddDays(6));
            Find<TextBlock>("WeekTotal").Text = FormatTime((ulong)total);

            var change = Find<TextBlock>("WeekChange");
            var difference = total - before;
            if (Math.Abs(difference) < 60)
            {
                change.Text = Loc.T("LOCPH_WeekSame");
                change.SetResourceReference(TextBlock.ForegroundProperty, "PhMuted");
            }
            else
            {
                change.Text = Loc.F(difference > 0 ? "LOCPH_WeekMore" : "LOCPH_WeekLess", FormatTime((ulong)Math.Abs(difference)));
                if (difference > 0)
                {
                    change.Foreground = new SolidColorBrush(Color.FromRgb(0x3C, 0xC4, 0x7C));
                }
                else
                {
                    change.SetResourceReference(TextBlock.ForegroundProperty, "PhMuted");
                }
            }

            var chart = Find<System.Windows.Controls.Primitives.UniformGrid>("WeekChart");
            var labels = Find<System.Windows.Controls.Primitives.UniformGrid>("WeekDays");
            chart.Children.Clear();
            labels.Children.Clear();
            var days = Enumerable.Range(0, 7)
                .Select(i => week.Where(s => s.Day == monday.AddDays(i)).Sum(s => s.Seconds)).ToList();
            var max = Math.Max(1, days.Max());
            for (var i = 0; i < 7; i++)
            {
                var day = monday.AddDays(i);
                var bar = new Border
                {
                    Height = days[i] == 0 ? 3 : 8 + 52.0 * days[i] / max,
                    Margin = new Thickness(2, 0, 2, 0),
                    CornerRadius = new CornerRadius(2),
                    VerticalAlignment = VerticalAlignment.Bottom,
                    ToolTip = Loc.Date(day) + ": " + FormatTime((ulong)days[i])
                };
                bar.SetResourceReference(Border.BackgroundProperty, days[i] == 0 ? "PhTrack" : "PhAccent");
                chart.Children.Add(bar);

                var label = new TextBlock
                {
                    Text = Loc.Culture.DateTimeFormat.GetShortestDayName(day.DayOfWeek),
                    FontSize = 12.5,
                    TextAlignment = TextAlignment.Center,
                    FontWeight = day == today ? FontWeights.Bold : FontWeights.Normal
                };
                label.SetResourceReference(TextBlock.ForegroundProperty, day == today ? "PhText" : "PhMuted");
                labels.Children.Add(label);
            }

            var button = Find<Button>("WeekGame");
            var top = week.GroupBy(s => s.GameId).OrderByDescending(x => x.Sum(s => s.Seconds)).FirstOrDefault();
            button.Visibility = top == null ? Visibility.Collapsed : Visibility.Visible;
            if (top != null)
            {
                var game = known[top.Key];
                button.Tag = game.Id; // Klick oeffnet die Details wie bei den Covern
                var cover = LoadImage(game.CoverImage, 240);
                Find<Border>("WeekCover").Background = cover == null
                    ? null
                    : new ImageBrush(cover) { Stretch = Stretch.Fill };
                Find<TextBlock>("WeekName").Text = game.Name;
                Find<TextBlock>("WeekFacts").Text = Loc.F(top.Count() == 1 ? "LOCPH_WeekSession" : "LOCPH_WeekSessions",
                    FormatTime((ulong)top.Sum(s => s.Seconds)), top.Count());
            }

            // Tage in Folge; wer heute noch nicht gespielt hat, behaelt die Serie bis heute Abend
            var played = new HashSet<DateTime>(sessions.Select(s => s.Day));
            var cursor = played.Contains(today) ? today : today.AddDays(-1);
            var streak = 0;
            while (played.Contains(cursor))
            {
                streak++;
                cursor = cursor.AddDays(-1);
            }

            var line = Find<TextBlock>("WeekStreak");
            line.Visibility = streak >= 2 ? Visibility.Visible : Visibility.Collapsed;
            line.Text = Loc.F("LOCPH_WeekStreak", streak);
        }
    }
}
