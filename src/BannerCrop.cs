using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Playnite.SDK.Data;

namespace PlayniteHome
{
    // Bildausschnitt eines Banners. Gilt fuer jede Bannerbreite, das Bild selbst bleibt unveraendert
    public class BannerCrop
    {
        public const double MaxZoom = 4;

        public string Name { get; set; }  // nur zum Lesen der Datei
        public string Image { get; set; } // mit einem anderen Bild gilt der Ausschnitt nicht mehr
        public double X { get; set; }     // 0 links, 0.5 Mitte, 1 rechts
        public double Y { get; set; }     // 0 oben, 0.5 Mitte, 1 unten
        public bool Mirrored { get; set; } // links und rechts vertauscht
        public double Zoom { get; set; }  // 0 ganzes Bild, 1 Flaeche gefuellt, darueber vergroessert

        public BannerCrop()
        {
            X = 0.5;
            Y = 0.5;
            Zoom = 1;
        }

        internal bool IsDefault
        {
            get { return !Mirrored && Math.Abs(X - 0.5) < 0.001 && Math.Abs(Y - 0.5) < 0.001 && Math.Abs(Zoom - 1) < 0.001; }
        }

        internal BannerCrop Copy()
        {
            return (BannerCrop)MemberwiseClone();
        }

        // Das ganze Banner kippt, zu sehen bleibt derselbe Ausschnitt
        internal void Mirror()
        {
            Mirrored = !Mirrored;
            X = 1 - X;
        }

        internal void Limit()
        {
            X = Limit(X, 1, 0.5);
            Y = Limit(Y, 1, 0.5);
            Zoom = Limit(Zoom, MaxZoom, 1);
        }

        private static double Limit(double value, double max, double fallback)
        {
            return double.IsNaN(value) ? fallback : Math.Round(Math.Max(0, Math.Min(max, value)), 4);
        }

        // Vergroesserung gegenueber dem Bild der Groesse aspect x 1
        internal double Scale(Size area, double aspect)
        {
            var fill = Math.Max(area.Width / aspect, area.Height);
            var whole = Math.Min(area.Width / aspect, area.Height);
            return Zoom < 1 ? whole + (fill - whole) * Zoom : fill * Zoom;
        }

        // Wo das ganze Bild in der Bannerflaeche liegt
        internal Rect Place(Size area, double aspect)
        {
            var height = Scale(area, aspect);
            var width = height * aspect;
            return new Rect((area.Width - width) * X, (area.Height - height) * Y, width, height);
        }
    }

    // Alle Ausschnitte in einer Datei, banners.json im Datenordner von Playnite Home
    internal static class BannerStore
    {
        private static string path;
        private static Dictionary<string, BannerCrop> crops = new Dictionary<string, BannerCrop>();

        public static void Init(string folder)
        {
            path = Path.Combine(folder, "banners.json");
            crops = new Dictionary<string, BannerCrop>();
            if (!File.Exists(path))
            {
                return;
            }

            try
            {
                var loaded = Serialization.FromJson<Dictionary<string, BannerCrop>>(File.ReadAllText(path));
                foreach (var item in loaded.Where(x => x.Value != null))
                {
                    item.Value.Limit();
                    crops[item.Key] = item.Value;
                }
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Banner-Anpassungen nicht lesbar");
                try
                {
                    // Nicht ueberschreiben, vielleicht laesst sich die Datei noch retten
                    File.Copy(path, path + ".defekt", true);
                }
                catch (Exception copy)
                {
                    Log.Warn(copy, "Banner-Anpassungen nicht gesichert");
                }
            }
        }

        public static bool Has(Guid id)
        {
            return crops.ContainsKey(id.ToString());
        }

        // null, wenn es fuer dieses Bild keine Anpassung gibt
        public static BannerCrop Get(Guid id, string image)
        {
            BannerCrop crop;
            return crops.TryGetValue(id.ToString(), out crop) && crop.Image == image ? crop.Copy() : null;
        }

