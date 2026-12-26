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
