using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace PlayniteHome
{
    // Kinobanner aus dem Hintergrundbild des Spiels, oben in den Spieldetails
    internal sealed class DetailBanner
    {
        private readonly Grid host;
        private readonly ScrollViewer scroll;
        private readonly TranslateTransform parallax = new TranslateTransform();
        private readonly ScaleTransform zoom = new ScaleTransform(1.06, 1.06);
        private readonly TranslateTransform pointer = new TranslateTransform();
        private readonly TranslateTransform sweep = new TranslateTransform(-1, 0);
        private readonly Border picture = new Border();
        private readonly Grid stage = new Grid();

        public DetailBanner(Grid host, ScrollViewer scroll, FrameworkElement area)
        {
            this.host = host;
            this.scroll = scroll;

            var motion = new TransformGroup();
            motion.Children.Add(zoom);
            motion.Children.Add(pointer);
            picture.RenderTransformOrigin = new Point(0.5, 0.4);
            picture.RenderTransform = motion;

            // Links laeuft das Bild aus, damit Titel und Knoepfe lesbar bleiben
            stage.OpacityMask = Fade(new Point(0, 0), new Point(1, 0),
                0x00, 0.12, 0x26, 0.34, 0xB0, 0.55, 0xFF, 0.78);
            stage.Children.Add(picture);

            // Ein einmaliger Lichtstreif beim Oeffnen
            var light = Fade(new Point(0, 0), new Point(1, 0.35), 0x00, 0.35, 0x38, 0.5, 0x00, 0.65);
            light.RelativeTransform = sweep;
            stage.Children.Add(new Border { Background = light });

            // Nach unten weich in den Hintergrund des Fensters
            var frame = new Grid
            {
                OpacityMask = Fade(new Point(0, 0), new Point(0, 1), 0xFF, 0.0, 0xF2, 0.22, 0xC8, 0.40, 0x8C, 0.56,
                    0x52, 0.70, 0x28, 0.82, 0x0C, 0.92, 0x00, 1.0)
            };
            frame.Children.Add(stage);

            host.Children.Add(frame);
            host.RenderTransform = parallax;

            // Beim Scrollen wandert das Banner langsamer mit und verblasst
            scroll.ScrollChanged += (s, e) =>
            {
                parallax.Y = -scroll.VerticalOffset * 0.45;
                host.Opacity = Math.Max(0, 1 - scroll.VerticalOffset / 260);
            };

            // Das Bild weicht der Maus leicht aus
            area.MouseMove += (s, e) => Follow(area, e);
            area.MouseLeave += (s, e) => Move(0, 0);
        }

        // Alphawerte und Positionen paarweise
        private static LinearGradientBrush Fade(Point start, Point end, params object[] stops)
        {
            var brush = new LinearGradientBrush { StartPoint = start, EndPoint = end };
            for (var i = 0; i + 1 < stops.Length; i += 2)
            {
                brush.GradientStops.Add(new GradientStop(
                    Color.FromArgb(Convert.ToByte(stops[i]), 255, 255, 255), Convert.ToDouble(stops[i + 1])));
            }

            return brush;
        }

        public void Show(ImageSource image)
        {
            Stop();
            if (image == null) { return; }

            picture.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
            parallax.Y = 0;
            host.Opacity = 1;
            host.Visibility = Visibility.Visible;

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            stage.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 0.92, TimeSpan.FromMilliseconds(800)) { EasingFunction = ease });

            Drift();
            sweep.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(-1, 1, TimeSpan.FromMilliseconds(1400)) { BeginTime = TimeSpan.FromMilliseconds(350) });
        }

        // Ruhemodus: Das Bild selbst gibt HomeView frei
        public void Rest()
        {
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        }

        public void Wake()
        {
            if (host.Visibility == Visibility.Visible) { Drift(); }
        }

        private void Drift()
        {
            // Langsame Kamerafahrt, hin und zurueck
            var drift = new DoubleAnimation(1.06, 1.16, TimeSpan.FromSeconds(22))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty, drift);
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty, drift);
        }

        public void Stop()
        {
            host.Visibility = Visibility.Collapsed;
            Rest();
            sweep.BeginAnimation(TranslateTransform.XProperty, null);
            picture.Background = null;
        }

        private void Follow(FrameworkElement area, MouseEventArgs e)
        {
            if (host.Visibility != Visibility.Visible || area.ActualWidth <= 0 || area.ActualHeight <= 0) { return; }

            var position = e.GetPosition(area);
            Move((0.5 - position.X / area.ActualWidth) * 18, (0.5 - position.Y / area.ActualHeight) * 8);
        }

        private void Move(double x, double y)
        {
            var time = TimeSpan.FromMilliseconds(450);
            pointer.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, time));
            pointer.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, time));
        }
    }
}
