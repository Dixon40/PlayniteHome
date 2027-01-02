using System;
using Playnite.SDK.Models;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Events;
using Playnite.SDK.Plugins;

namespace PlayniteHome
{
    public class HomePlugin : GenericPlugin
    {
        public override Guid Id
        {
            get { return new Guid("7c1f9a52-3b0e-4f4d-9a61-2d8e5c4b7a10"); }
        }

        public HomePlugin(IPlayniteAPI api) : base(api)
        {
            Properties = new GenericPluginProperties { HasSettings = true };
            Log.Init(GetPluginUserDataPath());
            InstallDates.Init(GetPluginUserDataPath());
            BannerStore.Init(GetPluginUserDataPath());
            KnownSubscriptions.Init(GetPluginUserDataPath());
            SharedLists.Init(GetPluginUserDataPath());
            RecompService.Init(GetPluginUserDataPath());
            UpcomingService.Init(GetPluginUserDataPath());
            DescriptionView.Init(GetPluginUserDataPath());
            ImageBackground.Folder = GetPluginUserDataPath();
        }

        private SidebarItem homeItem;
        private HomeSettings settings;
        private bool startupQueued;
        private bool startupDone;
        private OverlayWindow overlayWindow;

        private HomeSettings Settings
        {
            get { return settings ?? (settings = new HomeSettings(this)); }
        }

        // Offene Home-Seiten frischen danach ihre Daten auf
        internal static event Action GameEnded;

        // Ein Spiel laeuft jetzt, offene Home-Seiten gehen in den Ruhemodus
        internal static event Action GameLaunched;

        public override void OnGameStarted(OnGameStartedEventArgs args)
        {
            var handler = GameLaunched;
            if (handler != null)
            {
                handler();
            }

            // Auch wenn Home geschlossen ist, bleiben sonst gemeinsam genutzte Bilder im Speicher
            Application.Current.Dispatcher.BeginInvoke(new Action(SharedMemory.Release));
        }

        public override void OnGameStopped(OnGameStoppedEventArgs args)
        {
            var handler = GameEnded;
            if (handler != null)
            {
                handler();
            }
        }

        public override void OnGameInstalled(OnGameInstalledEventArgs args)
        {
            InstallDates.Set(args.Game.Id);
        }

        public override void OnGameUninstalled(OnGameUninstalledEventArgs args)
        {
            InstallDates.Remove(args.Game.Id);
        }

        public override void OnLibraryUpdated(OnLibraryUpdatedEventArgs args)
        {
            SyncInstallDates(PlayniteApi.Database.Games, true);
        }

        private static void SyncInstallDates(IEnumerable<Game> games, bool complete)
        {
            try
            {
                InstallDates.Sync(games, complete);
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Installationsstatus nicht abgleichbar");
            }
        }

        public override ISettings GetSettings(bool firstRunSettings)
        {
            return Settings;
        }

        public override UserControl GetSettingsView(bool firstRunSettings)
        {
            return HomeSettings.CreateView();
        }

