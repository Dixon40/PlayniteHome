using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace PlayniteHome
{
    // Merkt sich zu jedem Bild, wie es neu geladen wird
    internal static class ImageSourceInfo
    {
        private static readonly ConditionalWeakTable<ImageSource, Func<ImageSource>> loaders =
            new ConditionalWeakTable<ImageSource, Func<ImageSource>>();

        public static void Remember(ImageSource image, Func<ImageSource> load)
        {
            loaders.Add(image, load);
        }

        public static Func<ImageSource> Loader(ImageSource image)
        {
            Func<ImageSource> load;
            return image != null && loaders.TryGetValue(image, out load) ? load : null;
        }
    }

    // Laufende Ladevorgaenge warten hier, bis Home wieder wach ist
    internal class RestGate
    {
        private TaskCompletionSource<bool> awake;

        // Das Bild zeigt inzwischen etwas anderes oder nichts mehr, das freigegebene kommt nicht zurueck
        public Action<Image> Forget = image => { };

        public bool IsClosed
        {
            get { return awake != null; }
        }

        public Task Awake
        {
            get { return awake == null ? (Task)Task.FromResult(true) : awake.Task; }
        }

        public void Close()
        {
            awake = awake ?? new TaskCompletionSource<bool>();
        }

        public void Open()
        {
            var waiting = awake;
            awake = null;
            if (waiting != null)
            {
                waiting.TrySetResult(true);
            }
        }
    }

    // Bilder, die alle Home-Ansichten gemeinsam nutzen, und das Aufraeumen danach
    internal static class SharedMemory
    {
        private static int version;

        public static void Release()
        {
            RemoteImages.Release();
            HomeBackground.Release();
            ImageBackground.Release();
            Collect();
        }

        // Bildspeicher gibt .NET erst beim Aufraeumen zurueck. Kurz warten, bis die Anzeige die Bilder losgelassen hat
        private static async void Collect()
        {
            try
            {
                var current = ++version;
                var before = Megabytes();
                await Task.Delay(2000);
                if (current != version)
                {
                    return;
                }

                await Task.Run(() =>
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                });
                Log.Info("Speicher von Playnite: vorher " + before + " MB, jetzt " + Megabytes() + " MB");
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Speicher nicht aufgeraeumt");
            }
        }

        private static long Megabytes()
        {
            using (var process = Process.GetCurrentProcess())
            {
                return process.PrivateMemorySize64 / (1024 * 1024);
            }
        }
    }

    // Ruhemodus: Ist Home nicht zu sehen, werden Bilder freigegeben und Hintergrundarbeit
    // angehalten. Waehrend eines Spiels sofort, sonst nach 30 Sekunden
    internal partial class HomeView
    {
        // Ein freigegebenes Bild und sein Platz
        private class ParkedImage
        {
            public Image Target; // nur bei Image
            public Func<ImageSource> Load;
            public Action<ImageSource> Restore;
        }

        private readonly List<ParkedImage> parked = new List<ParkedImage>();
        private readonly RestGate gate = new RestGate();
        private DispatcherTimer restTimer;
        private bool asleep;
        private bool playing; // ein Spiel laeuft
        private bool newsDue;
        private int wakeCount;
        private readonly List<Window> watched = new List<Window>();

        private void StartRest()
        {
            gate.Forget = ForgetParked;
            if (restTimer == null)
            {
                restTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
                restTimer.Tick += (x, e) => Run(() =>
                {
                    restTimer.Stop();
                    if (OutOfSight())
                    {
                        Sleep();
                    }
                });
                view.IsVisibleChanged += (x, e) => Run(UpdateRest);
            }

            StopRest();
            HomePlugin.GameLaunched += GameLaunched;
            // Als Overlay haengt Home am Hauptfenster
            for (var window = Window.GetWindow(view); window != null; window = window.Owner)
            {
                window.StateChanged += RestChanged;
                window.Activated += RestChanged;
                window.IsVisibleChanged += RestVisibleChanged;
                watched.Add(window);
            }

            UpdateRest();
        }

        private void StopRest()
        {
            HomePlugin.GameLaunched -= GameLaunched;
            foreach (var window in watched)
            {
                window.StateChanged -= RestChanged;
                window.Activated -= RestChanged;
                window.IsVisibleChanged -= RestVisibleChanged;
            }

            watched.Clear();
            restTimer.Stop();
        }

        private void RestChanged(object sender, EventArgs e)
        {
            Run(UpdateRest);
        }

        private void RestVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            Run(UpdateRest);
        }

        private void GameLaunched()
        {
            view.Dispatcher.BeginInvoke(new Action(() => Run(UpdateRest)));
        }

        private void UpdateRest()
        {
            if (!view.IsLoaded)
            {
                return;
            }

            playing = api.Database.Games.Any(g => g.IsRunning);
            if (!OutOfSight())
            {
                restTimer.Stop();
                Wake();
            }
            else if (playing)
            {
                restTimer.Stop();
                Sleep();
            }
            else if (!asleep)
            {
                restTimer.Start();
            }
        }

        private void Sleep()
        {
            // Im Bearbeitungsmodus bleiben die ungespeicherten Aenderungen stehen
            if (asleep || editing)
            {
                return;
            }

            SaveBanner();
            asleep = true;
            gate.Close();
            slideTimer.Stop();
            fog.Stop();
            SetWatchers(false);

            // Cover: dieselben Karten ohne Bild, dadurch bleibt die Seite gleich hoch
            var megabytes = ImageMegabytes();
            var covers = coverCache.Count;
            coverCache.Clear();
            FillCovers();

            // Banner samt festgehaltenem altem Bild
            var old = Find<Image>("OldSlide");
            old.BeginAnimation(UIElement.OpacityProperty, null);
            old.Opacity = 0;
            old.Source = null;

            foreach (var name in new[] { "NextList", "UnlockList", "DetailAchList", "AchList" })
            {
                foreach (var card in Cards<PictureCard>(name))
                {
                    var target = card;
                    Park(card.Picture, image => target.Picture = image);
                }
            }

            foreach (var card in NewsCards())
            {
                card.Image = null; // laedt Wake ueber RemoteImages
            }

            description.Rest();
            banner.Rest();
            ParkTree(view);
            foreach (var name in new[] { "SkyLayer", "DetailSky", "AchSky", "StatsSky", "WeekSky", "BannerSky" })
            {
                var sky = Find<Control>(name);
                sky.ClearValue(Control.TemplateProperty);
                sky.Resources = new ResourceDictionary();
            }

            Log.Info("Ruhemodus an (" + (playing ? "Spiel laeuft" : "nicht zu sehen") + "): " + covers + " Cover und " +
                parked.Count + " weitere Bilder freigegeben, Bilder von Home zusammen rund " + megabytes + " MB");
            SharedMemory.Release();
        }

        private void Wake()
        {
            if (!asleep)
            {
                return;
            }

            asleep = false;
            Log.Info("Ruhemodus aus");
            ApplyTheme();
            RestoreParked();
            FillCovers();
            foreach (var card in NewsCards())
            {
                RemoteImages.Show(card, card.ImageUrl);
            }

            description.Wake();
            banner.Wake();
            gate.Open();
            fog.Start();
            slideTimer.Start();
            SetWatchers(true);
            Resume(); // neue Daten von GameActivity und Playnite Achievements nachholen
            if (newsDue)
            {
                newsDue = false;
                LoadFreeGames();
                LoadSubscriptions(false);
                LoadRecomps(false);
                LoadUpcoming(false);
            }
        }

        // Nur fuer das Log: entpackte Groesse aller Bilder von Home, die gleich freigegeben werden.
        // GIFs und Videos in der Beschreibung zaehlen nicht vollstaendig
        private long ImageMegabytes()
        {
            var found = new HashSet<ImageSource>(coverCache.Values.Where(x => x != null));
            found.UnionWith(HomeBackground.Loaded());
            found.UnionWith(ImageBackground.Loaded());
            found.UnionWith(RemoteImages.Loaded());
            foreach (var name in new[] { "NextList", "UnlockList", "DetailAchList", "AchList" })
            {
                found.UnionWith(Cards<PictureCard>(name).Select(c => c.Picture).Where(x => x != null));
            }

            CollectImages(view, found);
            found.Remove(Find<Image>("HomeLogo").Source); // bleibt geladen
            return found.OfType<System.Windows.Media.Imaging.BitmapSource>()
                .Sum(x => (long)x.PixelWidth * x.PixelHeight * x.Format.BitsPerPixel / 8) / (1024 * 1024);
        }

        private static void CollectImages(DependencyObject node, HashSet<ImageSource> found)
        {
            var border = node as Border;
            var brush = border == null ? null : border.Background as ImageBrush;
            var picture = node as Image;
            var source = picture != null ? picture.Source : brush != null ? brush.ImageSource : null;
            if (source != null)
            {
                found.Add(source);
            }

            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                CollectImages(VisualTreeHelper.GetChild(node, i), found);
            }
        }

        private void FillCovers()
        {
            foreach (var row in rows)
            {
                FillRow(row, row.Games);
            }

            FillStoreCovers();
            if (Searching)
            {
                UpdateSearch(true);
            }
        }

        private void SetWatchers(bool on)
        {
            foreach (var watcher in new[] { activityWatcher, achievementWatcher })
            {
                if (watcher != null)
                {
                    try
                    {
                        watcher.EnableRaisingEvents = on;
                    }
                    catch (Exception ex)
                    {
                        // z. B. Ordner inzwischen geloescht; der Rest muss trotzdem aufwachen
                        Log.Warn(ex, "Ordner nicht beobachtbar: " + watcher.Path);
                    }
                }
            }
        }

        private IEnumerable<T> Cards<T>(string listName)
        {
            var items = Find<ItemsControl>(listName).ItemsSource;
            return items == null ? Enumerable.Empty<T>() : items.OfType<T>();
        }

        private List<GiveawayCard> NewsCards()
        {
            return Cards<GiveawayCard>("FreeList").Concat(Cards<GiveawayCard>("GpList")).Concat(Cards<GiveawayCard>("RecompList"))
                .Concat(Cards<GiveawayCard>("UpcomingList")).ToList();
        }

        // Gibt das Bild frei, wenn bekannt ist, wie es wiederkommt
        private void Park(ImageSource image, Action<ImageSource> set, Image target = null)
        {
            var load = ImageSourceInfo.Loader(image);
            if (load != null)
            {
                set(null);
                parked.Add(new ParkedImage { Load = load, Restore = set, Target = target });
            }
        }

        private void ForgetParked(Image picture)
        {
            if (parked.RemoveAll(p => p.Target == picture) > 0)
            {
                picture.MinWidth = 0;
                picture.MinHeight = 0;
            }
        }

        // Alle uebrigen Bilder: Banner, Treppchen, Vorschlag, Spieldetails
        private void ParkTree(DependencyObject node)
        {
            var border = node as Border;
            var brush = border == null ? null : border.Background as ImageBrush;
            if (brush != null && !brush.IsFrozen && !BindingOperations.IsDataBound(brush, ImageBrush.ImageSourceProperty))
            {
                Park(brush.ImageSource, image => brush.ImageSource = image);
            }

            var picture = node as Image;
            if (picture != null && !BindingOperations.IsDataBound(picture, Image.SourceProperty))
            {
                var width = picture.ActualWidth;
                var height = picture.ActualHeight;
                Park(picture.Source, image =>
                {
                    // Der Platz bleibt frei, sonst verrutscht die Seite
                    picture.MinWidth = image == null ? width : 0;
                    picture.MinHeight = image == null ? height : 0;
                    if (image == null || picture.Source == null)
                    {
                        picture.Source = image; // sonst steht dort schon ein neues Bild
                    }
                }, picture);
            }

            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                ParkTree(VisualTreeHelper.GetChild(node, i));
            }
        }

        // Von oben nach unten; bricht ab, wenn Home inzwischen wieder ruht
        private async void RestoreParked()
        {
            var current = ++wakeCount;
            while (parked.Count > 0)
            {
                var item = parked[0];
                ImageSource image = null;
                try
                {
                    image = await Task.Run(item.Load);
                }
                catch (Exception ex)
                {
                    Log.Warn(ex, "Bild nach dem Ruhemodus nicht ladbar");
                }

                if (asleep || current != wakeCount)
                {
                    return;
                }

                if (parked.Remove(item))
                {
                    item.Restore(image);
                }
            }
        }
    }
}
