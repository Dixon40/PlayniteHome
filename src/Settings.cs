using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Threading;
using Playnite.SDK;

namespace PlayniteHome
{
    // Texte aus Localization\*.xaml; Playnite laedt sie passend zu seiner Spracheinstellung
    internal static class Loc
    {
        public static string T(string key)
        {
            return ResourceProvider.GetString(key);
        }

        public static string F(string key, params object[] args)
        {
            return string.Format(Culture, T(key), args);
        }

        public static CultureInfo Culture
        {
            get
            {
                // Beim Beenden von Playnite (z. B. Neustart nach Update) koennen die Texte schon entladen sein
                try
                {
                    return new CultureInfo(T("LOCPH_Culture"));
                }
                catch (ArgumentException)
                {
                    return CultureInfo.CurrentCulture;
                }
            }
        }

        public static string Date(DateTime date)
        {
            return date.ToString(T("LOCPH_DateFormat"), CultureInfo.InvariantCulture);
        }
    }

    public class SectionOption
    {
        public string Key { get; set; }
        public bool Visible { get; set; }

        public string Title
        {
            get
            {
                return Loc.T("LOCPH_Section" + Key);
            }
        }

        // Entfernt Unbekanntes und haengt fehlende Bereiche sichtbar an
        public static ObservableCollection<SectionOption> Normalize(IEnumerable<SectionOption> saved, params string[] keys)
        {
            var result = new ObservableCollection<SectionOption>();
            foreach (var item in saved ?? Enumerable.Empty<SectionOption>())
            {
                if (keys.Contains(item.Key) && result.All(x => x.Key != item.Key))
                {
                    result.Add(new SectionOption { Key = item.Key, Visible = item.Visible });
                }
            }

            foreach (var key in keys.Where(k => result.All(x => x.Key != k)))
            {
                result.Add(new SectionOption { Key = key, Visible = true });
            }

            return result;
        }
    }

