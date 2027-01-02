using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Playnite.SDK.Models;

namespace PlayniteHome
{
    // Ein Spiel in der Liste des Banner-Editors
    public class BannerGame : INotifyPropertyChanged
    {
        private Visibility mark;

        public event PropertyChangedEventHandler PropertyChanged;

        public string Name { get; set; }

        public Visibility Mark
        {
            get { return mark; }
            set
            {
                mark = value;
                var changed = PropertyChanged;
                if (changed != null)
                {
                    changed(this, new PropertyChangedEventArgs("Mark"));
                }
            }
        }

        internal Game Game;
        internal char Letter;
        internal string Search;
    }

    // "Banner anpassen": Bildausschnitt je Spiel verschieben und zoomen
    internal partial class HomeView
    {
        private const int BlurHeight = 24; // so klein geladen verschwimmt das Bild beim Vergroessern

        private BannerView heroView;
        private BannerView previewView;
        private PanelResizer bannerResizer;
        private List<BannerGame> bannerGames = new List<BannerGame>();
        private BannerGame bannerGame;
        private BannerCrop bannerStart;
        private DispatcherTimer bannerTimer;
        private bool bannerDirty;
        private bool bannerOnly;
        private bool bannerSetting; // Regler wird gerade vom Programm gestellt
        private int bannerFormat;
        private int bannerRequest;
        private Point? bannerGrip;

        private bool BannerOpen
        {
            get { return Find<FrameworkElement>("BannerOverlay").Visibility == Visibility.Visible; }
        }

        private void InitBanner()
        {
            heroView = new BannerView(Find<Border>("HeroBack"), Find<Border>("HeroImage"));
            previewView = new BannerView(Find<Border>("PreviewBack"), Find<Border>("PreviewImage"));
            Find<Button>("BannerEditButton").Click += (x, e) => Run(OpenBanner);
            Find<Button>("BannerCloseButton").Click += (x, e) => Run(CloseBanner);
            Find<Border>("BannerShade").MouseLeftButtonUp += (x, e) => Run(CloseBanner);
            for (var i = 0; i < 3; i++)
            {
                var format = i;
                Find<Button>("BannerFormat" + i).Click += (x, e) => Run(() => SetBannerFormat(format));
            }

            Find<Button>("BannerWhole").Click += (x, e) => Run(() => ChangeBanner(c => c.Zoom = 0));
            Find<Button>("BannerFill").Click += (x, e) => Run(() => ChangeBanner(c => c.Zoom = 1));
            Find<Button>("BannerMirror").Click += (x, e) => Run(() => ChangeBanner(c => c.Mirror()));
            Find<Button>("BannerUndo").Click += (x, e) => Run(() => ChangeBanner(c => TakeOver(c, bannerStart)));
            Find<Button>("BannerReset").Click += (x, e) => Run(() => ChangeBanner(c => TakeOver(c, new BannerCrop())));
            Find<Slider>("BannerZoom").ValueChanged += (x, e) =>
            {
                if (!bannerSetting)
                {
                    Run(() => ChangeBanner(c => c.Zoom = e.NewValue));
                }
            };

            // Speichern, sobald kurz nichts mehr veraendert wurde
            bannerTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            bannerTimer.Tick += (x, e) => Run(SaveBanner);
            view.Unloaded += (x, e) => Run(SaveBanner);

            InitBannerMouse();
            Find<Button>("BannerOnly").Click += (x, e) => Run(() =>
            {
                bannerOnly = !bannerOnly;
                FilterBanners();
            });
            Find<TextBox>("BannerSearch").TextChanged += (x, e) => Run(FilterBanners);
            Find<ListBox>("BannerList").SelectionChanged += (x, e) => Run(() =>
            {
                var item = Find<ListBox>("BannerList").SelectedItem as BannerGame;
                if (item != null && item != bannerGame)
                {
                    SelectBanner(item);
                }
            });

            var area = Find<Grid>("BannerArea");
            area.SizeChanged += (x, e) => Find<FrameworkElement>("BannerPreviewBox").MaxHeight = Math.Max(120, e.NewSize.Height * 0.42);
            RoundCorners("BannerArea");
            bannerResizer = MakeMovable("BannerOverlay", "BannerArea", 680, 520,
                () => settings.Options.RememberOverlays ? settings.Options.BannerRect : null, rect => settings.Options.BannerRect = rect);
        }

