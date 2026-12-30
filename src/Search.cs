using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Playnite.SDK.Models;

namespace PlayniteHome
{
    // Vergleicht Spielnamen ohne Gross-/Kleinschreibung, Akzente und Sonderzeichen
    internal static class GameSearch
    {
        // "Pokémon: Z-A" wird zu "pokemon z a"
        public static string Normalize(string text)
        {
            var result = new StringBuilder();
            foreach (var c in (text ?? "").Normalize(NormalizationForm.FormD))
            {
                if (c == 'ß')
                {
                    result.Append("ss");
                }
                else if (char.IsLetterOrDigit(c))
                {
                    result.Append(char.ToLowerInvariant(c));
                }
                else if (c != '\'' && c != '\u2019' &&
                    CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark &&
                    result.Length > 0 && result[result.Length - 1] != ' ')
                {
                    result.Append(' ');
                }
            }

            return result.ToString().Trim();
        }

        // Alle Woerter muessen vorkommen, die Reihenfolge ist egal.
        // Zuerst Treffer am Namensanfang, dann an Wortanfaengen, dann der Rest
        public static List<Game> Find(IEnumerable<Game> games, string needle)
        {
            var words = needle.Split(' ');
            return games.Select(g => new { Game = g, Rank = Rank(Normalize(g.Name), needle, words) })
                .Where(x => x.Rank >= 0)
                .OrderBy(x => x.Rank)
                .ThenBy(x => x.Game.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(x => x.Game)
                .ToList();
        }

        // -1: kein Treffer
        internal static int Rank(string name, string needle, string[] words)
        {
            // "spiderman" findet auch "Spider-Man"; kurze Woerter nicht, sonst passt zu viel
            var joined = name.Replace(" ", "");
            if (!words.All(w => name.Contains(w) || (w.Length >= 4 && joined.Contains(w))))
            {
                return -1;
            }

            if (name.StartsWith(needle, StringComparison.Ordinal))
            {
                return 0;
            }

            return words.All(w => (" " + name).Contains(" " + w)) ? 1 : 2;
        }
    }

    // Live-Suche: Treffer ersetzen beim Tippen die linke Spalte der Startseite
    internal partial class HomeView
    {
        private const int MaxHits = 48; // mehr Cover auf einmal machen das Tippen traege

        private readonly HashSet<string> searchCovers = new HashSet<string>();
        private DispatcherTimer searchTimer;
        private string searchNeedle = "";
        private List<Guid> searchShown;
        private bool showHidden; // Auge offen
        private bool hiddenDefault;

        private bool Searching
        {
            get { return searchNeedle.Length > 0; }
        }

        private void InitSearch()
        {
            var text = Find<TextBox>("SearchText");
            searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            searchTimer.Tick += (x, e) => Run(() =>
            {
                searchTimer.Stop();
                UpdateSearch(false);
            });
            text.TextChanged += (x, e) => Run(() =>
            {
                var empty = text.Text.Length == 0;
                Find<FrameworkElement>("SearchHint").Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                Find<FrameworkElement>("SearchClear").Visibility = empty ? Visibility.Hidden : Visibility.Visible;
                searchTimer.Stop();
                if (empty)
                {
                    UpdateSearch(false);
                }
                else
                {
                    searchTimer.Start(); // erst nach einer kurzen Tipppause suchen
                }
            });
            Find<Button>("SearchClear").Click += (x, e) => Run(() =>
            {
                ClearSearch();
                text.Focus();
            });
            Find<Button>("SearchEye").Click += (x, e) => Run(() =>
            {
                showHidden = !showHidden;
                UpdateSearch(false);
                text.Focus();
            });
            // Auch ein Klick auf die Lupe oder den Rand setzt den Cursor ins Feld
            Find<Border>("SearchBox").MouseLeftButtonDown += (x, e) =>
            {
                text.Focus();
                e.Handled = true;
            };
            Find<FrameworkElement>("SearchPanel").SizeChanged += (x, e) => Run(UpdateStickyColumn);
            view.Unloaded += (x, e) => searchTimer.Stop();
        }

        private void ClearSearch()
        {
            Find<TextBox>("SearchText").Clear();
        }

        // Esc leert zuerst die Suche; false, wenn es nichts zu leeren gibt
        private bool CancelSearch()
        {
            if (Find<TextBox>("SearchText").Text.Length == 0)
            {
                return false;
            }

            ClearSearch();
            Find<TextBox>("SearchText").Focus();
            return true;
        }

