using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace PlayniteHome
{
    // Felder der rechten Spalte und Cover-Reihen mit einem Pfeil einklappen
    internal partial class HomeView
    {
        private sealed class Card
        {
            public string Field;
            public Path Arrow;
            public StackPanel Body;
            public FrameworkElement Header;
            public Thickness HeaderMargin;
            public FrameworkElement Extra; // Knoepfe, die nur offen Sinn haben
        }

        private readonly List<Card> cards = new List<Card>();

        internal static Path CollapseArrow()
        {
            var arrow = new Path
            {
                Data = Geometry.Parse("M0,0 L12,0 L6,8 Z"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new RotateTransform()
            };
            arrow.SetResourceReference(Shape.FillProperty, "PhText");
            return arrow;
        }

        internal static Button CollapseButton(object content)
        {
            var button = new Button
            {
                Content = content,
                Background = Brushes.Transparent,
                Padding = new Thickness(0, 4, 0, 4),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            button.SetResourceReference(FrameworkElement.StyleProperty, "Flat");
            button.SetResourceReference(Control.ForegroundProperty, "PhText");
            button.SetResourceReference(FrameworkElement.ToolTipProperty, "LOCPH_Toggle");
            return button;
        }

        private void InitCards()
        {
            foreach (var key in new[] { "Stats", "Week", "Library", "Chart", "Suggest", "Unlocks" })
            {
                var card = (Border)Find<StackPanel>("Sec_" + key).Children[0];
                var panel = (StackPanel)card.Child;
                var header = (FrameworkElement)panel.Children[0];

                // Alles unter der Ueberschrift in einen eigenen Behaelter; die einzelnen
                // Teile behalten so ihre eigene Sichtbarkeit
                var body = new StackPanel();
                while (panel.Children.Count > 1)
                {
                    var child = panel.Children[1];
                    panel.Children.RemoveAt(1);
                    body.Children.Add(child);
                }

                panel.Children.Add(body);

                var item = new Card { Field = "card:" + key, Arrow = CollapseArrow(), Body = body };
                var button = CollapseButton(item.Arrow);
                button.Click += (x, e) => Run(() =>
                {
                    e.Handled = true;
                    ToggleField(item.Field);
                    ApplyCardState();
                });

                var line = header as Panel;
                if (line == null)
                {
                    // Nur ein Text als Ueberschrift ("Zuletzt freigeschaltet")
                    var dock = new DockPanel { Margin = header.Margin };
                    header.Margin = new Thickness(0);
                    header.VerticalAlignment = VerticalAlignment.Center;
                    panel.Children.RemoveAt(0);
                    dock.Children.Add(header);
                    panel.Children.Insert(0, dock);
                    line = dock;
                }

                if (key == "Chart") { item.Extra = (FrameworkElement)line.Children[0]; }
                if (key == "Suggest") { item.Extra = (FrameworkElement)line.Children[0]; }

                DockPanel.SetDock(button, Dock.Left);
                line.Children.Insert(0, button);
                item.Header = line;
                item.HeaderMargin = line.Margin;
                cards.Add(item);
            }

            ApplyCardState();
        }

        private void ApplyCardState()
        {
            foreach (var card in cards)
            {
                var collapsed = IsFieldCollapsed(card.Field);
                var visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
                card.Body.Visibility = visibility;
                if (card.Extra != null) { card.Extra.Visibility = visibility; }

                var margin = card.HeaderMargin;
                if (collapsed) { margin.Bottom = 0; }
                card.Header.Margin = margin;
                ((RotateTransform)card.Arrow.RenderTransform).Angle = collapsed ? -90 : 0;
            }

            // Die Spalte ist jetzt anders hoch
            view.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Run(UpdateStickyColumn)));
        }

        private List<string> CollapsedList()
        {
            return (settings.Options.CollapsedFields ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        }

        private bool IsFieldCollapsed(string field)
        {
            return CollapsedList().Contains(field);
        }

        private void ToggleField(string field)
        {
            var list = CollapsedList();
            if (!list.Remove(field)) { list.Add(field); }

            settings.Options.CollapsedFields = string.Join("|", list);
            // Im Bearbeitungsmodus speichert erst "Fertig"
            if (!editing) { settings.EndEdit(); }
        }
    }
}
