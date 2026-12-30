using System;
using System.Windows;
using System.Windows.Controls;

namespace PlayniteHome
{
    // Breite der Startseite. Die Werte sind nur Obergrenzen: Ist das Fenster
    // schmaler, sieht alles aus wie bei "Normal"
    internal partial class HomeView
    {
        private const double BannerHeight = 345;
        private const double BannerMaxHeight = 480;
        private const double SwitchMinWidth = 1600; // darunter sehen alle Stufen gleich aus
        private ScrollViewer widthScroll;

        private int PageWidthLevel
        {
            get { return Math.Max(0, Math.Min(2, settings.Options.PageWidth)); }
        }

        // Ein groesseres Banner braucht ein schaerfer geladenes Bild
        private int SlideDecodeHeight
        {
            get { return PageWidthLevel > 0 ? 1080 : 700; }
        }

        private void InitPageWidth(ScrollViewer main)
        {
            widthScroll = main;
            main.SizeChanged += (s, e) => Run(() =>
            {
                FitBanner();
                ShowWidthSwitch();
            });
            for (var i = 0; i < 3; i++)
            {
                var level = i;
                Find<Button>("WidthButton" + i).Click += (s, e) => Run(() => SetPageWidth(level));
            }

            Find<FrameworkElement>("Hero").SizeChanged += (s, e) =>
            {
                if (e.WidthChanged) { Run(FitBanner); }
            };
        }

        // Umschalter oben rechts, speichert sofort
        private void SetPageWidth(int level)
        {
            if (PageWidthLevel == level) { return; }

            settings.Options.PageWidth = level;
            settings.EndEdit();
            ApplyPageWidth();
            Show(index); // Bannerbild in passender Schaerfe laden
        }

        // Nur zeigen, wenn die Breite auch etwas bewirkt
        private void ShowWidthSwitch()
        {
            Find<FrameworkElement>("WidthSwitch").Visibility = !editing && widthScroll.ActualWidth >= SwitchMinWidth
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void ApplyPageWidth()
        {
            var level = PageWidthLevel;
            Find<Grid>("PageGrid").MaxWidth = level == 0 ? 1500 : level == 1 ? 1900 : double.PositiveInfinity;
            for (var i = 0; i < 3; i++)
            {
                MarkView(Find<Button>("WidthButton" + i), i == level);
            }

            FitBanner();
        }

        // Hoehe nach dem tatsaechlich vorhandenen Platz, nicht nach der gewaehlten Stufe
        private void FitBanner()
        {
            if (widthScroll == null) { return; }

            var hero = Find<FrameworkElement>("Hero");
            var height = BannerHeight;
            if (PageWidthLevel > 0)
            {
                var limit = Math.Min(BannerMaxHeight, widthScroll.ActualHeight * 0.4);
                height = Math.Round(Math.Max(BannerHeight, Math.Min(limit, hero.ActualWidth * 0.29)));
            }

            if (hero.Height != height) { hero.Height = height; }
        }
    }
}