        // reload: Spieldaten oder Einstellungen haben sich geaendert, Karten neu aufbauen
        private void UpdateSearch(bool reload)
        {
            var text = Find<TextBox>("SearchText").Text.Trim();
            var wasSearching = Searching;
            searchNeedle = GameSearch.Normalize(text);

            var panel = Find<FrameworkElement>("SearchPanel");
            var left = Find<FrameworkElement>("LeftColumn");
            panel.Margin = left.Margin;
            panel.Visibility = Searching ? Visibility.Visible : Visibility.Collapsed;
            left.Visibility = Searching ? Visibility.Collapsed : Visibility.Visible;
            if (wasSearching != Searching)
            {
                Find<ScrollViewer>("MainScroll").ScrollToTop();
            }

            // Jede neue Suche beginnt mit dem Wert aus den Einstellungen
            if (!Searching || !wasSearching || hiddenDefault != settings.Options.SearchHidden)
            {
                hiddenDefault = settings.Options.SearchHidden;
                showHidden = hiddenDefault;
            }

            if (!Searching)
            {
                Find<StackPanel>("SearchHost").Children.Clear();
                Find<StackPanel>("SearchHiddenHost").Children.Clear();
                searchShown = null;
                TrimSearchCovers(new List<Game>());
                return;
            }

            var found = GameSearch.Find(api.Database.Games, searchNeedle);
            var hits = found.Where(g => !g.Hidden).ToList();
            var hidden = showHidden ? found.Where(g => g.Hidden).ToList() : new List<Game>();
            var count = hits.Count + hidden.Count;
            Find<TextBlock>("SearchTitle").Text = count == 1
                ? Loc.F("LOCPH_SearchOne", text)
                : Loc.F("LOCPH_SearchCount", count, text);
            ShowPart("SearchNone", count == 0);
            ShowPart("SearchHiddenPart", hidden.Count > 0);
            Find<TextBlock>("SearchHiddenTitle").Text = Loc.F("LOCPH_SearchHidden", hidden.Count);
            Find<TextBlock>("SearchLimited").Text = Loc.F("LOCPH_SearchLimited", MaxHits);
            Find<TextBlock>("SearchHiddenLimited").Text = Loc.F("LOCPH_SearchLimited", MaxHits);
            ShowPart("SearchLimited", hits.Count > MaxHits);
            ShowPart("SearchHiddenLimited", hidden.Count > MaxHits);

            // Das Auge sagt nie, ob es versteckte Treffer gibt, solange es zu ist
            Find<TextBlock>("SearchEyeIcon").Text = showHidden ? "\uE7B3" : "\uED1A";
            var eye = Find<Button>("SearchEye");
            eye.ToolTip = Loc.T(showHidden ? "LOCPH_SearchEyeHide" : "LOCPH_SearchEyeShow");
            if (showHidden)
            {
                // Blau wie der gewaehlte Tab
                eye.Background = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
                eye.Foreground = Brushes.Black;
            }
            else
            {
                eye.SetResourceReference(Control.BackgroundProperty, "PhButtonBg");
                eye.SetResourceReference(Control.ForegroundProperty, "PhText");
            }

            // Gleiche Treffer wie eben: Karten stehen lassen, dann flackert nichts
            hits = hits.Take(MaxHits).ToList();
            hidden = hidden.Take(MaxHits).ToList();
            var ids = hits.Select(g => g.Id).Concat(new[] { Guid.Empty }).Concat(hidden.Select(g => g.Id)).ToList();
            if (!reload && searchShown != null && searchShown.SequenceEqual(ids))
            {
                return;
            }

            searchShown = ids;
            TrimSearchCovers(hits.Concat(hidden).ToList());
            ShowHits("SearchHost", hits);
            ShowHits("SearchHiddenHost", hidden);
        }

        private void ShowPart(string name, bool visible)
        {
            Find<FrameworkElement>(name).Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowHits(string hostName, List<Game> games)
        {
            var host = Find<StackPanel>(hostName);
            host.Children.Clear();
            if (games.Count == 0)
            {
                return;
            }

            // Eine Reihe mit genug Zeilen fuer alle Treffer, dadurch gibt es nichts zu blaettern
            var row = new CoverRowView((DataTemplate)view.Resources["CoverRow"], hostName, "", games.Count, games.Count);
            row.Hover = settings.Options.CoverHover;
            row.PlayOnHover = settings.Options.CoverPlayButton;
            row.SetFramed(false);
            row.SetState(false, false);
            host.Children.Add(row.Root);
            FillRow(row, games);
        }

        // Cover frueherer Treffer wieder freigeben, sonst waechst der Speicher mit jeder Suche
        private void TrimSearchCovers(List<Game> shown)
        {
            var current = new HashSet<string>(shown.Select(g => g.CoverImage).Where(p => !string.IsNullOrEmpty(p)));
            searchCovers.RemoveWhere(p => !current.Contains(p) && coverCache.Remove(p));
            searchCovers.UnionWith(current.Where(p => !coverCache.ContainsKey(p)));
        }
    }
}
