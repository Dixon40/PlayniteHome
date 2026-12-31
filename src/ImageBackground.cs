using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace PlayniteHome
{
    // Eigenes Bild als Hintergrund samt Effekten und Partikeln
    internal static class ImageBackground
    {
        private const int MaxWidth = 1920;

        // Ordner der Erweiterung; dorthin wird das gewaehlte Bild kopiert
        public static string Folder;

        private static string cacheKey;
        private static BitmapSource cache;

        public static ImageSource[] Loaded()
        {
            return cache == null ? new ImageSource[0] : new ImageSource[] { cache };
        }

        public static void Release()
        {
            cacheKey = null;
            cache = null;
        }

        // Gibt den neuen Dateinamen zurueck
        public static string Import(string source)
        {
            Load(source, 64); // wirft, wenn die Datei kein lesbares Bild ist
            var name = "background_" + DateTime.Now.Ticks.ToString(CultureInfo.InvariantCulture) +
                Path.GetExtension(source).ToLowerInvariant();
            Directory.CreateDirectory(Folder);
            File.Copy(source, Path.Combine(Folder, name), true);
            return name;
        }

        // Nach dem Speichern alte Kopien wegraeumen
        public static void Cleanup(string keep)
        {
            try
            {
                foreach (var file in Directory.GetFiles(Folder, "background_*"))
                {
                    if (!string.Equals(Path.GetFileName(file), keep, StringComparison.OrdinalIgnoreCase))
                    {
                        File.Delete(file);
                    }
                }
            }
            catch (IOException ex)
            {
                Log.Warn(ex, "Altes Hintergrundbild nicht geloescht");
            }
            catch (UnauthorizedAccessException ex)
            {
                Log.Warn(ex, "Altes Hintergrundbild nicht geloescht");
            }
        }

        // Vorlage aus Bild, Farbton, Abdunkeln, Vignette und der gewaehlten Animation
        public static ControlTemplate Template(HomeOptions options, ResourceDictionary resources, Color tint, double speed)
        {
            var image = Picture(options);
            resources["PhInkBrush"] = Brushes.White; // Animationen liegen hell ueber dem Bild
            resources["PhImageBrush"] = image == null
                ? (Brush)new SolidColorBrush(tint)
                : new ImageBrush(image) { Stretch = Stretch.UniformToFill };
            resources["PhTintBrush"] = new SolidColorBrush(tint) { Opacity = Limit(options.ImageTint, 0, 80) / 100.0 };
            resources["PhShadeBrush"] = new SolidColorBrush(Colors.Black) { Opacity = Limit(options.ImageDarken, 0, 90) / 100.0 };

            var vignette = new RadialGradientBrush { RadiusX = 0.75, RadiusY = 0.75 };
            vignette.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.45));
            vignette.GradientStops.Add(new GradientStop(Colors.Black, 1));
            vignette.Opacity = Limit(options.ImageVignette, 0, 100) / 100.0;
            resources["PhVignetteBrush"] = vignette;

            var move = "";
            if (options.ImageMotion == 1)
            {
                move = Loop(speed, Run("(UIElement.RenderTransform).(TransformGroup.Children)[0].(ScaleTransform.ScaleX)", 1, 1.15, 40) +
                    Run("(UIElement.RenderTransform).(TransformGroup.Children)[0].(ScaleTransform.ScaleY)", 1, 1.15, 40));
            }
            else if (options.ImageMotion == 2)
            {
                move = Loop(speed, Run("(UIElement.RenderTransform).(TransformGroup.Children)[1].(TranslateTransform.X)", -60, 60, 45));
            }

            // Beim Schwenken etwas groesser, damit am Rand keine Luecke entsteht
            var zoom = options.ImageMotion == 2 ? "1.15" : "1";

            var xaml = "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Control'>" +
                "<Grid ClipToBounds='True' IsHitTestVisible='False'>" +
                "<Rectangle Fill='{DynamicResource PhImageBrush}' RenderTransformOrigin='0.5,0.5'>" +
                "<Rectangle.RenderTransform><TransformGroup><ScaleTransform ScaleX='" + zoom + "' ScaleY='" + zoom + "'/>" +
                "<TranslateTransform/></TransformGroup></Rectangle.RenderTransform>" +
                (move.Length == 0 ? "" : "<Rectangle.Triggers>" + move + "</Rectangle.Triggers>") +
                "</Rectangle>" +
                "<Rectangle Fill='{DynamicResource PhTintBrush}'/>" +
                "<Rectangle Fill='{DynamicResource PhShadeBrush}'/>" +
                "<Rectangle Fill='{DynamicResource PhVignetteBrush}'/>" +
                "<Control Template='{DynamicResource PhMotion}' Opacity='{DynamicResource PhStrength}' Focusable='False'/>" +
                Particles(options.ImageParticles, speed) +
                "</Grid></ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        // 1 Schnee, 2 Sterne, 3 Bokeh. Feste Flaeche 1600 x 900, die Viewbox passt sie an
        public static string Particles(int kind, double speed)
        {
            if (kind < 1 || kind > 3)
            {
                return "";
            }

            var random = new Random(7);
            var count = kind == 1 ? 110 : kind == 2 ? 120 : 28;
            var text = new StringBuilder("<Viewbox xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "Stretch='UniformToFill' IsHitTestVisible='False'><Canvas Width='1600' Height='900' ClipToBounds='True'>");
            for (var i = 0; i < count; i++)
            {
                var size = kind == 1 ? 2 + random.NextDouble() * 5 : kind == 2 ? 1 + random.NextDouble() * 3 : 20 + random.NextDouble() * 70;
                var opacity = kind == 3 ? 0.05 + random.NextDouble() * 0.12 : 0.3 + random.NextDouble() * 0.6;
                var x = random.NextDouble() * 1600;
                var y = random.NextDouble() * 900;
                var seconds = kind == 1 ? 10 + random.NextDouble() * 16 : kind == 2 ? 1.5 + random.NextDouble() * 4 : 22 + random.NextDouble() * 25;
                var begin = -random.NextDouble() * seconds;

                string animation;
                if (kind == 1)
                {
                    animation = Run("(Canvas.Top)", -10, 910, seconds, begin, false) +
                        Run("(Canvas.Left)", x - 30, x + 30, seconds / 3, begin, true);
                }
                else if (kind == 2)
                {
                    animation = Run("Opacity", 0.05, opacity, seconds, begin, true);
                }
                else
                {
                    animation = Run("(Canvas.Top)", y + 90, y - 90, seconds, begin, true);
                }

                text.Append("<Ellipse Width='" + N(size) + "' Height='" + N(size) + "' Fill='White' Opacity='" + N(opacity) +
                    "' Canvas.Left='" + N(x) + "' Canvas.Top='" + N(y) + "'><Ellipse.Triggers>" + Loop(speed, animation) +
                    "</Ellipse.Triggers></Ellipse>");
            }

            return text.Append("</Canvas></Viewbox>").ToString();
        }

        private static string Loop(double speed, string animations)
        {
            return "<EventTrigger RoutedEvent='FrameworkElement.Loaded'><BeginStoryboard><Storyboard SpeedRatio='" + N(speed) + "'>" +
                animations + "</Storyboard></BeginStoryboard></EventTrigger>";
        }

        private static string Run(string property, double from, double to, double seconds)
        {
            return Run(property, from, to, seconds, 0, true);
        }

        private static string Run(string property, double from, double to, double seconds, double begin, bool back)
        {
            return "<DoubleAnimation Storyboard.TargetProperty='" + property + "' From='" + N(from) + "' To='" + N(to) +
                "' Duration='" + Time(seconds) + "' BeginTime='" + (begin < 0 ? "-" : "") + Time(Math.Abs(begin)) +
                "' AutoReverse='" + (back ? "True" : "False") + "' RepeatBehavior='Forever'/>";
        }

        private static string Time(double seconds)
        {
            return TimeSpan.FromSeconds(seconds).ToString("c", CultureInfo.InvariantCulture);
        }

        private static string N(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static int Limit(int value, int min, int max)
        {
            return Math.Max(min, Math.Min(max, value));
        }

        private static BitmapImage Load(string file, int width)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.UriSource = new Uri(file);
            image.DecodePixelWidth = width;
            image.EndInit();
            image.Freeze();
            return image;
        }

        // Unschaerfe und Saettigung werden einmal ins Bild gerechnet, das kostet beim Animieren nichts
        private static BitmapSource Picture(HomeOptions options)
        {
            if (string.IsNullOrEmpty(options.ImageFile) || Folder == null)
            {
                return null;
            }

            var file = Path.Combine(Folder, options.ImageFile);
            var blur = Limit(options.ImageBlur, 0, 40);
            var saturation = Limit(options.ImageSaturation, 0, 200);
            var key = file + "|" + blur + "|" + saturation;
            if (key == cacheKey)
            {
                return cache;
            }

            try
            {
                if (!File.Exists(file))
                {
                    return null;
                }

                BitmapSource result = Load(file, blur > 0 ? MaxWidth / 2 : MaxWidth);
                if (saturation != 100)
                {
                    result = Saturate(result, saturation / 100.0);
                }

                if (blur > 0)
                {
                    result = Blur(result, blur);
                }

                cacheKey = key;
                cache = result;
                return result;
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Hintergrundbild nicht lesbar");
                return null;
            }
        }

        private static BitmapSource Saturate(BitmapSource source, double amount)
        {
            var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            var width = converted.PixelWidth;
            var height = converted.PixelHeight;
            var pixels = new byte[width * height * 4];
            converted.CopyPixels(pixels, width * 4, 0);
            for (var i = 0; i < pixels.Length; i += 4)
            {
                var gray = 0.114 * pixels[i] + 0.587 * pixels[i + 1] + 0.299 * pixels[i + 2];
                for (var c = 0; c < 3; c++)
                {
                    var value = gray + (pixels[i + c] - gray) * amount;
                    pixels[i + c] = (byte)(value < 0 ? 0 : value > 255 ? 255 : value);
                }
            }

            var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
            result.Freeze();
            return result;
        }

        private static BitmapSource Blur(BitmapSource source, int radius)
        {
            var width = source.PixelWidth;
            var height = source.PixelHeight;
            var image = new Image
            {
                Source = source,
                Stretch = Stretch.Fill,
                Effect = new BlurEffect { Radius = radius, KernelType = KernelType.Gaussian }
            };

            // Ueber den Rand hinaus zeichnen, sonst wird er durchsichtig
            var area = new Rect(-radius, -radius, width + radius * 2, height + radius * 2);
            image.Measure(area.Size);
            image.Arrange(area);
            var result = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            result.Render(image);
            result.Freeze();
            return result;
        }
    }
}
