using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PlayniteHome
{
    // Eigener animierter Hintergrund. Alles bleibt in den Resources des jeweiligen
    // Controls, der Rest von Playnite und das aktive Theme sehen davon nichts.
    internal static class HomeBackground
    {
        public const string DefaultColor = "#3D2F5A";
        private const int LastStyle = 6;

        private static readonly Dictionary<string, ImageSource> images = new Dictionary<string, ImageSource>();
        private static string xaml;

        public static void Show(Control sky, HomeOptions options, bool enabled)
        {
            sky.ClearValue(Control.TemplateProperty);
            if (!enabled)
            {
                sky.Visibility = Visibility.Collapsed;
                return;
            }

            var resources = CreateResources(options);
            sky.Resources = resources;
            if (options.ImageBackground)
            {
                var speed = Limit(options.ImageSpeed, 25, 300) / 100.0;
                sky.Template = ImageBackground.Template(options, resources, Parse(options.ImageColor), speed);
            }
            else
            {
                sky.Template = WithParticles(options, resources);
            }

            sky.Visibility = Visibility.Visible;
        }

        // Partikel ueber den Farbhintergrund legen
        private static ControlTemplate WithParticles(HomeOptions options, ResourceDictionary resources)
        {
            var original = (ControlTemplate)resources["PhSkyTemplate"];
            var particles = ImageBackground.Particles(options.Particles, Limit(options.OwnSpeed, 25, 300) / 100.0);
            if (particles.Length == 0)
            {
                return original;
            }

            resources["PhPlainSky"] = original;
            return (ControlTemplate)XamlReader.Parse(
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Control'>" +
                "<Grid><Control Template='{DynamicResource PhPlainSky}' Focusable='False'/>" + particles + "</Grid></ControlTemplate>");
        }

        private static ResourceDictionary CreateResources(HomeOptions options)
        {
            var speed = Limit(options.ImageBackground ? options.ImageSpeed : options.OwnSpeed, 25, 300) / 100.0;
            var resources = (ResourceDictionary)XamlReader.Parse(LoadXaml().Replace(
                "SpeedRatio=\"1\"", "SpeedRatio=\"" + speed.ToString(CultureInfo.InvariantCulture) + "\""));

            var color = Parse(options.ImageBackground ? options.ImageColor : options.OwnColor);
            resources["PhBaseBrush"] = new SolidColorBrush(color);
            resources["PhInkBrush"] = new SolidColorBrush(IsLight(color) ? Mix(color, Color.FromRgb(0, 0, 0), 0.55) : Color.FromRgb(255, 255, 255));
            resources["PhStrength"] = Limit(options.ImageBackground ? options.ImageStrength : options.OwnStrength, 10, 100) / 100.0;
            resources["PhMotion"] = resources["PhMotion" + Limit(options.ImageBackground ? options.ImageStyle : options.OwnStyle, 0, LastStyle)];

            // Kachelgroessen gehoeren zu den Abstaenden und Wegen in Background.xaml
            resources["PhWaveAMask"] = Tile("wave-a", 1520, 380);
            resources["PhWaveBMask"] = Tile("wave-b", 1320, 330);
            resources["PhSparkleMask"] = Tile("sparkle", 1520, 380);
            resources["PhSilkFarMask"] = Tile("silk", 1900, 500);
            resources["PhSilkMidMask"] = Tile("silk", 1500, 420);
            resources["PhSilkNearMask"] = Tile("silk", 1900, 460);
            resources["PhSwellBackMask"] = Tile("swell", 1600, 500);
            resources["PhSwellFrontMask"] = Tile("swell", 1200, 360);
            resources["PhSheenMask"] = Tile("sheen", 1400, 2100);
            resources["PhSheenWideMask"] = Tile("sheen", 2100, 2700);
            resources["PhContourMask"] = Tile("contour", 1600, 640);
            var bloom = new ImageBrush(LoadImage("bloom")) { Stretch = Stretch.Fill };
            bloom.Freeze();
            resources["PhBloomMask"] = bloom;
            return resources;
        }

        // Farben fuer Text und Karten, passend zur gewaehlten Hintergrundfarbe
        public static Dictionary<string, Color> Colors(HomeOptions options)
        {
            var color = Parse(options.ImageBackground ? options.ImageColor : options.OwnColor);
            // Auf einem Bild ist helle Schrift auf dunklen, halbdurchsichtigen Karten am besten lesbar
            if (options.ImageBackground)
            {
                var bright = Mix(color, System.Windows.Media.Colors.White, 0.75);
                return new Dictionary<string, Color>
                {
                    { "PhPageBg", Color.FromRgb(16, 16, 20) },
                    { "PhOverlayBg", Color.FromRgb(28, 28, 34) },
                    { "PhText", Color.FromRgb(245, 244, 250) },
                    { "PhMuted", Color.FromRgb(205, 204, 214) },
                    { "PhAccent", bright },
                    { "PhAccent2", Color.FromArgb(160, bright.R, bright.G, bright.B) },
                    { "PhPercent", bright },
                    { "PhCardBg", Color.FromArgb(125, 0, 0, 0) },
                    { "PhCardBorder", Color.FromArgb(45, 255, 255, 255) },
                    { "PhButtonBg", Color.FromArgb(150, 40, 40, 48) },
                    { "PhTrack", Color.FromArgb(75, 255, 255, 255) },
                    { "PhIconBg", Color.FromArgb(45, 255, 255, 255) }
                };
            }

            var light = IsLight(color);
            var black = Color.FromRgb(0, 0, 0);
            var white = Color.FromRgb(255, 255, 255);
            var text = light ? Color.FromRgb(20, 20, 24) : Color.FromRgb(245, 244, 250);
            var accent = Mix(color, light ? black : white, light ? 0.65 : 0.75);
            return new Dictionary<string, Color>
            {
                { "PhPageBg", color },
                { "PhOverlayBg", Mix(color, light ? white : black, 0.25) },
                { "PhText", text },
                { "PhMuted", Mix(color, text, 0.82) },
                { "PhAccent", accent },
                { "PhAccent2", Color.FromArgb(160, accent.R, accent.G, accent.B) },
                { "PhPercent", accent },
                { "PhCardBg", Color.FromArgb(18, text.R, text.G, text.B) },
                { "PhCardBorder", Color.FromArgb(40, text.R, text.G, text.B) },
                { "PhButtonBg", Color.FromArgb(35, text.R, text.G, text.B) },
                { "PhTrack", Color.FromArgb(55, text.R, text.G, text.B) },
                { "PhIconBg", Color.FromArgb(30, text.R, text.G, text.B) }
            };
        }

        // Farbauswahl von Windows; null bei "Abbrechen"
        public static string PickColor(string current)
        {
            var start = Parse(current);
            using (var dialog = new System.Windows.Forms.ColorDialog())
            {
                dialog.FullOpen = true;
                dialog.Color = System.Drawing.Color.FromArgb(start.R, start.G, start.B);
                if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                {
                    return null;
                }

                return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}",
                    dialog.Color.R, dialog.Color.G, dialog.Color.B);
            }
        }

        private static Color Parse(string value)
        {
            try
            {
                var color = (Color)ColorConverter.ConvertFromString(value ?? DefaultColor);
                return Color.FromRgb(color.R, color.G, color.B);
            }
            catch (FormatException)
            {
                return (Color)ColorConverter.ConvertFromString(DefaultColor);
            }
        }

        // Ab hier ist dunkle Schrift besser lesbar als weisse
        private static bool IsLight(Color color)
        {
            return 0.2126 * color.ScR + 0.7152 * color.ScG + 0.0722 * color.ScB > 0.18;
        }

        private static Color Mix(Color from, Color to, double amount)
        {
            return Color.FromRgb(
                (byte)Math.Round(from.R + (to.R - from.R) * amount),
                (byte)Math.Round(from.G + (to.G - from.G) * amount),
                (byte)Math.Round(from.B + (to.B - from.B) * amount));
        }

        private static int Limit(int value, int min, int max)
        {
            return Math.Max(min, Math.Min(max, value));
        }

        private static ImageBrush Tile(string name, double width, double height)
        {
            var brush = new ImageBrush(LoadImage(name))
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, width, height),
                ViewportUnits = BrushMappingMode.Absolute,
                Stretch = Stretch.Fill
            };
            brush.Freeze();
            return brush;
        }

        public static List<ImageSource> Loaded()
        {
            return new List<ImageSource>(images.Values);
        }

        public static void Release()
        {
            images.Clear();
        }

        private static ImageSource LoadImage(string name)
        {
            ImageSource cached;
            if (images.TryGetValue(name, out cached))
            {
                return cached;
            }

            using (var stream = Open("Background." + name + ".png"))
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                images[name] = image;
                return image;
            }
        }

        private static string LoadXaml()
        {
            if (xaml == null)
            {
                using (var reader = new StreamReader(Open("Background.xaml")))
                {
                    xaml = reader.ReadToEnd();
                }
            }

            return xaml;
        }

        private static Stream Open(string name)
        {
            return typeof(HomeBackground).Assembly.GetManifestResourceStream(name);
        }
    }
}
