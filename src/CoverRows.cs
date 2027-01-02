using System.Windows.Media.Effects;
using System.Windows.Input;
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
        public const int MaxLines = 6;

        public string Key { get; set; }
        public bool Visible { get; set; }
        public string Sort { get; set; }
        public int Lines { get; set; } // Zeilen untereinander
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

        private static readonly string[] Keys = { "Installed", "Recent", "Favorites", "Added", "NotPlayed", "Preset1", "Preset2" };

        private static string DefaultSort(string key)
        {
            if (key == "Installed") return "InstallDate";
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
                    result.Add(new CoverRowOption { Key = item.Key, Visible = item.Visible && (!item.IsPreset || item.PresetId != Guid.Empty),
                        PresetId = item.PresetId,
                        Lines = Math.Max(1, Math.Min(MaxLines, item.Lines)),
                        Sort = item.Sort ?? DefaultSort(item.Key) });
                }
            }

            // Neu: "Installiert" steht auch bei gespeicherter Reihenfolge zuerst ganz oben
            if (result.All(x => x.Key != "Installed"))
            {
                result.Insert(0, new CoverRowOption { Key = "Installed", Visible = true, Sort = DefaultSort("Installed"), Lines = 1 });
            }

            foreach (var key in Keys.Where(k => result.All(x => x.Key != k)))
            {
                result.Add(new CoverRowOption { Key = key, Visible = !key.StartsWith("Preset", StringComparison.Ordinal),
                    Sort = DefaultSort(key), Lines = 1 });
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
            var source = Source(api, games, row, ref count, out title);
            return source == null ? null : Sort(api, source, row.Sort).Take(count).ToList();
        }

        // Wie viele Spiele es fuer die Reihe insgesamt gibt
        public static int Available(IPlayniteAPI api, List<Game> games, CoverRowOption row)
        {
            string title;
            var count = int.MaxValue;
            var source = Source(api, games, row, ref count, out title);
            return source == null ? 0 : source.Count();
        }

        // Alle Spiele, die in die Reihe gehoeren
        public static HashSet<Guid> Ids(IPlayniteAPI api, List<Game> games, CoverRowOption row)
        {
            string title;
            var count = int.MaxValue;
            return new HashSet<Guid>((Source(api, games, row, ref count, out title) ?? Enumerable.Empty<Game>()).Select(g => g.Id));
        }

        private static IEnumerable<Game> Source(IPlayniteAPI api, List<Game> games, CoverRowOption row, ref int count, out string title)
        {
            title = row.Key == "Recent" ? Loc.T("LOCPH_Recent") : row.Title;
            IEnumerable<Game> source;
            switch (row.Key)
            {
                case "Recent":
                    // erst die zuletzt gespielten auswaehlen, dann diese sortieren
                    source = games.Where(g => g.LastActivity != null).OrderByDescending(g => g.LastActivity).Take(count);
                    break;
                case "Installed":
                    source = games.Where(g => g.IsInstalled);
                    count = int.MaxValue; // alle startklaren Spiele, nicht nur die eingestellte Anzahl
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

            return source;
        }

        // Playnite merkt sich kein Installationsdatum. Zuerst zaehlt das selbst gemerkte (InstallDates),
        // dann der Installationsordner, der Ordner der .exe und zuletzt das Hinzufuegen
        private static DateTime InstallDate(IPlayniteAPI api, Game game)
        {
            var known = InstallDates.Get(game.Id);
            if (known != null)
            {
                return known.Value;
            }

            try
            {
                // Bei ROMs sagen Datei- und Ordnerdatum nichts aus (bleiben beim Verschieben erhalten),
                // dort zaehlt, wann das Spiel zu Playnite hinzugefuegt wurde
                if (game.IsInstalled && (game.Roms == null || game.Roms.Count == 0))
                {
                    var found = FolderDate(api, game, game.InstallDirectory) ?? ActionDate(api, game);
                    if (found != null)
                    {
                        return found.Value;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Installationsdatum nicht lesbar: " + game.Name);
            }

            return game.Added ?? DateTime.MinValue;
        }

        private static DateTime? FolderDate(IPlayniteAPI api, Game game, string directory)
        {
            var folder = FullPath(api, game, directory, null);
            return folder != null && System.IO.Directory.Exists(folder)
                ? System.IO.Directory.GetCreationTime(folder)
                : (DateTime?)null;
        }

        // Selbst hinzugefuegte Spiele: nur eine Aktion mit Pfad zur .exe
        private static DateTime? ActionDate(IPlayniteAPI api, Game game)
        {
            foreach (var action in game.GameActions ?? Enumerable.Empty<GameAction>())
            {
                if (!action.IsPlayAction || action.Type != GameActionType.File)
                {
                    continue;
                }

                var file = FullPath(api, game, action.Path, action.WorkingDir);
                if (file != null && System.IO.File.Exists(file))
                {
                    return System.IO.Directory.GetCreationTime(System.IO.Path.GetDirectoryName(file));
                }
            }

            return null;
        }

        // Ersetzt Platzhalter wie {InstallDir}; null, wenn kein vollstaendiger Pfad entsteht
        private static string FullPath(IPlayniteAPI api, Game game, string path, string baseFolder)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            var full = api.ExpandGameVariables(game, path);
            if (!System.IO.Path.IsPathRooted(full) && !string.IsNullOrEmpty(baseFolder))
            {
                full = System.IO.Path.Combine(api.ExpandGameVariables(game, baseFolder), full);
            }

            return System.IO.Path.IsPathRooted(full) ? full : null;
        }

        private static IEnumerable<Game> Sort(IPlayniteAPI api, IEnumerable<Game> games, string sort)
        {
            switch (sort)
            {
                case "LastPlayed":
                    return games.OrderByDescending(g => g.LastActivity);
                case "Added":
                    return games.OrderByDescending(g => g.Added);
                case "InstallDate":
                    return games.OrderByDescending(g => InstallDate(api, g));
                case "Playtime":
                    return games.OrderByDescending(g => g.Playtime);
                case "Random":
                    return games.ToList().OrderBy(g => random.Next()).ToList();
                default:
                    return games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase);
            }
        }
    }

    // Ordnet die Cover in mehreren Zeilen an, Seite fuer Seite nebeneinander
    public class CoverPanel : Panel
    {
        private const double Item = 158;
        private const double Gap = 14;
        private double rowHeight;

        public static readonly DependencyProperty ColumnsProperty = DependencyProperty.RegisterAttached("Columns", typeof(int), typeof(CoverPanel),
            new FrameworkPropertyMetadata(7, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty LinesProperty = DependencyProperty.RegisterAttached("Lines", typeof(int), typeof(CoverPanel),
            new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure));

        private int Columns
        {
            get { return Math.Max(1, (int)GetValue(ColumnsProperty)); }
        }

        private int Lines
        {
            get { return Math.Max(1, (int)GetValue(LinesProperty)); }
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            rowHeight = 0;
            foreach (UIElement child in InternalChildren)
            {
                child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
            }

            var count = InternalChildren.Count;
            if (count == 0)
            {
                return new Size();
            }

            if (Lines == 1)
            {
                return new Size(count * Item, rowHeight);
            }

            var pageSize = Columns * Lines;
            var pages = (count + pageSize - 1) / pageSize;
            var used = Math.Min(Lines, (count + Columns - 1) / Columns);
            return new Size(pages * Columns * Item, used * rowHeight + (used - 1) * Gap);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var pageSize = Columns * Lines;
            for (var i = 0; i < InternalChildren.Count; i++)
            {
                var x = i * Item;
                var y = 0.0;
                if (Lines > 1)
                {
                    var inPage = i % pageSize;
                    x = (i / pageSize * Columns + inPage % Columns) * Item;
                    y = (inPage / Columns) * (rowHeight + Gap);
                }

                InternalChildren[i].Arrange(new Rect(x, y, Item, rowHeight));
            }

            return finalSize;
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
        public event Action Toggled;
        public readonly ItemsControl List;

        public List<Game> Games;
        public LineStepper Stepper; // nur bei den Reihen der Startseite, nicht bei der Suche
        public event Action Arranged;
        public event Action Moved; // andere Seite oder andere Breite
        public int StartAt; // dieses Spiel bleibt auch nach einem Neuaufbau oder anderer Breite zu sehen

        // Das erste sichtbare Spiel
        public int First
        {
            get { return (int)Math.Round(offset / Item) * (lines == 1 ? 1 : lines); }
        }

        public int PageSize
        {
            get { return perPage * lines; }
        }

        public int Columns
        {
            get { return perPage; }
        }

        // Bei wenigen Spielen sind weniger Zeilen zu sehen als eingestellt
        public int VisibleLines
        {
            get { return Math.Max(1, Math.Min(lines, (total + perPage - 1) / perPage)); }
        }

        // Es gibt noch Spiele, die erst nach dem Blaettern zu sehen sind
        public bool HasHidden
        {
            get { return total > perPage * lines; }
        }

        private readonly Button headerButton;
        private readonly DockPanel headerLine;
        private readonly System.Windows.Shapes.Path arrow;
        private readonly StackPanel content;
        private readonly FrameworkElement body;
        private readonly Button left;
        private readonly Button right;
        private readonly Grid grid;
        private readonly TranslateTransform shift = new TranslateTransform();
        public int Hover; // 0 aus, 1 vergroessern, 2 anheben, 3 Bildzoom
        public bool PlayOnHover;

        private Button hovered;
        private readonly Border card;
        private int perPage = 7; // richtet sich nach der Breite
        private double offset;
        private int total;
        private readonly int lines;

        public CoverRowView(DataTemplate template, string key, string title, int count, int lineCount)
        {
            lines = Math.Max(1, lineCount);
            Key = key;
            Title = title;
            total = count;

            var panel = (StackPanel)template.LoadContent();
            card = new Border { Child = panel };
            Root = card;
            Header = (TextBlock)panel.Children[0];
            Header.Text = title;

            var dock = (DockPanel)panel.Children[1];
            content = panel;
            body = dock;

            // Ueberschrift mit Pfeil zum Einklappen
            panel.Children.RemoveAt(0);
            Header.Margin = new Thickness(0);
            arrow = HomeView.CollapseArrow();
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(arrow);
            line.Children.Add(Header);

            // Anzahl der Spiele als kleines Schild
            var number = new TextBlock { Text = count.ToString(), FontSize = 12.5 };
            number.SetResourceReference(TextBlock.ForegroundProperty, "PhText");
            var badge = new Border
            {
                Child = number,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8, 1, 8, 2),
                Margin = new Thickness(10, 2, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            badge.SetResourceReference(Border.BackgroundProperty, "PhButtonBg");
            line.Children.Add(badge);
            headerButton = HomeView.CollapseButton(line);
            headerButton.Click += (x, e) =>
            {
                e.Handled = true;
                if (Toggled != null) { Toggled(); }
            };
            headerLine = new DockPanel { LastChildFill = false };
            headerLine.Children.Add(headerButton);
            panel.Children.Insert(0, headerLine);
            left = (Button)dock.Children[0];
            right = (Button)dock.Children[1];
            grid = (Grid)((Viewbox)dock.Children[2]).Child;
            List = (ItemsControl)((StackPanel)grid.Children[0]).Children[0];
            List.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(CoverPanel)));
            List.SetValue(CoverPanel.LinesProperty, lines);
            List.SetValue(CoverPanel.ColumnsProperty, perPage);
            List.RenderTransform = shift;
            List.AddHandler(UIElement.MouseMoveEvent, new MouseEventHandler((x, e) => SetHover(CardAt(e.OriginalSource))));
            List.MouseLeave += (x, e) => SetHover(null);

            left.Click += (x, e) => Scroll(-perPage * Item);
            right.Click += (x, e) => Scroll(perPage * Item);
            // So viele Cover wie passen, damit sie bei jeder Fensterbreite etwa gleich gross bleiben
            dock.SizeChanged += (x, e) => Arrange(e);
            Scroll(0);
        }

        // Feld um die Kategorie. Es ragt seitlich in den Rand, damit die Cover
        // gleich gross bleiben und die Pfeile mit im Feld liegen
        public void SetFramed(bool framed)
        {
            if (framed)
            {
                card.Margin = new Thickness(-24, 0, -24, 18);
                card.Padding = new Thickness(23, 12, 23, 0);
                card.BorderThickness = new Thickness(1);
                card.CornerRadius = new CornerRadius(10);
                card.SetResourceReference(Border.BackgroundProperty, "PhCardBg");
                card.SetResourceReference(Border.BorderBrushProperty, "PhCardBorder");
            }
            else
            {
                card.Margin = new Thickness(0);
                card.Padding = new Thickness(0);
                card.BorderThickness = new Thickness(0);
                card.ClearValue(Border.BackgroundProperty);
                card.ClearValue(Border.BorderBrushProperty);
            }
        }

        // Ueberschrift zeigen (ohne Tabs) und Reihe ein- oder ausklappen
        public void SetState(bool header, bool collapsed)
        {
            headerLine.Visibility = header ? Visibility.Visible : Visibility.Collapsed;
            body.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            headerLine.Margin = new Thickness(0, 0, 0, collapsed ? 12 : 10);
            content.Margin = new Thickness(0, 0, 0, collapsed ? 0 : 14);
            ((RotateTransform)arrow.RenderTransform).Angle = collapsed ? -90 : 0;
        }

        // Plus und Minus ganz rechts neben dem Namen
        public void ShowStepperInHeader()
        {
            Stepper.Root.Margin = new Thickness(0);
            DockPanel.SetDock(Stepper.Root, Dock.Right);
            Stepper.MoveTo(headerLine);
        }

        // Weiterer Knopf rechts, links neben Plus und Minus
        public void AddToHeader(FrameworkElement element)
        {
            DockPanel.SetDock(element, Dock.Right);
            headerLine.Children.Add(element);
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
            // Je 6 Einheiten Luft links und rechts, damit vergroesserte Cover nicht abgeschnitten werden
            grid.Width = virtualWidth + 12;
            var used = Math.Max(1, Math.Min(lines, (total + fits - 1) / fits));
            left.Height = right.Height = (195 + (used - 1) * 279) * (width + 12) / (virtualWidth + 12);
            List.SetValue(CoverPanel.ColumnsProperty, fits);
            if (fits != perPage)
            {
                perPage = fits;
                if (Arranged != null) { Arranged(); }
            }

            offset = (lines == 1 ? StartAt : StartAt / PageSize * perPage) * Item;
            Scroll(0);
        }

        // Die Karte unter der Maus; der Spielen-Knopf darauf gehoert zur selben Karte
        private static Button CardAt(object source)
        {
            var node = source as DependencyObject;
            Button found = null;
            while (node != null && !(node is ItemsControl))
            {
                var button = node as Button;
                if (button != null && button.Name != "CoverPlay" && button.Name != "CoverStar")
                {
                    found = button;
                }

                node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
            }

            return found;
        }

        private void SetHover(Button card)
        {
            if (card == hovered)
            {
                return;
            }

            if (hovered != null)
            {
                Animate(hovered, false);
            }

            hovered = card;
            if (hovered != null)
            {
                Animate(hovered, true);
            }
        }

        private void Animate(Button card, bool on)
        {
            var box = card.Template.FindName("CoverBox", card) as Grid;
            var image = card.Template.FindName("CoverImage", card) as Border;
            var frame = card.Template.FindName("HoverFrame", card) as Border;
            var play = card.Template.FindName("CoverPlay", card) as Button;
            if (box == null || image == null || frame == null || play == null)
            {
                return;
            }

            play.Visibility = on && PlayOnHover ? Visibility.Visible : Visibility.Collapsed;

            if (Hover == 1 || Hover == 2)
            {
                var group = box.RenderTransform as TransformGroup;
                if (group == null || group.IsFrozen)
                {
                    group = new TransformGroup();
                    group.Children.Add(new ScaleTransform(1, 1));
                    group.Children.Add(new TranslateTransform());
                    box.RenderTransform = group;
                }

                var scale = on ? (Hover == 1 ? 1.06 : 1.03) : 1;
                group.Children[0].BeginAnimation(ScaleTransform.ScaleXProperty, To(scale));
                group.Children[0].BeginAnimation(ScaleTransform.ScaleYProperty, To(scale));
                if (Hover == 2)
                {
                    group.Children[1].BeginAnimation(TranslateTransform.YProperty, To(on ? -8 : 0));
                    frame.BeginAnimation(UIElement.OpacityProperty, To(on ? 1 : 0));
                    box.Effect = on
                        ? new DropShadowEffect { BlurRadius = 18, ShadowDepth = 8, Direction = 270, Opacity = 0.5, Color = Colors.Black }
                        : null;
                }
            }
            else if (Hover == 3 && image.Background != null)
            {
                var brush = image.Background as ImageBrush;
                if (brush == null)
                {
                    return;
                }

                var zoom = brush.IsFrozen ? null : brush.RelativeTransform as ScaleTransform;
                if (zoom == null)
                {
                    brush = brush.Clone();
                    zoom = new ScaleTransform(1, 1, 0.5, 0.5);
                    brush.RelativeTransform = zoom;
                    image.Background = brush;
                }

                zoom.BeginAnimation(ScaleTransform.ScaleXProperty, To(on ? 1.12 : 1));
                zoom.BeginAnimation(ScaleTransform.ScaleYProperty, To(on ? 1.12 : 1));
            }
        }

        private static DoubleAnimation To(double value)
        {
            return new DoubleAnimation(value, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
        }

        private void Scroll(double distance)
        {
            var max = lines == 1
                ? Math.Max(0, (total - perPage) * Item)
                : Math.Max(0, ((total + perPage * lines - 1) / (perPage * lines) - 1) * perPage * Item);
            offset = Math.Max(0, Math.Min(max, offset + distance));
            if (distance != 0)
            {
                StartAt = First;
            }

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
            if (Moved != null) { Moved(); }
        }
    }
}
