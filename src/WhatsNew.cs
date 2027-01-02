using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace PlayniteHome
{
    // "Was ist neu": Aenderungsliste im Build und das Fenster dazu
    internal static class WhatsNew
    {
        private const string ReleasesUrl = "https://github.com/Dixon40/PlayniteHome/releases";

        private class Change
        {
            public bool Fix;
            public string De;
            public string En;
        }

        private class Release
        {
            public Version Version;
            public Change[] Changes;
            public bool Teaser; // Ausblick unter der Liste
        }

        private static Change New(string de, string en)
        {
            return new Change { De = de, En = en };
        }

        private static Change Fixed(string de, string en)
        {
            return new Change { Fix = true, De = de, En = en };
        }

        // Neueste Version zuerst. Bei jeder neuen Version hier ergaenzen.
        private static readonly Release[] Releases =
        {
            new Release { Version = new Version(0, 63, 0), Changes = new[]
            {
                New("Neue Kachel \"Demnächst\": kommende PC-Spiele mit Erscheinungsdatum von Steam, mit den Reitern \"Meistgewünscht\" und \"Bald\"",
                    "New \"Coming soon\" tile: upcoming PC games with release dates from Steam, with the tabs \"Most wanted\" and \"Soon\""),
                New("Neue Kachel \"Recomps\": PC-Umsetzungen von Konsolenspielen aus dem Katalog von RecompLauncher, mit \"Trend der Woche\", \"Neueste\" und \"Updates\"",
                    "New \"Recomps\" tile: PC ports of console games from the RecompLauncher catalog, with \"Trending this week\", \"Newest\" and \"Updates\""),
                New("\"Abonnements\", \"Gerade kostenlos\", \"Recomps\" und \"Demnächst\" stehen zu zweit nebeneinander, wenn sie aufeinander folgen und genug Platz ist",
                    "\"Subscriptions\", the free games, \"Recomps\" and \"Coming soon\" sit side by side in pairs when they follow each other and there is enough room"),
                New("\"Deine Woche\" und die Wochenübersicht zeigen, welche Erfolge du beim Spielen freigeschaltet hast",
                    "\"Your week\" and the week overview show which achievements you unlocked while playing"),
                New("Favorit (Stern) und Status direkt in Home ändern. Home ändert dabei nur das Feld, das du anklickst. Abschaltbar in den Einstellungen",
                    "Change favorite (star) and completion status right in Home. Only the field you click is changed. Can be turned off in the settings"),
                New("Banner anpassen: Bild spiegeln",
                    "Adjust banner: mirror the picture"),
                New("Datum und Uhrzeit bei eigenen Screenshots",
                    "Date and time on your own screenshots"),
                New("Spielzeit unter den Covern lässt sich ausblenden, in den Einstellungen oder unter \"Startseite bearbeiten\"",
                    "Playtime below the covers can be hidden, in the settings or in edit mode"),
                New("Haus-Symbol in der Addon-Liste von Playnite",
                    "House icon in the add-on list of Playnite"),
                Fixed("Die Standard-Status von Playnite werden auf Deutsch angezeigt, wenn Playnite auf Deutsch läuft",
                    "The default completion statuses of Playnite are shown in German when Playnite runs in German")
            } },
            new Release { Version = new Version(0, 62, 0), Changes = new[]
            {
                New("Store-Ansicht: Der Knopf \"Store\" über den Cover-Reihen zeigt deine Spiele nach Store, als Cover oder als Liste. Abschaltbar in den Einstellungen",
                    "Store view: the \"Store\" button above the cover rows shows your games by store, as covers or as a list. Can be turned off in the settings"),
                New("\"Alles\" zeigt alle Stores auf einmal: je Store eine Cover-Reihe oder eine gemeinsame Liste. Sortierung und Zeilen merkt sich Home für jeden Store",
                    "\"All\" shows every store at once: one cover row per store or a single list. Home remembers sorting and lines for each store"),
                New("In der Store-Liste filtert ein Klick auf einen Buchstaben, rechts stehen Cover und Eckdaten zum Spiel unter der Maus",
                    "In the store list, click a letter to filter. Cover and key facts of the game under the mouse appear on the right"),
                New("Eigene Aufnahmen aus dem Addon Screenshots Visualizer in den Spieldetails, mit Umschalter \"Store\" / \"Eigene\"",
                    "Your own captures from the Screenshots Visualizer add-on in the game details, with a \"Store\" / \"Mine\" switch"),
                New("Spiele ohne Store heißen jetzt \"Lokal\" statt \"Playnite\"",
                    "Games without a store are now called \"Local\" instead of \"Playnite\""),
                New("Ist ein Screenshot-Addon in Playnite deaktiviert, zeigt Home seine Bilder nicht mehr",
                    "Home no longer shows pictures from a screenshot add-on that is disabled in Playnite"),
                Fixed("Nach dem Spielen springen die Cover-Reihen nicht mehr auf die erste Seite zurück",
                    "Cover rows no longer jump back to the first page after you played a game"),
                Fixed("Ruhemodus: Ein großer Screenshot bleibt nicht mehr im Speicher und taucht nach dem Aufwachen nicht mehr falsch auf",
                    "Sleep mode: a large screenshot no longer stays in memory or reappears by mistake after waking up")
            } },
            new Release { Version = new Version(0, 61, 0), Changes = new[]
            {
                New("Banner anpassen: Bildausschnitt für jedes Spiel mit der Maus verschieben und zoomen oder das ganze Bild zeigen (Knopf oben rechts am Banner). Deine Originalbilder bleiben unverändert",
                    "Adjust banner: move and zoom the picture for every game with the mouse, or show the whole picture (button at the top right of the banner). Your original pictures stay untouched"),
                New("\"Deine Woche\" zeigt auf Wunsch alle Spiele der Woche, ein Klick auf einen Tagesbalken nur die Spiele dieses Tages",
                    "\"Your week\" can list all games of the week, click a day bar to see only the games of that day"),
                New("Neues Fenster \"Wochenübersicht\": Spiele nach Tagen, auch für frühere Wochen",
                    "New \"Week overview\" window: games by day, for earlier weeks as well"),
                New("Ruhemodus: Beim Spielen gibt Home seine Bilder aus dem Arbeitsspeicher frei und lädt sie danach wieder",
                    "Sleep mode: while you play, Home frees the memory used by its pictures and loads them again afterwards"),
                New("Logo auf der Startseite",
                    "Logo on the home page"),
                New("Game Pass, Prime Gaming und \"Gerade kostenlos\" kommen jetzt aus einer Liste auf GitHub. Fehlt sie, fragt Home die Quellen wie bisher direkt",
                    "Game Pass, Prime Gaming and the free games now come from a list on GitHub. If it is missing, Home asks the sources directly as before"),
                New("Plus und Minus an den Cover-Reihen sind kleiner und unauffälliger",
                    "Plus and minus on the cover rows are smaller and less obtrusive"),
                Fixed("Fehlende Bilder bei \"Abonnements\" und \"Gerade kostenlos\" werden automatisch erneut geladen",
                    "Missing pictures in \"Subscriptions\" and the free games are loaded again automatically"),
                Fixed("Home sperrt die Dateien anderer Addons beim Lesen nicht mehr",
                    "Home no longer locks the files of other add-ons while reading them")
            } },
            new Release { Version = new Version(0, 60, 0), Changes = new[]
            {
                New("Live-Suche oben auf der Startseite: Treffer erscheinen als Cover, schon beim Tippen",
                    "Live search at the top of the home page: matches appear as covers while you type"),
                New("Knopf \"Versteckte\" in der Suche zeigt versteckte Spiele getrennt an (auch dauerhaft einstellbar)",
                    "\"Hidden\" button in the search shows hidden games separately (can be kept on in the settings)"),
                New("Neue Kachel \"Abonnements\" mit Reitern für Game Pass, EA Play, Ubisoft+ und Prime Gaming (ersetzt \"Neu im PC Game Pass\"). EA Play und Ubisoft+ sind anfangs aus und lassen sich in den Einstellungen einschalten",
                    "New \"Subscriptions\" tile with tabs for Game Pass, EA Play, Ubisoft+ and Prime Gaming (replaces \"New on PC Game Pass\"). EA Play and Ubisoft+ are off at first and can be turned on in the settings"),
                New("\"Abonnements\" und \"Gerade kostenlos\" stehen nebeneinander, wenn genug Platz ist",
                    "\"Subscriptions\" and the free games sit side by side when there is enough room"),
                New("Umschalter für die Breite der Startseite oben rechts (bei breiten Fenstern)",
                    "Home page width switch at the top right (in wide windows)"),
                New("Plus und Minus an jeder Cover-Reihe: Zeilen hinzufügen oder entfernen",
                    "Plus and minus on every cover row to add or remove lines"),
                Fixed("Das Banner wechselt nicht mehr weiter, solange Playnite minimiert ist",
                    "The banner no longer keeps changing while Playnite is minimized"),
                Fixed("Lange Namen bei kostenlosen Spielen gehen in eine zweite Zeile, das Datum steht hinter dem Store",
                    "Long names of free games wrap to a second line, the date follows the store")
            } },
            new Release { Version = new Version(0, 51, 0), Changes = new[]
            {
                New("Menü \"⋯\" an der Beschreibung: Schriftgröße bis +6 und Bilder/Videos oder alles zentrieren",
                    "\"⋯\" menu on the description: font size up to +6 and center images/videos or everything"),
                New("Breite der Startseite wählbar: Normal, Breit oder Volle Breite",
                    "Selectable home page width: normal, wide or full width"),
                New("Felder der rechten Spalte und Cover-Reihen lassen sich einklappen",
                    "Cards in the right column and cover rows can be collapsed"),
                New("Die rechte Spalte wandert beim Scrollen mit",
                    "The right column follows along while scrolling"),
                New("Neue Knöpfe zum Umschalten zwischen Tabs und Liste, Anzahl der Spiele als Schild",
                    "New buttons to switch between tabs and list, game count shown as a badge"),
                New("Monatskürzel unter dem Erfolge-Diagramm",
                    "Month names below the achievement chart"),
                New("Screenshots werden beim Öffnen der Details automatisch abgerufen (Screenshot Utilities)",
                    "Screenshots are fetched automatically when you open the details (Screenshot Utilities)"),
                Fixed("Nach dem Spielende wird die Startseite sofort aktualisiert",
                    "The home page updates right after you quit a game"),
                Fixed("Transparente AVIF-Bilder in der Beschreibung hatten einen weißen Hintergrund",
                    "Transparent AVIF images in the description had a white background"),
                Fixed("Die Knöpfe oben rechts haben mehr Abstand zu den Fensterknöpfen",
                    "More space between the top right buttons and the window buttons")
            } },
            new Release { Version = new Version(0, 50, 0), Changes = new[]
            {
                New("Spiele-Nebel: Hintergründe installierter Spiele blenden leicht ein und aus (Anzahl, Sichtbarkeit und Dauer einstellbar)",
                    "Game fog: backgrounds of installed games fade softly in and out (number, visibility and duration adjustable)"),
                New("Spieldetails mit Kino-Banner aus dem Hintergrundbild, Spiellogo und Info-Schildchen",
                    "Game details with a cinema banner from the background image, game logo and info chips"),
                New("Beschreibung mit Formatierung, Bildern, animierten GIFs und Videos",
                    "Description with formatting, images, animated GIFs and videos"),
                New("Screenshots in den Spieldetails mit Großansicht (Addon Screenshot Utilities)",
                    "Screenshots in the game details with a large viewer (Screenshot Utilities add-on)"),
                New("Neue Aufteilung der Spieldetails mit eigenem Feld für Beschreibung und HowLongToBeat",
                    "New game detail layout with separate cards for description and HowLongToBeat"),
                New("Größere Schrift auf der ganzen Startseite",
                    "Larger text across the home page"),
                New("Tab \"Info\" zeigt auch Screenshot Utilities und Extra Metadata Loader",
                    "The \"Info\" tab also lists Screenshot Utilities and Extra Metadata Loader"),
                Fixed("Mausrad scrollt auf der Startseite und in der Beschreibung schneller",
                    "The mouse wheel scrolls faster on the home page and in the description")
            } },
            new Release { Version = new Version(0, 41, 1), Changes = new[]
            {
                Fixed("Knöpfe für Einstellungen und Bearbeiten reagierten mit manchen Themes nicht (z.B. Glassnite Desktop)",
                    "The settings and edit buttons did not respond with some themes (e.g. Glassnite Desktop)")
            } },
            new Release { Version = new Version(0, 41, 0), Changes = new[]
            {
                New("Statistik-Übersicht: Kennzahlen, Genres, Stores und Plattformen, Top 10, Stunden je Monat und Erscheinungsjahre",
                    "Statistics overview: key figures, genres, stores and platforms, top 10, hours per month and release years"),
                New("Kachel \"Meistgespielt\" mit Siegerpodest (ersetzt \"Bibliothek in Zahlen\")",
                    "\"Most played\" tile with a podium (replaces \"Library in numbers\")"),
                New("Kachel \"Was spiele ich heute?\" mit passenden Vorschlägen, Würfel und Reiter \"Spielzeit\" (ersetzt \"Als Nächstes\")",
                    "\"What should I play?\" tile with matching suggestions, dice and a \"Playtime\" tab (replaces \"Next up\")"),
                New("Kachel \"Deine Woche\": Spielzeit, Vergleich zur Vorwoche und Spiel der Woche (benötigt GameActivity)",
                    "\"Your week\" tile: playtime, comparison with last week and game of the week (requires GameActivity)"),
                New("Cover-Reihe \"Installiert\", sortiert nach Installationsdatum (von Playnite nicht unterstützt, eigener Abfrage-Code, experimentell)",
                    "\"Installed\" cover row sorted by install date (not supported by Playnite, custom detection code, experimental)"),
                New("Tab \"Info\" zeigt, welche Addons installiert sind und Daten liefern",
                    "The \"Info\" tab shows which add-ons are installed and provide data"),
                New("Hintergrund jetzt standardmäßig auch in den Overlays",
                    "Background is now also used in the overlays by default")
            } },
            new Release { Version = new Version(0, 40, 0), Teaser = true, Changes = new[]
            {
                New("Bearbeitungsmodus direkt auf der Startseite (Stift-Knopf): Kacheln verschieben, ein- und ausblenden und einstellen",
                    "Edit mode right on the home page (pencil button): drag tiles, show, hide and configure them"),
                New("Rechtsklick auf eine Kachel öffnet ihre Optionen",
                    "Right-click a tile to open its options"),
                New("Cover-Reihen: je Kategorie bis zu 6 Zeilen, Reihenfolge, Sortierung und Filterpreset direkt wählbar",
                    "Cover rows: up to 6 lines per category, order, sorting and filter preset selectable in place"),
                New("Rahmen um Kategorien, Banner, Game Pass und Gerade kostenlos",
                    "Framed cards for categories, banner, Game Pass and free games"),
                New("Logo im Tab \"Info\"",
                    "Logo in the \"Info\" tab"),
                New("Banner-Pfeile schmal neben dem Bild, wie bei den Cover-Reihen",
                    "Slim banner arrows beside the image, matching the cover rows"),
                New("Spielstatus in drei Farben und gleichmäßig verteilt",
                    "Game status in three colors, evenly spaced"),
                Fixed("Fehlermeldung beim Ändern von Werten mit manchen Themes (BorderBrush)",
                    "Error message when changing values with some themes (BorderBrush)"),
                Fixed("Filterpreset-Reihen ohne ausgewähltes Preset sind jetzt ausgeschaltet",
                    "Filter preset rows without a selected preset are now switched off")
            } },
            new Release { Version = new Version(0, 38, 0), Changes = new[]
            {
                New("Eigenes Bild als Hintergrund mit Zoom, Schwenk, Unschärfe, Abdunkeln, Sättigung, Farbton und Vignette",
                    "Use your own image as background with zoom, pan, blur, darken, saturation, tint and vignette"),
                New("Partikel: Schnee, funkelnde Sterne und Bokeh-Lichter",
                    "Particles: snow, twinkling stars and bokeh lights"),
                New("\"Was ist neu\" nach jedem Update",
                    "\"What's new\" after every update")
            } },
            new Release { Version = new Version(0, 37, 0), Changes = new[]
            {
                New("Effekte beim Überfahren der Cover: Vergrößern, Anheben, Bildzoom",
                    "Cover hover effects: enlarge, lift, image zoom"),
                New("Spielen/Installieren-Knopf auf dem Cover (in den Einstellungen aktivierbar)",
                    "Play/install button on the cover (can be enabled in the settings)"),
                New("Gerade kostenlos: auch IndieGala", "Currently free: now includes IndieGala"),
                Fixed("Reine Handyspiele werden bei \"Gerade kostenlos\" nicht mehr angezeigt",
                    "Mobile-only games are no longer listed under \"Currently free\"")
            } },
            new Release { Version = new Version(0, 36, 2), Changes = new[]
            {
                Fixed("Rest des vorherigen Bildes am Rand des großen Banners",
                    "Leftover of the previous image at the edge of the large banner"),
                Fixed("Fehler beim Neustart von Playnite nach einem Update",
                    "Error while Playnite restarts after an update")
            } },
            new Release { Version = new Version(0, 36, 1), Changes = new[]
            {
                New("Eigene Logdatei, zu öffnen im Tab \"Info\"", "Own log file, open it in the \"Info\" tab"),
                Fixed("Gestreckte Cover bei eigenen Themes", "Stretched covers with custom themes")
            } }
        };

        // Nach einem Update: alles seit der zuletzt gesehenen Version.
        // Ohne gemerkte Version nur die installierte.
        public static void ShowAfterUpdate(Window owner, Version last, Version installed)
        {
            var list = new List<Release>();
            foreach (var release in Releases)
            {
                if (release.Version <= installed && (last == null ? release.Version == installed : release.Version > last))
                {
                    list.Add(release);
                }
            }

            if (list.Count > 0)
            {
                Show(owner, list);
            }
        }

        public static void ShowAll(Window owner)
        {
            Show(owner, Releases);
        }

        private static void Show(Window owner, IList<Release> releases)
        {
            const string xaml = @"
<Border xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
        xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Background='#FF202024' BorderBrush='#FF5A5A66' BorderThickness='1' CornerRadius='12' Padding='24,20'>
  <Border.Resources>
    <Style TargetType='TextBlock'>
      <Setter Property='Foreground' Value='#FFF2F2F2'/>
      <Setter Property='TextWrapping' Value='Wrap'/>
      <Setter Property='FontSize' Value='14'/>
    </Style>
    <Style x:Key='PhButton' TargetType='Button'>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Foreground' Value='White'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='Back' Background='#FF3A3A44' CornerRadius='6' Padding='18,8'>
              <ContentPresenter HorizontalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='Back' Property='Background' Value='#FF50505E'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
  </Border.Resources>
  <DockPanel>
    <TextBlock x:Name='Title' DockPanel.Dock='Top' FontSize='22' FontWeight='Bold' Margin='0,0,0,12'/>
    <DockPanel DockPanel.Dock='Bottom' Margin='0,16,0,0' LastChildFill='False'>
      <Button x:Name='GitHub' DockPanel.Dock='Left' Style='{StaticResource PhButton}'/>
      <Button x:Name='Close' DockPanel.Dock='Right' Style='{StaticResource PhButton}' IsDefault='True' IsCancel='True'/>
    </DockPanel>
    <ScrollViewer VerticalScrollBarVisibility='Auto'>
      <StackPanel x:Name='List' Margin='0,0,10,0'/>
    </ScrollViewer>
  </DockPanel>
</Border>";
            try
            {
                var panel = (Border)XamlReader.Parse(xaml);
                var german = Loc.Culture.TwoLetterISOLanguageName == "de";
                ((TextBlock)panel.FindName("Title")).Text = Loc.T("LOCPH_WhatsNew");
                var content = (StackPanel)panel.FindName("List");
                foreach (var release in releases)
                {
                    content.Children.Add(new TextBlock
                    {
                        Text = "Version " + release.Version,
                        FontWeight = FontWeights.Bold,
                        FontSize = 17,
                        Margin = new Thickness(0, 8, 0, 4)
                    });
                    AddGroup(content, release, false, german);
                    AddGroup(content, release, true, german);
                    if (release.Teaser && release == releases[0])
                    {
                        AddTeaser(content, german);
                    }
                }

                var window = new Window
                {
                    Title = "Playnite Home",
                    WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.NoResize,
                    AllowsTransparency = true,
                    Background = Brushes.Transparent,
                    ShowInTaskbar = false,
                    Width = 560,
                    SizeToContent = SizeToContent.Height,
                    MaxHeight = Math.Min(620, SystemParameters.WorkArea.Height - 40),
                    Content = panel
                };
                if (owner != null && owner.IsVisible)
                {
                    window.Owner = owner;
                    window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                }
                else
                {
                    window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                }

                var close = (Button)panel.FindName("Close");
                close.Content = Loc.T("LOCPH_Close");
                close.Click += (s, e) => window.Close();
                var github = (Button)panel.FindName("GitHub");
                github.Content = Loc.T("LOCPH_WhatsNewGitHub");
                github.Click += (s, e) =>
                {
                    try
                    {
                        Process.Start(ReleasesUrl);
                    }
                    catch (Exception ex)
                    {
                        Log.Warn(ex, "Browser nicht geoeffnet");
                    }
                };
                panel.MouseLeftButtonDown += (s, e) =>
                {
                    if (e.ButtonState == MouseButtonState.Pressed)
                    {
                        window.DragMove();
                    }
                };
                window.ShowDialog();
            }
            catch (Exception ex)
            {
                Log.Warn(ex, "Was-ist-neu-Fenster nicht angezeigt");
            }
        }

        private static void AddTeaser(StackPanel content, bool german)
        {
            var text = new TextBlock { Margin = new Thickness(0, 14, 0, 8) };
            text.Inlines.Add(new System.Windows.Documents.Run(german
                ? "In der nächsten Version kommt noch viel mehr "
                : "Much more is coming in the next version "));
            text.Inlines.Add(new System.Windows.Documents.Run("Stay Tuned")
                { FontWeight = FontWeights.Bold, FontStyle = FontStyles.Italic });
            content.Children.Add(text);
        }

        private static void AddGroup(StackPanel content, Release release, bool fix, bool german)
        {
            var started = false;
            foreach (var change in release.Changes)
            {
                if (change.Fix != fix)
                {
                    continue;
                }

                if (!started)
                {
                    started = true;
                    content.Children.Add(new TextBlock
                    {
                        Text = Loc.T(fix ? "LOCPH_WhatsNewFixed" : "LOCPH_WhatsNewNew"),
                        Opacity = 0.65,
                        Margin = new Thickness(0, 4, 0, 2)
                    });
                }

                var line = new DockPanel { Margin = new Thickness(4, 1, 0, 1) };
                var dot = new TextBlock { Text = "•", Margin = new Thickness(0, 0, 8, 0) };
                DockPanel.SetDock(dot, Dock.Left);
                line.Children.Add(dot);
                line.Children.Add(new TextBlock { Text = german ? change.De : change.En });
                content.Children.Add(line);
            }
        }
    }
}
