using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Playnite.SDK.Models;

namespace PlayniteHome
{
    // Spieleliste in "Deine Woche" und das Fenster "Wochenuebersicht" mit frueheren Wochen
    internal partial class HomeView
    {
        private const string WeekListOpen = "open:weeklist"; // steht in CollapsedFields, wenn die Liste offen ist

        private Dictionary<Guid, Game> weekKnown = new Dictionary<Guid, Game>();
        private List<PlaySession> weekSessions = new List<PlaySession>();
        private List<WeekUnlock> weekUnlocks = new List<WeekUnlock>();
        private DateTime weekMonday;     // Woche in der Kachel
        private DateTime? weekDay;       // angeklickter Tag in der Kachel
        private DateTime weekViewMonday; // Woche im Fenster
        private PanelResizer weekResizer;

        private bool WeekOpen
        {
            get { return Find<FrameworkElement>("WeekOverlay").Visibility == Visibility.Visible; }
        }

        private void InitWeek()
        {
            Find<Button>("WeekListButton").Click += (x, e) => Run(() =>
            {
                weekDay = null;
                ToggleField(WeekListOpen);
                ShowWeekDays();
                ShowWeekList();
            });
            Find<Button>("WeekOpenButton").Click += (x, e) => Run(OpenWeek);
            Find<Button>("WeekCloseButton").Click += (x, e) => CloseWeek();
            Find<Border>("WeekShade").MouseLeftButtonUp += (x, e) => CloseWeek();
            Find<Button>("WeekPrevButton").Click += (x, e) => Run(() => StepWeek(-1));
            Find<Button>("WeekNextButton").Click += (x, e) => Run(() => StepWeek(1));
            Find<Button>("WeekNowButton").Click += (x, e) => Run(() =>
            {
                weekViewMonday = weekMonday;
                ShowWeekPage();
            });

            RoundCorners("WeekArea");
            weekResizer = MakeMovable("WeekOverlay", "WeekArea", 460, 400,
                () => settings.Options.RememberOverlays ? settings.Options.WeekRect : null, rect => settings.Options.WeekRect = rect);
        }

        private List<PlaySession> SessionsOf(DateTime monday)
        {
            return weekSessions.Where(s => s.Day >= monday && s.Day < monday.AddDays(7) && s.Day <= DateTime.Today).ToList();
        }

        private List<WeekUnlock> UnlocksOf(DateTime monday)
        {
            return weekUnlocks.Where(u => u.Day >= monday && u.Day < monday.AddDays(7) && u.Day <= DateTime.Today).ToList();
        }

        // prefix: LOCPH_Week fuer die laufende Woche, LOCPH_WeekBefore fuer fruehere
        private static void ShowChange(TextBlock block, long difference, string prefix)
        {
            if (Math.Abs(difference) < 60)
            {
                block.Text = Loc.T(prefix + "Same");
                block.SetResourceReference(TextBlock.ForegroundProperty, "PhMuted");
                return;
            }

            block.Text = Loc.F(prefix + (difference > 0 ? "More" : "Less"), FormatTime((ulong)Math.Abs(difference)));
            if (difference > 0)
            {
                block.Foreground = new SolidColorBrush(Color.FromRgb(0x3C, 0xC4, 0x7C));
            }
            else
            {
                block.SetResourceReference(TextBlock.ForegroundProperty, "PhMuted");
            }
        }

        // Balken je Tag. Tage mit Spielzeit lassen sich auf der ganzen Hoehe anklicken
        private static void BuildDays(UniformGrid chart, UniformGrid labels, DateTime monday, List<PlaySession> week,
            List<WeekUnlock> won, DateTime? selected, Action<DateTime> click)
        {
            chart.Children.Clear();
            labels.Children.Clear();
            var days = Enumerable.Range(0, 7)
                .Select(i => week.Where(s => s.Day == monday.AddDays(i)).Sum(s => s.Seconds)).ToList();
            var max = Math.Max(1, days.Max());
            for (var i = 0; i < 7; i++)
            {
                var day = monday.AddDays(i);
                var count = won.Count(u => u.Day == day);
                var bar = new Border
                {
                    Height = days[i] == 0 ? 3 : 8 + (chart.Height - 8) * days[i] / max,
                    Margin = new Thickness(2, 0, 2, 0),
                    CornerRadius = new CornerRadius(2),
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Opacity = selected == null || selected == day ? 1 : 0.35
                };
                bar.SetResourceReference(Border.BackgroundProperty, days[i] == 0 ? "PhTrack" : "PhAccent");
                var column = new Border
                {
                    Background = Brushes.Transparent,
                    Child = bar,
                    ToolTip = Loc.Date(day) + ": " + FormatTime((ulong)days[i]) + (count == 0 ? "" : ", " + UnlockCount(count))
                };
                if (days[i] > 0 || count > 0)
                {
                    column.Cursor = Cursors.Hand;
                    System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(column, true);
                    column.MouseLeftButtonUp += (x, e) =>
                    {
                        e.Handled = true;
                        click(day);
                    };
                }

                chart.Children.Add(column);

                var label = new TextBlock
                {
                    Text = Loc.Culture.DateTimeFormat.GetShortestDayName(day.DayOfWeek),
                    FontSize = 12.5,
                    TextAlignment = TextAlignment.Center,
                    FontWeight = day == DateTime.Today || day == selected ? FontWeights.Bold : FontWeights.Normal
                };
                label.SetResourceReference(TextBlock.ForegroundProperty, day == DateTime.Today || day == selected ? "PhText" : "PhMuted");
                labels.Children.Add(label);
            }
        }

