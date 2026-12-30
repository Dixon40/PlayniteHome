using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PlayniteHome
{
    // "Neu im PC Game Pass" und "Gerade kostenlos" nebeneinander, wenn genug Platz ist
    internal partial class HomeView
    {
        private const double PairGap = 66; // beide Rahmen ragen je 24 in den Rand, sichtbar bleiben 18
        private const double PairMinWidth = 746; // darunter wieder untereinander

        private Grid pair;
        private bool pairBeside;

        private void InitPair()
        {
            pair = new Grid();
            pair.ColumnDefinitions.Add(new ColumnDefinition());
            pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(PairGap) });
            pair.ColumnDefinitions.Add(new ColumnDefinition());
            pair.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            pair.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            pair.SizeChanged += (x, e) =>
            {
                if (e.WidthChanged) { Run(ArrangePair); }
            };

            foreach (var name in new[] { "GamePassFrame", "FreeFrame" })
            {
                // Oben ausgerichtet meldet der Inhalt seine echte Hoehe, auch wenn der Rahmen hoeher ist
                var content = (FrameworkElement)Find<Border>(name).Child;
                content.VerticalAlignment = VerticalAlignment.Top;
                content.SizeChanged += (x, e) => Run(LevelPair);
            }
        }

        // Nur wenn beide sichtbar sind und direkt aufeinander folgen. Im Bearbeitungsmodus
        // steht alles untereinander, damit das Verschieben eindeutig bleibt
        private bool IsPair(IEnumerable<SectionOption> sections)
        {
            if (editing)
            {
                return false;
            }

            var keys = sections.Where(x => x.Visible).Select(x => x.Key).ToList();
            var free = keys.IndexOf("Free");
            var pass = keys.IndexOf("GamePass");
            return free >= 0 && pass >= 0 && Math.Abs(free - pass) == 1;
        }

        // Der erste der beiden Bereiche steht links
        private void AddToPair(Panel column, FrameworkElement section)
        {
            if (pair.Children.Count == 0)
            {
                column.Children.Add(pair);
            }

            pair.Children.Add(section);
            ArrangePair();
        }

        private void ArrangePair()
        {
            pairBeside = pair.Children.Count == 2 && pair.ActualWidth >= PairMinWidth;
            for (var i = 0; i < pair.Children.Count; i++)
            {
                var section = pair.Children[i];
                Grid.SetRow(section, pairBeside ? 0 : i);
                Grid.SetColumn(section, pairBeside ? i * 2 : 0);
                Grid.SetColumnSpan(section, pairBeside ? 1 : 3);
            }

            LevelPair();
        }

        // Beide Rahmen gleich hoch; ein eingeklappter bleibt klein
        private void LevelPair()
        {
            var pass = Find<Border>("GamePassFrame");
            var free = Find<Border>("FreeFrame");
            var height = 0.0;
            if (pairBeside && !settings.Options.FreeCollapsed && !settings.Options.GamePassCollapsed)
            {
                height = Math.Max(NaturalHeight(pass), NaturalHeight(free));
            }

            pass.MinHeight = height;
            free.MinHeight = height;
        }

        private static double NaturalHeight(Border frame)
        {
            return ((FrameworkElement)frame.Child).ActualHeight + frame.Padding.Top + frame.Padding.Bottom +
                frame.BorderThickness.Top + frame.BorderThickness.Bottom;
        }
    }
}
