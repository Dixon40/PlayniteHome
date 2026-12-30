using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PlayniteHome
{
    // Die rechte Spalte wandert beim Scrollen der Startseite mit
    internal partial class HomeView
    {
        private const double StickyGap = 24;
        private readonly TranslateTransform stickyShift = new TranslateTransform();
        private ScrollViewer stickyScroll;

        private void InitStickyColumn(ScrollViewer main)
        {
            stickyScroll = main;
            var left = Find<StackPanel>("LeftColumn");
            var right = Find<StackPanel>("RightColumn");
            right.RenderTransform = stickyShift;

            main.ScrollChanged += (s, e) => Run(UpdateStickyColumn);
            left.SizeChanged += (s, e) => Run(UpdateStickyColumn);
            right.SizeChanged += (s, e) => Run(UpdateStickyColumn);
        }

        private void UpdateStickyColumn()
        {
            if (stickyScroll == null) { return; }

            // Beim Suchen stehen links die Treffer
            var left = Find<StackPanel>(Searching ? "SearchPanel" : "LeftColumn");
            var right = Find<StackPanel>("RightColumn");
            var page = right.Parent as FrameworkElement;

            // Im Bearbeitungsmodus bleibt alles stehen, damit das Verschieben stimmt
            if (editing || page == null || !right.IsVisible)
            {
                stickyShift.Y = 0;
                return;
            }

            // Lage der Spalte ohne Verschiebung, gemessen im Inhalt der Seite
            var top = right.TranslatePoint(new Point(), page).Y - stickyShift.Y + page.Margin.Top;
            // Nicht ActualHeight: Die Spalte ist auf die Hoehe der ganzen Seite gestreckt
            var height = right.DesiredSize.Height;
            var view = stickyScroll.ViewportHeight;
            var offset = stickyScroll.VerticalOffset;
            var shift = stickyShift.Y;

            if (height + 2 * StickyGap <= view)
            {
                // Passt ganz ins Fenster: oben festhalten
                shift = offset + StickyGap - top;
            }
            else if (top + shift + height < offset + view - StickyGap)
            {
                // Hoeher als das Fenster, abwaerts: am unteren Ende festhalten
                shift = offset + view - StickyGap - height - top;
            }
            else if (top + shift > offset + StickyGap)
            {
                // Aufwaerts: am oberen Ende festhalten
                shift = offset + StickyGap - top;
            }

            // Nie ueber den Anfang oder das Ende der linken Spalte hinaus
            stickyShift.Y = Math.Max(0, Math.Min(shift, Math.Max(0, left.ActualHeight - height)));
        }
    }
}
