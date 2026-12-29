using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace PlayniteHome
{
    // Das Menue "..." am Feld "Beschreibung"
    internal partial class HomeView
    {
        private Popup textMenu;

        private void CloseTextMenu()
        {
            if (textMenu == null) { return; }

            textMenu.IsOpen = false;
            textMenu = null;
        }

        private void OpenTextMenu()
        {
            CloseTextMenu();
            var button = Find<Button>("DetailTextMenu");
            var content = new StackPanel { Width = 220 };
            var frame = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(250, 30, 26, 42)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 10, 14, 12),
                Child = content
            };
            frame.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Escape) { return; }

                CloseTextMenu();
                e.Handled = true;
            };

            // Rechtsbuendig unter dem Knopf, 250 = Breite samt Rand
            textMenu = new Popup
            {
                PlacementTarget = button,
                Placement = PlacementMode.Bottom,
                HorizontalOffset = button.ActualWidth - 250,
                VerticalOffset = 4,
                StaysOpen = false,
                AllowsTransparency = true,
                Child = frame
            };
            FillTextMenu(content);
            textMenu.IsOpen = true;
        }

        private void FillTextMenu(StackPanel content)
        {
            var options = settings.Options;
            var step = Math.Max(0, Math.Min(6, options.DescriptionFontStep));
            content.Children.Clear();

            content.Children.Add(MenuTitle("LOCPH_TextSize"));
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var minus = Small("\u2212", false, null, () => ChangeTextLook(content, step - 1, options.DescriptionAlign));
            var plus = Small("+", false, null, () => ChangeTextLook(content, step + 1, options.DescriptionAlign));
            minus.IsEnabled = step > 0;
            plus.IsEnabled = step < 6;
            minus.Opacity = step > 0 ? 1 : 0.35;
            plus.Opacity = step < 6 ? 1 : 0.35;
            var value = Label(step == 0 ? Loc.T("LOCPH_TextDefault") : "+" + step, false, 13);
            value.Width = 90;
            value.TextAlignment = TextAlignment.Center;
            row.Children.Add(minus);
            row.Children.Add(value);
            row.Children.Add(plus);
            content.Children.Add(row);

            content.Children.Add(MenuLine());
            content.Children.Add(MenuTitle("LOCPH_TextAlign"));
            var names = new[] { "LOCPH_AlignOriginal", "LOCPH_AlignMedia", "LOCPH_AlignAll" };
            for (var i = 0; i < names.Length; i++)
            {
                var mode = i;
                var mark = options.DescriptionAlign == mode ? "\u25CF  " : "\u25CB  ";
                content.Children.Add(MenuEntry(mark + Loc.T(names[mode]), () => ChangeTextLook(content, step, mode)));
            }

            content.Children.Add(MenuLine());
            content.Children.Add(MenuEntry(Loc.T("LOCPH_TextReset"), () => ChangeTextLook(content, 0, 0)));
        }

        // Sofort anzeigen und speichern, die Wahl gilt fuer alle Spiele
        private void ChangeTextLook(StackPanel content, int step, int align)
        {
            settings.Options.DescriptionFontStep = Math.Max(0, Math.Min(6, step));
            settings.Options.DescriptionAlign = align;
            description.SetLook(settings.Options.DescriptionFontStep, align);
            settings.EndEdit();
            FillTextMenu(content);
        }

        private static TextBlock MenuTitle(string key)
        {
            var title = Label(Loc.T(key), false, 13);
            title.FontWeight = FontWeights.SemiBold;
            title.Margin = new Thickness(0, 0, 0, 6);
            return title;
        }

        private static Border MenuLine()
        {
            return new Border
            {
                Height = 1,
                Margin = new Thickness(0, 10, 0, 10),
                Background = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255))
            };
        }

        private Button MenuEntry(string text, Action click)
        {
            var entry = Small(text, false, null, click);
            entry.HorizontalAlignment = HorizontalAlignment.Left;
            entry.Background = Brushes.Transparent;
            entry.Margin = new Thickness(0);
            return entry;
        }
    }
}
