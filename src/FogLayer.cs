using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Playnite.SDK;

namespace PlayniteHome
{
    // Spielehintergruende als leichter Nebel ueber dem eigentlichen Hintergrund.
    // Die Bilder werden bewusst winzig geladen: beim Vergroessern verschwimmen sie
    // von selbst, ohne teuren Weichzeichner.
    internal class FogLayer
    {
        private const int DecodeWidth = 220;

        private readonly Canvas canvas;
        private readonly IPlayniteAPI api;
        private readonly Func<bool> paused;
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private readonly Random random = new Random();
        private readonly Queue<Guid> recent = new Queue<Guid>();

        private bool enabled;
        private bool installedOnly;
        private bool loading;
        private double strength;
        private int duration;
        private int count;

        public FogLayer(Canvas canvas, IPlayniteAPI api, Func<bool> paused)
        {
            this.canvas = canvas;
            this.api = api;
            this.paused = paused;
            timer.Tick += (s, e) => Next();
        }

        public void Apply(bool show, bool onlyInstalled, int strengthPercent, int images, int durationSeconds)
        {
            enabled = show;
            installedOnly = onlyInstalled;
            strength = Math.Max(5, Math.Min(70, strengthPercent)) / 100.0;
            count = Math.Max(1, Math.Min(6, images));
            duration = Math.Max(8, Math.Min(40, durationSeconds));
            timer.Stop();
            canvas.Children.Clear();
            Start();
        }

        public void Start()
        {
            if (!enabled)
            {
                return;
            }

            // Das erste Bild kommt sofort, sobald die Seite ihre Groesse kennt
            timer.Interval = TimeSpan.FromMilliseconds(600);
            timer.Start();
        }

        public void Stop()
        {
            timer.Stop();
            canvas.Children.Clear();
        }

        private void Next()
        {
            try
            {
                var window = Window.GetWindow(canvas);
                if (loading || !canvas.IsVisible || canvas.ActualWidth < 100 ||
                    (window != null && window.WindowState == WindowState.Minimized) || paused())
                {
                    return;
                }

                timer.Interval = TimeSpan.FromSeconds((double)duration / count);
                var path = PickImage();
                if (path == null)
                {
                    return;
                }

                loading = true;
                var ui = TaskScheduler.FromCurrentSynchronizationContext();
                Task.Factory.StartNew(() => Load(path)).ContinueWith(task =>
                {
                    loading = false;
                    if (task.Exception != null)
                    {
                        Log.Warn(task.Exception.GetBaseException(), "Nebelbild nicht lesbar: " + path);
                    }
                    else if (enabled)
                    {
                        Show(task.Result);
                    }
                }, ui);
            }
            catch (Exception ex)
            {
                loading = false;
                timer.Stop();
                Log.Error(ex, "Spiele-Nebel angehalten");
            }
        }

        // Freie Stelle waehlen, bevorzugt auf der Seite mit weniger Bildern
        private int FreePlace()
        {
            var used = canvas.Children.OfType<FrameworkElement>().Select(c => (int)c.Tag).ToList();
            var free = Enumerable.Range(0, 6).Where(i => !used.Contains(i)).ToList();
            if (free.Count == 0)
            {
                return random.Next(6);
            }

            var left = used.Count(i => i < 3);
            var right = used.Count - left;
            var side = free.Where(i => left > right ? i >= 3 : right > left ? i < 3 : true).ToList();
            var choice = side.Count > 0 ? side : free;
            return choice[random.Next(choice.Count)];
        }

        private string PickImage()
        {
            var games = api.Database.Games
                .Where(g => !g.Hidden && !string.IsNullOrEmpty(g.BackgroundImage) && (!installedOnly || g.IsInstalled))
                .ToList();

            // Zuletzt gezeigte Spiele erst wieder, wenn genug andere dran waren
            var fresh = games.Where(g => !recent.Contains(g.Id)).ToList();
            if (fresh.Count == 0)
            {
                recent.Clear();
                fresh = games;
            }

            while (fresh.Count > 0)
            {
                var index = random.Next(fresh.Count);
                var game = fresh[index];
                fresh.RemoveAt(index);
                recent.Enqueue(game.Id);
                while (recent.Count > 20)
                {
                    recent.Dequeue();
                }

                var path = api.Database.GetFullFilePath(game.BackgroundImage);
                if (File.Exists(path))
                {
                    return path;
                }
            }

            return null;
        }

        private static BitmapImage Load(string path)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = DecodeWidth;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }

        private void Show(BitmapImage source)
        {
            var pageWidth = canvas.ActualWidth;
            var pageHeight = canvas.ActualHeight;
            var width = pageWidth * ((count > 3 ? 0.34 : 0.45) + random.NextDouble() * 0.15);
            var height = width * 0.62;

            // Oben links, links, unten links, oben rechts, rechts, unten rechts
            var spots = new[]
            {
                new Point(0, 0), new Point(0, 0.5), new Point(0, 1),
                new Point(1, 0), new Point(1, 0.5), new Point(1, 1)
            };
            var place = FreePlace();
            var spot = spots[place];

            var mask = new RadialGradientBrush();
            mask.GradientStops.Add(new GradientStop(Colors.Black, 0));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(190, 0, 0, 0), 0.4));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(70, 0, 0, 0), 0.72));
            mask.GradientStops.Add(new GradientStop(Colors.Transparent, 1));

            var move = new TranslateTransform();
            var patch = new System.Windows.Shapes.Rectangle
            {
                Width = width,
                Height = height,
                Fill = new ImageBrush(source) { Stretch = Stretch.UniformToFill },
                OpacityMask = mask,
                Opacity = 0,
                Tag = place,
                RenderTransform = move
            };
            RenderOptions.SetBitmapScalingMode(patch, BitmapScalingMode.Linear);

            // Leicht ueber den Rand hinaus, damit keine Kante zu sehen ist
            Canvas.SetLeft(patch, spot.X * (pageWidth - width) + (spot.X == 0 ? -0.12 : 0.12) * width);
            Canvas.SetTop(patch, spot.Y * (pageHeight - height) + (spot.Y - 0.5) * 0.2 * height);

            while (canvas.Children.Count > count)
            {
                canvas.Children.RemoveAt(0);
            }

            canvas.Children.Add(patch);

            var life = TimeSpan.FromSeconds(duration);
            var fade = new DoubleAnimationUsingKeyFrames { Duration = life };
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(strength, KeyTime.FromPercent(0.38)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(strength, KeyTime.FromPercent(0.62)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
            fade.Completed += (s, e) => canvas.Children.Remove(patch);
            patch.BeginAnimation(UIElement.OpacityProperty, fade);

            // Langsam vom Rand herein treiben
            var fromX = spot.X == 0 ? -70.0 : 70.0;
            var fromY = (spot.Y - 0.5) * 60;
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(fromX, 0, life));
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(fromY, 0, life));
        }
    }
}