        private void InitBannerMouse()
        {
            // Die Vorschau rechnet in echter Bannergroesse, die Viewbox rechnet die Maus schon um
            var preview = Find<Grid>("BannerPreview");
            preview.MouseLeftButtonDown += (x, e) =>
            {
                bannerGrip = e.GetPosition(preview);
                preview.CaptureMouse();
                e.Handled = true;
            };
            preview.MouseMove += (x, e) =>
            {
                if (bannerGrip == null)
                {
                    return;
                }

                var position = e.GetPosition(preview);
                var move = position - bannerGrip.Value;
                bannerGrip = position;
                Run(() => MoveBanner(move));
            };
            preview.MouseLeftButtonUp += (x, e) => preview.ReleaseMouseCapture();
            preview.LostMouseCapture += (x, e) => bannerGrip = null;
            preview.MouseWheel += (x, e) =>
            {
                e.Handled = true;
                Run(() => ChangeBanner(c => c.Zoom = Math.Max(0, Math.Min(BannerCrop.MaxZoom, c.Zoom + e.Delta / 120.0 * (c.Zoom < 1 ? 0.1 : 0.08)))));
            };
        }

        // Bild des Banners samt Ausschnitt auf der Startseite
        private void ShowHeroImage(Game game)
        {
            var path = BannerPath(game);
            var crop = BannerStore.Get(game.Id, path);
            var height = SlideDecodeHeight;
            if (crop != null && crop.Zoom > 1)
            {
                height = SharpHeight(path, (int)(height * crop.Zoom), height);
            }

            heroView.Show(LoadImage(path, height), crop != null && crop.Zoom < 1 ? LoadImage(path, BlurHeight) : null, crop, Brushes.DimGray);
        }

        // Hintergrundbild, sonst das Cover
        private string BannerPath(Game game)
        {
            return ImageExists(game.BackgroundImage) ? game.BackgroundImage : game.CoverImage;
        }

        private bool ImageExists(string databasePath)
        {
            return !string.IsNullOrEmpty(databasePath) && File.Exists(api.Database.GetFullFilePath(databasePath));
        }

        // Vergroessert wird schaerfer geladen, aber nie groesser als das Original
        private int SharpHeight(string databasePath, int wanted, int normal)
        {
            try
            {
                using (var stream = File.OpenRead(api.Database.GetFullFilePath(databasePath)))
                {
                    var original = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0].PixelHeight;
                    return Math.Max(normal, Math.Min(wanted, original));
                }
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Bildgroesse nicht lesbar: " + databasePath);
                return normal;
            }
        }

        private void OpenBanner()
        {
            if (editing || slides.Count == 0)
            {
                return;
            }

            bannerGames = api.Database.Games.Where(g => !g.Hidden && !string.IsNullOrEmpty(g.Name))
                .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(g => new BannerGame
                {
                    Game = g,
                    Name = g.Name,
                    Letter = FirstLetter(g.Name),
                    Search = GameSearch.Normalize(g.Name),
                    Mark = Visibility.Collapsed
                }).ToList();
            foreach (var item in bannerGames.Where(x => BannerStore.Has(x.Game.Id)))
            {
                item.Mark = BannerStore.Get(item.Game.Id, BannerPath(item.Game)) != null ? Visibility.Visible : Visibility.Collapsed;
            }

            bannerOnly = false;
            Find<TextBox>("BannerSearch").Clear();
            Find<FrameworkElement>("BannerOverlay").Visibility = Visibility.Visible;
            SetBannerFormat(0);
            FilterBanners();
            var current = bannerGames.FirstOrDefault(x => x.Game.Id == slides[index].Game.Id) ?? bannerGames.FirstOrDefault();
            if (current != null)
            {
                var list = Find<ListBox>("BannerList");
                list.SelectedItem = current;
                list.UpdateLayout();
                list.ScrollIntoView(current);
            }

            bannerResizer.Apply();
            Find<Button>("BannerCloseButton").Focus();
        }

