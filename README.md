<p align="center">
  <img src="branding/logo.jpg" alt="PlayniteHome – Your Games. Your Home." width="640">
</p>

<p align="center">
  
  <em>A home page for Playnite 10 in desktop mode</em>
</p>

<p align="center">
  <a href="https://github.com/Dixon40/PlayniteHome/releases"><b>Download</b></a> ·
  <a href="#deutsch">Deutsch</a> ·
  <a href="#english">English</a>
</p>

<p align="center">
  <img src="branding/screenshot.png" alt="Playnite Home screenshot" width="900">
</p>

---

## Deutsch

Playnite Home ergänzt die Seitenleiste von [Playnite](https://playnite.link/) um eine Startseite. Sie zeigt, was du zuletzt gespielt hast, wie es um deine Bibliothek steht und welche Spiele es gerade kostenlos gibt und vieles mehr.

### Funktionen

**Neu in 0.40**
- **Bearbeitungsmodus** direkt auf der Startseite (Stift-Knopf): Kacheln verschieben, ein- und ausblenden und einstellen, auch per Rechtsklick
- **Cover-Reihen** mit bis zu 6 Zeilen je Kategorie, Filterpreset und Sortierung direkt wählbar
- Neuer Look: Rahmen um die Bereiche, schmale Banner-Pfeile, farbiger Spielstatus

**Spiele**
- **Großes Banner** mit neu hinzugefügten, zuletzt gespielten und noch nicht gespielten Spielen
- **Cover-Reihen** für Zuletzt gespielt, Favoriten, Neu hinzugefügt, Nicht gespielt (zufällig) und zwei Filterpresets, per Tabs umschaltbar oder untereinander, per Pfeil blätterbar (5 bis 50 Cover, Standard 20)
- **Spielzeiten von HowLongToBeat** in Details und Banner sowie **Als Nächstes** (siehe Hinweis unten)
- **Neu im PC Game Pass** (deutscher Markt)
- **Gerade kostenlos** bei Steam, Epic Games Store, GOG und IndieGala (ohne reine Handyspiele)
- **Cover-Effekte** beim Überfahren mit der Maus (Vergrößern, Anheben, Bildzoom), auf Wunsch mit Spielen/Installieren-Knopf
- **Eigenes Bild als Hintergrund** mit Zoom, Schwenk, Unschärfe, Abdunkeln, Sättigung, Farbton, Vignette und Partikeln (Schnee, Sterne, Bokeh)
- **Was ist neu** nach jedem Update, jederzeit auch im Tab „Info“
- Spiele direkt von der Startseite aus starten oder installieren

**Statistik und Erfolge**
- Gesamte Spielzeit sowie beendete, angefangene und offene Spiele
- Größe der Bibliothek und Zahl der installierten Spiele
- Erfolge-Diagramm für die letzten 30 Tage oder 12 Monate \*
- Zuletzt freigeschaltete Erfolge \*

\* Benötigt das Addon **Playnite Achievements**.

**Anpassung**
- Bereiche direkt auf der Startseite ein- und ausblenden und innerhalb ihrer Spalte verschieben
- Heller Modus, dunkler Modus oder Hintergrund und Farben deines Playnite-Themes.
- **Crossbar als Standard-Hintergrund**, animiert und nur für Playnite Home: sechs Animationen, freie Farbe, Stärke und Geschwindigkeit, mit jedem Playnite-Theme
- Animierte Themes (Experimental) z.b Crossbar (https://github.com/danitesler/playnite-extensions) thx.danitesler werden auch unterstützt
- Erfolgsliste in der Detailansicht \*
- Einstellungen in Tabs und Update-Prüfung mit Installation per Klick
- Home als normale Ansicht oder als Overlay öffnen, auf Wunsch direkt beim Start
- Overlays verschieben und in der Größe ändern
- Deutsch und Englisch, passend zur Spracheinstellung von Playnite (weitere Sprachen kommen demnächst)

### Installation

1. `PlayniteHome.pext` unter [Releases](https://github.com/Dixon40/PlayniteHome/releases) herunterladen.
2. Die Datei doppelklicken und die Installation bestätigen.
3. Playnite neu starten.
4. In der Seitenleiste auf das Haus-Symbol klicken.

Für die Erfolge-Anzeigen zusätzlich Playnite Achievements installieren und dort einmal aktualisieren.

### Wichtig: Spielzeiten brauchen den Fork

Das ursprüngliche HowLongToBeat-Addon von Lacro59 funktioniert zurzeit nicht zuverlässig. Bitte diesen Fork verwenden: [Walteppich/playnite-howlongtobeat-plugin v3.13-sdk615](https://github.com/Walteppich/playnite-howlongtobeat-plugin/releases/tag/v3.13-sdk615). Er stammt von einem Dritten und gehört nicht zu Playnite Home. Die Zeiten zuerst im Addon herunterladen; Playnite Home liest nur die gespeicherten Daten.

### Selbst bauen

Voraussetzung ist Windows mit installiertem Playnite.

1. Repository herunterladen und vollständig entpacken.
2. `build.bat` starten. Das Skript erzeugt `PlayniteHome.pext`.
3. `PlayniteHome.pext` doppelklicken und Playnite neu starten.

Bei einer portablen Installation den Ordner angeben, in dem `Playnite.SDK.dll` liegt:

```bat
build.bat "D:\Playnite"
```

### Hinweise

- Die Game-Pass-Liste nutzt eine nicht dokumentierte Schnittstelle von Microsoft und kann jederzeit ausfallen.
- Neustart, Spielstart und die Position in der Seitenleiste nutzen interne Playnite-Funktionen. Ein Playnite-Update kann sie brechen.
- Die Datenbank von Playnite Achievements wird nur gelesen, nie verändert.
- Die Update-Prüfung fragt bei GitHub nach dem neuesten Release. Installiert wird erst nach deinem Klick.

### Fehler melden

Fehler und Ideen gerne als [Issue](https://github.com/Dixon40/PlayniteHome/issues) eintragen, am besten mit der Version von Playnite und Playnite Home.

---

## English

Playnite Home adds a home page to the [Playnite](https://playnite.link/) sidebar. It shows what you played last, how your library is doing and which games are currently free and much more.

### Features

**New in 0.40**
- **Edit mode** right on the home page (pencil button): drag, show, hide and configure tiles, also via right-click
- **Cover rows** with up to 6 lines per category, filter preset and sorting selectable in place
- New look: framed sections, slim banner arrows, colored game status

**Games**
- **Large banner** with recently added, recently played and unplayed games
- **Cover rows** for recently played, favorites, recently added, not played (random) and two filter presets, switchable via tabs or stacked, scrollable with arrows (5 to 50 covers, default 20)
- **HowLongToBeat playtimes** in details and banner, plus **Next up** (see note below)
- **New on PC Game Pass** (German market)
- **Currently free** on Steam, Epic Games Store, GOG and IndieGala (mobile-only games excluded)
- **Cover hover effects** (enlarge, lift, image zoom) with an optional play/install button
- **Your own image as background** with zoom, pan, blur, darken, saturation, tint, vignette and particles (snow, stars, bokeh)
- **What's new** after every update, also available any time in the "Info" tab
- Launch or install games straight from the home page

**Statistics and achievements**
- Total playtime, plus finished, started and unplayed games
- Library size and number of installed games
- Achievement chart for the last 30 days or 12 months \*
- Recently unlocked achievements \*

\* Requires the **Playnite Achievements** add-on.

**Customization**
- Show, hide and drag sections within their column, right on the home page
- Light mode, dark mode, or the background and colors of your Playnite theme
- **Crossbar as the default background**, animated and for Playnite Home only: six animations, any color, strength and speed, with any Playnite theme
- Animated themes (experimental)—for example, Crossbar (https://github.com/danitesler/playnite-extensions) thanks to danitesler—are also supported.
- Achievement list in the detail view \*
- Tabbed settings and update check with one-click install
- Open Home as a regular view or as an overlay, optionally at startup
- Move and resize overlays
- English and German, following the Playnite language setting (More Language soon)

### Installation

1. Download `PlayniteHome.pext` from [Releases](https://github.com/Dixon40/PlayniteHome/releases).
2. Double-click the file and confirm the installation.
3. Restart Playnite.
4. Click the house icon in the sidebar.

For the achievement sections, also install Playnite Achievements and refresh it once.

### Important: playtimes require the fork

The original HowLongToBeat add-on by Lacro59 currently does not work reliably. Please use this fork: [Walteppich/playnite-howlongtobeat-plugin v3.13-sdk615](https://github.com/Walteppich/playnite-howlongtobeat-plugin/releases/tag/v3.13-sdk615). It is maintained by a third party and is not part of Playnite Home. Download the times in the add-on first; Playnite Home only reads the stored data.

### Build from source

You need Windows with Playnite installed.

1. Download the repository and extract it completely.
2. Run `build.bat`. The script creates `PlayniteHome.pext`.
3. Double-click `PlayniteHome.pext` and restart Playnite.

For a portable installation, pass the folder that contains `Playnite.SDK.dll`:

```bat
build.bat "D:\Playnite"
```

### Notes

- The Game Pass list uses an undocumented Microsoft endpoint and may stop working at any time.
- Restart, game launch and the sidebar position rely on Playnite internals. A Playnite update may break them.
- The Playnite Achievements database is only read, never modified.
- The update check asks GitHub for the latest release. Nothing is installed until you click.

### Reporting bugs

Please open an [issue](https://github.com/Dixon40/PlayniteHome/issues) for bugs and ideas, ideally with your Playnite and Playnite Home versions.

---

## Datenquellen / Data sources

- Kostenlose Spiele / Free games: [GamerPower.com](https://www.gamerpower.com/)
- PC Game Pass: Microsoft / Xbox
- Animierte Hintergründe / Animated backgrounds: [Crossbar](https://github.com/danitesler/playnite-extensions/tree/main/src/themes/Crossbar) von / by danitesler, MIT ([THIRD-PARTY.txt](THIRD-PARTY.txt))

Keine Verbindung zu Playnite, Microsoft, Xbox, Valve, Epic, GOG oder GamerPower.<br>
<em>Not affiliated with Playnite, Microsoft, Xbox, Valve, Epic, GOG or GamerPower.</em>
