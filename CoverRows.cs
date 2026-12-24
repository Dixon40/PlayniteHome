using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace PlayniteHome
{
    // Einstellung einer Cover-Reihe
    public class CoverRowOption
    {
        public string Key { get; set; }
        public bool Visible { get; set; }
        public string Sort { get; set; }
        public Guid PresetId { get; set; }

        public string Title
        {
            get { return Loc.T("LOCPH_Row" + Key); }
        }

        public Visibility PresetVisibility
        {
            get { return IsPreset ? Visibility.Visible : Visibility.Collapsed; }
        }

        internal bool IsPreset
        {
            get { return Key != null && Key.StartsWith("Preset", StringComparison.Ordinal); }
        }

        private static readonly string[] Keys = { "Recent", "Favorites", "Added", "NotPlayed", "Preset1", "Preset2" };

        private static string DefaultSort(string key)
        {
            if (key == "Recent") return "LastPlayed";
            if (key == "Added") return "Added";
            if (key == "NotPlayed") return "Random";
            return "Name";
        }

        // Liefert eigene Kopien, entfernt Unbekanntes und haengt fehlende Reihen an
        public static ObservableCollection<CoverRowOption> Normalize(IEnumerable<CoverRowOption> saved)
        {
            var result = new ObservableCollection<CoverRowOption>();
            foreach (var item in saved ?? Enumerable.Empty<CoverRowOption>())
            {
                if (Keys.Contains(item.Key) && result.All(x => x.Key != item.Key))
                {
                    result.Add(new CoverRowOption { Key = item.Key, Visible = item.Visible, PresetId = item.PresetId,
                        Sort = item.Sort ?? DefaultSort(item.Key) });
                }
            }

            foreach (var key in Keys.Where(k => result.All(x => x.Key != k)))
            {
                result.Add(new CoverRowOption { Key = key, Visible = true, Sort = DefaultSort(key) });
            }

            return result;
        }
    }

    // Auswahlfeld in den Einstellungen
    public class Choice
    {
        public object Value { get; set; }
        public string Text { get; set; }
    }

    // Welche Spiele stehen in einer Reihe
    internal static class CoverSource
    {
        private static readonly Random random = new Random();

        // null, wenn die Reihe nicht angezeigt werden kann (kein Preset gewaehlt)
        public static List<Game> Games(IPlayniteAPI api, List<Game> games, CoverRowOption row, int count, out string title)
        {
            title = row.Key == "Recent" ? Loc.T("LOCPH_Recent") : row.Title;
            IEnumerable<Game> source;
            switch (row.Key)
            {
                case "Recent":
                    // erst die zuletzt gespielten auswaehlen, dann diese sortieren
                    source = games.Where(g => g.LastActivity != null).OrderByDescending(g => g.LastActivity).Take(count);
                    break;
                case "Favorites":
                    source = games.Where(g => g.Favorite);
                    break;
                case "Added":
                    source = games.OrderByDescending(g => g.Added).Take(count);
                    break;
                case "NotPlayed":
                    source = games.Where(g => g.Playtime == 0);
                    break;
                default:
                    var preset = row.PresetId == Guid.Empty ? null : api.Database.FilterPresets.Get(row.PresetId);
                    if (preset == null)
                    {
                        return null;
                    }

                    title = preset.Name;
                    var showHidden = preset.Settings != null && preset.Settings.Hidden;
                    source = api.Database.GetFilteredGames(preset.Settings).Where(g => showHidden || !g.Hidden);
                    break;
            }

            return Sort(source, row.Sort).Take(count).ToList();
        }

        private static IEnumerable<Game> Sort(IEnumerable<Game> games, string sort)
        {
            switch (sort)
            {
                case "LastPlayed":
                    return games.OrderByDescending(g => g.LastActivity);
                case "Added":
                    return games.OrderByDescending(g => g.Added);
                case "Playtime":
                    return games.OrderByDescending(g => g.Playtime);
                case "Random":
                    return games.ToList().OrderBy(g => random.Next()).ToList();
                default:
                    return games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase);
            }
        }
    }

    // Eine Reihe auf der Startseite samt Pfeilen und Blaettern
    internal class CoverRowView
    {
        private const double Item = 158; // Cover 146 x 195 (3:4) samt Abstand

        public readonly string Key;
        public readonly string Title;
        public readonly FrameworkElement Root;
        public readonly TextBlock Header;
        public readonly ItemsControl List;

        private readonly Button left;
        private readonly Button right;
        private readonly Grid grid;
        private readonly TranslateTransform shift = new TranslateTransform();
        private int perPage = 7; // richtet sich nach der Breite
        private double offset;
        private int total;

        public CoverRowView(DataTemplate template, string key, string title, int count)
        {
            Key = key;
            Title = title;
            total = count;

            var panel = (StackPanel)template.LoadContent();
            Root = panel;
            Header = (TextBlock)panel.Children[0];
            Header.Text = title;

            var dock = (DockPanel)panel.Children[1];
            left = (Button)dock.Children[0];
            right = (Button)dock.Children[1];
            grid = (Grid)((Viewbox)dock.Children[2]).Child;
            List = (ItemsControl)((StackPanel)grid.Children[0]).Children[0];
            List.RenderTransform = shift;

            left.Click += (x, e) => Scroll(-perPage * Item);
            right.Click += (x, e) => Scroll(perPage * Item);
            // So viele Cover wie passen, damit sie bei jeder Fensterbreite etwa gleich gross bleiben
            dock.SizeChanged += (x, e) => Arrange(e);
            Scroll(0);
        }

        private void Arrange(SizeChangedEventArgs e)
        {
            var width = e.NewSize.Width - 88; // ohne die Pfeile im Seitenrand
            if (!e.WidthChanged || width <= 0)
            {
                return;
            }

            var fits = Math.Max(3, (int)Math.Round((width + 12) / Item));
            var virtualWidth = fits * Item - 12;
            grid.Width = virtualWidth;
            left.Height = right.Height = 195 * width / virtualWidth;
            if (fits != perPage)
            {
                perPage = fits;
                offset = 0;
            }

            Scroll(0);
        }

        private void Scroll(double distance)
        {
            var max = Math.Max(0, (total - perPage) * Item);
            offset = Math.Max(0, Math.Min(max, offset + distance));

            if (distance == 0)
            {
                shift.BeginAnimation(TranslateTransform.XProperty, null);
                shift.X = -offset;
            }
            else
            {
                shift.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(-offset, TimeSpan.FromMilliseconds(350))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
                    });
            }

            // Die Pfeile liegen im Seitenrand; Hidden haelt die Cover buendig an ihrem Platz
            left.Visibility = offset > 0 ? Visibility.Visible : Visibility.Hidden;
            right.Visibility = offset < max ? Visibility.Visible : Visibility.Hidden;
        }
    }
}