        public override void OnApplicationStarted(OnApplicationStartedEventArgs args)
        {
            Log.Info("Start: Playnite Home " + HomeSettings.InstalledVersion() +
                ", Playnite " + PlayniteApi.ApplicationInfo.ApplicationVersion +
                ", " + Environment.OSVersion.VersionString +
                ", Sprache " + Loc.T("LOCPH_Culture"));

            // Installationen sofort bemerken, solange Playnite laeuft
            SyncInstallDates(PlayniteApi.Database.Games, true);
            PlayniteApi.Database.Games.ItemUpdated += (s, e) =>
                SyncInstallDates(e.UpdatedItems.Select(x => x.NewData), false);
            Application.Current.Dispatcher.BeginInvoke(
                DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    // Nur noetig, falls der fruehe Versuch nicht geklappt hat
                    if (!startupDone)
                    {
                        MoveHomeToTop();
                    }
                }));
            // Ganz zum Schluss, damit Home (auch als Overlay) schon offen ist
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.SystemIdle, new Action(ShowWhatsNew));
        }

        private void ShowWhatsNew()
        {
            try
            {
                var installed = HomeSettings.InstalledVersion();
                if (installed == null || PlayniteApi.ApplicationInfo.Mode != ApplicationMode.Desktop)
                {
                    return;
                }

                var options = Settings.Options;
                if (options.LastSeenVersion == installed.ToString())
                {
                    return;
                }

                Version last;
                Version.TryParse(options.LastSeenVersion, out last);

                // Vor dem Anzeigen merken, damit das Fenster nie doppelt kommt
                options.LastSeenVersion = installed.ToString();
                SavePluginSettings(options);
                if (options.ShowWhatsNew)
                {
                    WhatsNew.ShowAfterUpdate((Window)overlayWindow ?? Application.Current.MainWindow, last, installed);
                }
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Was ist neu konnte nicht geprueft werden.");
            }
        }

        // Das SDK hat keine Funktion fuer die Reihenfolge, deshalb wird die
        // Liste der Seitenleiste ueber Reflection umsortiert.
        private void MoveHomeToTop()
        {
            try
            {
                foreach (Window window in Application.Current.Windows)
                {
                    var model = window.DataContext;
                    var property = model == null ? null : model.GetType().GetProperty("SidebarItems");
                    var items = property == null ? null : property.GetValue(model, null) as IList;
                    if (items == null)
                    {
                        continue;
                    }

                    for (var i = 0; i < items.Count; i++)
                    {
                        var sideItem = items[i].GetType().GetProperty("SideItem");
                        if (sideItem != null && ReferenceEquals(sideItem.GetValue(items[i], null), homeItem))
                        {
                            var homeEntry = items[i];
                            items.GetType().GetMethod("Move").Invoke(items, new object[] { i, 0 });
                            if (Settings.Options.StartWithHome)
                            {
                                OpenEntry(homeEntry);
                            }

                            startupDone = true;
                            return;
                        }
                    }
                }

                Log.Warn("Home-Eintrag in der Seitenleiste nicht gefunden.");
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Home konnte nicht nach oben verschoben werden.");
            }
        }

        // Entspricht einem Klick auf den Eintrag in der Seitenleiste
        private static void OpenEntry(object entry)
        {
            var property = entry.GetType().GetProperty("Command");
            var command = property == null ? null : property.GetValue(entry, null) as ICommand;
            if (command != null)
            {
                command.Execute(null);
            }
        }

        private void ShowOverlay()
        {
            try
            {
                if (overlayWindow != null)
                {
                    overlayWindow.Activate();
                    return;
                }

                var owner = Application.Current.MainWindow;
                overlayWindow = new OverlayWindow(owner, close => new HomeView(PlayniteApi, Settings, () =>
                {
                    close();
                    OpenSettingsView();
                }, close).Create(), Settings);
                overlayWindow.Closed += (s, e) => overlayWindow = null;
                overlayWindow.Show();
                Log.Info("Home als Overlay geoeffnet");
            }
            catch (Exception ex)
            {
                overlayWindow = null;
                Log.Error(ex, "Home-Overlay konnte nicht geoeffnet werden.");
                PlayniteApi.Dialogs.ShowErrorMessage(ex.Message, "Playnite Home");
            }
        }

        public override IEnumerable<SidebarItem> GetSidebarItems()
        {
            var overlay = Settings.Options.OpenAsOverlay;
            homeItem = new SidebarItem
            {
                Title = Loc.T("LOCPH_Home"),
                Type = overlay ? SiderbarItemType.Button : SiderbarItemType.View,
                Icon = new TextBlock { Text = "\uE80F", FontFamily = new FontFamily("Segoe MDL2 Assets") }
            };
            if (overlay)
            {
                // Erst oeffnen, wenn das Hauptfenster fertig ist (wichtig beim Start)
                homeItem.Activated = () => Application.Current.Dispatcher.BeginInvoke(
                    DispatcherPriority.ApplicationIdle, new Action(ShowOverlay));
            }
            else
            {
                homeItem.Opened = () => new HomeView(PlayniteApi, Settings, () => OpenSettingsView(), () => { }).Create();
            }

            if (!startupQueued)
            {
                // Laeuft, sobald die Seitenleiste gefuellt ist, aber noch vor dem
                // ersten Zeichnen, damit die Bibliothek nicht aufblitzt
                startupQueued = true;
                Application.Current.Dispatcher.BeginInvoke(
                    DispatcherPriority.Normal, new Action(MoveHomeToTop));
            }

            yield return homeItem;
        }
    }
}