        private void CloseBanner()
        {
            SaveBanner();
            Find<FrameworkElement>("BannerOverlay").Visibility = Visibility.Collapsed;
            bannerRequest++;
            bannerGame = null;
            previewView.Show(null, null, null, null);
            Find<ListBox>("BannerList").ItemsSource = null;
            bannerGames = new List<BannerGame>();
        }

        private static char FirstLetter(string name)
        {
            var letter = char.ToUpperInvariant(name.Trim().Normalize(NormalizationForm.FormD).FirstOrDefault());
            return letter >= 'A' && letter <= 'Z' ? letter : '#';
        }

        private void FilterBanners()
        {
            if (!BannerOpen)
            {
                return;
            }

            var text = Find<TextBox>("BannerSearch").Text;
            Find<FrameworkElement>("BannerSearchHint").Visibility = text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var needle = GameSearch.Normalize(text.Trim());
            var shown = bannerGames.Where(x => (!bannerOnly || x.Mark == Visibility.Visible) && x.Search.Contains(needle)).ToList();
            var list = Find<ListBox>("BannerList");
            list.ItemsSource = shown;
            if (shown.Contains(bannerGame))
            {
                list.SelectedItem = bannerGame;
            }

            ShowLetters("BannerLetters", list, shown.Select(x => x.Letter).ToList());
            ShowBannerCount();
        }

        // ABC-Leiste: ein Klick springt in der Liste zum ersten Spiel mit diesem Buchstaben
        private void ShowLetters(string panelName, Control list, List<char> names)
        {
            var letters = Find<WrapPanel>(panelName);
            letters.Children.Clear();
            foreach (var letter in names.Distinct().OrderBy(x => x))
            {
                var first = names.IndexOf(letter);
                letters.Children.Add(LetterButton(letter.ToString(CultureInfo.InvariantCulture), () =>
                {
                    var scroll = list.Template.FindName("ListScroll", list) as ScrollViewer;
                    if (scroll != null)
                    {
                        scroll.ScrollToVerticalOffset(first); // zaehlt in Zeilen
                    }
                }));
            }
        }

        private Button LetterButton(string text, Action click)
        {
            var button = new Button
            {
                Style = (Style)view.Resources["Flat"],
                Content = text,
                FontSize = 12.5,
                MinWidth = 26,
                Padding = new Thickness(6, 3, 6, 3),
                Margin = new Thickness(0, 0, 4, 4)
            };
            MarkTab(button, false);
            button.Click += (x, e) => Run(click);
            return button;
        }

        private void ShowBannerCount()
        {
            var only = Find<Button>("BannerOnly");
            only.Content = Loc.F("LOCPH_BannerOnly", bannerGames.Count(x => x.Mark == Visibility.Visible));
            MarkTab("BannerOnly", bannerOnly);
        }

        // 0 wie gerade auf der Startseite, 1 schmales Fenster, 2 breites Fenster
        private void SetBannerFormat(int format)
        {
            bannerFormat = format;
            var hero = Find<FrameworkElement>("Hero");
            var preview = Find<Grid>("BannerPreview");
            var known = hero.ActualWidth > 100 && hero.ActualHeight > 100;
            preview.Width = format == 2 ? 1650 : format == 1 || !known ? 940 : hero.ActualWidth;
            preview.Height = format == 2 ? 480 : format == 1 || !known ? 345 : hero.ActualHeight;
            for (var i = 0; i < 3; i++)
            {
                MarkTab("BannerFormat" + i, i == format);
            }

            preview.UpdateLayout();
            ShowBannerZoom();
        }

