using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PlayniteHome
{
    // Ein Erfolg und der Tag, zu dem er in der Woche zaehlt
    internal class WeekUnlock
    {
        public Unlock Unlock;
        public DateTime Day;
        public string Clock; // leer, wenn nur das Datum bekannt ist

        // Erfolge aus einer Sitzung zaehlen zum Tag, an dem sie begann (auch nach Mitternacht), alle anderen zu ihrem Datum
        public static List<WeekUnlock> Assign(List<Unlock> unlocks, List<PlaySession> sessions)
        {
            var result = new List<WeekUnlock>();
            if (unlocks == null)
            {
                return result;
            }

            var played = sessions.ToLookup(s => s.GameId);
            foreach (var unlock in unlocks.Where(u => u.Unlocked && u.Time != null))
            {
                var time = unlock.Time.Value;
                var utc = time.ToUniversalTime();
                if (time.TimeOfDay == TimeSpan.Zero || utc.TimeOfDay == TimeSpan.Zero)
                {
                    result.Add(new WeekUnlock { Unlock = unlock, Day = time.TimeOfDay == TimeSpan.Zero ? time.Date : utc.Date, Clock = "" });
                    continue;
                }

                // Etwas Spielraum, weil die Uhren von Store und PC abweichen und Pausen nicht mitzaehlen
                var session = played[unlock.GameId]
                    .Where(s => time >= s.Start.AddMinutes(-5) && time <= s.Start.AddSeconds(s.Seconds).AddMinutes(15))
                    .OrderByDescending(s => s.Start).FirstOrDefault();
                result.Add(new WeekUnlock { Unlock = unlock, Day = session == null ? time.Date : session.Day, Clock = time.ToString("HH:mm") });
            }

            return result;
        }
    }

    // Erfolge in "Deine Woche" und in der Wochenuebersicht
    internal partial class HomeView
    {
        private const int WeekUnlocksShown = 3;
        private const string TrophyShape = "M4,1 H12 V2.5 H15 V5 C15,7.2 13.6,8.5 11.6,8.8 C11,10 10,10.8 9,11 V13 H11.5 V15 H4.5 V13 H7 V11 C6,10.8 5,10 4.4,8.8 C2.4,8.5 1,7.2 1,5 V2.5 H4 Z M4,4 H2.5 V5 C2.5,6.2 3.1,6.9 4,7.2 Z M12,4 V7.2 C12.9,6.9 13.5,6.2 13.5,5 V4 Z";

        private readonly HashSet<string> weekExpanded = new HashSet<string>(); // aufgeklappte Spiele im Fenster

        private static string UnlockCount(int count)
        {
            return count == 1 ? Loc.T("LOCPH_WeekUnlockOne") : Loc.F("LOCPH_WeekUnlocks", count);
        }

        private static StackPanel Trophy(string text, double size)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent };
            panel.Children.Add(new Path
            {
                Data = Geometry.Parse(TrophyShape), Fill = StarGold, Width = size + 1, Height = size + 1,
                Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0)
            });
            panel.Children.Add(new TextBlock { Text = text, FontSize = size, VerticalAlignment = VerticalAlignment.Center });
            return panel;
        }

        // Gesamtzahl neben der Spielzeit der Woche
        private void ShowUnlockCount(string name, int count)
        {
            var host = Find<Border>(name);
            host.Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
            host.Child = count == 0 ? null : Trophy(UnlockCount(count), 14);
        }

        private void FillUnlocks(StackPanel box, List<WeekUnlock> won)
        {
            box.Children.Clear();
            var key = won[0].Unlock.GameId + "|" + won[0].Day.Ticks;
            var open = weekExpanded.Contains(key);
            foreach (var item in open ? won : won.Take(WeekUnlocksShown))
            {
                box.Children.Add(UnlockRow(item));
            }

            var rest = won.Count - WeekUnlocksShown;
            if (rest <= 0)
            {
                return;
            }

            var text = new TextBlock { Text = open ? Loc.T("LOCPH_UnlockLess") : rest == 1 ? Loc.T("LOCPH_UnlockMoreOne") : Loc.F("LOCPH_UnlockMore", rest), FontSize = 13 };
            text.SetResourceReference(TextBlock.ForegroundProperty, "PhAccent");
            var more = new Button { Style = (Style)view.Resources["RowButton"], Content = text, HorizontalAlignment = HorizontalAlignment.Left };
            more.Click += (x, e) => Run(() =>
            {
                if (!weekExpanded.Remove(key))
                {
                    weekExpanded.Add(key);
                }

                FillUnlocks(box, won);
            });
            box.Children.Add(more);
        }

        private FrameworkElement UnlockRow(WeekUnlock item)
        {
            var unlock = item.Unlock;
            var row = new DockPanel { Margin = new Thickness(4, 3, 0, 3), Background = Brushes.Transparent };
            var source = LoadIcon(unlock.IconPath);
            FrameworkElement icon;
            if (source == null)
            {
                icon = new Path { Data = Geometry.Parse(TrophyShape), Fill = StarGold, Stretch = Stretch.Uniform, Margin = new Thickness(4) };
            }
            else
            {
                icon = new Image { Source = source };
            }

            var frame = new Grid { Width = 26, Height = 26, Margin = new Thickness(0, 0, 9, 0) };
            frame.Children.Add(icon);
            row.Children.Add(frame);

            var time = Muted(item.Clock, 12.5);
            time.VerticalAlignment = VerticalAlignment.Center;
            time.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(time, Dock.Right);
            row.Children.Add(time);
            row.Children.Add(new TextBlock { Text = unlock.Name, FontSize = 13.5, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });

            var lines = new List<string> { unlock.Name };
            if (!string.IsNullOrEmpty(unlock.Description))
            {
                lines.Add(unlock.Description);
            }

            if (unlock.Percent != null)
            {
                lines.Add(unlock.Percent.Value.ToString("0.0", Loc.Culture) + " %");
            }

            row.ToolTip = string.Join(Environment.NewLine, lines);
            return row;
        }
    }
}
