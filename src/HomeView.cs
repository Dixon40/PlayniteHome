using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace PlayniteHome
{
    // Karte, deren Bild wechseln kann, ohne die Liste neu aufzubauen
    public abstract class PictureCard : System.ComponentModel.INotifyPropertyChanged
    {
        private ImageSource picture;

        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;

        internal ImageSource Picture
        {
            get { return picture; }
            set
            {
                picture = value;
                var changed = PropertyChanged;
                if (changed != null)
                {
                    changed(this, new System.ComponentModel.PropertyChangedEventArgs("")); // alle Felder
                }
            }
        }
    }

    public class NextCard : PictureCard
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public string Note { get; set; }
        public string Hours { get; set; }

        public ImageSource Cover
        {
            get { return Picture; }
            set { Picture = value; }
        }
    }

    public class GameCard : PictureCard
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public string PlayedText { get; set; }
        public Visibility PlayedVisibility { get; set; }

        public ImageSource Cover
        {
            get { return Picture; }
            set { Picture = value; }
        }

        public Visibility DoneVisibility { get; set; }
        public string PlayText { get; set; }

        // Goldener Stern: Favorit. Der leere Rahmen erscheint erst unter der Maus
        public Visibility StarVisibility { get; set; }
        public double StarOpacity { get; set; }
        public Brush StarFill { get; set; }
        public Brush StarStroke { get; set; }
        public string StarTip { get; set; }
    }

    public class UnlockCard : PictureCard
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public string Game { get; set; }
        public string Date { get; set; }
        public string Description { get; set; }
        public double Opacity { get; set; }
        public string Percent { get; set; }

        public ImageSource Icon
        {
            get { return Picture; }
            set { Picture = value; }
        }
    }

    internal class Slide
    {
        public string Label;
        public Game Game;
    }

    internal partial class HomeView
    {
        private static readonly string[] DoneNames =
            { "completed", "beaten", "abgeschlossen", "durchgespielt", "beendet" };

        private readonly IPlayniteAPI api;
        private readonly Action openSettings;
        private readonly Action closeHost;
        private PanelResizer detailResizer;
        private PanelResizer achResizer;
        private readonly List<CoverRowView> rows = new List<CoverRowView>();
        private readonly Dictionary<string, ImageSource> coverCache = new Dictionary<string, ImageSource>();
        private string hltbUrl;
        private int nextRequest;
        private DispatcherTimer freeTimer;
        private DispatcherTimer slideTimer;
        private FogLayer fog;
        private bool freeLoading;
        private readonly List<Slide> slides = new List<Slide>();
        private UserControl view;
        private int index;
        private List<Unlock> unlocks;
        private bool byMonth = true;
        private readonly HomeSettings settings;

        private int MaxSlides
        {
            get { return Math.Max(1, Math.Min(20, settings.Options.SlideCount)); }
        }

        public HomeView(IPlayniteAPI api, HomeSettings settings, Action openSettings, Action closeHost)
        {
            this.settings = settings;
            this.api = api;
            this.openSettings = openSettings;
            this.closeHost = closeHost;
        }

        private T Find<T>(string name) where T : class
        {
            return (T)view.FindName(name);
        }

        public UserControl Create()
        {
            using (var stream = typeof(HomeView).Assembly.GetManifestResourceStream("HomeView.xaml"))
            {
                view = (UserControl)XamlReader.Load(stream);
            }

            HomeSettings.ShowLogo(Find<Image>("HomeLogo"), "HomeLogo.png");
            Find<Button>("PrevButton").Click += (s, e) => Run(() => MoveSlide(-1));
            Find<Button>("NextButton").Click += (s, e) => Run(() => MoveSlide(1));
            Find<Button>("LibraryButton").Click += (s, e) => Run(() =>
            {
                api.MainView.SwitchToLibraryView();
                closeHost();
            });
            Find<Button>("PlayButton").Click += (s, e) => Run(PlayOrInstall);
            Find<Button>("DetailsButton").Click += (s, e) => Run(() => ShowDetails(slides[index].Game.Id));

            // Erfolge oeffnen ein eigenes Overlay
            Find<ItemsControl>("UnlockList").AddHandler(Button.ClickEvent, new RoutedEventHandler((x, e) =>
            {
                var button = e.OriginalSource as Button;
                if (button != null && button.Tag is Guid)
                {
                    var id = (Guid)button.Tag;
                    e.Handled = true;
                    Run(() => ShowAchievements(id));
                }
            }));
            // Am Anfang oder Ende von Beschreibung und Erfolgsliste scrollt das Mausrad die ganze Detailansicht weiter
            // Eine Raste des Mausrads bewegt 120 statt der ueblichen 48 Pixel
            var main = Find<ScrollViewer>("MainScroll");
            InitStickyColumn(main);
            InitPageWidth(main);
            InitCards();
            InitPair();
            InitSubscriptions();
            main.PreviewMouseWheel += (x, e) =>
            {
                // Kleine Listen innerhalb der Seite (z. B. Filterauswahl) behalten ihr eigenes Scrollen
                var element = e.OriginalSource as DependencyObject;
                while (element != null && element != main)
                {
                    var inner = element as ScrollViewer;
                    if (inner != null && (e.Delta > 0 ? inner.VerticalOffset > 0 : inner.VerticalOffset < inner.ScrollableHeight))
                    {
                        return;
                    }

                    element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
                }

                main.ScrollToVerticalOffset(main.VerticalOffset - e.Delta);
                e.Handled = true;
            };
            PassWheel("DetailAchScroll");
            PassWheel("DetailTextScroll");
            var details = Find<ScrollViewer>("DetailScroll");
            details.SizeChanged += (x, e) => FitDetails();
            ((FrameworkElement)details.Content).SizeChanged += (x, e) => FitDetails();
            Find<Grid>("DetailColumns").SizeChanged += (x, e) => ArrangeDetailColumns();
            Find<Button>("HltbOpenButton").Click += (x, e) => Run(() => OpenUrl(hltbUrl));
            Find<Button>("AchCloseButton").Click += (x, e) => CloseDetails();
            Find<Border>("AchShade").MouseLeftButtonUp += (x, e) => CloseDetails();

            // Klicks auf die Cover-Karten
            view.AddHandler(Button.ClickEvent, new RoutedEventHandler((s, e) =>
            {
                var button = e.OriginalSource as Button;
                if (button != null && button.Tag is Guid)
                {
                    var id = (Guid)button.Tag;
                    if (button.Name == "CoverStar")
                    {
                        e.Handled = true;
                        Run(() => ToggleFavorite(id));
                    }
                    else if (button.Name == "CoverPlay")
                    {
                        e.Handled = true;
                        Run(() => StartOrInstall(id));
                    }
                    else
                    {
                        Run(() => ShowDetails(id));
                    }
                }
            }));

            Find<Button>("DaysButton").Click += (s, e) => Run(() => { byMonth = false; ShowChart(); });
            Find<Button>("MonthsButton").Click += (s, e) => Run(() => { byMonth = true; ShowChart(); });

            description = new DescriptionView(Find<StackPanel>("DetailDescription"), api, gate);
            banner = new DetailBanner(Find<Grid>("DetailBanner"), Find<ScrollViewer>("DetailScroll"), Find<Grid>("DetailArea"));
            extras = new DetailExtras(api, Find<Image>("DetailLogo"), Find<TextBlock>("DetailTitle"), Find<WrapPanel>("DetailChips"),
                Find<Border>("DetailShots"), Find<TextBlock>("DetailShotCount"), Find<StackPanel>("DetailShotList"), Find<Grid>("ShotOverlay"), gate,
                Find<FrameworkElement>("DetailShotTabs"), Find<Button>("ShotStoreTab"), Find<Button>("ShotOwnTab"), Find<ScrollViewer>("DetailShotScroll"), settings);
            Find<Button>("BackButton").Click += (x, e) => CloseDetails();
            Find<Border>("OverlayShade").MouseLeftButtonUp += (x, e) => CloseDetails();
            view.PreviewKeyDown += (x, e) =>
            {
                if (extras.HandleKey(e.Key))
                {
                    e.Handled = true;
                    return;
                }

                if (HandleWeekKey(e.Key))
                {
                    e.Handled = true;
                    return;
                }

                if (e.Key != Key.Escape)
                {
                    return;
                }

                if (textMenu != null && textMenu.IsOpen)
                {
                    CloseTextMenu();
                    e.Handled = true;
                    return;
                }

                // Zuerst die Details, danach die Statistik darunter
                if (Find<FrameworkElement>("Overlay").Visibility == Visibility.Visible ||
                    Find<FrameworkElement>("AchOverlay").Visibility == Visibility.Visible)
                {
                    CloseDetails();
                    e.Handled = true;
                }
                else if (BannerOpen)
                {
                    CloseBanner();
                    e.Handled = true;
                }
                else if (WeekOpen)
                {
                    CloseWeek();
                    e.Handled = true;
                }
                else if (StatsOpen)
                {
                    CloseStats();
                    e.Handled = true;
                }
                else if (CancelSearch())
                {
                    e.Handled = true;
                }
            };
            Find<Button>("DetailTextMenu").Click += (x, e) => Run(OpenTextMenu);
            Find<Button>("DetailPlayButton").Click += (x, e) => Run(() => StartOrInstall(detailId));
            Find<Button>("DetailLibraryButton").Click += (x, e) => Run(() => OpenInLibrary(detailId));

            Find<Button>("TabsViewButton").Click += (x, e) => Run(() => SetRowView(true));
            Find<Button>("ListViewButton").Click += (x, e) => Run(() => SetRowView(false));
            Find<Button>("ConfigButton").Click += (x, e) => Run(() =>
            {
                // Blockiert, bis das Einstellungsfenster wieder geschlossen ist
                openSettings();
                ApplySettings();
            });
            Find<Button>("UpdateButton").Click += (x, e) => Run(() =>
            {
                // Die Einstellungen starten dann direkt im Tab Info
                HomeSettings.OpenInfoTab = true;
                try
                {
                    openSettings();
                }
                finally
                {
                    HomeSettings.OpenInfoTab = false;
                }

                ApplySettings();
            });
            CheckUpdateButton();
            ApplyTheme();
            fog = new FogLayer(Find<Canvas>("FogLayer"), api, () =>
                Find<FrameworkElement>("Overlay").Visibility == Visibility.Visible ||
                Find<FrameworkElement>("AchOverlay").Visibility == Visibility.Visible || StatsOpen || WeekOpen || BannerOpen || playing);
            ApplyFog();
            InitEditMode();
            InitSuggest();
            InitStats();
            InitWeek();
            InitBanner();
            InitStores();
            InitGameEdit();
            InitSearch();

            slideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Max(2, settings.Options.SlideSeconds)) };
            slideTimer.Tick += (x, e) =>
            {
                // Pause, solange die Maus auf dem Banner ist, ein Overlay offen ist oder niemand Home sieht
                if (!OutOfSight() && !playing && !editing && !Searching && IsSectionVisible("Banner") && !Find<FrameworkElement>("Hero").IsMouseOver &&
                    Find<FrameworkElement>("Overlay").Visibility != Visibility.Visible &&
                    Find<FrameworkElement>("AchOverlay").Visibility != Visibility.Visible && !StatsOpen && !WeekOpen && !BannerOpen)
                {
                    Run(() => MoveSlide(1));
                }
            };

            // Abgerundete Ecken auch waehrend der Animation
            var area = Find<Grid>("SlideArea");
            area.SizeChanged += (x, e) => area.Clip = new RectangleGeometry(new Rect(e.NewSize), 10, 10);

            RoundCorners("DetailArea");
            RoundCorners("AchArea");

            detailResizer = MakeMovable("Overlay", "DetailArea", 440, 400,
                () => settings.Options.RememberOverlays ? settings.Options.DetailRect : null, rect => settings.Options.DetailRect = rect);
            achResizer = MakeMovable("AchOverlay", "AchArea", 360, 300,
                () => settings.Options.RememberOverlays ? settings.Options.AchievementRect : null, rect => settings.Options.AchievementRect = rect);

            ApplyLayout();

            Find<Button>("FreeToggle").Click += (x, e) => Run(() =>
            {
                settings.Options.FreeCollapsed = !settings.Options.FreeCollapsed;
                settings.EndEdit(); // speichert den Zustand
                ShowFreeState();
            });
            ShowFreeState();

            Find<Button>("GpToggle").Click += (x, e) => Run(() =>
            {
                settings.Options.GamePassCollapsed = !settings.Options.GamePassCollapsed;
                settings.EndEdit();
                ShowGamePassState();
                LoadSubscriptions(false); // zugeklappt wird nichts abgerufen
            });
            ShowGamePassState();
            InitRecomps();
            InitUpcoming();

            freeTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
            freeTimer.Tick += (x, e) =>
            {
                if (asleep)
                {
                    newsDue = true; // holt Wake nach
                    return;
                }

                LoadFreeGames();
                LoadSubscriptions(false);
                LoadRecomps(false);
                LoadUpcoming(false);
            };
            Find<Button>("FreeRefreshButton").Click += (x, e) => LoadFreeGames(true);
            Find<Button>("SourceButton").Click += (x, e) => Run(() => OpenUrl("https://www.gamerpower.com/"));

            // Klicks auf ein kostenloses Spiel
            view.AddHandler(Button.ClickEvent, new RoutedEventHandler((x, e) =>
            {
                var button = e.OriginalSource as Button;
                if (button != null && button.Tag is string)
                {
                    var url = (string)button.Tag;
                    Run(() => OpenUrl(url));
                }
            }));

            view.Loaded += (s, e) =>
            {
                Run(Wake); // falls die Ansicht im Ruhemodus ausgehaengt wurde
                Run(Refresh);
                LoadFreeGames();
                LoadSubscriptions(false);
                LoadRecomps(false);
                LoadUpcoming(false);
                freeTimer.Start();
                slideTimer.Interval = TimeSpan.FromSeconds(Math.Max(2, settings.Options.SlideSeconds));
                slideTimer.Start();
                fog.Start();
                StartLiveUpdate();
                Run(StartRest);
            };
            view.Unloaded += (s, e) =>
            {
                freeTimer.Stop();
                slideTimer.Stop();
                fog.Stop();
                StopLiveUpdate();
                StopRest();
            };
            return view;
        }

        private static readonly Dictionary<string, string> LightColors = new Dictionary<string, string>
        {
            { "PhPageBg", "#FFFFFF" },
            { "PhCardBg", "#FFFFFF" },
            { "PhOverlayBg", "#FFFFFF" },
            { "PhCardBorder", "#E3E6EA" },
            { "PhText", "#1B1B1B" },
            { "PhMuted", "#666666" },
            { "PhAccent", "#005FB8" },
            { "PhAccent2", "#3D7DB5" },
            { "PhButtonBg", "#EEF0F3" },
            { "PhTrack", "#DDE0E4" },
            { "PhIconBg", "#DCE9F8" },
            { "PhPercent", "#A0521D" }
        };

        private static readonly Dictionary<string, string> DarkColors = new Dictionary<string, string>
        {
            { "PhPageBg", "#1F1F1F" },
            { "PhCardBg", "#2B2B2B" },
            { "PhOverlayBg", "#2B2B2B" },
            { "PhCardBorder", "#3D3D3D" },
            { "PhText", "#F2F2F2" },
            { "PhMuted", "#B0B0B0" },
            { "PhAccent", "#60CDFF" },
            { "PhAccent2", "#8ABBE6" },
            { "PhButtonBg", "#3A3A3A" },
            { "PhTrack", "#484848" },
            { "PhIconBg", "#243B52" },
            { "PhPercent", "#E5A26B" }
        };

        private void ApplyTheme()
        {
            if (settings.Options.OwnBackground && ApplyOwnBackground())
            {
                return;
            }

            if (settings.Options.UseThemeBackground)
            {
                ApplyPlayniteTheme();
                ShowThemeAnimation("SkyLayer", true);
                ShowThemeAnimation("DetailSky", settings.Options.ThemeOverlays);
                ShowThemeAnimation("AchSky", settings.Options.ThemeOverlays);
                ShowThemeAnimation("StatsSky", settings.Options.ThemeOverlays);
                ShowThemeAnimation("WeekSky", settings.Options.ThemeOverlays);
                ShowThemeAnimation("BannerSky", settings.Options.ThemeOverlays);
                return;
            }

            ShowThemeAnimation("SkyLayer", false);
            ShowThemeAnimation("DetailSky", false);
            ShowThemeAnimation("AchSky", false);
            ShowThemeAnimation("StatsSky", false);
            ShowThemeAnimation("WeekSky", false);
            ShowThemeAnimation("BannerSky", false);

            foreach (var entry in settings.Options.DarkMode ? DarkColors : LightColors)
            {
                view.Resources[entry.Key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(entry.Value));
            }
        }

        // Eigener Hintergrund nur fuer Playnite Home, unabhaengig vom Playnite-Theme
        private bool ApplyOwnBackground()
        {
            try
            {
                var options = settings.Options;
                HomeBackground.Show(Find<Control>("SkyLayer"), options, true);
                HomeBackground.Show(Find<Control>("DetailSky"), options, options.ThemeOverlays);
                HomeBackground.Show(Find<Control>("AchSky"), options, options.ThemeOverlays);
                HomeBackground.Show(Find<Control>("StatsSky"), options, options.ThemeOverlays);
                HomeBackground.Show(Find<Control>("WeekSky"), options, options.ThemeOverlays);
                HomeBackground.Show(Find<Control>("BannerSky"), options, options.ThemeOverlays);
                foreach (var entry in HomeBackground.Colors(options))
                {
                    view.Resources[entry.Key] = new SolidColorBrush(entry.Value);
                }

                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Eigener Hintergrund nicht verfuegbar");
                return false;
            }
        }

        // Themes wie Crossbar zeichnen ihren animierten Hintergrund ueber eine eigene Vorlage
        private void ShowThemeAnimation(string layerName, bool enabled)
        {
            var sky = Find<Control>(layerName);
            if (enabled && Application.Current.TryFindResource("LocalCrossbarSkyTemplate") is ControlTemplate)
            {
                sky.SetResourceReference(Control.TemplateProperty, "LocalCrossbarSkyTemplate");
                sky.Visibility = Visibility.Visible;
            }
            else
            {
                sky.ClearValue(Control.TemplateProperty);
                sky.Visibility = Visibility.Collapsed;
            }
        }

        private void RoundCorners(string name)
        {
            var area = Find<Grid>(name);
            area.SizeChanged += (x, e) => area.Clip = new RectangleGeometry(new Rect(e.NewSize), 11, 11);
        }

        // Die Box um area wird verschiebbar, die Griffe liegen in area selbst
        private PanelResizer MakeMovable(string overlay, string areaName, double minWidth, double minHeight,
            Func<PanelRect> load, Action<PanelRect> save)
        {
            var area = Find<Grid>(areaName);
            var box = (FrameworkElement)area.Parent;
            var margin = box.Margin;
            var horizontal = box.HorizontalAlignment;
            var vertical = box.VerticalAlignment;
            var maxWidth = box.MaxWidth;
            var maxHeight = box.MaxHeight;

            var resizer = new PanelResizer(Find<Grid>(overlay), box, minWidth, minHeight, load,
                rect =>
                {
                    if (settings.Options.RememberOverlays)
                    {
                        save(rect);
                        settings.EndEdit();
                    }
                },
                () =>
                {
                    box.ClearValue(FrameworkElement.WidthProperty);
                    box.ClearValue(FrameworkElement.HeightProperty);
                    box.Margin = margin;
                    box.HorizontalAlignment = horizontal;
                    box.VerticalAlignment = vertical;
                    box.MaxWidth = maxWidth;
                    box.MaxHeight = maxHeight;
                });
            resizer.AddMoveHandle(area, 40, new Thickness(16, 4, 80, 0));
            resizer.AddResizeHandles(area, 8);
            return resizer;
        }

        // Hintergrund und Farben des aktiven Playnite-Themes
        private void ApplyPlayniteTheme()
        {
            var text = ThemeColor("TextBrush", Colors.White);
            var light = text.R + text.G + text.B > 382;
            var popup = ThemeBrush("PopupBackgroundBrush",
                new SolidColorBrush(light ? Color.FromRgb(43, 43, 43) : Colors.White));

            // Durchsichtig, damit der Fensterhintergrund des Themes sichtbar ist
            view.Resources["PhPageBg"] = Brushes.Transparent;
            view.Resources["PhText"] = new SolidColorBrush(text);
            view.Resources["PhMuted"] = ThemeBrush("TextBrushDarker", Tint(text, 170));
            view.Resources["PhAccent"] = ThemeBrush("GlyphBrush", new SolidColorBrush(text));
            view.Resources["PhAccent2"] = Tint(ThemeColor("GlyphBrush", text), 160);
            view.Resources["PhPercent"] = ThemeBrush("GlyphBrush", new SolidColorBrush(text));
            view.Resources["PhCardBg"] = Tint(text, 18);
            view.Resources["PhCardBorder"] = Tint(text, 40);
            view.Resources["PhButtonBg"] = Tint(text, 35);
            view.Resources["PhTrack"] = Tint(text, 55);
            view.Resources["PhIconBg"] = Tint(text, 30);
            // Ohne eigene Animation bekommt das Overlay den Fensterhintergrund des Themes
            view.Resources["PhOverlayBg"] = settings.Options.ThemeOverlays
                ? ThemeBrush("WindowBackgourndBrush", popup)
                : popup;
        }

        private static Brush ThemeBrush(string key, Brush fallback)
        {
            return Application.Current.TryFindResource(key) as Brush ?? fallback;
        }

        private static Color ThemeColor(string key, Color fallback)
        {
            var brush = Application.Current.TryFindResource(key) as SolidColorBrush;
            return brush == null ? fallback : brush.Color;
        }

        private static SolidColorBrush Tint(Color color, byte alpha)
        {
            return new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
        }

        private void ApplyFog()
        {
            var options = settings.Options;
            fog.Apply(options.GameFog, options.FogInstalledOnly, options.FogStrength, options.FogCount, options.FogDuration);
        }

        private void ApplySettings()
        {
            ApplyTheme();
            ApplyFog();
            ApplyLayout();
            Refresh();
            LoadFreeGames();
            LoadSubscriptions(false);
            LoadRecomps(false);
            LoadUpcoming(false);
            slideTimer.Interval = TimeSpan.FromSeconds(Math.Max(2, settings.Options.SlideSeconds));
        }

        // Bereiche nach den Einstellungen ein-/ausblenden und sortieren
        private void ApplyLayout()
        {
            var left = Find<StackPanel>("LeftColumn");
            var right = Find<StackPanel>("RightColumn");
            var status = Find<TextBlock>("AchievementStatus");
            Arrange(left, settings.Options.MainSections);
            Arrange(right, settings.Options.SideSections);
            right.Children.Add(status);

            var showSide = settings.Options.SideSections.Any(x => x.Visible);
            Find<ColumnDefinition>("SideColumn").Width = new GridLength(showSide ? 320 : 0);
            left.Margin = new Thickness(0, 0, showSide ? 44 : 0, 0);
            right.Visibility = showSide ? Visibility.Visible : Visibility.Collapsed;
            Find<FrameworkElement>("SearchPanel").Margin = left.Margin;
            ApplyPageWidth();
            ApplyCardState();
        }

        private void Arrange(Panel column, IEnumerable<SectionOption> sections)
        {
            column.Children.Clear();
            var main = column.Name == "LeftColumn";
            if (main)
            {
                ClearPairs();
            }

            var beside = main ? PairKeys(sections) : new List<string[]>();
            foreach (var section in sections)
            {
                var element = Find<FrameworkElement>("Sec_" + section.Key);
                element.Visibility = section.Visible ? Visibility.Visible : Visibility.Collapsed;
                var place = beside.FindIndex(x => x.Contains(section.Key));
                if (place >= 0)
                {
                    AddToPair(column, pairs[place], element);
                }
                else
                {
                    column.Children.Add(element);
                }
            }
        }

        private bool IsSectionVisible(string key)
        {
            return settings.Options.MainSections.Concat(settings.Options.SideSections)
                .Any(x => x.Key == key && x.Visible);
        }

        private void ShowFreeState()
        {
            var collapsed = settings.Options.FreeCollapsed;
            var visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            Find<FrameworkElement>("FreeCard").Visibility = visibility;
            Find<FrameworkElement>("FreeRefreshButton").Visibility = visibility;
            var arrow = Find<System.Windows.Shapes.Path>("FreeArrow");
            ((RotateTransform)arrow.RenderTransform).Angle = collapsed ? -90 : 0;
        }

        private void ShowGamePassState()
        {
            var collapsed = settings.Options.GamePassCollapsed;
            var visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            Find<FrameworkElement>("GpCard").Visibility = visibility;
            Find<FrameworkElement>("GpRefreshButton").Visibility = visibility;
            var arrow = Find<System.Windows.Shapes.Path>("GpArrow");
            ((RotateTransform)arrow.RenderTransform).Angle = collapsed ? -90 : 0;
        }

        private void ShowFreeGames(List<SubscriptionGame> games)
        {
            Find<ItemsControl>("FreeList").ItemsSource = games.Take(12).Select(g =>
            {
                var card = new GiveawayCard
                {
                    Title = g.Title,
                    Shop = g.Level,
                    Until = GiveawayService.Until(g.Until),
                    Url = g.Url
                };
                RemoteImages.Show(card, g.Image);
                return card;
            }).ToList();
        }

        private async void LoadFreeGames(bool force = false)
        {
            if (freeLoading || !IsSectionVisible("Free"))
            {
                return;
            }

            freeLoading = true;
            var status = Find<TextBlock>("FreeStatus");
            status.Text = Loc.T("LOCPH_Loading");
            try
            {
                // Bis die neue Liste da ist, steht schon die vom letzten Mal da
                var stored = Find<ItemsControl>("FreeList").ItemsSource == null ? SharedLists.Stored("free") : null;
                if (stored != null)
                {
                    ShowFreeGames(stored.Games);
                }

                var result = await GiveawayService.LoadAsync(force);
                Log.Info("Kostenlose Spiele geladen: " + result.Games.Count + ", Stand " + result.AsOf);
                ShowFreeGames(result.Games);
                status.Text = (result.Games.Count == 0 ? Loc.T("LOCPH_NoOffers") : "") + AsOf(result.AsOf);
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Playnite Home: kostenlose Spiele nicht abrufbar");
                status.Text = Loc.F("LOCPH_Failed", ex.Message);
            }
            finally
            {
                freeLoading = false;
            }
        }

        private static void OpenUrl(string url)
        {
            Uri uri;
            if (Uri.TryCreate(url, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps)
            {
                System.Diagnostics.Process.Start(uri.AbsoluteUri);
            }
        }

        private void Run(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Playnite Home");
                api.Dialogs.ShowErrorMessage(ex.Message, "Playnite Home");
            }
        }

        private Guid detailId;
        private DescriptionView description;
        private DetailBanner banner;
        private DetailExtras extras;

        private void ShowDetailInfo(Game game)
        {
            Find<TextBlock>("DetailInfo").Text =
                SourceName(game) + "   ·   " +
                Loc.F("LOCPH_Played", FormatTime(game.Playtime)) +
                (game.LastActivity != null ? "   ·   " + Loc.F("LOCPH_LastPlayed", Loc.Date(game.LastActivity.Value)) : "");
            ShowGameEdit(game);
        }

        private void ShowDetails(Guid id)
        {
            var game = api.Database.Games.Get(id);
            if (game == null)
            {
                return;
            }

            detailId = id;
            Find<TextBlock>("DetailTitle").Text = game.Name;
            ShowDetailInfo(game);
            description.MaxMediaWidth = settings.Options.DescriptionMediaWidth;
            description.SetLook(settings.Options.DescriptionFontStep, settings.Options.DescriptionAlign);
            description.Show(game, settings.Options.DescriptionAnimations);
            extras.Show(game, settings.Options);
            banner.Show(settings.Options.DetailBanner ? LoadImage(game.BackgroundImage, 720) : null);
            ShowDetailHltb(game);
            ShowDetailAchievements(id);
            Find<Button>("DetailPlayButton").Content = game.IsInstalled ? Loc.T("LOCPH_Play") : Loc.T("LOCPH_Install");

            var cover = LoadImage(game.CoverImage, 450);
            Find<Border>("DetailCover").Background = cover == null
                ? (Brush)Brushes.LightGray
                : new ImageBrush(cover) { Stretch = Stretch.Fill };

            Find<ScrollViewer>("DetailScroll").ScrollToTop();
            Find<ScrollViewer>("DetailTextScroll").ScrollToTop();
            Find<FrameworkElement>("Overlay").Visibility = Visibility.Visible;
            detailResizer.Apply();
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Run(FitDetails)));
            Find<Button>("BackButton").Focus();
        }

        private void CloseDetails()
        {
            CloseTextMenu();
            CloseStoreMenu();
            description.Clear();
            extras.Clear();
            banner.Stop();
            Find<FrameworkElement>("Overlay").Visibility = Visibility.Collapsed;
            Find<FrameworkElement>("AchOverlay").Visibility = Visibility.Collapsed;
            if (WeekOpen)
            {
                Find<Button>("WeekCloseButton").Focus();
            }
            else if (StatsOpen)
            {
                Find<Button>("StatsCloseButton").Focus();
            }
            else if (Searching)
            {
                Find<TextBox>("SearchText").Focus();
            }
        }

        private void ShowAchievements(Guid id)
        {
            var game = api.Database.Games.Get(id);
            if (game == null || unlocks == null)
            {
                return;
            }

            var list = unlocks.Where(u => u.GameId == id).ToList();
            Find<TextBlock>("AchTitle").Text = game.Name;
            Find<TextBlock>("AchSummary").Text = Loc.F("LOCPH_AchSummary", list.Count(u => u.Unlocked), list.Count);
            Find<ItemsControl>("AchList").ItemsSource = list
                .OrderByDescending(u => u.Unlocked).ThenByDescending(u => u.Time)
                .Select(u => ToCard(u)).ToList();

            Find<ScrollViewer>("AchScroll").ScrollToTop();
            Find<FrameworkElement>("AchOverlay").Visibility = Visibility.Visible;
            achResizer.Apply();
            Find<Button>("AchCloseButton").Focus();
        }

        private void OpenInLibrary(Guid id)
        {
            CloseStats();
            CloseWeek();
            api.MainView.SwitchToLibraryView();
            closeHost();
            // Die Detailansicht zeigt das ausgewaehlte Spiel immer an
            api.MainView.ActiveDesktopView = DesktopView.Details;
            Application.Current.Dispatcher.BeginInvoke(
                DispatcherPriority.ApplicationIdle,
                new Action(() => Run(() => api.MainView.SelectGame(id))));
        }

        private void PlayOrInstall()
        {
            StartOrInstall(slides[index].Game.Id);
        }

        private void StartOrInstall(Guid id)
        {
            var game = api.Database.Games.Get(id);
            if (game == null)
            {
                return;
            }

            if (game.IsInstalled)
            {
                StartFromUI(game);
            }
            else
            {
                Log.Info("Installation angefragt: " + game.Name);
                api.InstallGame(id);
            }

            closeHost();
        }

        // api.StartGame gilt fuer Playnite nicht als Start aus der Oberflaeche, deshalb
        // wuerde das Fenster nach Spielende versteckt bleiben. Darum wie die Bibliothek starten.
        private void StartFromUI(Playnite.SDK.Models.Game game)
        {
            Log.Info("Spielstart: " + game.Name);
            try
            {
                var type = Type.GetType("Playnite.PlayniteApplication, Playnite", true);
                var app = type.GetProperty("Current").GetValue(null, null);
                var editor = type.GetProperty("GamesEditor").GetValue(app, null);
                var play = editor.GetType().GetMethod("PlayGame",
                    new[] { typeof(Playnite.SDK.Models.Game), typeof(bool), typeof(int) });
                play.Invoke(editor, new object[] { game, true, -1 });
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Start wie aus der Bibliothek nicht moeglich");
                api.StartGame(game.Id);
            }
        }

        private async void CheckUpdateButton()
        {
            var installed = HomeSettings.InstalledVersion();
            if (installed == null)
            {
                return;
            }

            try
            {
                var info = await System.Threading.Tasks.Task.Run(() => UpdateService.Check(installed, false));
                Find<Button>("UpdateButton").Visibility = info.Url != null ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Playnite Home: Update-Pruefung fehlgeschlagen");
            }
        }

        private void Refresh()
        {
            var games = api.Database.Games.Where(g => !g.Hidden).ToList();
            InstallDates.Sync(api.Database.Games, true); // auch ausgeblendete zaehlen
            var played = games.Where(g => g.LastActivity != null)
                              .OrderByDescending(g => g.LastActivity).ToList();
            var recent = played.Take(6).ToList(); // fuer das Banner

            LoadAchievements(games);

            slides.Clear();
            var added = games.OrderByDescending(g => g.Added).ToList();
            var unplayed = games.Where(g => g.Playtime == 0).ToList();
            var random = new Random();

            AddSlide(Loc.T("LOCPH_SlideAdded"), added.FirstOrDefault());
            AddSlide(Loc.T("LOCPH_SlideContinue"), recent.FirstOrDefault());
            if (unplayed.Count > 0)
            {
                AddSlide(Loc.T("LOCPH_SlideUnplayed"), unplayed[random.Next(unplayed.Count)]);
            }

            // Bis zur eingestellten Anzahl auffuellen: abwechselnd neue und zuletzt gespielte
            for (var i = 1; i < added.Count && slides.Count < MaxSlides; i++)
            {
                AddSlide(Loc.T("LOCPH_SlideAdded"), added[i]);
                if (i < recent.Count && slides.Count < MaxSlides)
                {
                    AddSlide(Loc.T("LOCPH_SlideContinue"), recent[i]);
                }
            }

            var arrows = slides.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            Find<Button>("PrevButton").Visibility = arrows;
            Find<Button>("NextButton").Visibility = arrows;
            Find<FrameworkElement>("Hero").Visibility = slides.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (slides.Count > 0)
            {
                Show(0);
            }

            BuildRows(games, false);

            LoadNextUp(games);
            LoadSuggestions(games);
            LoadWeek(games);
            ShowPodium(games);

            ShowTotals(games);
        }

        private void ShowTotals(List<Game> games)
        {
            var done = games.Count(IsDone);
            var running = games.Count(g => !IsDone(g) && g.Playtime > 0);
            var open = games.Count - done - running;
            var seconds = games.Aggregate(0UL, (sum, g) => sum + g.Playtime);

            Find<TextBlock>("TotalHours").Text = (seconds / 3600) + " h";
            Find<TextBlock>("TotalGames").Text = Loc.F("LOCPH_PlayedIn", games.Count(g => g.Playtime > 0));
            Find<TextBlock>("DoneCount").Text = done.ToString();
            Find<TextBlock>("RunningCount").Text = running.ToString();
            Find<TextBlock>("OpenCount").Text = open.ToString();

            Find<ColumnDefinition>("DoneColumn").Width = new GridLength(done, GridUnitType.Star);
            Find<ColumnDefinition>("RunningColumn").Width = new GridLength(running, GridUnitType.Star);
            Find<ColumnDefinition>("OpenColumn").Width = new GridLength(Math.Max(open, games.Count == 0 ? 1 : 0), GridUnitType.Star);
        }

        // keepRandom: zufaellige Reihen nicht neu wuerfeln
        private void BuildRows(List<Game> games, bool keepRandom)
        {
            var host = Find<StackPanel>("RowHost");
            var created = new List<CoverRowView>(); // rows kennt bis zum Schluss noch die Spaltenzahl
            host.Children.Clear();
            LoadStores(games);
            rowsFreed = StoreShown;

            foreach (var option in settings.Options.CoverRows.Where(r => r.Visible))
            {
                try
                {
                    var before = rows.FirstOrDefault(r => r.Key == option.Key);
                    var row = CreateRow(option, games, keepRandom ? before : null);
                    if (row == null)
                    {
                        continue;
                    }

                    // Nach dem Spielen nicht auf die erste Seite zurueckspringen
                    if (before != null && (keepRandom || option.Sort != "Random"))
                    {
                        row.StartAt = before.StartAt;
                    }

                    created.Add(row);
                    host.Children.Add(row.Root);
                    FillRow(row, row.Games);
                }
                catch (Exception ex)
                {
                    Log.Warn(ex, "Playnite Home: Reihe " + option.Key + " nicht ladbar");
                }
            }

            rows.Clear();
            rows.AddRange(created);
            ShowRows();
            TrimCovers();
            if (Searching)
            {
                UpdateSearch(true); // Spielzeiten und Einstellungen auch bei den Treffern
            }
        }

        private GameCard CreateCard(Game g)
        {
            return new GameCard
            {
                Id = g.Id,
                Name = g.Name,
                PlayedText = Loc.F("LOCPH_Played", FormatTime(g.Playtime)),
                PlayedVisibility = settings.Options.CoverPlaytime ? Visibility.Visible : Visibility.Collapsed,
                PlayText = g.IsInstalled ? Loc.T("LOCPH_Play") : Loc.T("LOCPH_Install"),
                DoneVisibility = IsDone(g) ? Visibility.Visible : Visibility.Collapsed,
                StarVisibility = settings.Options.EditGames ? Visibility.Visible : Visibility.Collapsed,
                StarOpacity = g.Favorite ? 1 : 0,
                StarFill = g.Favorite ? StarGold : Brushes.Transparent,
                StarStroke = g.Favorite ? StarGold : Brushes.White,
                StarTip = StarTip(g)
            };
        }

        // Texte sofort, die Cover werden im Hintergrund geladen
        private async void FillRow(CoverRowView row, List<Game> games, bool search = false)
        {
            try
            {
                var cards = games.Select(CreateCard).ToList();

                // Schon geladene Cover sofort zeigen, dann blinkt beim Neuaufbau nichts
                var paths = games.Select(g => g.CoverImage).ToList();
                if (rowsFreed && !search)
                {
                    row.List.ItemsSource = cards; // verdeckt, die Cover kommen erst mit dem Zurueckschalten
                    return;
                }

                SetCovers(cards, paths);
                row.List.ItemsSource = cards;
                var missing = paths.Where(p => !string.IsNullOrEmpty(p) && !coverCache.ContainsKey(p)).Distinct().ToList();
                if (missing.Count == 0 || asleep)
                {
                    return;
                }

                var loaded = await System.Threading.Tasks.Task.Run(() => missing.Select(p => new { Path = p, Image = LoadImage(p, 360) }).ToList());
                if (asleep || (rowsFreed && !search))
                {
                    return; // das Aufwachen oder Zurueckschalten laedt neu
                }

                foreach (var item in loaded)
                {
                    coverCache[item.Path] = item.Image;
                }

                SetCovers(cards, paths);
                TrimCovers(); // die Reihe kann inzwischen ersetzt sein
                row.List.ItemsSource = cards.ToList();
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Playnite Home: Cover nicht ladbar");
            }
        }

        // Nur Cover behalten, die gerade in einer Reihe oder der Suche stehen. Sonst sammeln sich
        // die frueherer Zufallsauswahlen und Suchtreffer an
        private void TrimCovers()
        {
            var used = new HashSet<string>((rowsFreed ? new List<CoverRowView>() : rows).SelectMany(r => r.Games)
                .Concat(searchGames).Concat(storeRows.SelectMany(r => r.Kept))
                .Select(g => g.CoverImage).Where(p => !string.IsNullOrEmpty(p)));
            foreach (var path in coverCache.Keys.Where(p => !used.Contains(p)).ToList())
            {
                coverCache.Remove(path);
            }
        }

        private void SetCovers(List<GameCard> cards, List<string> paths)
        {
            for (var i = 0; i < cards.Count; i++)
            {
                ImageSource image;
                if (!string.IsNullOrEmpty(paths[i]) && coverCache.TryGetValue(paths[i], out image))
                {
                    cards[i].Cover = image;
                }
            }
        }

        // Alle Reihen untereinander oder eine Reihe mit Tableiste
        private void ShowRows()
        {
            var collapsed = settings.Options.RowsCollapsed;
            var selected = rows.FirstOrDefault(r => r.Key == settings.Options.SelectedRow) ?? rows.FirstOrDefault();
            var tabs = Find<WrapPanel>("RowTabs");
            // Mit Tabs ein Feld um alles, sonst hat jede Kategorie ihr eigenes
            var frame = Find<Border>("RecentFrame");
            frame.Style = collapsed ? (Style)view.Resources["Frame"] : null;
            tabs.Children.Clear();
            tabs.Visibility = collapsed ? Visibility.Visible : Visibility.Collapsed;
            MarkView(Find<Button>("TabsViewButton"), collapsed);
            MarkView(Find<Button>("ListViewButton"), !collapsed);
            Find<Border>("ViewSwitch").Visibility = rows.Count > 1 || collapsed ? Visibility.Visible : Visibility.Collapsed;

            foreach (var row in rows)
            {
                row.Root.Visibility = !collapsed || row == selected ? Visibility.Visible : Visibility.Collapsed;
                row.SetFramed(!collapsed);
                // Mit Tabs gibt es keine Ueberschrift und damit auch nichts einzuklappen
                var folded = !collapsed && IsFieldCollapsed("row:" + row.Key);
                row.SetState(!collapsed, folded);
                if (collapsed || folded || editing)
                {
                    row.Stepper.MoveTo(null);
                }
                else
                {
                    row.ShowStepperInHeader();
                }

                if (!collapsed)
                {
                    continue;
                }

                var key = row.Key;
                var tab = new Button
                {
                    Style = (Style)view.Resources["Flat"],
                    Content = row.Title,
                    Padding = new Thickness(14, 5, 14, 6),
                    Margin = new Thickness(0, 0, 6, 4)
                };
                if (row == selected)
                {
                    tab.Background = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
                    tab.Foreground = Brushes.Black;
                    tab.FontWeight = FontWeights.SemiBold;
                }
                else
                {
                    tab.SetResourceReference(Control.BackgroundProperty, "PhButtonBg");
                    tab.SetResourceReference(Control.ForegroundProperty, "PhText");
                }

                tab.Click += (x, e) => Run(() =>
                {
                    settings.Options.SelectedRow = key;
                    settings.EndEdit();
                    ShowRows();
                });
                tabs.Children.Add(tab);
            }

            // Hinter dem letzten Tab, gilt fuer die gewaehlte Reihe
            if (collapsed && selected != null && !editing)
            {
                selected.Stepper.Root.Margin = new Thickness(0, 0, 0, 4);
                selected.Stepper.MoveTo(tabs);
            }

            ShowStoreView();
        }

        private void SetRowView(bool tabs)
        {
            if (settings.Options.RowsCollapsed == tabs && !StoreShown) { return; }

            settings.Options.StoreOpen = false; // zurueck zu den Reihen
            settings.Options.RowsCollapsed = tabs;
            settings.EndEdit(); // speichert den Zustand
            ShowRows();
        }

        // Die aktive Ansicht ist blau wie der gewaehlte Tab
        private static void MarkView(Button button, bool active)
        {
            if (active)
            {
                button.Background = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
                button.Foreground = Brushes.Black;
            }
            else
            {
                button.Background = Brushes.Transparent;
                button.SetResourceReference(Control.ForegroundProperty, "PhText");
            }
        }

        // Minimiert oder ausgeblendet, zum Beispiel waehrend ein Spiel laeuft
        private bool OutOfSight()
        {
            // Als Overlay haengt Home am Hauptfenster, dann zaehlt auch dessen Zustand
            for (var window = Window.GetWindow(view); window != null; window = window.Owner)
            {
                if (!window.IsVisible || window.WindowState == WindowState.Minimized)
                {
                    return true;
                }
            }

            return !view.IsVisible;
        }

        private void MoveSlide(int direction)
        {
            if (slides.Count < 2)
            {
                return;
            }

            var content = Find<Grid>("SlideContent");
            var old = Find<Image>("OldSlide");
            var width = content.ActualWidth;
            var height = content.ActualHeight;
            if (width < 1 || height < 1)
            {
                Show(index + direction);
                return;
            }

            // Laufende Animation beenden und das alte Bild festhalten
            var newShift = (TranslateTransform)content.RenderTransform;
            var oldShift = (TranslateTransform)old.RenderTransform;
            newShift.BeginAnimation(TranslateTransform.XProperty, null);
            content.BeginAnimation(UIElement.OpacityProperty, null);
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
            {
                context.DrawRectangle(new VisualBrush(content), null, new Rect(0, 0, width, height));
            }

            var snapshot = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
            snapshot.Render(visual);
            old.Source = snapshot;

            Show(index + direction);

            var duration = TimeSpan.FromMilliseconds(Math.Max(100, settings.Options.TransitionMs));
            var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
            old.BeginAnimation(UIElement.OpacityProperty, null);
            content.BeginAnimation(UIElement.OpacityProperty, null);
            oldShift.BeginAnimation(TranslateTransform.XProperty, null);
            if (settings.Options.Fade)
            {
                old.BeginAnimation(UIElement.OpacityProperty,
                    new DoubleAnimation(1, 0, duration) { EasingFunction = ease });
                content.BeginAnimation(UIElement.OpacityProperty,
                    new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
            }
            else
            {
                var slideOut = new DoubleAnimation(0, -direction * width, duration) { EasingFunction = ease };
                // Sonst bleibt bei skalierter Anzeige ein schmaler Streifen des alten Bildes am Rand stehen
                slideOut.Completed += (x, e) =>
                {
                    if (old.Source == snapshot)
                    {
                        old.Source = null;
                    }
                };
                oldShift.BeginAnimation(TranslateTransform.XProperty, slideOut);
                // Das alte Bild blendet beim Hinausschieben aus, damit am Rand nichts haengen bleibt
                old.BeginAnimation(UIElement.OpacityProperty,
                    new DoubleAnimation(1, 0, duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                newShift.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(direction * width, 0, duration) { EasingFunction = ease });
            }

            // Nach einem Klick wieder die volle Zeit warten
            slideTimer.Stop();
            slideTimer.Start();
        }

        private void AddSlide(string label, Game game)
        {
            if (game != null && slides.Count < MaxSlides && slides.All(s => s.Game.Id != game.Id))
            {
                slides.Add(new Slide { Label = label, Game = game });
            }
        }

        private void Show(int newIndex)
        {
            if (slides.Count == 0)
            {
                return;
            }

            index = (newIndex + slides.Count) % slides.Count;
            var game = slides[index].Game;

            Find<TextBlock>("HeroLabel").Text = slides[index].Label;
            Find<TextBlock>("HeroTitle").Text = game.Name;
            Find<TextBlock>("HeroSource").Text = SourceName(game);
            Find<TextBlock>("HeroInfo").Text =
                (game.Added != null ? Loc.F("LOCPH_AddedOn", Loc.Date(game.Added.Value)) + "   " : "") +
                Loc.F("LOCPH_Played", FormatTime(game.Playtime));
            Find<Button>("PlayButton").Content = game.IsInstalled ? Loc.T("LOCPH_Play") : Loc.T("LOCPH_Install");

            ShowHeroImage(game);

            ShowHeroProgress(game.Id);
            ShowHeroHltb(game);

            Find<TextBlock>("Dots").Text = string.Join("  ", slides.Select((s, i) => i == index ? "▬" : "●"));
        }

        private UnlockCard ToCard(Unlock u)
        {
            return new UnlockCard
            {
                Name = u.Name,
                Description = u.Description,
                Date = !u.Unlocked ? Loc.T("LOCPH_Locked") : u.Time == null ? Loc.T("LOCPH_UnlockedNoDate") : Loc.Date(u.Time.Value),
                Percent = u.Percent == null ? "" : u.Percent.Value.ToString("0.0", Loc.Culture) + " %",
                Opacity = u.Unlocked ? 1.0 : 0.5,
                Icon = LoadIcon(u.IconPath)
            };
        }

        // Erfolgsliste neben der Beschreibung: freigeschaltete zuerst
        private void ShowDetailAchievements(Guid id)
        {
            var panel = Find<FrameworkElement>("DetailAch");
            var list = !settings.Options.DetailAchievements || unlocks == null
                ? null : unlocks.Where(u => u.GameId == id).ToList();
            if (list == null || list.Count == 0)
            {
                panel.Visibility = Visibility.Collapsed;
                return;
            }

            var done = list.Count(u => u.Unlocked);
            panel.Visibility = Visibility.Visible;
            Find<TextBlock>("DetailAchCount").Text = done + " / " + list.Count;
            var bar = Find<ProgressBar>("DetailAchBar");
            bar.Maximum = list.Count;
            bar.Value = done;
            Find<ItemsControl>("DetailAchList").ItemsSource = list
                .OrderByDescending(u => u.Unlocked).ThenByDescending(u => u.Time)
                .Select(u => ToCard(u)).ToList();

            Find<ScrollViewer>("DetailAchScroll").ScrollToTop();
        }

        private void PassWheel(string name)
        {
            Find<ScrollViewer>(name).PreviewMouseWheel += (x, e) =>
            {
                var inner = (ScrollViewer)x;
                if (e.Delta > 0 ? inner.VerticalOffset <= 0 : inner.VerticalOffset >= inner.ScrollableHeight)
                {
                    var outer = Find<ScrollViewer>("DetailScroll");
                    outer.ScrollToVerticalOffset(outer.VerticalOffset - e.Delta / 3.0);
                    e.Handled = true;
                }
                else if (name == "DetailTextScroll")
                {
                    // Die Beschreibung ist lang: 120 Pixel je Raste wie auf der Hauptseite
                    inner.ScrollToVerticalOffset(inner.VerticalOffset - e.Delta);
                    e.Handled = true;
                }
            };
        }

        // Die Beschreibung fuellt den Platz bis unten und scrollt fuer sich
        private void FitDetails()
        {
            var details = Find<ScrollViewer>("DetailScroll");
            var content = (FrameworkElement)details.Content;
            var columns = Find<Grid>("DetailColumns");
            var text = Find<ScrollViewer>("DetailTextScroll");
            if (!columns.IsDescendantOf(content) || details.ViewportHeight <= 0) { return; }

            // Schmal stehen die Erfolge darunter, dann scrollt alles gemeinsam
            var height = double.PositiveInfinity;
            if (columns.ActualWidth >= 500)
            {
                // 16 = unterer Innenabstand und Rand des Feldes
                var top = text.TranslatePoint(new Point(), content).Y;
                height = Math.Round(Math.Max(200, details.ViewportHeight - top - 16));
            }

            if (text.MaxHeight != height) { text.MaxHeight = height; }

            // Die Erfolge reichen ebenfalls bis unten
            var list = Find<ScrollViewer>("DetailAchScroll");
            var rows = 200.0;
            if (columns.ActualWidth >= 500 && list.IsDescendantOf(content) && Find<Border>("DetailAch").IsVisible)
            {
                var top = list.TranslatePoint(new Point(), content).Y;
                rows = Math.Round(Math.Max(120, details.ViewportHeight - top - 16));
            }

            if (list.MaxHeight != rows) { list.MaxHeight = rows; }
        }

        // Ist das Overlay schmal, steht die Liste unter der Beschreibung statt daneben
        private void ArrangeDetailColumns()
        {
            var narrow = Find<Grid>("DetailColumns").ActualWidth < 500;
            var panel = Find<StackPanel>("DetailSide");
            Grid.SetRow(panel, narrow ? 1 : 0);
            Grid.SetColumn(panel, narrow ? 0 : 1);
            panel.Margin = narrow ? new Thickness(0, 18, 0, 0) : new Thickness(18, 0, 0, 0);
        }

        private void LoadAchievements(List<Game> games)
        {
            var status = Find<TextBlock>("AchievementStatus");
            status.Visibility = Visibility.Collapsed;
            try
            {
                unlocks = AchievementStore.Load(api);
                if (unlocks == null)
                {
                    status.Text = Loc.T("LOCPH_NoAchData");
                }
            }
            catch (Exception ex)
            {
                unlocks = null;
                Log.Error(ex, "Playnite Home: Erfolge nicht lesbar");
                status.Text = Loc.F("LOCPH_AchError", ex.Message);
            }

            var cards = unlocks == null ? Visibility.Collapsed : Visibility.Visible;
            Find<FrameworkElement>("ChartCard").Visibility = cards;
            Find<FrameworkElement>("UnlockCardBox").Visibility = cards;
            if (unlocks == null)
            {
                status.Visibility = Visibility.Visible;
                return;
            }

            var names = games.ToDictionary(g => g.Id, g => g.Name);
            unlocks = unlocks.Where(u => names.ContainsKey(u.GameId)).ToList();
            Find<ItemsControl>("UnlockList").ItemsSource = unlocks
                .Where(u => u.Unlocked && u.Time != null)
                .OrderByDescending(u => u.Time)
                .Take(Math.Max(1, Math.Min(20, settings.Options.UnlockCount)))
                .Select(u => new UnlockCard
                {
                    Id = u.GameId,
                    Name = u.Name,
                    Game = names[u.GameId],
                    Date = Loc.Date(u.Time.Value),
                    Percent = u.Percent == null ? "" : u.Percent.Value.ToString("0.0", Loc.Culture) + " %",
                    Icon = LoadIcon(u.IconPath)
                }).ToList();
            ShowChart();
        }

        private void ShowHeroProgress(Guid gameId)
        {
            var list = unlocks == null ? null : unlocks.Where(u => u.GameId == gameId).ToList();
            var panel = Find<FrameworkElement>("HeroProgress");
            if (list == null || list.Count == 0)
            {
                panel.Visibility = Visibility.Collapsed;
                return;
            }

            panel.Visibility = Visibility.Visible;
            var done = list.Count(u => u.Unlocked);
            var bar = Find<ProgressBar>("HeroBar");
            bar.Maximum = list.Count;
            bar.Value = done;
            Find<TextBlock>("HeroProgressText").Text = Loc.F("LOCPH_HeroProgress", done, list.Count);
        }

        private void ShowChart()
        {
            if (unlocks == null)
            {
                return;
            }

            var today = DateTime.Today;
            var first = byMonth ? new DateTime(today.Year, today.Month, 1).AddMonths(-11) : today.AddDays(-29);
            var counts = new int[byMonth ? 12 : 30];
            foreach (var u in unlocks.Where(u => u.Unlocked && u.Time != null))
            {
                var t = u.Time.Value;
                var i = byMonth
                    ? (t.Year - first.Year) * 12 + t.Month - first.Month
                    : (t.Date - first).Days;
                if (i >= 0 && i < counts.Length)
                {
                    counts[i]++;
                }
            }

            var chart = Find<System.Windows.Controls.Primitives.UniformGrid>("Chart");
            chart.Columns = counts.Length;
            chart.Children.Clear();
            // Monatskuerzel nur in der Monatsansicht, 30 Tage waeren zu eng
            var labels = Find<System.Windows.Controls.Primitives.UniformGrid>("ChartLabels");
            labels.Children.Clear();
            labels.Columns = counts.Length;
            labels.Visibility = byMonth ? Visibility.Visible : Visibility.Collapsed;
            var max = Math.Max(1, counts.Max());
            for (var i = 0; i < counts.Length; i++)
            {
                var start = byMonth ? first.AddMonths(i) : first.AddDays(i);
                var barElement = new Border
                {
                    Height = counts[i] == 0 ? 3 : 8 + 82.0 * counts[i] / max,
                    Margin = new Thickness(1.5, 0, 1.5, 0),
                    CornerRadius = new CornerRadius(2),
                    VerticalAlignment = VerticalAlignment.Bottom,
                    ToolTip = (byMonth ? start.ToString("MMMM yyyy", Loc.Culture) : Loc.Date(start)) + ": " + counts[i]
                };
                barElement.SetResourceReference(Border.BackgroundProperty, counts[i] == 0 ? "PhTrack" : "PhAccent");
                chart.Children.Add(barElement);

                if (byMonth)
                {
                    var name = start.ToString("MMM", Loc.Culture).TrimEnd('.');
                    var label = new TextBlock
                    {
                        Text = name.Length > 3 ? name.Substring(0, 3) : name,
                        FontSize = 10.5,
                        TextAlignment = TextAlignment.Center,
                        ToolTip = barElement.ToolTip
                    };
                    label.SetResourceReference(TextBlock.ForegroundProperty, "PhMuted");
                    labels.Children.Add(label);
                }
            }

            Find<TextBlock>("ChartSummary").Text = Loc.F(byMonth ? "LOCPH_Chart12" : "LOCPH_Chart30", counts.Sum());
        }

        private ImageSource LoadIcon(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            try
            {
                if (!Path.IsPathRooted(path))
                {
                    path = Path.Combine(AchievementStore.DataFolder(api), path);
                }

                if (!File.Exists(path))
                {
                    return null;
                }

                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = 80;
                image.UriSource = new Uri(path);
                image.EndInit();
                image.Freeze();
                ImageSourceInfo.Remember(image, () => LoadIcon(path));
                return image;
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Symbol nicht lesbar: " + path);
                return null;
            }
        }

        private ImageSource LoadImage(string databasePath, int decodeHeight)
        {
            if (string.IsNullOrEmpty(databasePath))
            {
                return null;
            }

            try
            {
                var path = api.Database.GetFullFilePath(databasePath);
                if (!File.Exists(path))
                {
                    return null;
                }

                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelHeight = decodeHeight;
                image.UriSource = new Uri(path);
                image.EndInit();
                image.Freeze();
                ImageSourceInfo.Remember(image, () => LoadImage(databasePath, decodeHeight));
                return image;
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Bild nicht lesbar: " + databasePath);
                return null;
            }
        }

        private void ShowHeroHltb(Game game)
        {
            var entry = HltbStore.Get(HltbStore.Folder(api), game.Id);
            var panel = Find<FrameworkElement>("HeroHltb");
            if (entry == null || entry.Main <= 0)
            {
                panel.Visibility = Visibility.Collapsed;
                return;
            }

            var played = (double)game.Playtime;
            panel.Visibility = Visibility.Visible;
            Find<ProgressBar>("HeroHltbBar").Value = Math.Min(100, played * 100 / entry.Main);
            Find<TextBlock>("HeroHltbText").Text = played >= entry.Main
                ? Loc.F("LOCPH_HltbHeroDone", Hours(entry.Main))
                : Loc.F("LOCPH_HltbHero", Hours(entry.Main), Hours(entry.Main - played));
        }

        private void ShowDetailHltb(Game game)
        {
            var entry = HltbStore.Get(HltbStore.Folder(api), game.Id);
            var panel = Find<FrameworkElement>("DetailHltb");
            panel.Visibility = entry == null ? Visibility.Collapsed : Visibility.Visible;
            if (entry == null)
            {
                return;
            }

            hltbUrl = entry.Url;
            Find<Button>("HltbOpenButton").Visibility = string.IsNullOrEmpty(hltbUrl) ? Visibility.Collapsed : Visibility.Visible;
            ShowHltbTile(1, entry.Main, game.Playtime);
            ShowHltbTile(2, entry.Extra, game.Playtime);
            ShowHltbTile(3, entry.Full, game.Playtime);
        }

        private void ShowHltbTile(int number, long seconds, ulong playtime)
        {
            var percent = seconds > 0 ? (double)playtime * 100 / seconds : 0;
            Find<TextBlock>("HltbHours" + number).Text = seconds > 0 ? Loc.F("LOCPH_HltbHours", Hours(seconds)) : "–";
            Find<ProgressBar>("HltbBar" + number).Value = Math.Min(100, percent);
            Find<TextBlock>("HltbText" + number).Text = seconds <= 0 ? " "
                : percent >= 100 ? Loc.T("LOCPH_HltbReached")
                : Loc.F("LOCPH_HltbPercent", Math.Floor(percent));
        }

        private static string Hours(double seconds)
        {
            return (seconds / 3600).ToString("0.#", Loc.Culture);
        }

        // Ungespielte Spiele, installierte zuerst, dann die kuerzeste Hauptstory
        private async void LoadNextUp(List<Game> games)
        {
            if (!IsSectionVisible("Suggest"))
            {
                return;
            }

            var request = ++nextRequest;
            var installedOnly = settings.Options.SuggestInstalledOnly;
            try
            {
                var folder = HltbStore.Folder(api);
                var candidates = games.Where(g => g.Playtime == 0 && !IsDone(g) && (!installedOnly || g.IsInstalled)).ToList();
                var picks = await System.Threading.Tasks.Task.Run(() => candidates
                    .Select(g => new { Game = g, Entry = HltbStore.Get(folder, g.Id) })
                    .Where(x => x.Entry != null && x.Entry.Main > 0)
                    .OrderByDescending(x => x.Game.IsInstalled)
                    .ThenBy(x => x.Entry.Main)
                    .Take(4)
                    .ToList());
                if (request != nextRequest)
                {
                    return; // inzwischen wurde neu geladen
                }

                Find<ItemsControl>("NextList").ItemsSource = picks.Select(x => new NextCard
                {
                    Id = x.Game.Id,
                    Name = x.Game.Name,
                    Note = Loc.T(x.Game.IsInstalled ? "LOCPH_NextInstalled" : "LOCPH_NextNotInstalled"),
                    Hours = Loc.F("LOCPH_HltbHours", Hours(x.Entry.Main)),
                    Cover = LoadImage(x.Game.CoverImage, 120)
                }).ToList();

                var status = Find<TextBlock>("NextStatus");
                status.Text = Loc.T("LOCPH_NextNone");
                status.Visibility = picks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Playnite Home: Als Naechstes nicht ladbar");
            }
        }

        private static bool IsDone(Game game)
        {
            var status = game.CompletionStatus;
            return status != null && status.Name != null && DoneNames.Contains(status.Name.ToLowerInvariant());
        }

        private static string FormatTime(ulong seconds)
        {
            return (seconds / 3600) + "h " + (seconds % 3600 / 60) + "m";
        }
    }
}
