using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Playnite.SDK.Models;

namespace PlayniteHome
{
    // Daten auffrischen, waehrend Home offen bleibt: nach dem Spielende und wenn
    // GameActivity oder Playnite Achievements spaeter noch etwas speichern
    internal partial class HomeView
    {
        private FileSystemWatcher activityWatcher;
        private FileSystemWatcher achievementWatcher;
        private DispatcherTimer quietTimer;
        private DispatcherTimer lateTimer;
        private Window hostWindow;
        private string activityStamp;
        private string achievementStamp;
        private bool gamePending;
        private int lateStep;

        private void StartLiveUpdate()
        {
            try
            {
                StopLiveUpdate();

                if (quietTimer == null)
                {
                    // Erst laden, wenn ein paar Sekunden lang nichts mehr gespeichert wurde
                    quietTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                    quietTimer.Tick += (s, e) => Run(() =>
                    {
                        quietTimer.Stop();
                        UpdateData();
                    });

                    // Zweiter und dritter Durchlauf, etwa 5 und 20 Sekunden nach dem Spielende
                    lateTimer = new DispatcherTimer();
                    lateTimer.Tick += (s, e) => Run(() =>
                    {
                        lateTimer.Stop();
                        UpdateData();
                        if (++lateStep == 1)
                        {
                            lateTimer.Interval = TimeSpan.FromSeconds(15);
                            lateTimer.Start();
                        }
                    });

                    view.IsVisibleChanged += (s, e) => Run(Resume);
                }

                activityStamp = ActivityStamp();
                achievementStamp = AchievementStamp();
                activityWatcher = Watch(ActivityStore.Folder(api), "*.json");
                achievementWatcher = Watch(AchievementStore.DataFolder(api), "achievement_cache.db*");

                hostWindow = Window.GetWindow(view);
                if (hostWindow != null)
                {
                    hostWindow.Activated += WindowChanged;
                    hostWindow.StateChanged += WindowChanged;
                }

                HomePlugin.GameEnded += GameEnded;
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Playnite Home: Automatisches Aktualisieren nicht verfuegbar");
            }
        }

        private void StopLiveUpdate()
        {
            HomePlugin.GameEnded -= GameEnded;
            if (hostWindow != null)
            {
                hostWindow.Activated -= WindowChanged;
                hostWindow.StateChanged -= WindowChanged;
                hostWindow = null;
            }

            if (activityWatcher != null)
            {
                activityWatcher.Dispose();
                activityWatcher = null;
            }

            if (achievementWatcher != null)
            {
                achievementWatcher.Dispose();
                achievementWatcher = null;
            }

            if (quietTimer != null)
            {
                quietTimer.Stop();
                lateTimer.Stop();
            }
        }

        private FileSystemWatcher Watch(string folder, string filter)
        {
            if (!Directory.Exists(folder))
            {
                return null;
            }

            var watcher = new FileSystemWatcher(folder, filter)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size
            };
            FileSystemEventHandler changed = (s, e) => view.Dispatcher.BeginInvoke(new Action(() =>
            {
                quietTimer.Stop();
                quietTimer.Start();
            }));
            watcher.Changed += changed;
            watcher.Created += changed;
            watcher.Deleted += changed;
            watcher.Renamed += (s, e) => changed(s, e);
            watcher.EnableRaisingEvents = true;
            return watcher;
        }

        private void GameEnded()
        {
            view.Dispatcher.BeginInvoke(new Action(() => Run(() =>
            {
                gamePending = true;
                UpdateData();
                lateStep = 0;
                lateTimer.Stop();
                lateTimer.Interval = TimeSpan.FromSeconds(5);
                lateTimer.Start();
            })));
        }

        private void WindowChanged(object sender, EventArgs e)
        {
            Run(Resume);
        }

        // Was liegen geblieben ist, solange Home nicht zu sehen war
        private void Resume()
        {
            if (quietTimer != null)
            {
                quietTimer.Stop();
                quietTimer.Start();
            }
        }

        private void UpdateData()
        {
            // Unsichtbar oder waehrend eines Spiels wird nichts geladen, das holt Resume nach
            var window = Window.GetWindow(view);
            if (!view.IsVisible || (window != null && window.WindowState == WindowState.Minimized) ||
                api.Database.Games.Any(g => g.IsRunning))
            {
                return;
            }

            var activity = ActivityStamp();
            var achievement = AchievementStamp();
            var newActivity = activity != activityStamp;
            var newAchievement = achievement != achievementStamp;
            if (!gamePending && !newActivity && !newAchievement)
            {
                return;
            }

            var games = api.Database.Games.Where(g => !g.Hidden).ToList();
            var afterGame = gamePending;
            gamePending = false;
            activityStamp = activity;
            achievementStamp = achievement;

            if (afterGame)
            {
                // Zuletzt gespielt, Spielzeiten und Zahlen stehen sofort in Playnite
                BuildRows(games);
                ShowTotals(games);
                ShowPodium(games);
            }

            if (afterGame || newActivity)
            {
                LoadWeek(games);
            }

            if (afterGame || newAchievement)
            {
                LoadAchievements(games);
                if (Find<FrameworkElement>("Overlay").Visibility == Visibility.Visible)
                {
                    var game = api.Database.Games.Get(detailId);
                    if (game != null)
                    {
                        ShowDetailInfo(game);
                        ShowDetailAchievements(detailId);
                    }
                }
            }

            // Zum Pruefen, ob nach dem Spielende wirklich neue Daten ankamen
            Log.Info("Aktualisiert: Spielende=" + (afterGame ? "ja" : "nein") +
                ", neue Aktivitaet=" + (newActivity ? "ja" : "nein") +
                ", neue Erfolgsdaten=" + (newAchievement ? "ja" : "nein") +
                ", Erfolge gesamt=" + (unlocks == null ? "-" : unlocks.Count.ToString()));
        }

        private string ActivityStamp()
        {
            try
            {
                var folder = new DirectoryInfo(ActivityStore.Folder(api));
                if (!folder.Exists)
                {
                    return "";
                }

                var files = folder.GetFiles("*.json");
                return files.Length + "/" + (files.Length == 0 ? 0 : files.Max(f => f.LastWriteTimeUtc.Ticks));
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Playnite Home: GameActivity Ordner nicht lesbar");
                return "";
            }
        }

        // Leere Begleitdateien zaehlen nicht, sonst loest das eigene Lesen neu aus
        private string AchievementStamp()
        {
            try
            {
                var path = Path.Combine(AchievementStore.DataFolder(api), "achievement_cache.db");
                return string.Join("/", new[] { path, path + "-wal" }.Select(p =>
                {
                    var file = new FileInfo(p);
                    return !file.Exists || file.Length == 0
                        ? "0"
                        : file.Length.ToString(CultureInfo.InvariantCulture) + ":" + file.LastWriteTimeUtc.Ticks;
                }).ToArray());
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Playnite Home: Erfolgsdaten nicht pruefbar");
                return "";
            }
        }
    }
}
