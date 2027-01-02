using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace PlayniteHome
{
    // Vorschaubilder aus dem Internet fuer "Abonnements", "Gerade kostenlos", "Recomps" und "Demnaechst".
    // WPF laedt Bilder zwar auch selbst, versucht es aber nur einmal und meldet Fehler nicht:
    // Direkt nach dem Start blieben die Bilder dann leer. Alle Aufrufe kommen aus dem Oberflaechen-Thread
    internal static class RemoteImages
    {
        private static readonly Dictionary<string, Task<BitmapImage>> images = new Dictionary<string, Task<BitmapImage>>();
        // Dieselben Bilder verpackt (je rund 30 KB), damit nach dem Ruhemodus nichts neu heruntergeladen wird
        private static readonly ConcurrentDictionary<string, byte[]> packed = new ConcurrentDictionary<string, byte[]>();
        private static readonly SemaphoreSlim slots = new SemaphoreSlim(4);
        private static readonly int[] pauses = { 0, 2000, 8000 }; // vor jedem Versuch, in Millisekunden

        // Schon geladene Bilder stehen sofort da, die anderen folgen, sobald sie da sind
        public static async void Show(GiveawayCard card, string url)
        {
            card.ImageUrl = url;
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || (uri.Scheme != Uri.UriSchemeHttps && !uri.IsLoopback))
            {
                return;
            }

            Task<BitmapImage> task;
            if (!images.TryGetValue(url, out task))
            {
                byte[] small;
                task = packed.TryGetValue(url, out small) ? Task.Run(() => Decode(small)) : LoadAsync(url, uri);
                images[url] = task;
            }

            try
            {
                card.Image = await task;
            }
            catch (Exception ex)
            {
                Task<BitmapImage> current;
                if (images.TryGetValue(url, out current) && current == task)
                {
                    images.Remove(url); // beim naechsten Anzeigen neu versuchen
                    Log.Warn(ex, "Vorschaubild nicht ladbar: " + url);
                }
            }
        }

        public static List<BitmapImage> Loaded()
        {
            return images.Values.Where(t => t.Status == TaskStatus.RanToCompletion).Select(t => t.Result).ToList();
        }

        // Entpackte Bilder loslassen, die verpackten bleiben
        public static void Release()
        {
            foreach (var url in images.Where(x => x.Value.IsCompleted && packed.ContainsKey(x.Key)).Select(x => x.Key).ToList())
            {
                images.Remove(url);
            }
        }

        private static async Task<BitmapImage> LoadAsync(string url, Uri uri)
        {
            for (var attempt = 0; ; attempt++)
            {
                await Task.Delay(pauses[attempt]).ConfigureAwait(false);
                await slots.WaitAsync().ConfigureAwait(false);
                try
                {
                    return await Task.Run(() =>
                    {
                        var image = Decode(SubscriptionSources.DownloadData(uri));
                        packed[url] = Pack(image);
                        return image;
                    }).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    if (attempt == pauses.Length - 1)
                    {
                        throw;
                    }
                }
                finally
                {
                    slots.Release();
                }
            }
        }

        private static byte[] Pack(BitmapSource image)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var stream = new MemoryStream())
            {
                encoder.Save(stream);
                return stream.ToArray();
            }
        }

        // Nur in Anzeigegroesse entpacken, die Vorlagen sind teils sehr gross
        private static BitmapImage Decode(byte[] data)
        {
            using (var stream = new MemoryStream(data))
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = 200;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }
    }
}
