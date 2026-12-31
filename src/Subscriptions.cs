using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PlayniteHome
{
    // Kachel "Abonnements": ein Reiter je Abo. Geladen wird ein Reiter erst, wenn er offen ist
    internal partial class HomeView
    {
        private class SubscriptionTab
        {
            public string Key;
            public string Title;
            public string Source; // Text der Quellenangabe
            public Func<HomeOptions, bool> Enabled;
            public Func<string> Url;
            public TimeSpan MaxAge;

            public bool Loading;
            public DateTime Loaded;
            public string Status = "";
            public List<SubscriptionGame> Games;
        }

        private List<SubscriptionTab> subscriptions;

        private void InitSubscriptions()
        {
            subscriptions = new List<SubscriptionTab>
            {
                new SubscriptionTab
                {
                    Key = "GamePass", Title = "Game Pass", Source = "LOCPH_SourceMicrosoft",
                    Enabled = o => o.SubsGamePass, MaxAge = TimeSpan.FromMinutes(29),
                    Url = () => "https://www.xbox.com/" + Loc.T("LOCPH_Culture") + "/xbox-game-pass/pc-game-pass"
                },
                new SubscriptionTab
                {
                    Key = "Ea", Title = "EA Play", Source = "LOCPH_SourceEa",
                    Enabled = o => o.SubsEa, MaxAge = TimeSpan.FromHours(6),
                    Url = () => "https://www.ea.com/" + Loc.T("LOCPH_Culture").ToLowerInvariant() + "/ea-play"
                },
                new SubscriptionTab
                {
                    Key = "Ubisoft", Title = "Ubisoft+", Source = "LOCPH_SourceUbisoft",
                    Enabled = o => o.SubsUbisoft, MaxAge = TimeSpan.FromHours(6),
                    Url = () => "https://store.ubisoft.com/ubisoftplus"
                },
                new SubscriptionTab
                {
                    Key = "Prime", Title = "Prime Gaming", Source = "LOCPH_SourcePrime",
                    Enabled = o => o.SubsPrime, MaxAge = TimeSpan.FromHours(1),
                    Url = () => "https://github.com/eikowagenknecht/lootscraper"
                }
            };

            Find<Button>("GpRefreshButton").Click += (x, e) => LoadSubscriptions(true);
            Find<Button>("GpSourceButton").Click += (x, e) => Run(() =>
            {
                var tab = ActiveSubscription();
                if (tab != null)
                {
                    OpenUrl(tab.Url());
                }
            });
        }

        private SubscriptionTab ActiveSubscription()
        {
            var enabled = subscriptions.Where(t => t.Enabled(settings.Options)).ToList();
            return enabled.FirstOrDefault(t => t.Key == settings.Options.SubsTab) ?? enabled.FirstOrDefault();
        }

        private void ShowSubscriptions()
        {
            var active = ActiveSubscription();
            var bar = Find<WrapPanel>("SubsTabs");
            bar.Children.Clear();
            foreach (var tab in subscriptions.Where(t => t.Enabled(settings.Options)))
            {
                var key = tab.Key;
                var button = new Button
                {
                    Style = (Style)view.Resources["Flat"],
                    Content = tab.Title,
                    Padding = new Thickness(12, 4, 12, 5),
                    Margin = new Thickness(0, 0, 6, 6)
                };
                if (tab == active)
                {
                    button.Background = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
                    button.Foreground = Brushes.Black;
                    button.FontWeight = FontWeights.SemiBold;
                }
                else
                {
                    button.SetResourceReference(Control.BackgroundProperty, "PhButtonBg");
                    button.SetResourceReference(Control.ForegroundProperty, "PhText");
                }

                button.Click += (x, e) => Run(() =>
                {
                    settings.Options.SubsTab = key;
                    if (!editing)
                    {
                        settings.EndEdit();
                    }

                    LoadSubscriptions(false);
                });
                bar.Children.Add(button);
            }

            var source = Find<Button>("GpSourceButton");
            source.Visibility = active == null ? Visibility.Collapsed : Visibility.Visible;
            var status = Find<TextBlock>("GpStatus");
            var list = Find<ItemsControl>("GpList");
            if (active == null)
            {
                status.Text = Loc.T("LOCPH_SubsNone");
                list.ItemsSource = null;
                return;
            }

            source.Content = Loc.T(active.Source);
            status.Text = active.Loading ? Loc.T("LOCPH_Loading") : active.Status;
            list.ItemsSource = active.Games == null ? null : active.Games
                .Take(Math.Max(1, settings.Options.GamePassCount)).Select(ToCard).ToList();
        }

        private static GiveawayCard ToCard(SubscriptionGame game)
        {
            var card = new GiveawayCard
            {
                Title = game.Title,
                Shop = game.Level,
                Until = game.Until != null ? Loc.F("LOCPH_Until", Loc.Date(game.Until.Value))
                    : game.Since != null ? Loc.F("LOCPH_Since", Loc.Date(game.Since.Value))
                    : game.Released != null ? Loc.F("LOCPH_Released", Loc.Date(game.Released.Value)) : "",
                Url = game.Url
            };
            RemoteImages.Show(card, game.Image);
            return card;
        }

        // Heute genuegt die Uhrzeit
        private static string AsOf(DateTime time)
        {
            return Loc.F("LOCPH_AsOf", (time.Date == DateTime.Today ? "" : Loc.Date(time) + ", ") + time.ToString("HH:mm"));
        }

        // force: auch neu laden, wenn der Stand noch frisch ist
        private async void LoadSubscriptions(bool force)
        {
            var tab = ActiveSubscription();
            var load = tab != null && !tab.Loading && IsSectionVisible("GamePass") && !settings.Options.GamePassCollapsed &&
                (force || tab.Games == null || DateTime.Now - tab.Loaded > tab.MaxAge);
            if (!load)
            {
                Run(ShowSubscriptions);
                return;
            }

            var culture = Loc.T("LOCPH_Culture");
            var shared = SubscriptionSources.SharedKey(tab.Key, culture);
            if (tab.Games == null && shared != null)
            {
                // Bis die neue Liste da ist, steht schon die vom letzten Mal da
                var stored = SharedLists.Stored(shared);
                tab.Games = stored == null ? null : stored.Games;
            }

            tab.Loading = true;
            Run(ShowSubscriptions);
            try
            {
                var result = await SubscriptionSources.LoadAsync(tab.Key, culture, force);
                var games = result.Games;
                Log.Info("Abo " + tab.Key + " geladen: " + games.Count + " Spiele, Stand " + result.AsOf);
                tab.Games = games.Take(20).ToList(); // mehr lassen die Einstellungen nicht zu
                tab.Loaded = DateTime.Now;
                tab.Status = (games.Count == 0 ? Loc.T("LOCPH_NoGames") : "") +
                    AsOf(result.AsOf);
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Playnite Home: Abo " + tab.Key + " nicht abrufbar");
                tab.Status = Loc.F("LOCPH_Failed", ex.Message);
            }
            finally
            {
                tab.Loading = false;
            }

            // Inzwischen kann ein anderer Reiter offen sein
            if (ActiveSubscription() == tab)
            {
                Run(ShowSubscriptions);
            }
        }
    }
}