        private void ShowWeekDays()
        {
            var week = SessionsOf(weekMonday);
            var won = UnlocksOf(weekMonday);
            if (weekDay != null && week.All(s => s.Day != weekDay) && won.All(u => u.Day != weekDay))
            {
                weekDay = null; // neue Woche oder Spiel inzwischen entfernt
            }

            BuildDays(Find<UniformGrid>("WeekChart"), Find<UniformGrid>("WeekDays"), weekMonday, week, won, weekDay, day => Run(() =>
            {
                if (editing)
                {
                    return;
                }

                // Noch ein Klick auf denselben Tag zeigt wieder die ganze Woche
                weekDay = weekDay == day ? (DateTime?)null : day;
                if (!IsFieldCollapsed(WeekListOpen))
                {
                    ToggleField(WeekListOpen);
                }

                ShowWeekDays();
                ShowWeekList();
            }));
        }

        private void ShowWeekList()
        {
            var week = SessionsOf(weekMonday);
            var won = UnlocksOf(weekMonday);
            var open = IsFieldCollapsed(WeekListOpen);
            var count = week.Select(s => s.GameId).Union(won.Select(u => u.Unlock.GameId)).Count();
            Find<FrameworkElement>("WeekListPart").Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
            Find<Button>("WeekListButton").Content = open ? Loc.T("LOCPH_WeekListHide")
                : count == 1 ? Loc.T("LOCPH_WeekListShowOne") : Loc.F("LOCPH_WeekListShow", count);
            Find<FrameworkElement>("WeekListBody").Visibility = open ? Visibility.Visible : Visibility.Collapsed;

            var list = Find<StackPanel>("WeekList");
            list.Children.Clear();
            var title = Find<TextBlock>("WeekListTitle");
            title.Visibility = weekDay == null ? Visibility.Collapsed : Visibility.Visible;
            if (!open)
            {
                return;
            }

            var shown = weekDay == null ? week : week.Where(s => s.Day == weekDay).ToList();
            if (weekDay != null)
            {
                won = won.Where(u => u.Day == weekDay).ToList();
                title.Text = DayTitle(weekDay.Value) + "  ·  " + FormatTime((ulong)shown.Sum(s => s.Seconds));
            }

            AddGames(list, shown, won, new Dictionary<Guid, ImageSource>(), false);
        }

        private static string DayTitle(DateTime day)
        {
            return day.ToString("dddd", Loc.Culture) + ", " + Loc.Date(day);
        }

        // Je Spiel eine Zeile, das meistgespielte zuerst. Der Klick wird wie bei den Covern ueber die Guid im Tag verarbeitet
        // details: Erfolge einzeln darunter (Fenster), sonst nur ihre Zahl (Kachel)
        private void AddGames(Panel list, List<PlaySession> sessions, List<WeekUnlock> won, Dictionary<Guid, ImageSource> covers, bool details)
        {
            var played = sessions.ToLookup(s => s.GameId);
            var unlocked = won.ToLookup(u => u.Unlock.GameId);
            foreach (var id in played.Select(g => g.Key).Union(unlocked.Select(g => g.Key))
                .OrderByDescending(x => played[x].Sum(s => s.Seconds)).ThenByDescending(x => unlocked[x].Count()).ToList())
            {
                var group = played[id].ToList();
                var game = weekKnown[id];
                ImageSource cover;
                if (!covers.TryGetValue(game.Id, out cover))
                {
                    cover = LoadImage(game.CoverImage, 100);
                    covers[game.Id] = cover;
                }

                var image = new Border { Width = 30, Height = 40, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 10, 0) };
                if (cover == null)
                {
                    image.SetResourceReference(Border.BackgroundProperty, "PhTrack");
                }
                else
                {
                    image.Background = new ImageBrush(cover) { Stretch = Stretch.Fill };
                }

                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(new TextBlock { Text = game.Name, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis });
                text.Children.Add(Muted(group.Count == 0 ? Loc.T("LOCPH_WeekNoSession")
                    : Loc.F(group.Count == 1 ? "LOCPH_WeekSession" : "LOCPH_WeekSessions",
                        FormatTime((ulong)group.Sum(s => s.Seconds)), group.Count), 12.5));

                var row = new DockPanel();
                row.Children.Add(image);
                var count = unlocked[id].Count();
                if (count > 0 && !details)
                {
                    var badge = Trophy(count.ToString(), 13);
                    badge.Margin = new Thickness(10, 0, 2, 0);
                    badge.ToolTip = UnlockCount(count);
                    DockPanel.SetDock(badge, Dock.Right);
                    row.Children.Add(badge);
                }

                row.Children.Add(text);
                list.Children.Add(new Button { Style = (Style)view.Resources["RowButton"], Tag = game.Id, Content = row });
                if (count > 0 && details)
                {
                    var box = new StackPanel { Margin = new Thickness(44, 0, 4, 8) };
                    FillUnlocks(box, unlocked[id].OrderBy(u => u.Unlock.Time).ToList());
                    list.Children.Add(box);
                }
            }
        }