        // false, wenn nicht gespeichert werden konnte
        public static bool Set(Guid id, BannerCrop crop)
        {
            var key = id.ToString();
            if (crop.IsDefault)
            {
                if (!crops.Remove(key))
                {
                    return true;
                }
            }
            else
            {
                crops[key] = crop.Copy();
            }

            try
            {
                // Erst vollstaendig schreiben, dann tauschen: Ein Absturz laesst nie eine halbe Datei zurueck
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var temp = path + ".tmp";
                File.WriteAllText(temp, Serialization.ToJson(crops, true));
                if (File.Exists(path))
                {
                    File.Replace(temp, path, null);
                }
                else
                {
                    File.Move(temp, path);
                }

                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Banner-Anpassung nicht gespeichert");
                return false;
            }
        }
    }

    // Zeichnet ein Banner mit seinem Ausschnitt, auf der Startseite und in der Vorschau
    internal class BannerView
    {
        private readonly Border back;
        private readonly Border image;
        private ImageBrush brush;
        private double aspect;

        public BannerCrop Crop { get; private set; }

        public BannerView(Border back, Border image)
        {
            this.back = back;
            this.image = image;
            image.SizeChanged += (x, e) => Layout();
        }

        // blurred: winziges Bild fuer die Flaeche neben einem Bild, das sie nicht fuellt
        public void Show(ImageSource source, ImageSource blurred, BannerCrop crop, Brush empty)
        {
            var bitmap = source as BitmapSource;
            Crop = crop ?? new BannerCrop();
            brush = null;
            back.Background = blurred == null ? null : new ImageBrush(blurred) { Stretch = Stretch.UniformToFill };
            if (bitmap == null || bitmap.PixelHeight == 0)
            {
                back.Visibility = Visibility.Collapsed;
                image.OpacityMask = null;
                image.Background = empty;
                return;
            }

            aspect = (double)bitmap.PixelWidth / bitmap.PixelHeight;
            brush = new ImageBrush(source) { Stretch = Stretch.Fill, ViewportUnits = BrushMappingMode.Absolute };
            image.Background = brush;
            Layout();
        }

        public Size Area
        {
            get { return new Size(image.ActualWidth, image.ActualHeight); }
        }

        public Rect Picture
        {
            get { return Crop.Place(Area, aspect); }
        }

        public bool HasPicture
        {
            get { return brush != null && image.ActualWidth > 0 && image.ActualHeight > 0; }
        }

        // Groesse gegenueber einem Bild, das die Flaeche gerade fuellt
        public double Percent
        {
            get { return Crop.Scale(Area, aspect) / new BannerCrop().Scale(Area, aspect) * 100; }
        }

        public void Layout()
        {
            if (!HasPicture)
            {
                return;
            }

            var area = Area;
            var place = Picture;
            brush.Viewport = place;
            brush.Transform = Crop.Mirrored ? new ScaleTransform(-1, 1, place.Left + place.Width / 2, 0) : Transform.Identity;
            if (back.Background != null)
            {
                back.Background.RelativeTransform = Crop.Mirrored ? new ScaleTransform(-1, 1, 0.5, 0.5) : Transform.Identity;
            }

            var side = place.Width < area.Width - 1;
            var top = place.Height < area.Height - 1;
            back.Visibility = side || top ? Visibility.Visible : Visibility.Collapsed;
            image.OpacityMask = side ? Fade(place.Left, place.Right, area.Width, false)
                : top ? Fade(place.Top, place.Bottom, area.Height, true) : null;
        }

        // Die freien Bildkanten laufen weich aus, am Bannerrand bleibt das Bild voll sichtbar
        private static Brush Fade(double from, double to, double end, bool vertical)
        {
            var mask = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = vertical ? new Point(0, from) : new Point(from, 0),
                EndPoint = vertical ? new Point(0, to) : new Point(to, 0)
            };
            mask.GradientStops.Add(new GradientStop(from > 1 ? Colors.Transparent : Colors.Black, 0));
            mask.GradientStops.Add(new GradientStop(Colors.Black, 0.12));
            mask.GradientStops.Add(new GradientStop(Colors.Black, 0.88));
            mask.GradientStops.Add(new GradientStop(to < end - 1 ? Colors.Transparent : Colors.Black, 1));
            return mask;
        }
    }
}
