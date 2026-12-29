using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Playnite.SDK.Models;

namespace PlayniteHome
{
    internal class StatEntry
    {
        public string Label;
        public double Value;
        public Brush Color;
    }

    // Statistik-Overlay: Kennzahlen, Genres, Stores/Plattformen, Top 10, Jahre, Monate
    internal partial class HomeView
    {
        private static readonly string[] ChartColors =
            { "#45AEF0", "#3CC47C", "#F0A93B", "#8B6FE8", "#E8677A", "#2BC0B4", "#D9C23B", "#C06FD0" };

        private PanelResizer statsResizer;
        private List<Game> statsGames = new List<Game>();
        private bool genreByTime;
        private bool byPlatform;
        private int statsRequest;

        private bool StatsOpen
        {
            get { return Find<FrameworkElement>("StatsOverlay").Visibility == Visibility.Visible; }
        }

        private void InitStats()
        {
            Find<Button>("StatsButton").Click += (x, e) => Run(ShowStats);
            Find<Button>("StatsCloseButton").Click += (x, e) => CloseStats();
            Find<Border>("StatsShade").MouseLeftButtonUp += (x, e) => CloseStats();
            Find<Button>("GenreCountButton").Click += (x, e) => Run(() => { genreByTime = false; ShowGenres(); });
            Find<Button>("GenreTimeButton").Click += (x, e) => Run(() => { genreByTime = true; ShowGenres(); });
            Find<Button>("StoreButton").Click += (x, e) => Run(() => { byPlatform = false; ShowStores(); });
            Find<Button>("PlatformButton").Click += (x, e) => Run(() => { byPlatform = true; ShowStores(); });
            Find<Grid>("StatsColumns").SizeChanged += (x, e) => ArrangeStatsColumns();

            // Die Statistik-Kachel oeffnet das Overlay ebenfalls (nicht im Bearbeitungsmodus)
            var tile = Find<StackPanel>("Sec_Stats");
            tile.MouseEnter += (x, e) =>
            {
                var card = (FrameworkElement)tile.Children[0];
                if (editing)
                {
                    card.ClearValue(FrameworkElement.CursorProperty);
                }
                else
                {
                    card.Cursor = Cursors.Hand;
                }
            };
            tile.MouseLeftButtonUp += (x, e) =>
            {
                if (!editing)
                {
                    Run(ShowStats);
                }
            };

            RoundCorners("StatsArea");
            statsResizer = MakeMovable("StatsOverlay", "StatsArea", 520, 400,
                () => settings.Options.RememberOverlays ? settings.Options.StatsRect : null, rect => settings.Options.StatsRect = rect);
        }

        private void CloseStats()
        {
            Find<FrameworkElement>("StatsOverlay").Visibility = Visibility.Collapsed;
        }

        private void ShowStats()
        {
            statsGames = api.Database.Games.Where(g => !g.Hidden).ToList();
            ShowFigures();
            ShowGenres();
            ShowStores();
            ShowTopGames();
            ShowYears();
            LoadMonths(statsGames);

            Find<ScrollViewer>("StatsScroll").ScrollToTop();
            Find<FrameworkElement>("StatsOverlay").Visibility = Visibility.Visible;
            statsResizer.Apply();
            Find<Button>("StatsCloseButton").Focus();
        }

        private void ArrangeStatsColumns()
        {
            var grid = Find<Grid>("StatsColumns");
            var narrow = grid.ActualWidth < 700;
            var cards = new[] { "GenreCard", "StoreCard", "TopCard", "TimeCards" };
            for (var i = 0; i < cards.Length; i++)
            {
                var card = Find<FrameworkElement>(cards[i]);
                Grid.SetRow(card, narrow ? i : i / 2);
                Grid.SetColumn(card, narrow ? 0 : i % 2);
                Grid.SetColumnSpan(card, narrow ? 2 : 1);
                card.Margin = new Thickness(!narrow && i % 2 == 1 ? 7 : 0, 0, !narrow && i % 2 == 0 ? 7 : 0, 14);
            }
        }

