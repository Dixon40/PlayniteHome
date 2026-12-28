using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PlayniteHome
{
    // Animiertes GIF: WPF zeigt von sich aus nur das erste Bild
    internal sealed class GifImage : Image
    {
        private readonly BitmapDecoder decoder;
        private readonly WriteableBitmap surface;
        private readonly byte[] canvas;
        private readonly int width;
        private readonly int height;
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private byte[] saved;
        private int index = -1;
        private Int32Rect area;
        private int disposal;

        public GifImage(string file)
        {
            using (var stream = new MemoryStream(File.ReadAllBytes(file)))
            {
                decoder = new GifBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            }

            width = Number(decoder.Metadata, "/logscrdesc/Width", decoder.Frames[0].PixelWidth);
            height = Number(decoder.Metadata, "/logscrdesc/Height", decoder.Frames[0].PixelHeight);
            canvas = new byte[width * height * 4];
            surface = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);

            Source = surface;
            Stretch = Stretch.Uniform;
            StretchDirection = StretchDirection.DownOnly;

            timer.Tick += (s, e) => Next();
            Next();

            // Laeuft nur, solange das Bild zu sehen ist
            IsVisibleChanged += (s, e) =>
            {
                if (IsVisible && decoder.Frames.Count > 1) { timer.Start(); }
                else { timer.Stop(); }
            };
        }

        private static int Number(ImageMetadata metadata, string query, int fallback)
        {
            var data = metadata as BitmapMetadata;
            if (data == null || !data.ContainsQuery(query)) { return fallback; }

            return Convert.ToInt32(data.GetQuery(query));
        }

        private void Next()
        {
            // Das vorherige Bild je nach Vorgabe wieder entfernen
            if (disposal == 2)
            {
                for (var y = area.Y; y < area.Y + area.Height; y++)
                {
                    Array.Clear(canvas, (y * width + area.X) * 4, area.Width * 4);
                }
            }
            else if (disposal == 3 && saved != null)
            {
                Buffer.BlockCopy(saved, 0, canvas, 0, canvas.Length);
            }

            index = (index + 1) % decoder.Frames.Count;
            if (index == 0) { Array.Clear(canvas, 0, canvas.Length); }

            var frame = decoder.Frames[index];
            var left = Math.Min(Number(frame.Metadata, "/imgdesc/Left", 0), width);
            var top = Math.Min(Number(frame.Metadata, "/imgdesc/Top", 0), height);
            area = new Int32Rect(left, top, Math.Min(frame.PixelWidth, width - left), Math.Min(frame.PixelHeight, height - top));
            disposal = Number(frame.Metadata, "/grctlext/Disposal", 0);
            saved = disposal == 3 ? (byte[])canvas.Clone() : null;

            var pixels = new byte[frame.PixelWidth * frame.PixelHeight * 4];
            new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, frame.PixelWidth * 4, 0);
            for (var y = 0; y < area.Height; y++)
            {
                for (var x = 0; x < area.Width; x++)
                {
                    var from = (y * frame.PixelWidth + x) * 4;

                    // Durchsichtige Punkte lassen das bisherige Bild stehen
                    if (pixels[from + 3] != 0)
                    {
                        Buffer.BlockCopy(pixels, from, canvas, ((top + y) * width + left + x) * 4, 4);
                    }
                }
            }

            surface.WritePixels(new Int32Rect(0, 0, width, height), canvas, width * 4, 0);

            // Verzoegerung in Hundertstelsekunden, sehr kleine Werte wie im Browser auf 100 ms
            var delay = Number(frame.Metadata, "/grctlext/Delay", 10);
            timer.Interval = TimeSpan.FromMilliseconds(delay < 2 ? 100 : delay * 10);
        }
    }
}