        private void OpenWeek()
        {
            if (editing)
            {
                return;
            }

            weekViewMonday = weekMonday;
            Find<FrameworkElement>("WeekOverlay").Visibility = Visibility.Visible;
            ShowWeekPage();
            weekResizer.Apply();
            Find<Button>("WeekCloseButton").Focus();
        }

        private void CloseWeek()
        {
            Find<FrameworkElement>("WeekOverlay").Visibility = Visibility.Collapsed;
            Find<StackPanel>("WeekViewList").Children.Clear();
            weekExpanded.Clear();
        }

        private DateTime FirstWeek()
        {
            if (weekSessions.Count == 0)
            {
                return weekMonday;
            }

            var first = weekSessions.Min(s => s.Day);
            return first.AddDays(-(((int)first.DayOfWeek + 6) % 7));
        }

        private void StepWeek(int direction)
        {
            var next = weekViewMonday.AddDays(7 * direction);
            if (next >= FirstWeek() && next <= weekMonday)
            {
                weekViewMonday = next;
                ShowWeekPage();
            }
        }

        // Pfeiltasten blaettern, solange keine Details darueber liegen
        private bool HandleWeekKey(Key key)
        {
            if ((key != Key.Left && key != Key.Right) || !WeekOpen ||
                Find<FrameworkElement>("Overlay").Visibility == Visibility.Visible)
            {
                return false;
            }

            Run(() => StepWeek(key == Key.Left ? -1 : 1));
            return true;
        }

        private void ShowWeekPage()
        {
            ShowWeekView();
            Find<ScrollViewer>("WeekScroll").ScrollToTop();
        }

        private void ShowWeekView()
        {
            var monday = weekViewMonday;
            var current = monday == weekMonday;
            var week = SessionsOf(monday);
            var won = UnlocksOf(monday);
            ShowUnlockCount("WeekViewUnlocks", won.Count);
            Find<TextBlock>("WeekViewRange").Text = Loc.F("LOCPH_WeekRangeYear", monday, monday.AddDays(6));
            Enable("WeekPrevButton", monday > FirstWeek());
            Enable("WeekNextButton", !current);
            Find<Button>("WeekNowButton").Visibility = current ? Visibility.Collapsed : Visibility.Visible;

            // Die laufende Woche wird wie in der Kachel nur mit denselben Tagen der Vorwoche verglichen
            var total = week.Sum(s => s.Seconds);
            var before = SessionsOf(monday.AddDays(-7)).Where(s => !current || s.Day <= DateTime.Today.AddDays(-7)).Sum(s => s.Seconds);
            Find<TextBlock>("WeekViewTotal").Text = FormatTime((ulong)total);
            ShowChange(Find<TextBlock>("WeekViewChange"), total - before, current ? "LOCPH_Week" : "LOCPH_WeekBefore");

            var list = Find<StackPanel>("WeekViewList");
            list.Children.Clear();
            var fields = new Dictionary<DateTime, FrameworkElement>();
            var covers = new Dictionary<Guid, ImageSource>();
            foreach (var date in week.Select(s => s.Day).Union(won.Select(u => u.Day)).OrderBy(d => d).ToList())
            {
                var day = week.Where(s => s.Day == date).ToList();
                var head = new DockPanel { Margin = new Thickness(4, 0, 4, 6) };
                var time = Muted(day.Count == 0 ? "" : FormatTime((ulong)day.Sum(s => s.Seconds)), 13.5);
                time.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(time, Dock.Right);
                head.Children.Add(time);
                head.Children.Add(new TextBlock { Text = DayTitle(date), FontSize = 15.5, FontWeight = FontWeights.SemiBold });

                var panel = new StackPanel();
                panel.Children.Add(head);
                AddGames(panel, day, won.Where(u => u.Day == date).ToList(), covers, true);
                var field = new Border
                {
                    Style = (Style)view.Resources["Card"],
                    Padding = new Thickness(14, 12, 14, 10),
                    Margin = new Thickness(0, 0, 0, 12),
                    Child = panel
                };
                fields[date] = field;
                list.Children.Add(field);
            }

            Find<FrameworkElement>("WeekViewNone").Visibility = fields.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            BuildDays(Find<UniformGrid>("WeekViewChart"), Find<UniformGrid>("WeekViewDays"), monday, week, won, null,
                day => fields[day].BringIntoView());
        }

        private void Enable(string name, bool enabled)
        {
            var button = Find<Button>(name);
            button.IsEnabled = enabled;
            button.Opacity = enabled ? 1 : 0.35;
        }
    }
}