        private void ShowFigures()
        {
            var panel = Find<UniformGrid>("StatsFigures");
            panel.Children.Clear();
            var seconds = statsGames.Aggregate(0UL, (sum, g) => sum + g.Playtime);
            AddFigure(panel, statsGames.Count.ToString("N0", Loc.Culture), "LOCPH_StatsGames");
            AddFigure(panel, statsGames.Count(g => g.IsInstalled).ToString("N0", Loc.Culture), "LOCPH_StatsInstalled");
            AddFigure(panel, (seconds / 3600).ToString("N0", Loc.Culture) + " h", "LOCPH_StatsPlaytime");
            AddFigure(panel, statsGames.Count(g => g.Playtime == 0).ToString("N0", Loc.Culture), "LOCPH_StatsNeverPlayed");
        }

        private void AddFigure(Panel panel, string value, string key)
        {
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = value, FontSize = 27.5, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center });
            var label = Muted(Loc.T(key), 12);
            label.TextAlignment = TextAlignment.Center;
            stack.Children.Add(label);
            var card = new Border
            {
                Style = (Style)view.Resources["Card"],
                Padding = new Thickness(8, 12, 8, 12),
                Margin = new Thickness(panel.Children.Count == 0 ? 0 : 5, 0, panel.Children.Count == 3 ? 0 : 5, 14),
                Child = stack
            };
            panel.Children.Add(card);
        }

        private static TextBlock Muted(string text, double size)
        {
            var block = new TextBlock { Text = text, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis };
            block.SetResourceReference(TextBlock.ForegroundProperty, "PhMuted");
            return block;
        }

        private void MarkToggle(string name, bool active)
        {
            var button = Find<Button>(name);
            if (active)
            {
                button.Background = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
                button.Foreground = Brushes.Black;
            }
            else
            {
                button.SetResourceReference(Control.BackgroundProperty, "PhButtonBg");
                button.SetResourceReference(Control.ForegroundProperty, "PhText");
            }
        }

        // Die groessten 8 Eintraege, der Rest wird zu "Sonstige"
        private static List<StatEntry> TopEntries(Dictionary<string, double> totals)
        {
            var sorted = totals.Where(x => x.Value > 0).OrderByDescending(x => x.Value).ThenBy(x => x.Key).ToList();
            var result = sorted.Take(ChartColors.Length).Select((x, i) => new StatEntry
            {
                Label = x.Key,
                Value = x.Value,
                Color = new SolidColorBrush((Color)ColorConverter.ConvertFromString(ChartColors[i]))
            }).ToList();

            var rest = sorted.Skip(ChartColors.Length).Sum(x => x.Value);
            if (rest > 0)
            {
                result.Add(new StatEntry
                {
                    Label = Loc.T("LOCPH_StatsOther"),
                    Value = rest,
                    Color = new SolidColorBrush(Color.FromRgb(0x8A, 0x8F, 0x98))
                });
            }

            return result;
        }

        private static void AddTo(Dictionary<string, double> totals, string key, double value)
        {
            double old;
            totals.TryGetValue(key, out old);
            totals[key] = old + value;
        }

        private void ShowGenres()
        {
            MarkToggle("GenreCountButton", !genreByTime);
            MarkToggle("GenreTimeButton", genreByTime);

            var totals = new Dictionary<string, double>();
            foreach (var game in statsGames.Where(g => g.Genres != null))
            {
                foreach (var genre in game.Genres)
                {
                    AddTo(totals, genre.Name, genreByTime ? game.Playtime / 3600.0 : 1);
                }
            }

            var entries = TopEntries(totals);
            var sum = entries.Sum(x => x.Value);
            var canvas = Find<Canvas>("GenreDonut");
            canvas.Children.Clear();
            var legend = Find<StackPanel>("GenreLegend");
            legend.Children.Clear();
            Find<TextBlock>("GenreTotal").Text = sum > 0 ? totals.Count.ToString() : "–";

            var angle = 0.0;
            foreach (var entry in entries)
            {
                var share = entry.Value / sum;
                var value = genreByTime
                    ? Math.Round(entry.Value).ToString("N0", Loc.Culture) + " h"
                    : entry.Value.ToString("N0", Loc.Culture);
                var slice = Slice(angle, share * 360, entry.Color);
                slice.ToolTip = entry.Label + ": " + value;
                canvas.Children.Add(slice);
                angle += share * 360;

                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2), ToolTip = entry.Label + ": " + value };
                var dot = new Ellipse { Width = 9, Height = 9, Fill = entry.Color, Margin = new Thickness(0, 0, 7, 0) };
                DockPanel.SetDock(dot, Dock.Left);
                row.Children.Add(dot);
                var percent = Muted(Math.Round(share * 100).ToString("0") + " %", 12);
                percent.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(percent, Dock.Right);
                row.Children.Add(percent);
                row.Children.Add(new TextBlock { Text = entry.Label, FontSize = 13.5, TextTrimming = TextTrimming.CharacterEllipsis });
                legend.Children.Add(row);
            }

            if (entries.Count == 0)
            {
                legend.Children.Add(Muted(Loc.T("LOCPH_StatsNoData"), 12));
            }
        }

        // Ein Stueck des Rings; 0 Grad ist oben
        private static System.Windows.Shapes.Path Slice(double start, double sweep, Brush color)
        {
            const double center = 75, radius = 62, width = 22;
            var path = new System.Windows.Shapes.Path { Stroke = color, StrokeThickness = width };
            if (sweep >= 359.9)
            {
                path.Data = new EllipseGeometry(new Point(center, center), radius, radius);
                return path;
            }

            Func<double, Point> at = a => new Point(
                center + radius * Math.Sin(a * Math.PI / 180), center - radius * Math.Cos(a * Math.PI / 180));
            var figure = new PathFigure { StartPoint = at(start) };
            figure.Segments.Add(new ArcSegment(at(start + sweep), new Size(radius, radius), 0,
                sweep > 180, SweepDirection.Clockwise, true));
            var geometry = new PathGeometry();
            geometry.Figures.Add(figure);
            path.Data = geometry;
            return path;
        }

        private void ShowStores()
        {
            MarkToggle("StoreButton", !byPlatform);
            MarkToggle("PlatformButton", byPlatform);

            var totals = new Dictionary<string, double>();
            foreach (var game in statsGames)
            {
                if (!byPlatform)
                {
                    AddTo(totals, game.Source != null ? game.Source.Name : "Playnite", 1);
                }
                else if (game.Platforms != null)
                {
                    foreach (var platform in game.Platforms)
                    {
                        AddTo(totals, platform.Name, 1);
                    }
                }
            }

            var entries = TopEntries(totals);
            var list = Find<StackPanel>("StoreList");
            list.Children.Clear();
            var max = entries.Count == 0 ? 1 : entries.Max(x => x.Value);
            foreach (var entry in entries)
            {
                var head = new DockPanel();
                var count = Muted(entry.Value.ToString("N0", Loc.Culture), 12);
                DockPanel.SetDock(count, Dock.Right);
                head.Children.Add(count);
                head.Children.Add(new TextBlock { Text = entry.Label, FontSize = 13.5, TextTrimming = TextTrimming.CharacterEllipsis });

                var track = new Grid { Height = 6, Margin = new Thickness(0, 3, 0, 8) };
                track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(entry.Value, GridUnitType.Star) });
                track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(max - entry.Value, GridUnitType.Star) });
                var back = new Border { CornerRadius = new CornerRadius(3) };
                back.SetResourceReference(Border.BackgroundProperty, "PhTrack");
                Grid.SetColumnSpan(back, 2);
                track.Children.Add(back);
                track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = entry.Color });

                list.Children.Add(head);
                list.Children.Add(track);
            }

            if (entries.Count == 0)
            {
                list.Children.Add(Muted(Loc.T("LOCPH_StatsNoData"), 12));
            }
        }

        private void ShowTopGames()
        {
            var list = Find<StackPanel>("TopList");
            list.Children.Clear();
            var top = statsGames.Where(g => g.Playtime > 0).OrderByDescending(g => g.Playtime).Take(10).ToList();
            for (var i = 0; i < top.Count; i++)
            {
                var game = top[i];
                var row = new DockPanel();
                var rank = Muted((i + 1).ToString(), 12);
                rank.Width = 22;
                rank.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(rank);

                var cover = LoadImage(game.CoverImage, 100);
                var image = new Border { Width = 30, Height = 40, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 10, 0) };
                if (cover == null)
                {
                    image.SetResourceReference(Border.BackgroundProperty, "PhTrack");
                }
                else
                {
                    image.Background = new ImageBrush(cover) { Stretch = Stretch.Fill };
                }

                row.Children.Add(image);
                var time = Muted(FormatTime(game.Playtime), 12);
                time.VerticalAlignment = VerticalAlignment.Center;
                time.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(time, Dock.Right);
                row.Children.Add(time);
                row.Children.Add(new TextBlock
                {
                    Text = game.Name,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                });

                // Der Klick wird wie bei den Covern ueber die Guid im Tag verarbeitet
                list.Children.Add(new Button { Style = (Style)view.Resources["RowButton"], Tag = game.Id, Content = row });
            }

            if (top.Count == 0)
            {
                list.Children.Add(Muted(Loc.T("LOCPH_StatsNoData"), 12));
            }
        }

        // Siegertreppchen in der Kachel "Meistgespielt": links Platz 2, Mitte 1, rechts 3
        private void ShowPodium(List<Game> games)
        {
            var podium = Find<UniformGrid>("Podium");
            podium.Children.Clear();
            var top = games.Where(g => g.Playtime > 0).OrderByDescending(g => g.Playtime).Take(3).ToList();
            Find<FrameworkElement>("PodiumBody").Visibility = top.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

            foreach (var place in new[] { 1, 0, 2 })
            {
                if (place >= top.Count)
                {
                    podium.Children.Add(new Border());
                    continue;
                }

                var game = top[place];
                var stack = new StackPanel();

                var cover = LoadImage(game.CoverImage, 240);
                var image = new Border
                {
                    Width = place == 0 ? 80 : 66,
                    Height = place == 0 ? 107 : 88,
                    CornerRadius = new CornerRadius(5),
                    Margin = new Thickness(0, 0, 0, 5),
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                if (cover == null)
                {
                    image.SetResourceReference(Border.BackgroundProperty, "PhTrack");
                }
                else
                {
                    image.Background = new ImageBrush(cover) { Stretch = Stretch.Fill };
                }

                stack.Children.Add(image);

                // Stufe in Gold, Silber oder Bronze
                stack.Children.Add(new Border
                {
                    Height = place == 0 ? 44 : place == 1 ? 32 : 22,
                    CornerRadius = new CornerRadius(4, 4, 0, 0),
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                        place == 0 ? "#E5B93C" : place == 1 ? "#B4BCC6" : "#C98650")),
                    Child = new TextBlock
                    {
                        Text = (place + 1).ToString(),
                        FontSize = place == 0 ? 20 : 15,
                        FontWeight = FontWeights.Bold,
                        Foreground = Brushes.Black,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                });

                // Feste Hoehe, damit alle drei Stufen auf einer Linie stehen
                stack.Children.Add(new TextBlock
                {
                    Text = game.Name,
                    FontSize = 12.5,
                    Height = 30,
                    LineHeight = 15,
                    LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                    TextWrapping = TextWrapping.Wrap,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextAlignment = TextAlignment.Center,
                    Margin = new Thickness(0, 5, 0, 0)
                });
                podium.Children.Add(new Button
                {
                    Style = (Style)view.Resources["RowButton"],
                    Tag = game.Id, // Klick oeffnet die Details wie bei den Covern
                    ToolTip = game.Name,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Content = stack
                });
            }
        }

        // Die letzten 12 Jahre einzeln, alles davor in einer Saeule
        private void ShowYears()
        {
            var years = statsGames.Where(g => g.ReleaseDate != null).Select(g => g.ReleaseDate.Value.Year).ToList();
            var first = DateTime.Today.Year - 11;
            var entries = new List<StatEntry>
            {
                new StatEntry { Label = Loc.T("LOCPH_StatsOlder"), Value = years.Count(y => y < first) }
            };
            for (var year = first; year <= DateTime.Today.Year; year++)
            {
                entries.Add(new StatEntry { Label = (year % 100).ToString("00"), Value = years.Count(y => y == year) });
            }

            ShowColumns(Find<UniformGrid>("YearChart"), entries);
        }

        private void ShowColumns(UniformGrid chart, List<StatEntry> entries)
        {
            chart.Children.Clear();
            chart.Columns = entries.Count;
            var max = Math.Max(1, entries.Max(x => x.Value));
            foreach (var entry in entries)
            {
                var value = Math.Round(entry.Value);
                var stack = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Background = Brushes.Transparent,
                    ToolTip = entry.Label + ": " + value.ToString("N0", Loc.Culture)
                };
                var number = Muted(value > 0 ? value.ToString("0") : "", 10);
                number.TextAlignment = TextAlignment.Center;
                number.TextTrimming = TextTrimming.None;
                stack.Children.Add(number);
                var bar = new Border
                {
                    Height = entry.Value <= 0 ? 2 : 4 + 70 * entry.Value / max,
                    Margin = new Thickness(2, 2, 2, 4),
                    CornerRadius = new CornerRadius(2)
                };
                bar.SetResourceReference(Border.BackgroundProperty, entry.Value <= 0 ? "PhTrack" : "PhAccent");
                stack.Children.Add(bar);
                var label = Muted(entry.Label, 10);
                label.TextAlignment = TextAlignment.Center;
                label.TextTrimming = TextTrimming.None;
                stack.Children.Add(label);
                chart.Children.Add(stack);
            }
        }

        private async void LoadMonths(List<Game> games)
        {
            var request = ++statsRequest;
            var status = Find<TextBlock>("MonthStatus");
            var chart = Find<UniformGrid>("MonthChart");
            chart.Children.Clear();
            status.Visibility = Visibility.Visible;
            status.Text = Loc.T("LOCPH_Loading");
            try
            {
                var folder = ActivityStore.Folder(api);
                var sessions = await System.Threading.Tasks.Task.Run(() =>
                    Directory.Exists(folder) ? ActivityStore.Read(folder) : null);
                if (request != statsRequest)
                {
                    return;
                }

                if (sessions == null)
                {
                    status.Text = Loc.T("LOCPH_StatsNoActivity");
                    return;
                }

                var known = new HashSet<Guid>(games.Select(g => g.Id));
                var current = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
                var entries = Enumerable.Range(0, 12).Select(i =>
                {
                    var month = current.AddMonths(i - 11);
                    return new StatEntry
                    {
                        Label = month.ToString("MMM", Loc.Culture).TrimEnd('.'),
                        Value = sessions.Where(s => known.Contains(s.GameId) &&
                            s.Day.Year == month.Year && s.Day.Month == month.Month).Sum(s => s.Seconds) / 3600.0
                    };
                }).ToList();
                status.Visibility = Visibility.Collapsed;
                ShowColumns(chart, entries);
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Playnite Home: Monatsstatistik nicht ladbar");
                status.Text = Loc.F("LOCPH_Failed", ex.Message);
            }
        }
    }
}
