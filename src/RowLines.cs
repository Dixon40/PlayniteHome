using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Playnite.SDK.Models;

namespace PlayniteHome
{
    // Minus und Plus an einer Cover-Reihe: weniger oder mehr Zeilen
    internal class LineStepper
    {
        public readonly Border Root;
        public readonly Button Less;
        public readonly Button More;
        private readonly TextBlock number;

        public LineStepper(Style style)
        {
            Less = Create(style, "M1,5 L9,5", "LOCPH_LinesLess");
            More = Create(style, "M1,5 L9,5 M5,1 L5,9", "LOCPH_LinesMore");
            number = new TextBlock
            {
                MinWidth = 13,
                FontSize = 12,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                FontWeight = FontWeights.Normal
            };
            number.SetResourceReference(TextBlock.ForegroundProperty, "PhText");
            number.SetResourceReference(FrameworkElement.ToolTipProperty, "LOCPH_EditLines");

            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(Less);
            line.Children.Add(number);
            line.Children.Add(More);
            Root = new Border { Child = line, CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center };
            Root.SetResourceReference(Border.BackgroundProperty, "PhButtonBg");
            // Zurueckhaltend, erst unter der Maus in voller Staerke
            Root.Opacity = 0.65;
            Root.MouseEnter += (x, e) => Root.Opacity = 1;
            Root.MouseLeave += (x, e) => Root.Opacity = 0.65;
        }

        private static Button Create(Style style, string shape, string tip)
        {
            var icon = new Path { Data = Geometry.Parse(shape), Width = 10, Height = 10, Stretch = Stretch.None, StrokeThickness = 1.4 };
            icon.SetResourceReference(Shape.StrokeProperty, "PhText");
            var button = new Button { Style = style, Content = icon, Background = Brushes.Transparent, Padding = new Thickness(8, 5, 8, 5) };
            button.SetResourceReference(FrameworkElement.ToolTipProperty, tip);
            return button;
        }

        public void Update(int lines, bool canGrow)
        {
            number.Text = lines.ToString();
            Enable(Less, lines > 1);
            Enable(More, lines < CoverRowOption.MaxLines && canGrow);
        }

        private static void Enable(Button button, bool enabled)
        {
            button.IsEnabled = enabled;
            button.Opacity = enabled ? 1 : 0.35;
        }

        // Je nach Ansicht sitzt das Feld in der Ueberschrift oder hinter den Tabs
        public void MoveTo(Panel target)
        {
            var parent = Root.Parent as Panel;
            if (parent == target)
            {
                return;
            }

            if (parent != null)
            {
                parent.Children.Remove(Root);
            }

            if (target != null)
            {
                target.Children.Add(Root);
            }
        }
    }

    internal partial class HomeView
    {
        // So viele Spiele laedt eine Reihe; genug, um alle Zeilen zu fuellen
        private int RowLimit(int lines)
        {
            var columns = rows.Count == 0 ? 12 : Math.Max(12, rows.Max(r => r.Columns));
            return Math.Max(Math.Max(5, Math.Min(50, settings.Options.RecentCount)), lines * columns);
        }

        // null, wenn es fuer die Reihe nichts zu zeigen gibt. previous: die Reihe, die ersetzt wird
        private CoverRowView CreateRow(CoverRowOption option, List<Game> games, CoverRowView previous)
        {
            string title;
            var limit = RowLimit(option.Lines);
            var list = CoverSource.Games(api, games, option, limit, out title);
            if (list == null || list.Count == 0)
            {
                return null;
            }

            if (previous != null && option.Sort == "Random")
            {
                // Nicht neu wuerfeln: vorhandene Spiele behalten, nur neue anhaengen
                var valid = CoverSource.Ids(api, games, option);
                list = previous.Games.Where(g => valid.Contains(g.Id)).Concat(list.Where(g => previous.Games.All(p => p.Id != g.Id))).Take(list.Count).ToList();
            }

            var more = list.Count >= limit && CoverSource.Available(api, games, option) > list.Count;
            var row = new CoverRowView((DataTemplate)view.Resources["CoverRow"], option.Key, title, list.Count, option.Lines);
            row.Games = list;
            row.Hover = settings.Options.CoverHover;
            row.PlayOnHover = settings.Options.CoverPlayButton;
            var field = "row:" + option.Key;
            row.Toggled += () => Run(() =>
            {
                ToggleField(field);
                ShowRows();
            });

            var stepper = new LineStepper((Style)view.Resources["Flat"]);
            row.Stepper = stepper;
            Action update = () => stepper.Update(row.VisibleLines, more || row.HasHidden);
            row.Arranged += update;
            update();
            stepper.Less.Click += (x, e) => Run(() => ChangeLines(row, option, -1));
            stepper.More.Click += (x, e) => Run(() => ChangeLines(row, option, 1));
            return row;
        }

        // Ersetzt nur diese eine Reihe, der Rest der Seite bleibt stehen
        private void ChangeLines(CoverRowView row, CoverRowOption option, int step)
        {
            // Von den sichtbaren Zeilen aus zaehlen, damit jeder Klick etwas bewirkt
            var lines = Math.Max(1, Math.Min(CoverRowOption.MaxLines, row.VisibleLines + step));
            var position = rows.IndexOf(row);
            if (position < 0)
            {
                return;
            }

            option.Lines = lines;
            settings.EndEdit();

            var games = api.Database.Games.Where(g => !g.Hidden).ToList();
            var next = CreateRow(option, games, row);
            if (next == null)
            {
                BuildRows(games, false); // Spiele inzwischen entfernt
                return;
            }

            var host = Find<StackPanel>("RowHost");
            var place = host.Children.IndexOf(row.Root);
            row.Stepper.MoveTo(null);
            host.Children.RemoveAt(place);
            host.Children.Insert(place, next.Root);
            rows[position] = next;
            FillRow(next, next.Games);
            ShowRows();
        }
    }
}
