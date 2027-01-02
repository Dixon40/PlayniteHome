using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PlayniteHome
{
    // "Abonnements", "Gerade kostenlos", "Recomps" und "Demnaechst" zu zweit nebeneinander, wenn genug Platz ist
    internal partial class HomeView
    {
        private const double PairGap = 66; // beide Rahmen ragen je 24 in den Rand, sichtbar bleiben 18
        private const double PairMinWidth = 746; // darunter wieder untereinander

        // Bereich und sein Rahmen
        private static readonly Dictionary<string, string> PairFrames = new Dictionary<string, string>
        {
            { "GamePass", "GamePassFrame" },
            { "Free", "FreeFrame" },
            { "Recomps", "RecompFrame" },
            { "Upcoming", "UpcomingFrame" }
        };

        // Je zwei Kacheln teilen sich ein Gitter
        private Grid[] pairs;

        private void InitPair()
        {
            pairs = new Grid[PairFrames.Count / 2];
            for (var i = 0; i < pairs.Length; i++)
            {
                var pair = new Grid();
                pair.ColumnDefinitions.Add(new ColumnDefinition());
                pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(PairGap) });
                pair.ColumnDefinitions.Add(new ColumnDefinition());
                pair.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                pair.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                pair.SizeChanged += (x, e) =>
                {
                    if (e.WidthChanged) { Run(() => ArrangePair(pair)); }
                };
                pairs[i] = pair;
            }

            foreach (var name in PairFrames.Values)
            {
                // Oben ausgerichtet meldet der Inhalt seine echte Hoehe, auch wenn der Rahmen hoeher ist
                var content = (FrameworkElement)Find<Border>(name).Child;
                content.VerticalAlignment = VerticalAlignment.Top;
                content.SizeChanged += (x, e) => Run(LevelPairs);
            }
        }

        // Sichtbare Kacheln, die direkt aufeinander folgen, immer zu zweit; eine uebrige bleibt
        // in voller Breite. Im Bearbeitungsmodus steht alles untereinander, damit das
        // Verschieben eindeutig bleibt
        private List<string[]> PairKeys(IEnumerable<SectionOption> sections)
        {
            var keys = sections.Where(x => x.Visible).Select(x => x.Key).ToList();
            var found = new List<string[]>();
            for (var i = 0; !editing && i + 1 < keys.Count; i++)
            {
                if (PairFrames.ContainsKey(keys[i]) && PairFrames.ContainsKey(keys[i + 1]))
                {
                    found.Add(new[] { keys[i], keys[i + 1] });
                    i++;
                }
            }

            return found;
        }

        private void ClearPairs()
        {
            foreach (var pair in pairs)
            {
                pair.Children.Clear();
            }

            LevelPairs(); // hebt die gemeinsame Hoehe auf
        }

        // Der erste der beiden Bereiche steht links
        private void AddToPair(Panel column, Grid pair, FrameworkElement section)
        {
            if (pair.Children.Count == 0)
            {
                column.Children.Add(pair);
            }

            pair.Children.Add(section);
            ArrangePair(pair);
        }

        private static bool IsBeside(Grid pair)
        {
            return pair.Children.Count == 2 && pair.ActualWidth >= PairMinWidth;
        }

        private void ArrangePair(Grid pair)
        {
            var beside = IsBeside(pair);
            for (var i = 0; i < pair.Children.Count; i++)
            {
                var section = pair.Children[i];
                Grid.SetRow(section, beside ? 0 : i);
                Grid.SetColumn(section, beside ? i * 2 : 0);
                Grid.SetColumnSpan(section, beside ? 1 : 3);
            }

            LevelPairs();
        }

        // Beide Rahmen gleich hoch; ein eingeklappter bleibt klein
        private void LevelPairs()
        {
            var heights = PairFrames.Keys.ToDictionary(x => x, x => 0.0);
            foreach (var pair in pairs.Where(IsBeside))
            {
                var inside = PairFrames.Keys.Where(x => pair.Children.Contains(Find<FrameworkElement>("Sec_" + x))).ToList();
                if (!inside.Any(IsNewsCollapsed))
                {
                    var height = inside.Max(x => NaturalHeight(Find<Border>(PairFrames[x])));
                    inside.ForEach(x => heights[x] = height);
                }
            }

            foreach (var item in PairFrames)
            {
                Find<Border>(item.Value).MinHeight = heights[item.Key];
            }
        }

        private bool IsNewsCollapsed(string key)
        {
            var options = settings.Options;
            return key == "Free" ? options.FreeCollapsed : key == "GamePass" ? options.GamePassCollapsed
                : key == "Recomps" ? options.RecompsCollapsed : options.UpcomingCollapsed;
        }

        private static double NaturalHeight(Border frame)
        {
            return ((FrameworkElement)frame.Child).ActualHeight + frame.Padding.Top + frame.Padding.Bottom +
                frame.BorderThickness.Top + frame.BorderThickness.Bottom;
        }
    }
}