    // Gespeicherte Position und Groesse eines Overlays
    public class PanelRect
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
    }

    public class HomeOptions
    {
        public HomeOptions()
        {
            RowsCollapsed = true; // nur eine Cover-Reihe mit Tabs
            CoverHover = 2; // anheben
            StartWithHome = true;
            SlideSeconds = 5;
            TransitionMs = 600;
            UnlockCount = 5;
            RecentCount = 20;
            DetailAchievements = true;
            DetailAchievementCount = 5;
            SlideCount = 5;
            RememberOverlays = true;
            GamePassCount = 8;
            SubsGamePass = true;
            SubsPrime = true; // EA und Ubisoft bleiben aus, siehe LOCPH_SubsEaHint
            OwnBackground = true;
            ThemeOverlays = true;
            OwnStyle = 1;
            OwnColor = HomeBackground.DefaultColor;
            OwnStrength = 100;
            OwnSpeed = 100;
            ImageDarken = 35;
            ImageSaturation = 100;
            ImageVignette = 40;
            ImageMotion = 1;
            ImageColor = HomeBackground.DefaultColor;
            ImageStrength = 100;
            ImageSpeed = 100;
            ShowWhatsNew = true;
            DescriptionAnimations = true;
            DescriptionMediaWidth = 616;
            DetailBanner = true;
            DetailLogo = true;
            DetailChips = true;
            DetailShots = true;
            GameFog = true;
            FogInstalledOnly = true;
            FogStrength = 25;
            FogCount = 3;
            FogDuration = 16;
            ShowStores = true;
            EditGames = true;
            CoverPlaytime = true;
            StoreSort = "Name";
            StoreLines = 1;
            StoreOptions = new List<StoreOption>();
        }

        public int SlideSeconds { get; set; }
        public int TransitionMs { get; set; }
        public int UnlockCount { get; set; }
        public int RecentCount { get; set; }
        public bool DetailAchievements { get; set; }
        public int DetailAchievementCount { get; set; }
        public int SlideCount { get; set; }
        public ObservableCollection<SectionOption> MainSections { get; set; }
        public ObservableCollection<SectionOption> SideSections { get; set; }
        public ObservableCollection<CoverRowOption> CoverRows { get; set; }
        public bool RowsCollapsed { get; set; }
        public bool SuggestInstalledOnly { get; set; }
        public bool InstallSortApplied { get; set; }
        public bool OverlayBackgroundApplied { get; set; }
        public bool SuggestQuick { get; set; } // Reiter "Spielzeit"
        public int CoverHover { get; set; }
        public bool CoverPlayButton { get; set; }
        public bool CoverPlaytime { get; set; } // Spielzeit unter dem Namen in den Cover-Reihen
        public bool SearchHidden { get; set; } // Live-Suche beginnt mit offenem Auge
        public string SelectedRow { get; set; }

        public bool EditGames { get; set; } // Favorit und Status lassen sich in Home aendern

        // Store-Ansicht anstelle der Cover-Reihen
        public bool ShowStores { get; set; }
        public bool StoreOpen { get; set; }
        public string StoreKey { get; set; }
        public bool StoreAsList { get; set; }
        public string StoreSort { get; set; }
        public bool StoreInstalledOnly { get; set; }
        public int StoreLines { get; set; }
        public List<StoreOption> StoreOptions { get; set; } // je Store, sonst gelten StoreSort und StoreLines

        public void EnsureSections()
        {
            CoverRows = CoverRowOption.Normalize(CoverRows);

            // Einmalig: "Installiert" nach Installationsdatum, auch wenn schon etwas anderes gespeichert ist
            if (!InstallSortApplied)
            {
                foreach (var row in CoverRows.Where(r => r.Key == "Installed"))
                {
                    row.Sort = "InstallDate";
                }

                InstallSortApplied = true;
            }

            // Einmalig: Hintergrund auch in den Overlays, auch bei schon gespeicherten Einstellungen
            if (!OverlayBackgroundApplied)
            {
                ThemeOverlays = true;
                OverlayBackgroundApplied = true;
            }

            // Wer schon eine gespeicherte Reihenfolge hat, bekommt Game Pass direkt ueber "Gerade kostenlos"
            if (MainSections != null && MainSections.All(x => x.Key != "GamePass"))
            {
                var free = MainSections.ToList().FindIndex(x => x.Key == "Free");
                if (free >= 0)
                {
                    MainSections.Insert(free, new SectionOption { Key = "GamePass", Visible = true });
                }
            }

            MainSections = SectionOption.Normalize(MainSections, "Banner", "Recent", "GamePass", "Free", "Recomps", "Upcoming");
            // "Als Naechstes" steckt jetzt als Reiter in "Was spiele ich heute?" und gibt dessen Platz vor
            if (SideSections != null && SideSections.All(x => x.Key != "Suggest"))
            {
                var list = SideSections.ToList();
                var next = list.FindIndex(x => x.Key == "NextUp");
                if (next < 0)
                {
                    next = list.FindIndex(x => x.Key == "Library") + 1;
                }

                SideSections.Insert(next, new SectionOption { Key = "Suggest", Visible = true });
            }

            // Der Wochenrueckblick kommt unter die Statistik
            if (SideSections != null && SideSections.All(x => x.Key != "Week"))
            {
                var stats = SideSections.ToList().FindIndex(x => x.Key == "Stats");
                SideSections.Insert(stats + 1, new SectionOption { Key = "Week", Visible = true });
            }

            SideSections = SectionOption.Normalize(SideSections, "Stats", "Week", "Library", "Suggest", "Chart", "Unlocks");
        }
        public int GamePassCount { get; set; }
        public bool GamePassCollapsed { get; set; }

        // Reiter der Kachel "Abonnements" (intern heisst sie weiter GamePass)
        public bool SubsGamePass { get; set; }
        public bool SubsEa { get; set; }
        public bool SubsUbisoft { get; set; }
        public bool SubsPrime { get; set; }
        public string SubsTab { get; set; }

        public bool RememberOverlays { get; set; }
        public PanelRect DetailRect { get; set; }
        public PanelRect AchievementRect { get; set; }
        public PanelRect StatsRect { get; set; }
        public PanelRect WeekRect { get; set; }
        public PanelRect BannerRect { get; set; }
        public PanelRect HomeRect { get; set; }
        public bool Fade { get; set; }
        public bool FreeCollapsed { get; set; }
        public bool RecompsCollapsed { get; set; }
        public bool UpcomingCollapsed { get; set; }
        public string UpcomingTab { get; set; } // Wanted oder Soon
        public string RecompsTab { get; set; } // New, Updates oder Top
        public bool StartWithHome { get; set; }
        public bool OpenAsOverlay { get; set; }
        public bool DarkMode { get; set; }
        public bool UseThemeBackground { get; set; }
        public bool ThemeOverlays { get; set; }

        // Eigener Hintergrund, den nur Playnite Home zeigt
        public bool OwnBackground { get; set; }
        public int OwnStyle { get; set; }
        public string OwnColor { get; set; }
        public int OwnStrength { get; set; }
        public int OwnSpeed { get; set; }

        // Eigenes Bild statt Farbflaeche
        public bool ImageBackground { get; set; }
        public string ImageFile { get; set; }
        public int ImageBlur { get; set; }
        public int ImageDarken { get; set; }
        public int ImageSaturation { get; set; }
        public int ImageTint { get; set; }
        public int ImageVignette { get; set; }
        public int ImageMotion { get; set; }
        public int Particles { get; set; }

        // Das eigene Bild hat eigene Animations- und Farbwerte
        public int ImageStyle { get; set; }
        public int ImageParticles { get; set; }
        public string ImageColor { get; set; }
        public int ImageStrength { get; set; }
        public int ImageSpeed { get; set; }

        public bool ShowWhatsNew { get; set; }
        public bool DescriptionAnimations { get; set; }
        public int DescriptionMediaWidth { get; set; }
        public int DescriptionFontStep { get; set; }
        public int DescriptionAlign { get; set; }
        public string CollapsedFields { get; set; } // eingeklappte Felder und Cover-Reihen
        public int PageWidth { get; set; } // 0 = Normal, 1 = Breit, 2 = Volle Breite
        public bool DetailBanner { get; set; }
        public bool DetailLogo { get; set; }
        public bool DetailChips { get; set; }
        public bool DetailShots { get; set; }
        public bool ShotsOwn { get; set; } // Umschalter in den Details: eigene Aufnahmen statt Store-Bilder
        public bool GameFog { get; set; }
        public bool FogInstalledOnly { get; set; }
        public int FogStrength { get; set; }
        public int FogCount { get; set; }
        public int FogDuration { get; set; }
        public string LastSeenVersion { get; set; }

        // Auswahl im Einstellungsfenster: 0 hell, 1 dunkel, 2 Playnite-Theme, 3 eigener, 4 Bild
        [Playnite.SDK.Data.DontSerialize]
        public int BackgroundMode
        {
            get { return OwnBackground ? (ImageBackground ? 4 : 3) : UseThemeBackground ? 2 : DarkMode ? 1 : 0; }
            set
            {
                if (value < 0)
                {
                    return;
                }

                OwnBackground = value >= 3;
                ImageBackground = value == 4;
                UseThemeBackground = value == 2;
                DarkMode = value == 1;
            }
        }

        public HomeOptions Copy()
        {
            var copy = new HomeOptions { SlideSeconds = SlideSeconds, TransitionMs = TransitionMs, Fade = Fade, DarkMode = DarkMode,
                UseThemeBackground = UseThemeBackground,
                ThemeOverlays = ThemeOverlays,
                OwnBackground = OwnBackground,
                OwnStyle = OwnStyle,
                OwnColor = OwnColor,
                OwnStrength = OwnStrength,
                OwnSpeed = OwnSpeed,
                UnlockCount = UnlockCount,
                StartWithHome = StartWithHome,
                OpenAsOverlay = OpenAsOverlay,
                SlideCount = SlideCount,
                FreeCollapsed = FreeCollapsed };
            copy.RememberOverlays = RememberOverlays;
            copy.DescriptionAnimations = DescriptionAnimations;
            copy.DescriptionMediaWidth = DescriptionMediaWidth;
            copy.DescriptionFontStep = DescriptionFontStep;
            copy.DescriptionAlign = DescriptionAlign;
            copy.PageWidth = PageWidth;
            copy.CollapsedFields = CollapsedFields;
            copy.DetailBanner = DetailBanner;
            copy.DetailLogo = DetailLogo;
            copy.DetailChips = DetailChips;
            copy.DetailShots = DetailShots;
            copy.ShotsOwn = ShotsOwn;
            copy.GameFog = GameFog;
            copy.FogInstalledOnly = FogInstalledOnly;
            copy.FogStrength = FogStrength;
            copy.FogCount = FogCount;
            copy.FogDuration = FogDuration;
            copy.RecentCount = RecentCount;
            copy.DetailAchievements = DetailAchievements;
            copy.DetailAchievementCount = DetailAchievementCount;
            copy.GamePassCount = GamePassCount;
            copy.GamePassCollapsed = GamePassCollapsed;
            copy.SubsGamePass = SubsGamePass;
            copy.SubsEa = SubsEa;
            copy.SubsUbisoft = SubsUbisoft;
            copy.SubsPrime = SubsPrime;
            copy.SubsTab = SubsTab;
            copy.RecompsCollapsed = RecompsCollapsed;
            copy.RecompsTab = RecompsTab;
            copy.UpcomingCollapsed = UpcomingCollapsed;
            copy.UpcomingTab = UpcomingTab;
            copy.DetailRect = DetailRect; // werden nur ersetzt, nie veraendert
            copy.AchievementRect = AchievementRect;
            copy.StatsRect = StatsRect;
            copy.WeekRect = WeekRect;
            copy.BannerRect = BannerRect;
            copy.HomeRect = HomeRect;
            copy.MainSections = MainSections;
            copy.SideSections = SideSections;
            copy.CoverRows = CoverRows;
            copy.RowsCollapsed = RowsCollapsed;
            copy.SuggestInstalledOnly = SuggestInstalledOnly;
            copy.InstallSortApplied = InstallSortApplied;
            copy.OverlayBackgroundApplied = OverlayBackgroundApplied;
            copy.SuggestQuick = SuggestQuick;
            copy.CoverHover = CoverHover;
            copy.ImageBackground = ImageBackground;
            copy.ImageFile = ImageFile;
            copy.ImageBlur = ImageBlur;
            copy.ImageDarken = ImageDarken;
            copy.ImageSaturation = ImageSaturation;
            copy.ImageTint = ImageTint;
            copy.ImageVignette = ImageVignette;
            copy.ImageMotion = ImageMotion;
            copy.Particles = Particles;
            copy.ImageStyle = ImageStyle;
            copy.ImageParticles = ImageParticles;
            copy.ImageColor = ImageColor;
            copy.ImageStrength = ImageStrength;
            copy.ImageSpeed = ImageSpeed;
            copy.ShowWhatsNew = ShowWhatsNew;
            copy.LastSeenVersion = LastSeenVersion;
            copy.CoverPlayButton = CoverPlayButton;
            copy.CoverPlaytime = CoverPlaytime;
            copy.SearchHidden = SearchHidden;
            copy.SelectedRow = SelectedRow;
            copy.ShowStores = ShowStores;
            copy.EditGames = EditGames;
            copy.StoreOpen = StoreOpen;
            copy.StoreKey = StoreKey;
            copy.StoreAsList = StoreAsList;
            copy.StoreSort = StoreSort;
            copy.StoreInstalledOnly = StoreInstalledOnly;
            copy.StoreLines = StoreLines;
            copy.StoreOptions = (StoreOptions ?? new List<StoreOption>())
                .Select(o => new StoreOption { Key = o.Key, Sort = o.Sort, Lines = o.Lines }).ToList();
            copy.EnsureSections(); // legt eigene Kopien der Listen an
            return copy;
        }
    }

    // Einstellungsseite unter Add-ons -> Erweiterungseinstellungen
    public class HomeSettings : ObservableObject, ISettings
    {
        private readonly HomePlugin plugin;
        private HomeOptions options;
        private HomeOptions backup;

        public HomeSettings(HomePlugin plugin)
        {
            this.plugin = plugin;
            options = plugin.LoadPluginSettings<HomeOptions>() ?? new HomeOptions();
            options.EnsureSections();
            ImportOldTheme();

            // Einstellungen von vor 0.34 kennen Crossbar nicht: Wer dort Theme oder Dunkel gewaehlt hat, behaelt das
            if (options.UseThemeBackground || options.DarkMode)
            {
                options.OwnBackground = false;
            }
        }

        // Bis Version 0.8 stand der Hell/Dunkel-Modus in theme.txt
        private void ImportOldTheme()
        {
            var file = Path.Combine(plugin.GetPluginUserDataPath(), "theme.txt");
            if (!File.Exists(file))
            {
                return;
            }

            try
            {
                options.DarkMode = File.ReadAllText(file).Trim() == "dark";
                plugin.SavePluginSettings(options);
                File.Delete(file);
            }
            catch (IOException ex)
            {
                Log.Warn(ex, "Alte Einstellung nicht uebernommen");
            }
        }

        public string VersionText
        {
            get
            {
                var version = InstalledVersion();
                return version == null ? "" : Loc.F("LOCPH_InfoVersion", version);
            }
        }

        // Version aus der extension.yaml neben der DLL
        internal static Version InstalledVersion()
        {
            try
            {
                var folder = Path.GetDirectoryName(typeof(HomeSettings).Assembly.Location);
                return new Version(YamlValue(File.ReadAllLines(Path.Combine(folder, "extension.yaml")), "Version"));
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Version nicht lesbar");
                return null;
            }
        }

        // Addons im Tab Info: installiert? Daten vorhanden?
        public string AchievementsState
        {
            get
            {
                return AddonState("e6aad2c9-6e06-4d8d-ac55-ac3b252b5f7b",
                    () => File.Exists(Path.Combine(AchievementStore.DataFolder(plugin.PlayniteApi), "achievement_cache.db")));
            }
        }

        public string ActivityState
        {
            get { return AddonState(ActivityStore.AddonId, () => HasJson(ActivityStore.Folder(plugin.PlayniteApi))); }
        }

        public string HltbState
        {
            get { return AddonState(HltbStore.AddonId, () => HasJson(HltbStore.Folder(plugin.PlayniteApi))); }
        }

        public string ShotsState
        {
            get
            {
                var folder = Path.Combine(plugin.PlayniteApi.Paths.ExtensionsDataPath, "485d682f-73e9-4d54-b16f-b8dd49e88f90");
                return AddonState("485d682f-73e9-4d54-b16f-b8dd49e88f90",
                    () => Directory.Exists(folder) && Directory.EnumerateDirectories(folder)
                        .Any(x => Directory.EnumerateFiles(x, "*.json", SearchOption.AllDirectories).Any()));
            }
        }

        public string OwnShotsState
        {
            get { return AddonState(DetailExtras.OwnAddon, () => HasJson(DetailExtras.OwnFolder(plugin.PlayniteApi))); }
        }

        public string LogoState
        {
            get
            {
                var folder = Path.Combine(plugin.PlayniteApi.Paths.ConfigurationPath, "ExtraMetadata", "games");
                return AddonState("705fdbca-e1fc-4004-b839-1d040b8b4429",
                    () => Directory.Exists(folder) && Directory.EnumerateDirectories(folder)
                        .Any(x => File.Exists(Path.Combine(x, "Logo.png"))));
            }
        }

        private static bool HasJson(string folder)
        {
            return Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*.json").Any();
        }

        private string AddonState(string id, Func<bool> hasData)
        {
            try
            {
                if (!AddonFile.IsActive(plugin.PlayniteApi, id))
                {
                    return Loc.T("LOCPH_AddonMissing");
                }

                return Loc.T(hasData() ? "LOCPH_AddonOk" : "LOCPH_AddonNoData");
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Addon nicht pruefbar: " + id);
                return "";
            }
        }

        private UpdateInfo update;
        private bool updateBusy;
        private string updateStatus;

        public string UpdateStatus
        {
            get { return updateStatus; }
            private set
            {
                updateStatus = value;
                OnPropertyChanged("UpdateStatus");
            }
        }

        // Der Button erscheint nur, wenn es eine neuere Version mit .pext gibt
        public Visibility UpdateVisibility
        {
            get { return update != null && update.Url != null ? Visibility.Visible : Visibility.Collapsed; }
        }

        public bool UpdateIdle
        {
            get { return !updateBusy; }
        }

        private void SetUpdate(UpdateInfo info, bool busy)
        {
            update = info;
            updateBusy = busy;
            OnPropertyChanged("UpdateVisibility");
            OnPropertyChanged("UpdateIdle");
        }

        private async void CheckForUpdate()
        {
            var installed = InstalledVersion();
            if (installed == null || updateBusy)
            {
                return;
            }

            SetUpdate(null, true);
            UpdateStatus = Loc.T("LOCPH_UpdateChecking");
            try
            {
                var info = await System.Threading.Tasks.Task.Run(() => UpdateService.Check(installed, true));
                SetUpdate(info, false);
                Log.Info("Update-Pruefung: neueste Version " + info.Latest);
                UpdateStatus = info.Url != null
                    ? Loc.F("LOCPH_UpdateAvailable", info.Latest)
                    : Loc.T("LOCPH_UpdateNone");
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Update-Pruefung fehlgeschlagen");
                SetUpdate(null, false);
                UpdateStatus = Loc.T("LOCPH_UpdateFailed");
            }
        }

        private async void InstallUpdate()
        {
            var info = update;
            if (info == null || info.Url == null || updateBusy)
            {
                return;
            }

            SetUpdate(info, true);
            UpdateStatus = Loc.T("LOCPH_UpdateDownloading");
            try
            {
                var path = await System.Threading.Tasks.Task.Run(() => UpdateService.Download(info));
                UpdateService.Install(plugin.PlayniteApi, path);
                Log.Info("Update " + info.Latest + " an Playnite uebergeben");
                UpdateStatus = Loc.F("LOCPH_UpdateAvailable", info.Latest);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Update nicht installiert");
                UpdateStatus = Loc.F("LOCPH_UpdateInstallFailed", ex.Message);
            }

            SetUpdate(info, false);
        }

        public List<Choice> SortChoices
        {
            get
            {
                return new[] { "LastPlayed", "Added", "InstallDate", "Name", "Playtime", "Random" }
                    .Select(k => new Choice { Value = k, Text = Loc.T("LOCPH_Sort" + k) }).ToList();
            }
        }

        public List<Choice> PresetChoices
        {
            get
            {
                var list = new List<Choice> { new Choice { Value = Guid.Empty, Text = Loc.T("LOCPH_PresetNone") } };
                list.AddRange(plugin.PlayniteApi.Database.FilterPresets.OrderBy(p => p.Name)
                    .Select(p => new Choice { Value = p.Id, Text = p.Name }));
                return list;
            }
        }

        public string ThemeLabel
        {
            get { return Loc.F("LOCPH_ThemeBackground", CurrentThemeName()); }
        }

        // Playnite liefert nur die ID, der Name steht in der theme.yaml des Themes
        private string CurrentThemeName()
        {
            var api = plugin.PlayniteApi;
            var id = api.ApplicationSettings.DesktopTheme;
            try
            {
                foreach (var root in new[] { api.Paths.ConfigurationPath, api.Paths.ApplicationPath })
                {
                    var themes = Path.Combine(root, "Themes", "Desktop");
                    if (!Directory.Exists(themes))
                    {
                        continue;
                    }

                    foreach (var folder in Directory.GetDirectories(themes))
                    {
                        var file = Path.Combine(folder, "theme.yaml");
                        if (File.Exists(file))
                        {
                            var lines = File.ReadAllLines(file);
                            var name = YamlValue(lines, "Name");
                            if (name != null && YamlValue(lines, "Id") == id)
                            {
                                return name;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Theme-Name nicht lesbar");
            }

            return id;
        }

        // Nur Eintraege der obersten Ebene, damit Link-Namen nicht zaehlen
        private static string YamlValue(string[] lines, string key)
        {
            foreach (var line in lines)
            {
                if (line.StartsWith(key + ":", StringComparison.Ordinal))
                {
                    return line.Substring(key.Length + 1).Trim().Trim('\'', '"');
                }
            }

            return null;
        }

        public HomeOptions Options
        {
            get { return options; }
            set
            {
                options = value;
                OnPropertyChanged("Options");
            }
        }

        public void ConfirmDefaults()
        {
            var confirm = new MessageBoxOption(Loc.T("LOCPH_Confirm"));
            var cancel = new MessageBoxOption(Loc.T("LOCPH_Cancel"), true, true);
            var choice = plugin.PlayniteApi.Dialogs.ShowMessage(
                Loc.T("LOCPH_ConfirmDefaults"),
                "Playnite Home",
                MessageBoxImage.Question,
                new List<MessageBoxOption> { confirm, cancel });
            if (choice == confirm)
            {
                ResetToDefaults();
            }
        }

        // Wird erst mit "Speichern" dauerhaft, "Abbrechen" stellt den alten Stand her
        public void ResetToDefaults()
        {
            var defaults = new HomeOptions();
            defaults.EnsureSections();
            // Sonst kaeme "Was ist neu" nach dem Zuruecksetzen noch einmal
            defaults.LastSeenVersion = options.LastSeenVersion;
            Options = defaults;
        }

        public void BeginEdit()
        {
            backup = options.Copy();
            CheckForUpdate();
        }

        public void CancelEdit()
        {
            Options = backup;
            backup = null;
        }

        public void EndEdit()
        {
            plugin.SavePluginSettings(options);
            Log.Info("Einstellungen gespeichert");
            PlayniteHome.ImageBackground.Cleanup(options.ImageFile);

            // EndEdit wird auch ohne Einstellungsfenster genutzt, dann gibt es kein backup
            var needsRestart = backup != null && backup.OpenAsOverlay != options.OpenAsOverlay;
            backup = null;
            if (needsRestart)
            {
                // Erst fragen, wenn das Einstellungsfenster geschlossen ist
                Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(AskRestart));
            }
        }

        private void AskRestart()
        {
            var restart = new MessageBoxOption(Loc.T("LOCPH_RestartNow"), true);
            var later = new MessageBoxOption(Loc.T("LOCPH_Later"), false, true);
            var choice = plugin.PlayniteApi.Dialogs.ShowMessage(
                Loc.T("LOCPH_AskRestart"),
                "Playnite Home",
                MessageBoxImage.Question,
                new List<MessageBoxOption> { restart, later });
            if (choice == restart)
            {
                RestartPlaynite();
            }
        }

        // Die SDK bietet keinen Neustart an, deshalb der Weg ueber Playnite selbst
        private void RestartPlaynite()
        {
            try
            {
                var type = Type.GetType("Playnite.PlayniteApplication, Playnite", true);
                var app = type.GetProperty("Current").GetValue(null, null);
                type.GetMethod("Restart", new[] { typeof(bool) }).Invoke(app, new object[] { true });
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Neustart nicht moeglich");
                plugin.PlayniteApi.Dialogs.ShowMessage(Loc.T("LOCPH_RestartManually"), "Playnite Home");
            }
        }

        public bool VerifySettings(out List<string> errors)
        {
            errors = new List<string>();
            return true;
        }

        private static void OpenLink(string url)
        {
            try
            {
                System.Diagnostics.Process.Start(url);
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Link nicht geoeffnet: " + url);
            }
        }

        // Pfeiltasten der Bereichsliste
        private static void Move(object sender, RoutedEventArgs e)
        {
            var button = e.OriginalSource as Button;
            var section = button == null ? null : button.DataContext as SectionOption;
            var settings = ((FrameworkElement)sender).DataContext as HomeSettings;
            if (settings != null && button != null && "defaults".Equals(button.Tag))
            {
                settings.ConfirmDefaults();
                return;
            }

            if (settings != null && button != null && "update".Equals(button.Tag))
            {
                settings.InstallUpdate();
                return;
            }

            var url = button == null ? null : button.Tag as string;
            if (settings != null && "image".Equals(url))
            {
                if (settings.PickImage())
                {
                    ShowPreview((UserControl)sender);
                }

                return;
            }

            if (settings != null && url != null && url.StartsWith("color:", StringComparison.Ordinal))
            {
                var color = url == "color:pick"
                    ? HomeBackground.PickColor(settings.Options.ImageBackground ? settings.Options.ImageColor : settings.Options.OwnColor)
                    : url.Substring("color:".Length);
                if (color != null)
                {
                    if (settings.Options.ImageBackground)
                    {
                        settings.Options.ImageColor = color;
                    }
                    else
                    {
                        settings.Options.OwnColor = color;
                    }

                    ShowPreview((UserControl)sender);
                }

                return;
            }

            if ("whatsnew".Equals(url))
            {
                WhatsNew.ShowAll(Window.GetWindow((DependencyObject)sender));
                return;
            }

            if ("log".Equals(url))
            {
                Log.Open();
                return;
            }

            if (url != null && url.StartsWith("https://", StringComparison.Ordinal))
            {
                OpenLink(url);
                return;
            }

            var row = button == null ? null : button.DataContext as CoverRowOption;
            if (row != null && settings != null)
            {
                var rowList = settings.Options.CoverRows;
                var old = rowList.IndexOf(row);
                var next = old + ("up".Equals(button.Tag) ? -1 : 1);
                if (old >= 0 && next >= 0 && next < rowList.Count)
                {
                    rowList.Move(old, next);
                }

                return;
            }

            if (section == null || settings == null)
            {
                return;
            }

            var list = settings.Options.MainSections.Contains(section)
                ? settings.Options.MainSections
                : settings.Options.SideSections;
            var from = list.IndexOf(section);
            var to = from + ((string)button.Tag == "up" ? -1 : 1);
            if (from >= 0 && to >= 0 && to < list.Count)
            {
                list.Move(from, to);
            }
        }

        private bool PickImage()
        {
            var file = plugin.PlayniteApi.Dialogs.SelectFile("JPG, PNG, BMP|*.jpg;*.jpeg;*.png;*.bmp");
            if (string.IsNullOrEmpty(file))
            {
                return false;
            }

            try
            {
                options.ImageFile = PlayniteHome.ImageBackground.Import(file);
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Bild nicht uebernommen");
                plugin.PlayniteApi.Dialogs.ShowErrorMessage(Loc.T("LOCPH_ImageError"), "Playnite Home");
                return false;
            }
        }

        // Vorschau im Tab "Hintergrund"
        private static void ShowPreview(UserControl view)
        {
            var settings = view.DataContext as HomeSettings;
            if (settings == null)
            {
                return;
            }

            try
            {
                HomeBackground.Show((Control)view.FindName("Preview"), settings.Options, settings.Options.OwnBackground);
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Vorschau nicht verfuegbar");
            }
        }

        private static void ConnectPreview(UserControl view)
        {
            var queued = false;
            Action refresh = () =>
            {
                if (queued)
                {
                    return;
                }

                // Erst wenn die Bindungen ihre Werte uebernommen haben
                queued = true;
                view.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    queued = false;
                    ShowPreview(view);
                }));
            };
            view.AddHandler(RangeBase.ValueChangedEvent, new RoutedPropertyChangedEventHandler<double>((s, e) =>
            {
                if (e.OriginalSource is Slider)
                {
                    refresh();
                }
            }));
            view.AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler((s, e) =>
            {
                if (e.OriginalSource is ComboBox)
                {
                    refresh();
                }
            }));

            // "Standard" tauscht alle Optionen auf einmal aus
            HomeSettings connected = null;
            System.ComponentModel.PropertyChangedEventHandler changed = (s, e) => refresh();
            view.Loaded += (s, e) =>
            {
                if (connected == null)
                {
                    connected = view.DataContext as HomeSettings;
                    if (connected != null)
                    {
                        connected.PropertyChanged += changed;
                    }
                }

                refresh();
            };
            view.Unloaded += (s, e) =>
            {
                if (connected != null)
                {
                    connected.PropertyChanged -= changed;
                    connected = null;
                }
            };
        }

        // Setzt der Update-Button der Startseite
        internal static bool OpenInfoTab;

        internal static void ShowLogo(System.Windows.Controls.Image image, string resource)
        {
            using (var stream = typeof(HomeSettings).Assembly.GetManifestResourceStream(resource))
            {
                if (image == null || stream == null)
                {
                    return;
                }

                var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                image.Source = bitmap;
            }
        }

        public static UserControl CreateView()
        {
            const string xaml = @"
<UserControl xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
             xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <UserControl.Resources>
    <ControlTemplate x:Key='Swatch' TargetType='Button'>
      <Border Background='{TemplateBinding Background}' BorderBrush='#90FFFFFF' BorderThickness='1' CornerRadius='6'/>
    </ControlTemplate>
    <DataTemplate x:Key='Section'>
      <DockPanel Margin='0,2'>
        <Button DockPanel.Dock='Right' Tag='down' Width='34' Height='28' Padding='0' Margin='4,0,0,0' ToolTip='{DynamicResource LOCPH_MoveDown}'>
          <Path Data='M0,0 L12,0 L6,8 Z' Fill='{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}'/>
        </Button>
        <Button DockPanel.Dock='Right' Tag='up' Width='34' Height='28' Padding='0' Margin='0' ToolTip='{DynamicResource LOCPH_MoveUp}'>
          <Path Data='M0,8 L12,8 L6,0 Z' Fill='{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}'/>
        </Button>
        <CheckBox Content='{Binding Title}' IsChecked='{Binding Visible}' VerticalAlignment='Center'/>
      </DockPanel>
    </DataTemplate>
  </UserControl.Resources>
  <DockPanel>
  <Button DockPanel.Dock='Top' Content='{DynamicResource LOCPH_Defaults}' Tag='defaults' HorizontalAlignment='Right'
          Margin='10,6,24,4' ToolTip='{DynamicResource LOCPH_DefaultsTip}'/>
  <TabControl x:Name='Tabs'>
    <TabItem Header='{DynamicResource LOCPH_TabMain}'>
      <ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'>
  <StackPanel Margin='10,14,24,24' MaxWidth='460' HorizontalAlignment='Left'>
    <TextBlock Text='{DynamicResource LOCPH_SetStart}' FontWeight='Bold' Margin='0,0,0,10'/>
    <CheckBox Content='{DynamicResource LOCPH_SetStartWithHome}' IsChecked='{Binding Options.StartWithHome}' Margin='0,0,0,8'/>
    <CheckBox Content='{DynamicResource LOCPH_SetOverlay}' IsChecked='{Binding Options.OpenAsOverlay}' Margin='0,0,0,22'/>
    <TextBlock Text='{DynamicResource LOCPH_SetSearch}' FontWeight='Bold' Margin='0,0,0,10'/>
    <CheckBox Content='{DynamicResource LOCPH_SetSearchHidden}' ToolTip='{DynamicResource LOCPH_SetSearchHiddenTip}' IsChecked='{Binding Options.SearchHidden}' Margin='0,0,0,22'/>
    <TextBlock Text='{DynamicResource LOCPH_SetStores}' FontWeight='Bold' Margin='0,0,0,10'/>
    <CheckBox Content='{DynamicResource LOCPH_SetShowStores}' IsChecked='{Binding Options.ShowStores}' Margin='0,0,0,22'/>
    <TextBlock Text='{DynamicResource LOCPH_SetEditGames}' FontWeight='Bold' Margin='0,0,0,10'/>
    <CheckBox Content='{DynamicResource LOCPH_SetEditGamesCheck}' IsChecked='{Binding Options.EditGames}' Margin='0,0,0,4'/>
    <TextBlock Text='{DynamicResource LOCPH_SetEditGamesHint}' TextWrapping='Wrap' Opacity='0.7' Margin='0,0,0,22'/>
    <TextBlock Text='{DynamicResource LOCPH_SetOverlays}' FontWeight='Bold' Margin='0,0,0,10'/>
    <CheckBox Content='{DynamicResource LOCPH_SetRemember}' IsChecked='{Binding Options.RememberOverlays}' Margin='0,0,0,10'/>
    <CheckBox Content='{DynamicResource LOCPH_SetAnimations}' IsChecked='{Binding Options.DescriptionAnimations}' Margin='0,0,0,10'/>
    <DockPanel Width='460' HorizontalAlignment='Left'>
      <TextBlock DockPanel.Dock='Right' Text='{Binding Options.DescriptionMediaWidth}'/>
      <TextBlock Text='{DynamicResource LOCPH_SetMediaWidth}'/>
    </DockPanel>
    <Slider Width='460' HorizontalAlignment='Left' Minimum='300' Maximum='1200' TickFrequency='2' IsSnapToTickEnabled='True'
            Value='{Binding Options.DescriptionMediaWidth}' Margin='0,4,0,12'/>
    <CheckBox Content='{DynamicResource LOCPH_SetDetailBanner}' IsChecked='{Binding Options.DetailBanner}' Margin='0,0,0,10'/>
    <CheckBox Content='{DynamicResource LOCPH_SetDetailLogo}' IsChecked='{Binding Options.DetailLogo}' Margin='0,0,0,10'/>
    <CheckBox Content='{DynamicResource LOCPH_SetDetailChips}' IsChecked='{Binding Options.DetailChips}' Margin='0,0,0,10'/>
    <CheckBox Content='{DynamicResource LOCPH_SetDetailShots}' IsChecked='{Binding Options.DetailShots}' Margin='0,0,0,22'/>
    <TextBlock Text='{DynamicResource LOCPH_SetSections}' FontWeight='Bold' Margin='0,0,0,10'/>
    <TextBlock Text='{DynamicResource LOCPH_SetLeft}' Margin='0,0,0,4'/>
    <ItemsControl ItemsSource='{Binding Options.MainSections}' ItemTemplate='{StaticResource Section}' Margin='0,0,0,12'/>
    <TextBlock Text='{DynamicResource LOCPH_SetRight}' Margin='0,0,0,4'/>
    <ItemsControl ItemsSource='{Binding Options.SideSections}' ItemTemplate='{StaticResource Section}'/>
  </StackPanel>
      </ScrollViewer>
    </TabItem>
    <TabItem Header='{DynamicResource LOCPH_TabAppearance}'>
      <ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'>
  <StackPanel Margin='10,14,24,24' MaxWidth='460' HorizontalAlignment='Left'>
    <TextBlock Text='{DynamicResource LOCPH_SetPageWidth}' FontWeight='Bold' Margin='0,0,0,6'/>
    <ComboBox SelectedIndex='{Binding Options.PageWidth}' Margin='0,0,0,4'>
      <ComboBoxItem Content='{DynamicResource LOCPH_PageWidth0}'/>
      <ComboBoxItem Content='{DynamicResource LOCPH_PageWidth1}'/>
      <ComboBoxItem Content='{DynamicResource LOCPH_PageWidth2}'/>
    </ComboBox>
    <TextBlock Text='{DynamicResource LOCPH_SetPageWidthHint}' TextWrapping='Wrap' Opacity='0.7' Margin='0,0,0,22'/>
    <TextBlock Text='{DynamicResource LOCPH_SetRows}' FontWeight='Bold' Margin='0,0,0,10'/>
    <ItemsControl ItemsSource='{Binding Options.CoverRows}' Focusable='False' Margin='0,0,0,14'>
      <ItemsControl.ItemTemplate>
        <DataTemplate>
          <StackPanel Margin='0,0,0,10'>
            <DockPanel>
              <Button DockPanel.Dock='Right' Tag='down' Content='▼' Width='30' Margin='4,0,0,0'/>
              <Button DockPanel.Dock='Right' Tag='up' Content='▲' Width='30' Margin='8,0,0,0'/>
              <ComboBox DockPanel.Dock='Right' Width='180' SelectedValuePath='Value' DisplayMemberPath='Text' SelectedValue='{Binding Sort}'
                        ItemsSource='{Binding DataContext.SortChoices, Mode=OneWay, RelativeSource={RelativeSource AncestorType=UserControl}}'/>
              <CheckBox IsChecked='{Binding Visible}' Content='{Binding Title, Mode=OneWay}' VerticalAlignment='Center'/>
            </DockPanel>
            <ComboBox Visibility='{Binding PresetVisibility, Mode=OneWay}' Margin='22,4,0,0' SelectedValuePath='Value' DisplayMemberPath='Text' SelectedValue='{Binding PresetId}'
                      ItemsSource='{Binding DataContext.PresetChoices, Mode=OneWay, RelativeSource={RelativeSource AncestorType=UserControl}}'/>
          </StackPanel>
        </DataTemplate>
      </ItemsControl.ItemTemplate>
    </ItemsControl>
    <DockPanel>
      <TextBlock DockPanel.Dock='Right' Text='{Binding Options.RecentCount}'/>
      <TextBlock Text='{DynamicResource LOCPH_SetCoverCount}' FontWeight='Bold'/>
    </DockPanel>
    <Slider Width='460' Minimum='5' Maximum='50' TickFrequency='1' IsSnapToTickEnabled='True'
            Value='{Binding Options.RecentCount}' Margin='0,4,0,14'/>
    <TextBlock Text='{DynamicResource LOCPH_SetHover}' FontWeight='Bold' Margin='0,0,0,6'/>
    <ComboBox SelectedIndex='{Binding Options.CoverHover}' Margin='0,0,0,8'>
      <ComboBoxItem Content='{DynamicResource LOCPH_Hover0}'/>
      <ComboBoxItem Content='{DynamicResource LOCPH_Hover1}'/>
      <ComboBoxItem Content='{DynamicResource LOCPH_Hover2}'/>
      <ComboBoxItem Content='{DynamicResource LOCPH_Hover3}'/>
    </ComboBox>
    <CheckBox Content='{DynamicResource LOCPH_SetHoverPlay}' IsChecked='{Binding Options.CoverPlayButton}' Margin='0,0,0,8'/>
    <CheckBox Content='{DynamicResource LOCPH_SetCoverPlaytime}' IsChecked='{Binding Options.CoverPlaytime}' Margin='0,0,0,22'/>
    <TextBlock Text='{DynamicResource LOCPH_SetBanner}' FontWeight='Bold' Margin='0,0,0,14'/>
    <DockPanel>
      <TextBlock DockPanel.Dock='Right' Text='{Binding Options.SlideCount}'/>
      <TextBlock Text='{DynamicResource LOCPH_SetGameCount}'/>
    </DockPanel>
    <Slider Width='460' Minimum='1' Maximum='20' TickFrequency='1' IsSnapToTickEnabled='True'
            Value='{Binding Options.SlideCount}' Margin='0,4,0,16'/>
    <DockPanel>
      <TextBlock DockPanel.Dock='Right' Text='{Binding Options.SlideSeconds, StringFormat={}{0} s}'/>
      <TextBlock Text='{DynamicResource LOCPH_SetSlideSeconds}'/>
    </DockPanel>
    <Slider Width='460' Minimum='2' Maximum='30' TickFrequency='1' IsSnapToTickEnabled='True'
            Value='{Binding Options.SlideSeconds}' Margin='0,4,0,16'/>
    <DockPanel>
      <TextBlock DockPanel.Dock='Right' Text='{Binding Options.TransitionMs, StringFormat={}{0} ms}'/>
      <TextBlock Text='{DynamicResource LOCPH_SetTransition}'/>
    </DockPanel>
    <Slider Width='460' Minimum='100' Maximum='3000' TickFrequency='100' IsSnapToTickEnabled='True'
            Value='{Binding Options.TransitionMs}' Margin='0,4,0,16'/>
    <CheckBox Content='{DynamicResource LOCPH_SetFade}' IsChecked='{Binding Options.Fade}'/>
  </StackPanel>
      </ScrollViewer>
    </TabItem>
    <TabItem Header='{DynamicResource LOCPH_TabBackground}'>
      <ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'>
  <StackPanel Margin='10,14,24,24' MaxWidth='460' HorizontalAlignment='Left'>
    <DockPanel Margin='0,0,0,18'>
      <Grid DockPanel.Dock='Left' Width='18' Height='18' Margin='0,0,8,0' VerticalAlignment='Center'>
        <Ellipse Fill='#2F7FD1'/>
        <Path Data='M8,4 H10 V6 H8 Z M8,7.5 H10 V14 H8 Z' Fill='White'/>
      </Grid>
      <TextBlock Text='{DynamicResource LOCPH_BgInfo}' TextWrapping='Wrap' VerticalAlignment='Center'/>
    </DockPanel>
    <TextBlock Text='{DynamicResource LOCPH_SetFogTitle}' FontWeight='Bold' Margin='0,0,0,10'/>
    <CheckBox Content='{DynamicResource LOCPH_SetFog}' IsChecked='{Binding Options.GameFog}' Margin='0,0,0,10'/>
    <CheckBox Content='{DynamicResource LOCPH_SetFogInstalled}' IsChecked='{Binding Options.FogInstalledOnly}' Margin='0,0,0,10'/>
    <DockPanel Width='460' HorizontalAlignment='Left'>
      <TextBlock DockPanel.Dock='Right' Text='{Binding Options.FogStrength}'/>
      <TextBlock Text='{DynamicResource LOCPH_SetFogStrength}'/>
    </DockPanel>
    <Slider Width='460' HorizontalAlignment='Left' Minimum='5' Maximum='70' TickFrequency='1' IsSnapToTickEnabled='True'
            Value='{Binding Options.FogStrength}' Margin='0,4,0,12'/>
    <DockPanel Width='460' HorizontalAlignment='Left'>
      <TextBlock DockPanel.Dock='Right' Text='{Binding Options.FogCount}'/>
      <TextBlock Text='{DynamicResource LOCPH_SetFogCount}'/>
    </DockPanel>
    <Slider Width='460' HorizontalAlignment='Left' Minimum='1' Maximum='6' TickFrequency='1' IsSnapToTickEnabled='True'
            Value='{Binding Options.FogCount}' Margin='0,4,0,12'/>
    <DockPanel Width='460' HorizontalAlignment='Left'>
      <TextBlock DockPanel.Dock='Right' Text='{Binding Options.FogDuration}'/>
      <TextBlock Text='{DynamicResource LOCPH_SetFogDuration}'/>
    </DockPanel>
    <Slider Width='460' HorizontalAlignment='Left' Minimum='8' Maximum='40' TickFrequency='1' IsSnapToTickEnabled='True'
            Value='{Binding Options.FogDuration}' Margin='0,4,0,12'/>
    <TextBlock Text='{DynamicResource LOCPH_BgSource}' FontWeight='Bold' Margin='0,10,0,10'/>
    <ComboBox x:Name='ModeBox' Width='460' SelectedIndex='{Binding Options.BackgroundMode}' Margin='0,0,0,14'>
      <ComboBoxItem Content='{DynamicResource LOCPH_BgLight}'/>
      <ComboBoxItem Content='{DynamicResource LOCPH_SetDark}'/>
      <ComboBoxItem Content='{Binding ThemeLabel, Mode=OneWay}'/>
      <ComboBoxItem Content='{DynamicResource LOCPH_BgOwn}'/>
      <ComboBoxItem Content='{DynamicResource LOCPH_BgImage}'/>
    </ComboBox>
    <StackPanel Margin='0,0,0,18'>
      <StackPanel.Style>
        <Style TargetType='StackPanel'>
          <Setter Property='Visibility' Value='Collapsed'/>
          <Style.Triggers>
            <DataTrigger Binding='{Binding SelectedIndex, ElementName=ModeBox}' Value='2'>
              <Setter Property='Visibility' Value='Visible'/>
            </DataTrigger>
            <DataTrigger Binding='{Binding SelectedIndex, ElementName=ModeBox}' Value='3'>
              <Setter Property='Visibility' Value='Visible'/>
            </DataTrigger>
            <DataTrigger Binding='{Binding SelectedIndex, ElementName=ModeBox}' Value='4'>
              <Setter Property='Visibility' Value='Visible'/>
            </DataTrigger>
          </Style.Triggers>
        </Style>
      </StackPanel.Style>
      <CheckBox Content='{DynamicResource LOCPH_SetThemeOverlays}' IsChecked='{Binding Options.ThemeOverlays}'/>
    </StackPanel>
    <StackPanel Margin='0'>
      <StackPanel.Style>
        <Style TargetType='StackPanel'>
          <Setter Property='Visibility' Value='Collapsed'/>
          <Style.Triggers>
            <DataTrigger Binding='{Binding SelectedIndex, ElementName=ModeBox}' Value='3'>
              <Setter Property='Visibility' Value='Visible'/>
            </DataTrigger>
            <DataTrigger Binding='{Binding SelectedIndex, ElementName=ModeBox}' Value='4'>
              <Setter Property='Visibility' Value='Visible'/>
            </DataTrigger>
          </Style.Triggers>
        </Style>
      </StackPanel.Style>
      <TextBlock Text='{DynamicResource LOCPH_BgPreview}' FontWeight='Bold' Margin='0,0,0,8'/>
      <Border Width='460' Height='190' BorderThickness='1' BorderBrush='#60808080' HorizontalAlignment='Left' Margin='0,0,0,18'>
        <Control x:Name='Preview' Focusable='False' IsTabStop='False' IsHitTestVisible='False'/>
      </Border>
      <StackPanel>
        <StackPanel.Style>
          <Style TargetType='StackPanel'>
            <Setter Property='Visibility' Value='Collapsed'/>
            <Style.Triggers>
              <DataTrigger Binding='{Binding SelectedIndex, ElementName=ModeBox}' Value='4'>
                <Setter Property='Visibility' Value='Visible'/>
              </DataTrigger>
            </Style.Triggers>
          </Style>
        </StackPanel.Style>
        <Button Content='{DynamicResource LOCPH_ImagePick}' Tag='image' HorizontalAlignment='Left' Padding='14,6' Margin='0,0,0,14'/>
      <TextBlock Text='{DynamicResource LOCPH_ImageMotion}' Margin='0,0,0,6'/>
      <ComboBox SelectedIndex='{Binding Options.ImageMotion}' Margin='0,0,0,16'>
        <ComboBoxItem Content='{DynamicResource LOCPH_Motion0}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_Motion1}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_Motion2}'/>
      </ComboBox>
        <DockPanel>
          <TextBlock DockPanel.Dock='Right' Text='{Binding Options.ImageBlur, StringFormat={}{0}}'/>
          <TextBlock Text='{DynamicResource LOCPH_ImageBlur}'/>
        </DockPanel>
        <Slider Width='460' Minimum='0' Maximum='40' TickFrequency='1' IsSnapToTickEnabled='True'
                Value='{Binding Options.ImageBlur}' Margin='0,4,0,12'/>
        <DockPanel>
          <TextBlock DockPanel.Dock='Right' Text='{Binding Options.ImageDarken, StringFormat={}{0} %}'/>
          <TextBlock Text='{DynamicResource LOCPH_ImageDarken}'/>
        </DockPanel>
        <Slider Width='460' Minimum='0' Maximum='90' TickFrequency='1' IsSnapToTickEnabled='True'
                Value='{Binding Options.ImageDarken}' Margin='0,4,0,12'/>
        <DockPanel>
          <TextBlock DockPanel.Dock='Right' Text='{Binding Options.ImageSaturation, StringFormat={}{0} %}'/>
          <TextBlock Text='{DynamicResource LOCPH_ImageSaturation}'/>
        </DockPanel>
        <Slider Width='460' Minimum='0' Maximum='200' TickFrequency='1' IsSnapToTickEnabled='True'
                Value='{Binding Options.ImageSaturation}' Margin='0,4,0,12'/>
        <DockPanel>
          <TextBlock DockPanel.Dock='Right' Text='{Binding Options.ImageTint, StringFormat={}{0} %}'/>
          <TextBlock Text='{DynamicResource LOCPH_ImageTint}'/>
        </DockPanel>
        <Slider Width='460' Minimum='0' Maximum='80' TickFrequency='1' IsSnapToTickEnabled='True'
                Value='{Binding Options.ImageTint}' Margin='0,4,0,12'/>
        <DockPanel>
          <TextBlock DockPanel.Dock='Right' Text='{Binding Options.ImageVignette, StringFormat={}{0} %}'/>
          <TextBlock Text='{DynamicResource LOCPH_ImageVignette}'/>
        </DockPanel>
        <Slider Width='460' Minimum='0' Maximum='100' TickFrequency='1' IsSnapToTickEnabled='True'
                Value='{Binding Options.ImageVignette}' Margin='0,4,0,12'/>
      </StackPanel>
      <StackPanel>
        <StackPanel.Style>
          <Style TargetType='StackPanel'>
            <Setter Property='Visibility' Value='Collapsed'/>
            <Style.Triggers>
              <DataTrigger Binding='{Binding SelectedIndex, ElementName=ModeBox}' Value='3'>
                <Setter Property='Visibility' Value='Visible'/>
              </DataTrigger>
            </Style.Triggers>
          </Style>
        </StackPanel.Style>
      <TextBlock Text='{DynamicResource LOCPH_Particles}' Margin='0,0,0,6'/>
      <ComboBox SelectedIndex='{Binding Options.Particles}' Margin='0,0,0,16'>
        <ComboBoxItem Content='{DynamicResource LOCPH_Particle0}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_Particle1}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_Particle2}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_Particle3}'/>
      </ComboBox>
      <TextBlock Text='{DynamicResource LOCPH_BgAnimation}' Margin='0,0,0,6'/>
      <ComboBox SelectedIndex='{Binding Options.OwnStyle}' Margin='0,0,0,16'>
        <ComboBoxItem Content='{DynamicResource LOCPH_BgStyle0}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_BgStyle1}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_BgStyle2}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_BgStyle3}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_BgStyle4}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_BgStyle5}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_BgStyle6}'/>
      </ComboBox>
      <TextBlock Text='{DynamicResource LOCPH_BgColor}' Margin='0,0,0,8'/>
      <WrapPanel>
        <Button Tag='color:#3D2F5A' ToolTip='#3D2F5A' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#3D2F5A'/>
        <Button Tag='color:#1F3A6B' ToolTip='#1F3A6B' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#1F3A6B'/>
        <Button Tag='color:#0F4C5C' ToolTip='#0F4C5C' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#0F4C5C'/>
        <Button Tag='color:#1E5138' ToolTip='#1E5138' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#1E5138'/>
        <Button Tag='color:#6B2737' ToolTip='#6B2737' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#6B2737'/>
        <Button Tag='color:#7A4419' ToolTip='#7A4419' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#7A4419'/>
        <Button Tag='color:#5A2D66' ToolTip='#5A2D66' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#5A2D66'/>
        <Button Tag='color:#2B2F36' ToolTip='#2B2F36' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#2B2F36'/>
        <Button Tag='color:#101014' ToolTip='#101014' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#101014'/>
      </WrapPanel>
      <Button Content='{DynamicResource LOCPH_BgPick}' Tag='color:pick' HorizontalAlignment='Left' Padding='14,6' Margin='0,0,0,18'/>
      <DockPanel>
        <TextBlock DockPanel.Dock='Right' Text='{Binding Options.OwnStrength, StringFormat={}{0} %}'/>
        <TextBlock Text='{DynamicResource LOCPH_BgStrength}'/>
      </DockPanel>
      <Slider Width='460' Minimum='10' Maximum='100' TickFrequency='5' IsSnapToTickEnabled='True'
              Value='{Binding Options.OwnStrength}' Margin='0,4,0,16'/>
      <DockPanel>
        <TextBlock DockPanel.Dock='Right' Text='{Binding Options.OwnSpeed, StringFormat={}{0} %}'/>
        <TextBlock Text='{DynamicResource LOCPH_BgSpeed}'/>
      </DockPanel>
      <Slider Width='460' Minimum='25' Maximum='300' TickFrequency='5' IsSnapToTickEnabled='True'
              Value='{Binding Options.OwnSpeed}' Margin='0,4,0,16'/>
      </StackPanel>
      <StackPanel>
        <StackPanel.Style>
          <Style TargetType='StackPanel'>
            <Setter Property='Visibility' Value='Collapsed'/>
            <Style.Triggers>
              <DataTrigger Binding='{Binding SelectedIndex, ElementName=ModeBox}' Value='4'>
                <Setter Property='Visibility' Value='Visible'/>
              </DataTrigger>
            </Style.Triggers>
          </Style>
        </StackPanel.Style>
      <TextBlock Text='{DynamicResource LOCPH_Particles}' Margin='0,0,0,6'/>
      <ComboBox SelectedIndex='{Binding Options.ImageParticles}' Margin='0,0,0,16'>
        <ComboBoxItem Content='{DynamicResource LOCPH_Particle0}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_Particle1}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_Particle2}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_Particle3}'/>
      </ComboBox>
      <TextBlock Text='{DynamicResource LOCPH_BgAnimation}' Margin='0,0,0,6'/>
      <ComboBox SelectedIndex='{Binding Options.ImageStyle}' Margin='0,0,0,16'>
        <ComboBoxItem Content='{DynamicResource LOCPH_BgStyle0}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_BgStyle1}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_BgStyle2}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_BgStyle3}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_BgStyle4}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_BgStyle5}'/>
        <ComboBoxItem Content='{DynamicResource LOCPH_BgStyle6}'/>
      </ComboBox>
      <TextBlock Text='{DynamicResource LOCPH_BgColor}' Margin='0,0,0,8'/>
      <WrapPanel>
        <Button Tag='color:#3D2F5A' ToolTip='#3D2F5A' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#3D2F5A'/>
        <Button Tag='color:#1F3A6B' ToolTip='#1F3A6B' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#1F3A6B'/>
        <Button Tag='color:#0F4C5C' ToolTip='#0F4C5C' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#0F4C5C'/>
        <Button Tag='color:#1E5138' ToolTip='#1E5138' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#1E5138'/>
        <Button Tag='color:#6B2737' ToolTip='#6B2737' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#6B2737'/>
        <Button Tag='color:#7A4419' ToolTip='#7A4419' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#7A4419'/>
        <Button Tag='color:#5A2D66' ToolTip='#5A2D66' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#5A2D66'/>
        <Button Tag='color:#2B2F36' ToolTip='#2B2F36' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#2B2F36'/>
        <Button Tag='color:#101014' ToolTip='#101014' Width='40' Height='30' Margin='0,0,8,8' Cursor='Hand' Template='{StaticResource Swatch}' Background='#101014'/>
      </WrapPanel>
      <Button Content='{DynamicResource LOCPH_BgPick}' Tag='color:pick' HorizontalAlignment='Left' Padding='14,6' Margin='0,0,0,18'/>
      <DockPanel>
        <TextBlock DockPanel.Dock='Right' Text='{Binding Options.ImageStrength, StringFormat={}{0} %}'/>
        <TextBlock Text='{DynamicResource LOCPH_BgStrength}'/>
      </DockPanel>
      <Slider Width='460' Minimum='10' Maximum='100' TickFrequency='5' IsSnapToTickEnabled='True'
              Value='{Binding Options.ImageStrength}' Margin='0,4,0,16'/>
      <DockPanel>
        <TextBlock DockPanel.Dock='Right' Text='{Binding Options.ImageSpeed, StringFormat={}{0} %}'/>
        <TextBlock Text='{DynamicResource LOCPH_BgSpeed}'/>
      </DockPanel>
      <Slider Width='460' Minimum='25' Maximum='300' TickFrequency='5' IsSnapToTickEnabled='True'
              Value='{Binding Options.ImageSpeed}' Margin='0,4,0,16'/>
      </StackPanel>
    </StackPanel>
  </StackPanel>
      </ScrollViewer>
    </TabItem>
    <TabItem Header='{DynamicResource LOCPH_TabMisc}'>
      <ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'>
  <StackPanel Margin='10,14,24,24' MaxWidth='460' HorizontalAlignment='Left'>
    <TextBlock Text='{DynamicResource LOCPH_GamePass}' FontWeight='Bold' Margin='0,0,0,14'/>
    <DockPanel>
      <TextBlock DockPanel.Dock='Right' Text='{Binding Options.GamePassCount}'/>
      <TextBlock Text='{DynamicResource LOCPH_SetGameCount}'/>
    </DockPanel>
    <Slider Width='460' Minimum='1' Maximum='20' TickFrequency='1' IsSnapToTickEnabled='True'
            Value='{Binding Options.GamePassCount}' Margin='0,4,0,12'/>
    <CheckBox Content='{DynamicResource LOCPH_SubsGamePass}' IsChecked='{Binding Options.SubsGamePass}' Margin='0,0,0,8'/>
    <CheckBox Content='{DynamicResource LOCPH_SubsEa}' IsChecked='{Binding Options.SubsEa}' Margin='0,0,0,3'/>
    <TextBlock Text='{DynamicResource LOCPH_SubsEaHint}' TextWrapping='Wrap' Opacity='0.7' Margin='24,0,0,10'/>
    <CheckBox Content='{DynamicResource LOCPH_SubsUbisoft}' IsChecked='{Binding Options.SubsUbisoft}' Margin='0,0,0,3'/>
    <TextBlock Text='{DynamicResource LOCPH_SubsUbisoftHint}' TextWrapping='Wrap' Opacity='0.7' Margin='24,0,0,10'/>
    <CheckBox Content='{DynamicResource LOCPH_SubsPrime}' IsChecked='{Binding Options.SubsPrime}' Margin='0,0,0,22'/>
    <TextBlock Text='{DynamicResource LOCPH_Unlocks}' FontWeight='Bold' Margin='0,0,0,10'/>
    <DockPanel>
      <TextBlock DockPanel.Dock='Right' Text='{Binding Options.UnlockCount}'/>
      <TextBlock Text='{DynamicResource LOCPH_SetUnlockCount}'/>
    </DockPanel>
    <Slider Width='460' Minimum='1' Maximum='20' TickFrequency='1' IsSnapToTickEnabled='True'
            Value='{Binding Options.UnlockCount}' Margin='0,4,0,0'/>
    <CheckBox Content='{DynamicResource LOCPH_SetDetailAch}' IsChecked='{Binding Options.DetailAchievements}' Margin='0,22,0,8'/>
  </StackPanel>
      </ScrollViewer>
    </TabItem>
    <TabItem Header='{DynamicResource LOCPH_TabInfo}'>
      <ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'>
  <DockPanel>
  <Image x:Name='InfoLogo' DockPanel.Dock='Right' Width='132' Height='129' VerticalAlignment='Top' Margin='0,14,24,0'
         RenderOptions.BitmapScalingMode='HighQuality'/>
  <StackPanel Margin='10,14,24,24' MaxWidth='460' HorizontalAlignment='Left'>
    <TextBlock Text='Playnite Home' FontSize='22' FontWeight='Bold'/>
    <TextBlock Text='{Binding VersionText, Mode=OneWay}' Margin='0,2,0,6' Opacity='0.7'/>
    <TextBlock Text='{Binding UpdateStatus, Mode=OneWay}' TextWrapping='Wrap' Margin='0,0,0,8'/>
    <Button Content='{DynamicResource LOCPH_UpdateInstall}' Tag='update' Visibility='{Binding UpdateVisibility, Mode=OneWay}'
            IsEnabled='{Binding UpdateIdle, Mode=OneWay}' HorizontalAlignment='Left' Padding='14,6' Margin='0,0,0,14'/>
    <TextBlock Text='{DynamicResource LOCPH_InfoAbout}' TextWrapping='Wrap' Margin='0,0,0,14'/>
    <Button Content='{DynamicResource LOCPH_InfoGitHub}' Tag='https://github.com/Dixon40/PlayniteHome' HorizontalAlignment='Left' Padding='14,6' Margin='0,0,0,10'/>
    <Button Content='{DynamicResource LOCPH_InfoLog}' Tag='log' HorizontalAlignment='Left' Padding='14,6' Margin='0,0,0,10'/>
    <Button Content='{DynamicResource LOCPH_WhatsNew}' Tag='whatsnew' HorizontalAlignment='Left' Padding='14,6' Margin='0,0,0,10'/>
    <CheckBox Content='{DynamicResource LOCPH_SetWhatsNew}' IsChecked='{Binding Options.ShowWhatsNew}' Margin='0,0,0,22'/>
    <TextBlock Text='{DynamicResource LOCPH_InfoAddons}' FontWeight='Bold' Margin='0,0,0,10'/>
    <TextBlock Text='{DynamicResource LOCPH_InfoAchievements}' TextWrapping='Wrap' Margin='0,0,0,3'/>
    <TextBlock Text='{Binding AchievementsState, Mode=OneWay}' FontWeight='SemiBold' TextWrapping='Wrap' Margin='0,0,0,7'/>
    <Button Content='{DynamicResource LOCPH_InfoAchievementsButton}' Tag='https://github.com/justin-delano/PlayniteAchievements' HorizontalAlignment='Left' Padding='14,6' Margin='0,0,0,16'/>
    <TextBlock Text='{DynamicResource LOCPH_InfoActivity}' TextWrapping='Wrap' Margin='0,0,0,3'/>
    <TextBlock Text='{Binding ActivityState, Mode=OneWay}' FontWeight='SemiBold' TextWrapping='Wrap' Margin='0,0,0,7'/>
    <Button Content='{DynamicResource LOCPH_InfoActivityButton}' Tag='https://github.com/Lacro59/playnite-gameactivity-plugin' HorizontalAlignment='Left' Padding='14,6' Margin='0,0,0,16'/>
    <TextBlock Text='{DynamicResource LOCPH_InfoFork}' TextWrapping='Wrap' Margin='0,0,0,3'/>
    <TextBlock Text='{Binding HltbState, Mode=OneWay}' FontWeight='SemiBold' TextWrapping='Wrap' Margin='0,0,0,7'/>
    <Button Content='{DynamicResource LOCPH_InfoForkButton}' Tag='https://github.com/Walteppich/playnite-howlongtobeat-plugin/releases/tag/v3.13-sdk615' HorizontalAlignment='Left' Padding='14,6' Margin='0,0,0,10'/>
    <Button Content='{DynamicResource LOCPH_InfoHltbButton}' Tag='https://github.com/Lacro59/playnite-howlongtobeat-plugin' HorizontalAlignment='Left' Padding='14,6' Margin='0,0,0,16'/>
    <TextBlock Text='{DynamicResource LOCPH_InfoShots}' TextWrapping='Wrap' Margin='0,0,0,3'/>
    <TextBlock Text='{Binding ShotsState, Mode=OneWay}' FontWeight='SemiBold' TextWrapping='Wrap' Margin='0,0,0,7'/>
    <Button Content='{DynamicResource LOCPH_InfoShotsButton}' Tag='https://github.com/HerrKnarz/Playnite-Extensions' HorizontalAlignment='Left' Padding='14,6' Margin='0,0,0,16'/>
    <TextBlock Text='{DynamicResource LOCPH_InfoOwnShots}' TextWrapping='Wrap' Margin='0,0,0,3'/>
    <TextBlock Text='{Binding OwnShotsState, Mode=OneWay}' FontWeight='SemiBold' TextWrapping='Wrap' Margin='0,0,0,7'/>
    <Button Content='{DynamicResource LOCPH_InfoOwnShotsButton}' Tag='https://github.com/Lacro59/playnite-screenshotsvisualizer-plugin' HorizontalAlignment='Left' Padding='14,6' Margin='0,0,0,16'/>
    <TextBlock Text='{DynamicResource LOCPH_InfoLogo}' TextWrapping='Wrap' Margin='0,0,0,3'/>
    <TextBlock Text='{Binding LogoState, Mode=OneWay}' FontWeight='SemiBold' TextWrapping='Wrap' Margin='0,0,0,7'/>
    <Button Content='{DynamicResource LOCPH_InfoLogoButton}' Tag='https://github.com/darklinkpower/PlayniteExtensionsCollection' HorizontalAlignment='Left' Padding='14,6' Margin='0,0,0,22'/>
    <TextBlock Text='{DynamicResource LOCPH_InfoSources}' FontWeight='Bold' Margin='0,0,0,10'/>
    <TextBlock Text='GamerPower.com · Microsoft / Xbox' TextWrapping='Wrap'/>
    <TextBlock Text='{DynamicResource LOCPH_BgCredit}' TextWrapping='Wrap' Margin='0,6,0,0'/>
  </StackPanel>
  </DockPanel>
      </ScrollViewer>
    </TabItem>
  </TabControl>
  </DockPanel>
</UserControl>";
            var view = (UserControl)XamlReader.Parse(xaml);
            ShowLogo(view.FindName("InfoLogo") as System.Windows.Controls.Image, "Logo.png");
            if (OpenInfoTab)
            {
                OpenInfoTab = false;
                ((TabControl)view.FindName("Tabs")).SelectedIndex = 4;
            }

            view.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(Move));
            ConnectPreview(view);
            return view;
        }
    }
}
