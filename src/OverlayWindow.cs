using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace PlayniteHome
{
    // Home als Fenster ueber der aktuellen Playnite-Ansicht
    internal class OverlayWindow : Window
    {
        private const string CloseButtonXaml = @"
<Button xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
        Width='36' Height='36' Margin='0,0,0,8' HorizontalAlignment='Right' Cursor='Hand' ToolTip='{DynamicResource LOCPH_CloseEsc}'>
  <Button.Template>
    <ControlTemplate TargetType='Button'>
      <Border Background='#E6202020' BorderBrush='White' BorderThickness='1' CornerRadius='18'>
        <TextBlock Text='✕' Foreground='White' FontSize='17.5' HorizontalAlignment='Center' VerticalAlignment='Center'/>
      </Border>
    </ControlTemplate>
  </Button.Template>
</Button>";

        // Deckt genau den Inhalt des Playnite-Fensters ab, auch wenn es maximiert ist
        private void CoverOwner(Window owner)
        {
            var content = owner.Content as FrameworkElement;
            var source = PresentationSource.FromVisual(owner);
            if (content == null || source == null)
            {
                WindowStartupLocation = WindowStartupLocation.CenterOwner;
                Width = owner.ActualWidth;
                Height = owner.ActualHeight;
                return;
            }

            var corner = source.CompositionTarget.TransformFromDevice.Transform(content.PointToScreen(new Point(0, 0)));
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = corner.X;
            Top = corner.Y;
            Width = content.ActualWidth;
            Height = content.ActualHeight;
        }

        public OverlayWindow(Window owner, Func<Action, UserControl> createView, HomeSettings settings)
        {
            Owner = owner;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            ShowInTaskbar = false;
            CoverOwner(owner);
            Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0));

            var view = createView(Close);
            var frame = new Border { CornerRadius = new CornerRadius(12), Child = view };
            frame.SetResourceReference(Border.BackgroundProperty, "WindowBackgourndBrush");
            frame.SizeChanged += (s, e) => frame.Clip = new RectangleGeometry(new Rect(e.NewSize), 12, 12);

            // Eigene Vorlage, damit das X in jedem Theme sichtbar ist
            var close = (Button)XamlReader.Parse(CloseButtonXaml);
            close.Click += (s, e) => Close();

            // Das X sitzt in einer eigenen Leiste ueber der Home-Seite
            var panel = new DockPanel();
            DockPanel.SetDock(close, Dock.Top);
            panel.Children.Add(close);
            panel.Children.Add(frame);

            // Aussen bleibt ein abgedunkelter Rand, ein Klick darauf schliesst.
            // Der schmale Rand um das Panel nimmt die Griffe zum Groessenaendern auf.
            const double grip = 8;
            panel.Margin = new Thickness(grip);
            var chrome = new Grid();
            chrome.Children.Add(panel);
            var root = new Grid { Background = Brushes.Transparent };
            root.Children.Add(chrome);

            Action restore = () =>
            {
                var side = Math.Max(0, root.ActualWidth * 0.14 - grip);
                var top = Math.Max(0, root.ActualHeight * 0.11 - grip);
                chrome.ClearValue(FrameworkElement.WidthProperty);
                chrome.ClearValue(FrameworkElement.HeightProperty);
                chrome.HorizontalAlignment = HorizontalAlignment.Stretch;
                chrome.VerticalAlignment = VerticalAlignment.Stretch;
                chrome.Margin = new Thickness(side, top, side, top);
            };
            var resizer = new PanelResizer(root, chrome, 600, 400,
                () => settings.Options.RememberOverlays ? settings.Options.HomeRect : null,
                rect =>
                {
                    if (settings.Options.RememberOverlays)
                    {
                        settings.Options.HomeRect = rect;
                        settings.EndEdit();
                    }
                },
                restore);
            resizer.AddMoveHandle(chrome, 36, new Thickness(grip * 2, grip, 56, 0));
            resizer.AddResizeHandles(chrome, grip);
            root.MouseLeftButtonUp += (s, e) =>
            {
                if (ReferenceEquals(e.OriginalSource, root))
                {
                    Close();
                }
            };
            Content = root;
            // Ansicht aushaengen, damit ihre Timer angehalten werden
            Closed += (s, e) => frame.Child = null;

            // Offene Detailfenster fangen Esc vorher selbst ab
            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    Close();
                }
            };
            Loaded += (s, e) => view.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
    }

    // Macht ein Overlay verschiebbar und in der Groesse aenderbar.
    // Ohne gespeicherte Werte bleibt die Standardanordnung erhalten.
    internal class PanelResizer
    {
        private const string HandleXaml = @"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Thumb'>
  <Grid Background='Transparent'>CONTENT</Grid>
</ControlTemplate>";

        private const string MoveMark =
            "<Border Width='48' Height='5' CornerRadius='3' Background='#99808080' VerticalAlignment='Center' HorizontalAlignment='Center'/>";

        private const string CornerMark =
            "<Path Data='M10,0 L0,10 M10,5 L5,10' Stroke='#B0808080' StrokeThickness='1.5' HorizontalAlignment='Right' VerticalAlignment='Bottom' Margin='0,0,3,3'/>";

        private readonly FrameworkElement host;
        private readonly FrameworkElement panel;
        private readonly double minWidth;
        private readonly double minHeight;
        private readonly Func<PanelRect> load;
        private readonly Action<PanelRect> save;
        private readonly Action restore;
        private Rect current;
        private bool moved;

        public PanelResizer(FrameworkElement host, FrameworkElement panel, double minWidth, double minHeight,
            Func<PanelRect> load, Action<PanelRect> save, Action restore)
        {
            this.host = host;
            this.panel = panel;
            this.minWidth = minWidth;
            this.minHeight = minHeight;
            this.load = load;
            this.save = save;
            this.restore = restore;
            host.SizeChanged += (s, e) => Apply();
        }

        public void Apply()
        {
            var saved = load();
            if (saved == null || saved.Width <= 0 || saved.Height <= 0)
            {
                restore();
                return;
            }

            if (host.ActualWidth <= 0 || host.ActualHeight <= 0)
            {
                return;
            }

            // Ein kleineres Fenster veraendert die gespeicherten Werte nicht
            var width = Math.Min(Math.Max(saved.Width, minWidth), host.ActualWidth);
            var height = Math.Min(Math.Max(saved.Height, minHeight), host.ActualHeight);
            Place(new Rect(Clamp(saved.X, 0, host.ActualWidth - width), Clamp(saved.Y, 0, host.ActualHeight - height), width, height));
        }

        // Griffe an Raendern und Ecken; handles liegt deckungsgleich auf dem Panel
        public void AddResizeHandles(Grid handles, double size)
        {
            var corner = size * 2;
            Add(handles, "", Cursors.SizeWE, HorizontalAlignment.Left, VerticalAlignment.Stretch, size, double.NaN, -1, 0);
            Add(handles, "", Cursors.SizeWE, HorizontalAlignment.Right, VerticalAlignment.Stretch, size, double.NaN, 1, 0);
            Add(handles, "", Cursors.SizeNS, HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, size, 0, -1);
            Add(handles, "", Cursors.SizeNS, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, size, 0, 1);
            Add(handles, "", Cursors.SizeNWSE, HorizontalAlignment.Left, VerticalAlignment.Top, corner, corner, -1, -1);
            Add(handles, "", Cursors.SizeNESW, HorizontalAlignment.Right, VerticalAlignment.Top, corner, corner, 1, -1);
            Add(handles, "", Cursors.SizeNESW, HorizontalAlignment.Left, VerticalAlignment.Bottom, corner, corner, -1, 1);
            Add(handles, CornerMark, Cursors.SizeNWSE, HorizontalAlignment.Right, VerticalAlignment.Bottom, corner, corner, 1, 1);
        }

        // Leiste zum Verschieben am oberen Rand, rechts bleibt Platz fuer das X
        public void AddMoveHandle(Grid handles, double height, Thickness margin)
        {
            var thumb = Add(handles, MoveMark, Cursors.SizeAll, HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, height, 0, 0);
            thumb.Margin = margin;
            thumb.ToolTip = Loc.T("LOCPH_DragToMove");
        }

        private Thumb Add(Grid handles, string mark, Cursor cursor, HorizontalAlignment horizontal, VerticalAlignment vertical,
            double width, double height, int dirX, int dirY)
        {
            var thumb = new Thumb
            {
                Template = (ControlTemplate)XamlReader.Parse(HandleXaml.Replace("CONTENT", mark)),
                Cursor = cursor,
                HorizontalAlignment = horizontal,
                VerticalAlignment = vertical,
                Width = width,
                Height = height,
                Focusable = false
            };
            thumb.DragStarted += (s, e) =>
            {
                moved = false;
                var corner = panel.TranslatePoint(new Point(0, 0), host);
                current = new Rect(corner.X, corner.Y, panel.ActualWidth, panel.ActualHeight);
            };
            thumb.DragDelta += (s, e) => Drag(dirX, dirY, e.HorizontalChange, e.VerticalChange);
            thumb.DragCompleted += (s, e) =>
            {
                if (moved)
                {
                    save(new PanelRect { X = current.X, Y = current.Y, Width = current.Width, Height = current.Height });
                }
            };
            handles.Children.Add(thumb);
            return thumb;
        }

        // dirX/dirY: -1 linker/oberer Rand, 1 rechter/unterer Rand, beide 0 = verschieben
        private void Drag(int dirX, int dirY, double dx, double dy)
        {
            if (dx == 0 && dy == 0)
            {
                return;
            }

            double left = current.Left, top = current.Top, right = current.Right, bottom = current.Bottom;
            if (dirX == 0 && dirY == 0)
            {
                left = Clamp(left + dx, 0, host.ActualWidth - current.Width);
                top = Clamp(top + dy, 0, host.ActualHeight - current.Height);
                right = left + current.Width;
                bottom = top + current.Height;
            }
            else
            {
                if (dirX < 0) left = Clamp(left + dx, 0, right - minWidth);
                if (dirX > 0) right = Clamp(right + dx, left + minWidth, host.ActualWidth);
                if (dirY < 0) top = Clamp(top + dy, 0, bottom - minHeight);
                if (dirY > 0) bottom = Clamp(bottom + dy, top + minHeight, host.ActualHeight);
            }

            moved = true;
            Place(new Rect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top)));
        }

        private void Place(Rect rect)
        {
            current = rect;
            panel.HorizontalAlignment = HorizontalAlignment.Left;
            panel.VerticalAlignment = VerticalAlignment.Top;
            panel.MaxWidth = double.PositiveInfinity;
            panel.MaxHeight = double.PositiveInfinity;
            panel.Margin = new Thickness(rect.X, rect.Y, 0, 0);
            panel.Width = rect.Width;
            panel.Height = rect.Height;
        }

        private static double Clamp(double value, double min, double max)
        {
            return Math.Max(min, Math.Min(value, max));
        }
    }
}
