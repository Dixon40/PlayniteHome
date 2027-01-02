using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;

namespace PlayniteHome
{
    // Eine Zeile in der Store-Liste
    public class StoreItem
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public string PlayedText { get; set; }
        public Visibility InstalledVisibility { get; set; }
        public string StoreName { get; set; }
        public Visibility StoreVisibility { get; set; } // nur unter "Alles"
        internal Game Game;
    }

    // Sortierung und Zeilen eines Stores, Key "All" steht fuer die Liste unter "Alles"
    public class StoreOption
    {
        public string Key { get; set; }
        public string Sort { get; set; }
        public int Lines { get; set; }
    }

    // Store-Ansicht: Spiele einer Bibliothek (Steam, Epic, ...) als Cover-Reihe oder als Liste.
    // Offen ersetzt sie die normalen Cover-Reihen
    internal partial class HomeView
    {
        private class Store
        {
            public string Key;
            public string Name;
            public List<Game> Games;
        }

        // Cover-Reihe eines Stores. Einzeln gewaehlt gibt es eine davon, unter "Alles" eine je Store
        private class StoreRow
        {
            public string Key;
            public string State; // aendert sich etwas daran, wird die Reihe neu aufgebaut
            public string View; // Sortierung und Filter; gleich geblieben heisst: gleiche Seite zeigen
            public CoverRowView Row;
            public Button Sort; // nur unter "Alles"
            public List<Game> Games;
            public ObservableCollection<GameCard> Cards = new ObservableCollection<GameCard>();
            public List<Game> Kept = new List<Game>(); // Spiele, deren Cover im Speicher bleiben
            public int Request;
            public bool Folded;
            public bool Near; // zu sehen oder kurz davor
        }

        private const int CoverBatch = 12;
        private const string AllStores = "All";

        private List<Store> stores = new List<Store>();
        private readonly List<StoreRow> storeRows = new List<StoreRow>();
        private bool rowsFreed; // die normalen Reihen sind verdeckt und haben keine Cover geladen
        private string storeKey; // gewaehlter Store oder AllStores
        private string storeListState; // was die Liste gerade zeigt
        private string storeListView;
        private Game storeInfoGame;
        private Popup storeMenu;
        private char? storeLetter; // nur Spiele mit diesem Buchstaben, null zeigt alle
        private Game storeHovered;
        private DispatcherTimer storeInfoTimer;
        private int storeInfoRequest;

        private bool StoreShown
        {
            get { return settings.Options.StoreOpen && settings.Options.ShowStores && !editing && stores.Count > 0; }
        }

        private void InitStores()
        {
            InitStoreInfo();
            Find<Button>("StoreViewButton").Click += (x, e) => Run(() => ChangeStore(o => o.StoreOpen = !o.StoreOpen));
            Find<Button>("StoreCovers").Click += (x, e) => Run(() => ChangeStore(o => o.StoreAsList = false));
            Find<Button>("StoreAsList").Click += (x, e) => Run(() => ChangeStore(o => o.StoreAsList = true));
            Find<Button>("StoreInstalled").Click += (x, e) => Run(() => ChangeStore(o => o.StoreInstalledOnly = !o.StoreInstalledOnly));
            foreach (var name in new[] { "Name", "LastPlayed", "Playtime" })
            {
                var sort = name;
                Find<Button>("StoreSort" + sort).Click += (x, e) => Run(() => SortStore(storeKey, sort));
            }

            // Cover nur fuer Reihen laden, die zu sehen sind
            Find<ScrollViewer>("MainScroll").ScrollChanged += (x, e) => Run(UpdateNearRows);
            Find<StackPanel>("StoreHost").IsVisibleChanged += (x, e) => UpdateNearRowsLater();
            view.Unloaded += (x, e) => CloseStoreMenu();
        }

        private void ChangeStore(Action<HomeOptions> change)
        {
            change(settings.Options);
            settings.EndEdit(); // speichert den Zustand
            ShowRows();
        }

        private StoreOption StoreOptionFor(string key)
        {
            var options = settings.Options;
            return (options.StoreOptions ?? new List<StoreOption>()).FirstOrDefault(o => o.Key == key)
                ?? new StoreOption { Key = key, Sort = options.StoreSort, Lines = options.StoreLines };
        }

        private void ChangeStoreOption(string key, Action<StoreOption> change)
        {
            ChangeStore(o =>
            {
                var option = StoreOptionFor(key);
                o.StoreOptions = (o.StoreOptions ?? new List<StoreOption>()).Where(x => x.Key != key).Concat(new[] { option }).ToList();
                change(option);
            });
        }

        private void SortStore(string key, string sort)
        {
            ChangeStoreOption(key, o => o.Sort = sort);
        }

        // Nach Playnites Feld "Bibliothek", der groesste Store zuerst
        private void LoadStores(List<Game> games)
        {
            stores = games.GroupBy(g => g.PluginId)
                .Select(g => new Store { Key = g.Key.ToString(), Name = StoreName(g.Key, g), Games = g.ToList() })
                .OrderByDescending(s => s.Games.Count)
                .ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        // Quelle fuer Banner, Details und Statistik. Ohne Quelle zaehlt die Bibliothek, ohne beides "Lokal"
        private string SourceName(Game game)
        {
            return game.Source != null ? game.Source.Name : StoreName(game.PluginId, new[] { game });
        }

        private string StoreName(Guid library, IEnumerable<Game> games)
        {
            if (library == Guid.Empty)
            {
                return Loc.T("LOCPH_StoreLocal"); // ohne Bibliothek, meist von Hand hinzugefuegt
            }

            var plugin = api.Addons == null ? null
                : api.Addons.Plugins.OfType<LibraryPlugin>().FirstOrDefault(p => p.Id == library);
            if (plugin != null)
            {
                return plugin.Name;
            }

            // Bibliothek deinstalliert oder abgeschaltet: haeufigste Quelle ihrer Spiele
            var source = games.Where(g => g.Source != null).GroupBy(g => g.Source.Name)
                .OrderByDescending(g => g.Count()).FirstOrDefault();
            return source == null ? Loc.T("LOCPH_StoreUnknown") : source.Key;
        }

        // Letzter Schritt von ShowRows
        private void ShowStoreView()
        {
            var open = StoreShown;
            FreeRows(open);
            ShowPart("StoreViewButton", settings.Options.ShowStores && !editing && stores.Count > 0);
            MarkTab("StoreViewButton", open);
            ShowPart("StorePanel", open);
            ShowPart("RowHost", !open);
            if (!open)
            {
                CloseStore();
                return;
            }

            Find<Border>("RecentFrame").Style = null;
            ShowPart("RowTabs", false);
            // Beide unmarkiert, ein Klick fuehrt zurueck zu den Reihen
            ShowPart("ViewSwitch", true);
            MarkView(Find<Button>("TabsViewButton"), false);
            MarkView(Find<Button>("ListViewButton"), false);

            var all = settings.Options.StoreKey == AllStores && stores.Count > 1;
            var store = all
                ? new Store { Key = AllStores, Name = Loc.T("LOCPH_StoreEverything"), Games = stores.SelectMany(s => s.Games).ToList() }
                : stores.FirstOrDefault(s => s.Key == settings.Options.StoreKey) ?? stores[0];
            storeKey = store.Key;
            ShowStoreTabs();
            ShowStore(store, all);
        }

        // Solange die Store-Ansicht die normalen Reihen verdeckt, brauchen sie keine Cover
        private void FreeRows(bool free)
        {
            if (free == rowsFreed)
            {
                return;
            }

            rowsFreed = free;
            foreach (var row in rows)
            {
                FillRow(row, row.Games);
            }

            TrimCovers();
        }

        private void CloseStore()
        {
            CloseStoreMenu();
            RemoveStoreRows(r => true);
            ClearStoreList();
        }

        private void RemoveStoreRows(Func<StoreRow, bool> match)
        {
            foreach (var row in storeRows.Where(match).ToList())
            {
                row.Request++; // laufendes Laden verwerfen
                row.Row.Stepper.MoveTo(null);
                Find<StackPanel>("StoreHost").Children.Remove(row.Row.Root);
                storeRows.Remove(row);
            }

            TrimCovers();
        }

        private void ClearStoreList()
        {
            storeInfoTimer.Stop();
            storeInfoRequest++;
            storeHovered = null;
            storeInfoGame = null;
            storeLetter = null;
            storeListState = null;
            storeListView = null;
            Find<ItemsControl>("StoreItems").ItemsSource = null;
            Find<Border>("StoreInfoCover").Background = null;
        }

        private void ShowStoreTabs()
        {
            var tabs = Find<WrapPanel>("StoreTabs");
            tabs.Children.Clear();
            if (stores.Count > 1)
            {
                // Etwas Abstand, denn "Alles" ist selbst kein Store
                var all = AddStoreTab(tabs, AllStores, Loc.T("LOCPH_StoreEverything"), stores.Sum(s => s.Games.Count), 18);
                all.SetResourceReference(FrameworkElement.ToolTipProperty, "LOCPH_StoreEverythingTip");
            }

            foreach (var store in stores)
            {
                AddStoreTab(tabs, store.Key, store.Name, store.Games.Count, 6);
            }
        }

        private Button AddStoreTab(Panel tabs, string key, string name, int count, double gap)
        {
            var tab = new Button
            {
                Style = (Style)view.Resources["Flat"],
                Content = StoreTabContent(name, count),
                Padding = new Thickness(14, 5, 10, 6),
                Margin = new Thickness(0, 0, gap, 6)
            };
            MarkTab(tab, key == storeKey);
            tab.Click += (x, e) => Run(() => ChangeStore(o =>
            {
                o.StoreKey = key;
                storeLetter = null;
            }));
            tabs.Children.Add(tab);
            return tab;
        }

        // Name und Spielezahl als kleines Schildchen. Der Ton kommt von der Schriftfarbe,
        // so bleibt es auch auf dem blauen, gewaehlten Knopf zu sehen
        private static UIElement StoreTabContent(string name, int count)
        {
            var fill = new Border { CornerRadius = new CornerRadius(9), Opacity = 0.14 };
            fill.SetBinding(Border.BackgroundProperty, new Binding("Foreground")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1)
            });
            var badge = new Grid { Margin = new Thickness(8, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            badge.Children.Add(fill);
            badge.Children.Add(new TextBlock { Text = count.ToString(), FontSize = 12.5, Margin = new Thickness(8, 1, 8, 2) });

            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            line.Children.Add(badge);
            return line;
        }

        private List<Game> SortedGames(Store store)
        {
            var sort = StoreOptionFor(store.Key).Sort;
            var games = store.Games.Where(g => !settings.Options.StoreInstalledOnly || g.IsInstalled)
                .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase);
            return (sort == "LastPlayed" ? games.OrderByDescending(g => g.LastActivity)
                : sort == "Playtime" ? games.OrderByDescending(g => g.Playtime) : games).ToList();
        }

        private string GamesState(IEnumerable<Game> games)
        {
            return string.Join("|", games.Select(g => g.Id + g.Name + g.CoverImage + g.Playtime + g.IsInstalled + IsDone(g) + g.Favorite));
        }

        private void ShowStore(Store store, bool all)
        {
            var options = settings.Options;
            var asRows = all && !options.StoreAsList; // dann hat jede Reihe ihre eigene Sortierung
            var sort = StoreOptionFor(store.Key).Sort;
            MarkTab("StoreCovers", !options.StoreAsList);
            MarkTab("StoreAsList", options.StoreAsList);
            MarkTab("StoreInstalled", options.StoreInstalledOnly);
            MarkTab("StoreSortName", sort != "LastPlayed" && sort != "Playtime");
            MarkTab("StoreSortLastPlayed", sort == "LastPlayed");
            MarkTab("StoreSortPlaytime", sort == "Playtime");
            foreach (var part in new[] { "StoreSortLabel", "StoreSortName", "StoreSortLastPlayed", "StoreSortPlaytime" })
            {
                ShowPart(part, !asRows);
            }

            var games = SortedGames(store);
            Find<TextBlock>("StoreTitle").Text = store.Name;
            Find<TextBlock>("StoreCount").Text = games.Count.ToString();
            Find<TextBlock>("StoreEmpty").Text = Loc.T(all ? "LOCPH_StoreNoneInstalled" : "LOCPH_StoreNoGames");
            ShowPart("StoreEmpty", games.Count == 0);
            ShowPart("StoreHost", !options.StoreAsList && games.Count > 0);
            ShowPart("StoreListPart", options.StoreAsList && games.Count > 0);

            if (!options.StoreAsList && games.Count > 0)
            {
                ClearStoreList();
                ShowStoreRows(asRows ? stores : new List<Store> { store }, asRows);
                return;
            }

            RemoveStoreRows(r => true);
            // Hat sich nichts geaendert, bleibt die Liste samt Scrollposition stehen
            var state = store.Key + sort + options.StoreInstalledOnly + GamesState(games);
            if (state != storeListState)
            {
                storeListState = state;
                ShowStoreList(games, sort);
            }
        }

        private void ShowStoreList(List<Game> games, string sort)
        {
            // Buchstaben helfen nur, wenn die Liste nach dem Namen sortiert ist
            var byName = sort != "LastPlayed" && sort != "Playtime";
            var names = byName ? games.Select(g => FirstLetter(g.Name ?? "")).ToList() : new List<char>();
            if (storeLetter != null && !names.Contains(storeLetter.Value))
            {
                storeLetter = null;
            }

            var letters = Find<WrapPanel>("StoreLetters");
            letters.Children.Clear();
            ShowPart("StoreLetters", byName);
            AddStoreLetter(letters, Loc.T("LOCPH_StoreAll"), null, games, sort);
            foreach (var letter in names.Distinct().OrderBy(x => x))
            {
                AddStoreLetter(letters, letter.ToString(CultureInfo.InvariantCulture), letter, games, sort);
            }

            var list = Find<ItemsControl>("StoreItems");
            var scroll = list.Template == null ? null : list.Template.FindName("ListScroll", list) as ScrollViewer;
            var shown = storeKey + sort + settings.Options.StoreInstalledOnly + storeLetter;
            // Nach dem Spielen oder Aktualisieren an derselben Stelle bleiben
            var same = shown == storeListView;
            var position = same && scroll != null ? scroll.VerticalOffset : 0;
            storeListView = shown;
            var all = storeKey == AllStores;
            var items = games.Where(g => storeLetter == null || FirstLetter(g.Name ?? "") == storeLetter).Select(g => new StoreItem
            {
                Id = g.Id,
                Game = g,
                Name = g.Name,
                StoreName = all ? StoreOf(g) : "",
                StoreVisibility = all ? Visibility.Visible : Visibility.Collapsed,
                PlayedText = g.Playtime == 0 ? "" : FormatTime(g.Playtime),
                InstalledVisibility = g.IsInstalled ? Visibility.Visible : Visibility.Collapsed
            }).ToList();
            list.ItemsSource = items;
            if (scroll != null)
            {
                scroll.ScrollToVerticalOffset(position);
            }

            // Ohne Maus auf der Liste steht rechts das erste Spiel, dann ist das Feld nie leer
            if (items.Count > 0)
            {
                var before = same ? items.FirstOrDefault(i => i.Game == storeInfoGame) : null;
                ShowStoreInfo((before ?? items[0]).Game);
            }
        }

        private string StoreOf(Game game)
        {
            var key = game.PluginId.ToString();
            var store = stores.FirstOrDefault(s => s.Key == key);
            return store == null ? "" : store.Name;
        }

        // Ein Klick zeigt nur Spiele mit diesem Buchstaben, noch ein Klick wieder alle
        private void AddStoreLetter(Panel letters, string text, char? letter, List<Game> games, string sort)
        {
            var button = LetterButton(text, () =>
            {
                storeLetter = letter == storeLetter ? null : letter;
                ShowStoreList(games, sort);
            });
            MarkTab(button, letter == storeLetter);
            letters.Children.Add(button);
        }

        private void InitStoreInfo()
        {
            // Erst kurz stehen bleiben, sonst laedt jedes Spiel, ueber das die Maus huscht
            storeInfoTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            storeInfoTimer.Tick += (x, e) => Run(() =>
            {
                storeInfoTimer.Stop();
                if (storeHovered != null)
                {
                    ShowStoreInfo(storeHovered);
                }
            });
            view.Unloaded += (x, e) => storeInfoTimer.Stop();
            var list = Find<ItemsControl>("StoreItems");
            list.MouseMove += (x, e) => HoverStoreItem(e.OriginalSource);
            list.MouseLeave += (x, e) => HoverStoreItem(null);
            list.GotKeyboardFocus += (x, e) => HoverStoreItem(e.OriginalSource);

            // In einem schmalen Fenster braucht die Liste den Platz selbst
            var area = Find<Grid>("StoreListArea");
            area.SizeChanged += (x, e) =>
            {
                if (!e.WidthChanged)
                {
                    return;
                }

                var wide = e.NewSize.Width >= 640;
                area.Height = wide ? area.MaxHeight : double.NaN;
                ShowPart("StoreInfo", wide);
                Find<ColumnDefinition>("StoreInfoColumn").Width = new GridLength(wide ? 10 : 0, GridUnitType.Star);
            };
        }

        private void HoverStoreItem(object source)
        {
            var element = source as FrameworkElement;
            var item = element == null ? null : element.DataContext as StoreItem;
            var game = item == null ? null : item.Game;
            if (game == storeHovered)
            {
                return;
            }

            storeHovered = game;
            storeInfoTimer.Stop();
            if (game != null)
            {
                storeInfoTimer.Start();
            }
        }

        private async void ShowStoreInfo(Game game)
        {
            try
            {
                var request = ++storeInfoRequest;
                storeInfoGame = game;
                Find<TextBlock>("StoreInfoName").Text = game.Name;
                ShowStar("StoreInfoStar", game);
                var facts = Find<StackPanel>("StoreInfoFacts");
                facts.Children.Clear();
                AddFact(facts, "LOCPH_Store", storeKey == AllStores ? StoreOf(game) : null);
                AddFact(facts, "LOCPH_StoreFactState", Loc.T(game.IsInstalled ? "LOCPH_NextInstalled" : "LOCPH_NextNotInstalled"));
                AddFact(facts, "LOCPH_SortPlaytime", game.Playtime == 0 ? Loc.T("LOCPH_StoreNeverPlayed") : FormatTime(game.Playtime));
                AddFact(facts, "LOCPH_SortLastPlayed", game.LastActivity == null ? null : Loc.Date(game.LastActivity.Value));
                var hltb = HltbStore.Get(HltbStore.Folder(api), game.Id);
                AddFact(facts, "LOCPH_StoreFactHltb", hltb == null || hltb.Main <= 0 ? null : Hours(hltb.Main));
                AddFact(facts, "LOCPH_StoreFactYear", game.ReleaseYear == null ? null : game.ReleaseYear.ToString());
                AddFact(facts, "LOCPH_StoreFactDeveloper", game.Developers == null ? null : string.Join(", ", game.Developers.Take(2).Select(d => d.Name)));
                AddFact(facts, "LOCPH_StatsGenres", game.Genres == null ? null : string.Join(", ", game.Genres.Take(3).Select(g => g.Name)));
                Find<TextBlock>("StoreInfoText").Text = PlainText(game.Description);

                var cover = Find<Border>("StoreInfoCover");
                cover.Background = null;
                var path = game.CoverImage;
                var image = await Task.Run(() => LoadImage(path, 400));
                await gate.Awake;
                if (request == storeInfoRequest && image != null)
                {
                    cover.Background = new ImageBrush(image) { Stretch = Stretch.Fill };
                }
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Spielinfo in der Store-Liste nicht anzeigbar");
            }
        }

        private static void AddFact(Panel facts, string label, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return;
            }

            var line = new TextBlock
            {
                FontSize = 13.5,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                LineHeight = 19,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                MaxHeight = 38,
                Margin = new Thickness(0, 0, 0, 7)
            };
            var name = new Run(Loc.T(label) + ":  ");
            name.SetResourceReference(TextElement.ForegroundProperty, "PhMuted");
            line.Inlines.Add(name);
            line.Inlines.Add(new Run(value));
            facts.Children.Add(line);
        }

        // Anfang der Beschreibung ohne Formatierung; die gespeicherte Beschreibung bleibt, wie sie ist
        internal static string PlainText(string html)
        {
            var text = Regex.Replace(html ?? "", @"<(style|script)\b.*?</\1>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            text = WebUtility.HtmlDecode(Regex.Replace(text, "<[^>]*>", " "));
            text = Regex.Replace(text, @"\s+", " ").Trim();
            return text.Length > 900 ? text.Substring(0, 900) + "..." : text;
        }

        // Unveraenderte Reihen bleiben stehen, nur die uebrigen werden neu aufgebaut
        private void ShowStoreRows(List<Store> shown, bool all)
        {
            var options = settings.Options;
            var host = Find<StackPanel>("StoreHost");
            var next = new List<StoreRow>();
            foreach (var store in shown)
            {
                var games = SortedGames(store);
                if (games.Count == 0)
                {
                    continue; // "Nur installierte"
                }

                var option = StoreOptionFor(store.Key);
                var filter = option.Sort + options.StoreInstalledOnly;
                var state = store.Name + all + filter + option.Lines + options.CoverHover + options.CoverPlayButton + options.CoverPlaytime + options.EditGames + GamesState(games);
                var old = storeRows.FirstOrDefault(r => r.Key == store.Key);
                if (old == null || old.State != state)
                {
                    var row = CreateStoreRow(store, games, option, all);
                    row.State = state;
                    row.View = filter;
                    if (old != null)
                    {
                        // Bis zum ersten Anordnen behalten, dann blinkt nichts
                        row.Kept = old.Kept;
                        row.Near = old.Near;
                        row.Row.StartAt = old.View == filter ? old.Row.StartAt : 0;
                    }

                    AddStoreCards(row, row.Row.StartAt + 2 * row.Row.PageSize);
                    old = row;
                }

                next.Add(old);
            }

            var removed = storeRows.Where(r => !next.Contains(r)).ToList();
            storeRows.AddRange(next.Where(r => !storeRows.Contains(r)));
            RemoveStoreRows(removed.Contains);
            storeRows.Clear();
            storeRows.AddRange(next);
            for (var i = 0; i < next.Count; i++)
            {
                var root = next[i].Row.Root;
                if (i >= host.Children.Count || host.Children[i] != root)
                {
                    host.Children.Remove(root);
                    host.Children.Insert(i, root);
                }

                ShowStoreHeader(next[i], all);
            }

            UpdateNearRowsLater();
        }

        private StoreRow CreateStoreRow(Store store, List<Game> games, StoreOption option, bool all)
        {
            var key = store.Key;
            var lines = Math.Max(1, Math.Min(CoverRowOption.MaxLines, option.Lines));
            var row = new CoverRowView((DataTemplate)view.Resources["CoverRow"], key, store.Name, games.Count, lines);
            row.Hover = settings.Options.CoverHover;
            row.PlayOnHover = settings.Options.CoverPlayButton;
            row.SetFramed(false);

            var result = new StoreRow { Key = key, Row = row, Games = games };
            var stepper = new LineStepper((Style)view.Resources["Flat"]);
            row.Stepper = stepper;
            Action update = () => stepper.Update(row.VisibleLines, row.HasHidden);
            row.Arranged += update;
            update();
            stepper.Less.Click += (x, e) => Run(() => ChangeStoreLines(key, row, -1));
            stepper.More.Click += (x, e) => Run(() => ChangeStoreLines(key, row, 1));
            if (all)
            {
                row.Toggled += () => Run(() =>
                {
                    ToggleField("store:" + key);
                    ShowRows();
                });
                row.ShowStepperInHeader();
                result.Sort = StoreSortButton(key, option.Sort);
                row.AddToHeader(result.Sort);
            }
            else
            {
                stepper.MoveTo(Find<StackPanel>("StoreTools"));
            }

            row.List.ItemsSource = result.Cards;
            // Die Cover kommen erst, wenn die Breite feststeht, und dann Seite fuer Seite
            row.Moved += () => Run(() => FillStoreRow(result));
            row.Root.SizeChanged += (x, e) => UpdateNearRowsLater();
            return result;
        }

        private void ShowStoreHeader(StoreRow row, bool all)
        {
            row.Folded = all && IsFieldCollapsed("store:" + row.Key);
            row.Row.SetState(all, row.Folded);
            if (all)
            {
                var visibility = row.Folded ? Visibility.Collapsed : Visibility.Visible;
                row.Row.Stepper.Root.Visibility = visibility;
                row.Sort.Visibility = visibility;
            }
        }

        private static string SortText(string sort)
        {
            return Loc.T(sort == "LastPlayed" ? "LOCPH_SortLastPlayed" : sort == "Playtime" ? "LOCPH_SortPlaytime" : "LOCPH_SortName");
        }

        // Kleiner Knopf in der Kopfzeile, zurueckhaltend wie Plus und Minus daneben
        private Button StoreSortButton(string key, string sort)
        {
            var arrow = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M0,0 L8,0 L4,5 Z"),
                Margin = new Thickness(8, 2, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            arrow.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "PhText");
            var label = new StackPanel { Orientation = Orientation.Horizontal };
            label.Children.Add(new TextBlock { Text = Loc.T("LOCPH_StoreSort") + " " + SortText(sort) });
            label.Children.Add(arrow);
            var button = new Button
            {
                Style = (Style)view.Resources["Flat"],
                Content = label,
                FontSize = 12.5,
                Padding = new Thickness(10, 3, 10, 4),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.75
            };
            button.SetResourceReference(Control.BackgroundProperty, "PhButtonBg");
            button.SetResourceReference(Control.ForegroundProperty, "PhText");
            button.MouseEnter += (x, e) => button.Opacity = 1;
            button.MouseLeave += (x, e) => button.Opacity = 0.75;
            button.Click += (x, e) => Run(() => OpenStoreMenu(button, key));
            return button;
        }

        private void CloseStoreMenu()
        {
            if (storeMenu != null)
            {
                storeMenu.IsOpen = false;
                storeMenu = null;
            }
        }

        private void OpenStoreMenu(Button button, string key)
        {
            var current = StoreOptionFor(key).Sort;
            OpenChoiceMenu(button, new[] { "Name", "LastPlayed", "Playtime" }.ToList(), SortText,
                sort => SortText(sort) == SortText(current), sort => SortStore(key, sort));
        }

        // Kleines Menue unter einem Knopf, aus dem genau ein Eintrag gilt
        private void OpenChoiceMenu<T>(Button button, List<T> items, Func<T, string> text, Func<T, bool> active, Action<T> choose)
        {
            CloseStoreMenu();
            var content = new StackPanel { MinWidth = 150 };
            foreach (var entry in items)
            {
                var item = entry;
                content.Children.Add(MenuEntry((active(item) ? "\u25CF  " : "\u25CB  ") + text(item), () =>
                {
                    CloseStoreMenu();
                    choose(item);
                }));
            }

            var frame = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(250, 30, 26, 42)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6),
                Child = content
            };
            frame.PreviewKeyDown += (x, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    CloseStoreMenu();
                    e.Handled = true;
                }
            };
            storeMenu = new Popup
            {
                PlacementTarget = button,
                Placement = PlacementMode.Bottom,
                VerticalOffset = 4,
                StaysOpen = false,
                AllowsTransparency = true,
                Child = frame
            };
            storeMenu.IsOpen = true;
        }

        private void ChangeStoreLines(string key, CoverRowView row, int step)
        {
            // Von den sichtbaren Zeilen aus zaehlen, damit jeder Klick etwas bewirkt
            var lines = Math.Max(1, Math.Min(CoverRowOption.MaxLines, row.VisibleLines + step));
            ChangeStoreOption(key, o => o.Lines = lines);
        }

        private void AddStoreCards(StoreRow row, int count)
        {
            while (row.Cards.Count < Math.Min(count, row.Games.Count))
            {
                row.Cards.Add(CreateCard(row.Games[row.Cards.Count]));
            }
        }

        private void UpdateNearRowsLater()
        {
            view.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Run(UpdateNearRows)));
        }

        // Etwas vor dem Sichtbaren laden, erst deutlich dahinter freigeben
        private void UpdateNearRows()
        {
            var scroll = Find<ScrollViewer>("MainScroll");
            if (storeRows.Count == 0 || scroll.ViewportHeight <= 0 || !Find<StackPanel>("StoreHost").IsVisible)
            {
                return;
            }

            foreach (var row in storeRows.ToList())
            {
                var root = row.Row.Root;
                if (root.ActualHeight <= 0 || !scroll.IsAncestorOf(root))
                {
                    continue;
                }

                var margin = row.Near ? 600 : 300;
                var top = root.TransformToAncestor(scroll).Transform(new Point()).Y;
                var near = !row.Folded && top < scroll.ViewportHeight + margin && top + root.ActualHeight > -margin;
                if (near != row.Near)
                {
                    row.Near = near;
                    FillStoreRow(row);
                }
            }
        }

        private void FillStoreCovers()
        {
            foreach (var row in storeRows.ToList())
            {
                FillStoreRow(row);
            }
        }

        // Cover der sichtbaren Seite und je einer davor und danach. Die uebrigen werden wieder
        // freigegeben, so bleibt der Speicher auch bei sehr vielen Spielen klein
        private async void FillStoreRow(StoreRow target)
        {
            try
            {
                var request = ++target.Request;
                var row = target.Row;
                var games = target.Games;
                var from = Math.Max(0, row.First - row.PageSize);
                var to = Math.Min(games.Count, row.First + 2 * row.PageSize);
                AddStoreCards(target, to);

                var load = target.Near && !asleep; // das Aufwachen laedt neu
                for (var i = 0; i < target.Cards.Count; i++)
                {
                    if (!load || i < from || i >= to)
                    {
                        target.Cards[i].Cover = null;
                    }
                }

                target.Kept = load ? games.GetRange(from, to - from) : new List<Game>();
                TrimCovers();
                if (!load)
                {
                    return;
                }

                // Zuerst die sichtbare Seite, dann die danach und zuletzt die davor
                var cards = target.Cards.ToList();
                var order = Enumerable.Range(row.First, to - row.First).Concat(Enumerable.Range(from, row.First - from)).ToList();
                for (var n = 0; n < order.Count; n += CoverBatch)
                {
                    var batch = order.Skip(n).Take(CoverBatch).ToList();
                    var paths = batch.Select(i => games[i].CoverImage).ToList();
                    var missing = paths.Where(p => !string.IsNullOrEmpty(p) && !coverCache.ContainsKey(p)).Distinct().ToList();
                    if (missing.Count > 0)
                    {
                        var loaded = await Task.Run(() => missing.Select(p => LoadImage(p, 360)).ToList());
                        if (asleep || request != target.Request)
                        {
                            return; // inzwischen weitergeblaettert, weggescrollt, geschlossen oder eingeschlafen
                        }

                        for (var i = 0; i < missing.Count; i++)
                        {
                            coverCache[missing[i]] = loaded[i];
                        }
                    }

                    SetCovers(batch.Select(i => cards[i]).ToList(), paths);
                }
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Cover der Store-Ansicht nicht ladbar");
            }
        }
    }
}