        private async void SelectBanner(BannerGame item)
        {
            try
            {
                SaveBanner();
                bannerGame = item;
                var request = ++bannerRequest;
                var path = BannerPath(item.Game);
                bannerStart = BannerStore.Get(item.Game.Id, path) ?? new BannerCrop();
                previewView.Show(null, null, null, null); // sonst liesse sich noch das vorige Bild verschieben
                ShowBannerZoom();
                Find<TextBlock>("PreviewTitle").Text = item.Name;
                var picture = await Task.Run(() => LoadImage(path, 1080));
                var blurred = await Task.Run(() => LoadImage(path, BlurHeight));
                if (request != bannerRequest)
                {
                    return; // inzwischen ein anderes Spiel gewaehlt oder geschlossen
                }

                previewView.Show(picture, blurred, bannerStart.Copy(), null);
                Find<TextBlock>("BannerStatus").Text = Loc.T(picture == null ? "LOCPH_BannerNoImage" : "LOCPH_BannerHelp");
                ShowBannerZoom();
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Banner nicht anzeigbar: " + item.Name);
            }
        }

        private static void TakeOver(BannerCrop target, BannerCrop source)
        {
            target.X = source.X;
            target.Y = source.Y;
            target.Zoom = source.Zoom;
            target.Mirrored = source.Mirrored;
        }

        private void MoveBanner(Vector move)
        {
            if (!previewView.HasPicture)
            {
                return;
            }

            // Verschieben geht nur, wo das Bild ueber die Flaeche hinausragt oder Platz laesst
            var area = previewView.Area;
            var place = previewView.Picture;
            var freeX = area.Width - place.Width;
            var freeY = area.Height - place.Height;
            ChangeBanner(c =>
            {
                if (Math.Abs(freeX) > 1) { c.X += move.X / freeX; }
                if (Math.Abs(freeY) > 1) { c.Y += move.Y / freeY; }
            });
        }

        private void ChangeBanner(Action<BannerCrop> change)
        {
            if (bannerGame == null || !previewView.HasPicture)
            {
                return;
            }

            change(previewView.Crop);
            previewView.Crop.Limit();
            previewView.Layout();
            ShowBannerZoom();
            bannerDirty = true;
            bannerTimer.Stop();
            bannerTimer.Start();
        }

        private void ShowBannerZoom()
        {
            var ready = previewView.HasPicture;
            bannerSetting = true;
            Find<Slider>("BannerZoom").Value = ready ? previewView.Crop.Zoom : 1;
            bannerSetting = false;
            MarkTab("BannerMirror", ready && previewView.Crop.Mirrored);
            Find<TextBlock>("BannerPercent").Text = ready ? Math.Round(previewView.Percent) + " %" : "";
        }

        private void SaveBanner()
        {
            bannerTimer.Stop();
            if (!bannerDirty || bannerGame == null)
            {
                return;
            }

            bannerDirty = false;
            var game = bannerGame.Game;
            var crop = previewView.Crop.Copy();
            crop.Name = game.Name;
            crop.Image = BannerPath(game);
            var saved = BannerStore.Set(game.Id, crop);
            Find<TextBlock>("BannerStatus").Text = Loc.T(saved ? "LOCPH_BannerHelp" : "LOCPH_BannerFailed");
            bannerGame.Mark = crop.IsDefault ? Visibility.Collapsed : Visibility.Visible;
            ShowBannerCount();

            // Steht das Spiel gerade im Banner der Startseite, sofort mitziehen
            if (slides.Count > 0 && slides[index].Game.Id == game.Id)
            {
                ShowHeroImage(slides[index].Game);
            }
        }
    }
}
