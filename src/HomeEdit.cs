using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace PlayniteHome
{
    // Gestrichelter Rahmen um eine Kachel; blau bei der gezogenen
    internal class EditAdorner : Adorner
    {
        public bool Active;

        public EditAdorner(UIElement element) : base(element)
        {
            IsHitTestVisible = false;
        }

        protected override void OnRender(DrawingContext context)
        {
            var size = AdornedElement.RenderSize;
            var brush = new SolidColorBrush(Active ? Color.FromRgb(0x4C, 0xC2, 0xFF) : Color.FromArgb(150, 160, 160, 170));
            var pen = new Pen(brush, Active ? 2.5 : 1.5) { DashStyle = new DashStyle(new double[] { 5, 3 }, 0) };
            // In der linken Spalte ragen die Felder in den Rand, der Rahmen liegt aussen herum
            var parent = VisualTreeHelper.GetParent(AdornedElement) as FrameworkElement;
            var side = parent != null && parent.Name == "LeftColumn" ? 28 : 7;
            context.DrawRoundedRectangle(null, pen, new Rect(-side, -4, size.Width + side * 2, size.Height + 4), 10, 10);
        }
    }

    // Anzeige beim Ziehen: markiertes Ziel und Schild an der Maus
    internal class DragAdorner : Adorner
    {
        private readonly Border target;
        private readonly Border chip;
        private readonly TextBlock chipText;
        private Rect targetArea = Rect.Empty;
        private Point mouse;

        public DragAdorner(UIElement element, string targetText) : base(element)
        {
            IsHitTestVisible = false;
            var accent = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
            target = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(120, 0x4C, 0xC2, 0xFF)),
                BorderBrush = accent,
                BorderThickness = new Thickness(3),
                CornerRadius = new CornerRadius(10),
                Child = new Border
                {
                    Background = accent,
                    CornerRadius = new CornerRadius(16),
                    Padding = new Thickness(16, 6, 16, 7),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = targetText, Foreground = Brushes.Black, FontWeight = FontWeights.SemiBold, FontSize = 15.5 }
                }
            };
            chipText = new TextBlock { Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 14.5 };
            chip = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(245, 30, 26, 42)),
                BorderBrush = accent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 6, 12, 7),
                Child = chipText
            };
            AddVisualChild(target);
            AddVisualChild(chip);
        }

        // area leer: kein Ziel unter der Maus
        public void Update(Point position, string text, Rect area)
        {
            mouse = position;
            chipText.Text = text;
            targetArea = area;
            target.Visibility = area.IsEmpty ? Visibility.Hidden : Visibility.Visible;
            InvalidateMeasure();
            InvalidateArrange();
        }

        protected override int VisualChildrenCount
        {
            get { return 2; }
        }

        protected override Visual GetVisualChild(int index)
        {
            return index == 0 ? target : chip;
        }

        protected override Size MeasureOverride(Size constraint)
        {
            var size = AdornedElement.RenderSize;
            target.Measure(targetArea.IsEmpty ? new Size() : targetArea.Size);
            chip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return size;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            target.Arrange(targetArea.IsEmpty ? new Rect() : targetArea);
            chip.Arrange(new Rect(new Point(mouse.X + 16, mouse.Y + 12), chip.DesiredSize));
            return finalSize;
        }
    }

    // Bearbeitungsmodus der Startseite: Kacheln verschieben und direkt einstellen
    internal partial class HomeView
    {
        private const string GripGlyph = "\uE784";
        private const string GearGlyph = "\uE713";
        private const string HideGlyph = "\uED1A";
        private const string UpGlyph = "\uE70E";
        private const string DownGlyph = "\uE70D";

        private bool editing;
        private HomeOptions editBackup;
        private Popup popup;
        private FrameworkElement dragged;
        private Point dragStart;
        private bool dragging;
        private int dropIndex;
        private DragAdorner dragMark;

        private void InitEditMode()
        {
            Find<Button>("EditButton").Click += (x, e) => Run(StartEdit);
            Find<Button>("EditAddButton").Click += (x, e) => Run(() => ShowHidden((Button)x));
            Find<Button>("EditCancelButton").Click += (x, e) => Run(() => EndEditMode(false));
            Find<Button>("EditDoneButton").Click += (x, e) => Run(() => EndEditMode(true));

            foreach (var section in settings.Options.MainSections.Concat(settings.Options.SideSections).ToList())
            {
                Attach(section.Key, Find<StackPanel>("Sec_" + section.Key));
            }

            // Nicht gespeicherte Aenderungen beim Verlassen der Seite verwerfen
            view.Unloaded += (x, e) =>
            {
                ClosePopup();
                if (editing)
                {
                    Run(() => EndEditMode(false));
                }
            };
        }

        private void Attach(string key, StackPanel section)
        {
            section.PreviewMouseRightButtonUp += (x, e) =>
            {
                e.Handled = true;
                Run(() => ShowOptions(key, section, PlacementMode.MousePoint));
            };
            section.MouseLeftButtonDown += (x, e) =>
            {
                if (!editing)
                {
                    return;
                }

                dragged = section;
                dragStart = e.GetPosition(view);
                dragging = false;
                section.CaptureMouse();
                e.Handled = true;
            };
            section.MouseMove += (x, e) =>
            {
                if (dragged == section)
                {
                    Run(() => Drag(e));
                }
            };
            section.MouseLeftButtonUp += (x, e) =>
            {
                if (dragged == section)
                {
                    Run(() => Drop(key));
                }
            };
            section.LostMouseCapture += (x, e) =>
            {
                if (dragged == section)
                {
                    ResetDrag();
                }
            };
        }

        private void StartEdit()
        {
            ClosePopup();
            ClearSearch();
            editBackup = settings.Options.Copy();
            openChoice = null;
            openRow = null;
            editing = true;
            ApplyLayout(); // alles untereinander
            ShowEditControls();
            ShowRows(); // ohne Plus und Minus
            Decorate();
        }

        private void EndEditMode(bool save)
        {
            if (!editing)
            {
                return;
            }

            ClosePopup();
            ResetDrag();
            editing = false;
            Undecorate();
            if (save)
            {
                settings.EndEdit();
            }
            else
            {
                settings.Options = editBackup;
            }

            editBackup = null;
            ShowEditControls();
            Reload();
        }

        private void ShowEditControls()
        {
            UpdateStickyColumn();
            ShowWidthSwitch();
            Find<FrameworkElement>("EditBar").Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
            Find<FrameworkElement>("SearchBox").Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
            Find<FrameworkElement>("EditButton").Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
            Find<FrameworkElement>("ConfigButton").Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
            if (editing)
            {
                Find<FrameworkElement>("UpdateButton").Visibility = Visibility.Collapsed;
            }
            else
            {
                CheckUpdateButton();
            }
        }

        private void Reload()
        {
            ApplyLayout();
            Refresh();
            ShowFreeState();
            ShowGamePassState();
            ShowRecompState();
            ShowUpcomingState();
            LoadFreeGames();
            LoadSubscriptions(false);
            LoadRecomps(false);
            LoadUpcoming(false);
            slideTimer.Interval = TimeSpan.FromSeconds(Math.Max(2, settings.Options.SlideSeconds));
        }

        // Nach jeder Aenderung; ausserhalb des Bearbeitungsmodus wird sofort gespeichert
        private void Changed()
        {
            if (!editing)
            {
                settings.EndEdit();
            }

            Reload();
            if (editing)
            {
                Decorate();
            }
        }

        private IEnumerable<StackPanel> Sections()
        {
            return settings.Options.MainSections.Concat(settings.Options.SideSections)
                .Select(x => Find<StackPanel>("Sec_" + x.Key));
        }

        private SectionOption Section(string key)
        {
            return settings.Options.MainSections.Concat(settings.Options.SideSections).First(x => x.Key == key);
        }

        private void Undecorate()
        {
            foreach (var section in Sections())
            {
                for (var i = section.Children.Count - 1; i >= 0; i--)
                {
                    var child = (FrameworkElement)section.Children[i];
                    if (child.Name == "PhEditHead")
                    {
                        section.Children.RemoveAt(i);
                    }
                    else
                    {
                        child.IsHitTestVisible = true;
                    }
                }

                section.ClearValue(Panel.BackgroundProperty);
                section.ClearValue(FrameworkElement.CursorProperty);
                var layer = AdornerLayer.GetAdornerLayer(section);
                var adorners = layer == null ? null : layer.GetAdorners(section);
                if (adorners != null)
                {
                    foreach (var adorner in adorners.OfType<EditAdorner>().ToList())
                    {
                        layer.Remove(adorner);
                    }
                }
            }
        }

        private void Decorate()
        {
            Undecorate();
            foreach (var option in settings.Options.MainSections.Concat(settings.Options.SideSections).Where(x => x.Visible).ToList())
            {
                var key = option.Key;
                var section = Find<StackPanel>("Sec_" + key);
                foreach (UIElement child in section.Children)
                {
                    child.IsHitTestVisible = false;
                }

                section.Background = Brushes.Transparent;
                section.Cursor = Cursors.SizeAll;
                section.Children.Insert(0, Head(key, section));
                var layer = AdornerLayer.GetAdornerLayer(section);
                if (layer != null)
                {
                    layer.Add(new EditAdorner(section));
                }
            }
        }

        // Leiste ueber der Kachel: Griff, Name, Zahnrad, Ausblenden
        private FrameworkElement Head(string key, StackPanel section)
        {
            var line = new DockPanel();
            var hide = Small(HideGlyph, true, "LOCPH_EditHide", () =>
            {
                Section(key).Visible = false;
                Changed();
            });
            DockPanel.SetDock(hide, Dock.Right);
            line.Children.Add(hide);

            var gear = Small(GearGlyph, true, "LOCPH_EditOptions", () => ShowOptions(key, section, PlacementMode.MousePoint));
            DockPanel.SetDock(gear, Dock.Right);
            line.Children.Add(gear);

            line.Children.Add(Label(GripGlyph + "  ", true, 13));
            line.Children.Add(Label(Section(key).Title, false, 13));

            var content = new StackPanel();
            content.Children.Add(line);
            if (key == "Recent")
            {
                AddRowControls(content, false);
            }

            return new Border
            {
                Name = "PhEditHead",
                Background = new SolidColorBrush(Color.FromArgb(240, 30, 26, 42)),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 4, 4, 4),
                Margin = ((FrameworkElement)section.Parent).Name == "LeftColumn"
                    ? new Thickness(-24, 0, -24, 6)
                    : new Thickness(0, 0, 0, 6),
                Child = content
            };
        }

        private static TextBlock Label(string text, bool icon, double size)
        {
            var label = new TextBlock
            {
                Text = text,
                Foreground = Brushes.White,
                FontSize = size,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            if (icon)
            {
                label.FontFamily = new FontFamily("Segoe MDL2 Assets");
            }

            return label;
        }

        private Button Small(string text, bool icon, string tooltip, Action click)
        {
            const string template = @"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
  <Border x:Name='Box' Background='{TemplateBinding Background}' CornerRadius='6' Padding='{TemplateBinding Padding}'>
    <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
  </Border>
  <ControlTemplate.Triggers>
    <Trigger Property='IsMouseOver' Value='True'>
      <Setter TargetName='Box' Property='Opacity' Value='0.75'/>
    </Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>";
            var button = new Button
            {
                Template = (ControlTemplate)XamlReader.Parse(template),
                Content = Label(text, icon, 13),
                Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                Cursor = Cursors.Hand,
                MinWidth = 28,
                Height = 26,
                Padding = new Thickness(7, 0, 7, 0),
                Margin = new Thickness(4, 0, 0, 0)
            };
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(button, true);
            if (tooltip != null)
            {
                button.ToolTip = Loc.T(tooltip);
            }

            button.Click += (x, e) =>
            {
                e.Handled = true;
                Run(click);
            };
            return button;
        }

        // Zeilen je Cover-Kategorie, Reihenfolge und Sichtbarkeit
        private void AddRowControls(Panel target, bool inPopup)
        {
            foreach (var option in settings.Options.CoverRows.ToList())
            {
                var row = option;
                var open = openRow == row.Key;
                var box = new StackPanel();
                var line = new DockPanel();
                var controls = new StackPanel { Orientation = Orientation.Horizontal };
                DockPanel.SetDock(controls, Dock.Right);
                controls.Children.Add(Label(Loc.T("LOCPH_EditLines"), false, 12));
                controls.Children.Add(Stepper(() => row.Lines, v => row.Lines = v, 1, CoverRowOption.MaxLines, 1, inPopup));
                controls.Children.Add(Small(UpGlyph, true, "LOCPH_EditUp", () => MoveRow(row, -1, target, inPopup)));
                controls.Children.Add(Small(DownGlyph, true, "LOCPH_EditDown", () => MoveRow(row, 1, target, inPopup)));
                var gear = Small(GearGlyph, true, "LOCPH_EditRowOptions", () =>
                {
                    openRow = open ? null : row.Key;
                    openChoice = null;
                    Redraw(inPopup);
                });
                if (open)
                {
                    Highlight(gear);
                }

                controls.Children.Add(gear);
                // Ein Preset kann erst eingeschaltet werden, wenn eines gewaehlt ist
                var missing = row.IsPreset && row.PresetId == Guid.Empty;
                if (missing)
                {
                    controls.Children.Add(Small(Loc.T("LOCPH_EditOff"), false, "LOCPH_EditPickPreset", () =>
                    {
                        openRow = row.Key;
                        openChoice = row.Key + ":preset";
                        Redraw(inPopup);
                    }));
                }
                else
                {
                    controls.Children.Add(Switch(row.Visible, value => row.Visible = value, inPopup));
                }
                line.Children.Add(controls);

                // Bei Presets steht der gewaehlte Name direkt in der Zeile
                var preset = row.IsPreset && row.PresetId != Guid.Empty ? api.Database.FilterPresets.Get(row.PresetId) : null;
                var name = Label(preset == null ? row.Title : preset.Name, false, 13);
                name.Margin = new Thickness(0, 0, 16, 0);
                name.Opacity = row.Visible && !missing ? 1 : 0.5;
                line.Children.Add(name);
                box.Children.Add(line);

                if (open)
                {
                    if (row.IsPreset)
                    {
                        var presets = new List<Choice> { new Choice { Value = Guid.Empty, Text = Loc.T("LOCPH_PresetNone") } };
                        presets.AddRange(api.Database.FilterPresets.OrderBy(x => x.Name)
                            .Select(x => new Choice { Value = x.Id, Text = x.Name }));
                        AddChoice(box, row.Key + ":preset", "LOCPH_EditPreset", presets, row.PresetId,
                            value =>
                        {
                            // Preset waehlen schaltet die Reihe ein, "kein Preset" schaltet sie aus
                            row.PresetId = (Guid)value;
                            row.Visible = row.PresetId != Guid.Empty;
                        }, inPopup);
                    }

                    var sorts = new[] { "LastPlayed", "Added", "InstallDate", "Name", "Playtime", "Random" }
                        .Select(x => new Choice { Value = x, Text = Loc.T("LOCPH_Sort" + x) }).ToList();
                    AddChoice(box, row.Key + ":sort", "LOCPH_EditSort", sorts, row.Sort,
                        value => row.Sort = (string)value, inPopup);
                }

                // Jede Reihe in einem eigenen Feld, damit alles klar zugeordnet ist
                target.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb((byte)(open ? 38 : 16), 255, 255, 255)),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 3, 3, open ? 8 : 3),
                    Margin = new Thickness(0, 4, 0, 0),
                    Child = box
                });
            }
        }

        private string openRow;

        private void Redraw(bool inPopup)
        {
            if (inPopup)
            {
                RefreshPopup();
            }
            else
            {
                Decorate();
            }
        }

        private static void Highlight(Button button)
        {
            button.Background = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
            ((TextBlock)button.Content).Foreground = Brushes.Black;
        }

        private string openChoice;

        // Aufklappbare Auswahl im selben Fenster; eine ComboBox wuerde das Popup schliessen
        private void AddChoice(Panel target, string id, string label, IList<Choice> choices, object current,
            Action<object> set, bool inPopup)
        {
            var open = openChoice == id;
            var selected = choices.FirstOrDefault(x => Equals(x.Value, current)) ?? choices.FirstOrDefault();
            var head = Small(Loc.T(label) + ": " + (selected == null ? "" : selected.Text) + (open ? "  ▴" : "  ▾"), false, null, () =>
            {
                openChoice = open ? null : id;
                Redraw(inPopup);
            });
            head.HorizontalAlignment = HorizontalAlignment.Left;
            head.Margin = new Thickness(0, 5, 0, 0);
            target.Children.Add(head);
            if (!open)
            {
                return;
            }

            var list = new StackPanel();
            foreach (var item in choices)
            {
                var choice = item;
                var button = Small(choice.Text, false, null, () =>
                {
                    openChoice = null;
                    set(choice.Value);
                    Changed();
                    if (inPopup)
                    {
                        RefreshPopup();
                    }
                });
                button.Margin = new Thickness(0, 2, 0, 0);
                button.HorizontalAlignment = HorizontalAlignment.Stretch;
                if (choice == selected)
                {
                    Highlight(button);
                }

                list.Children.Add(button);
            }

            target.Children.Add(new ScrollViewer
            {
                MaxHeight = 200,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = list
            });
        }

        private void MoveRow(CoverRowOption row, int direction, Panel target, bool inPopup)
        {
            var list = settings.Options.CoverRows;
            var from = list.IndexOf(row);
            var to = from + direction;
            if (from < 0 || to < 0 || to >= list.Count)
            {
                return;
            }

            list.Move(from, to);
            Changed();
            if (inPopup)
            {
                RefreshPopup();
            }
        }

        private FrameworkElement Stepper(Func<int> get, Action<int> set, int min, int max, int step, bool inPopup)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 8, 0) };
            var value = Label(get().ToString(), false, 13);
            value.MinWidth = 26;
            value.TextAlignment = TextAlignment.Center;
            Action<int> change = delta =>
            {
                var next = Math.Max(min, Math.Min(max, get() + delta));
                if (next == get())
                {
                    return;
                }

                set(next);
                value.Text = next.ToString();
                Changed();
            };
            panel.Children.Add(Small("−", false, null, () => change(-step)));
            panel.Children.Add(value);
            panel.Children.Add(Small("+", false, null, () => change(step)));
            return panel;
        }

        private Button Switch(bool on, Action<bool> set, bool inPopup)
        {
            var state = on;
            Button button = null;
            button = Small(Loc.T(on ? "LOCPH_EditOn" : "LOCPH_EditOff"), false, null, () =>
            {
                state = !state;
                set(state);
                Changed();
                if (inPopup)
                {
                    RefreshPopup();
                }
            });
            button.MinWidth = 42;
            if (on)
            {
                button.Background = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
                ((TextBlock)button.Content).Foreground = Brushes.Black;
            }

            return button;
        }

        // Kleiner Text unter einer Einstellung
        private static void Hint(Panel target, string key)
        {
            var hint = Label(Loc.T(key), false, 12);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.MaxWidth = 260;
            hint.HorizontalAlignment = HorizontalAlignment.Left;
            hint.Opacity = 0.7;
            hint.Margin = new Thickness(0, 2, 0, 4);
            target.Children.Add(hint);
        }

        private static void Option(Panel target, string key, FrameworkElement control)
        {
            var line = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            DockPanel.SetDock(control, Dock.Right);
            line.Children.Add(control);
            var label = Label(Loc.T(key), false, 13);
            label.Margin = new Thickness(0, 0, 16, 0);
            line.Children.Add(label);
            target.Children.Add(line);
        }

        private Action popupFill;

        private void RefreshPopup()
        {
            if (popup != null && popupFill != null)
            {
                popupFill();
            }
        }

        private void ClosePopup()
        {
            if (popup != null)
            {
                popup.IsOpen = false;
                popup = null;
            }

            popupFill = null;
        }

        private void OpenPopup(FrameworkElement target, PlacementMode placement, Action<StackPanel> fill)
        {
            ClosePopup();
            openChoice = null;
            openRow = null;
            var content = new StackPanel { MinWidth = 260 };
            popup = new Popup
            {
                PlacementTarget = target,
                Placement = placement,
                StaysOpen = false,
                AllowsTransparency = true,
                Child = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(250, 30, 26, 42)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(14, 10, 14, 12),
                    Child = new ScrollViewer { MaxHeight = 600, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content }
                }
            };
            popupFill = () =>
            {
                content.Children.Clear();
                fill(content);
            };
            popupFill();
            popup.IsOpen = true;
        }

        // Fenster zum Zahnrad bzw. Rechtsklick
        private void ShowOptions(string key, FrameworkElement target, PlacementMode placement)
        {
            OpenPopup(target, placement, content =>
            {
                var options = settings.Options;
                var title = Label(Section(key).Title, false, 15);
                title.FontWeight = FontWeights.SemiBold;
                content.Children.Add(title);

                if (key == "Banner")
                {
                    Option(content, "LOCPH_EditSlides", Stepper(() => options.SlideCount, v => options.SlideCount = v, 1, 20, 1, true));
                    Option(content, "LOCPH_EditSeconds", Stepper(() => options.SlideSeconds, v => options.SlideSeconds = v, 2, 30, 1, true));
                    Option(content, "LOCPH_EditFade", Switch(options.Fade, v => options.Fade = v, true));
                    Option(content, "LOCPH_EditDuration", Stepper(() => options.TransitionMs, v => options.TransitionMs = v, 100, 3000, 100, true));
                }
                else if (key == "Recent")
                {
                    Option(content, "LOCPH_EditCovers", Stepper(() => options.RecentCount, v => options.RecentCount = v, 5, 50, 1, true));
                    Option(content, "LOCPH_EditTabs", Switch(options.RowsCollapsed, v => options.RowsCollapsed = v, true));
                    Option(content, "LOCPH_SetCoverPlaytime", Switch(options.CoverPlaytime, v => options.CoverPlaytime = v, true));
                    Option(content, "LOCPH_SetHoverPlay", Switch(options.CoverPlayButton, v => options.CoverPlayButton = v, true));
                    var hovers = Enumerable.Range(0, 4)
                        .Select(x => new Choice { Value = x, Text = Loc.T("LOCPH_Hover" + x) }).ToList();
                    AddChoice(content, "hover", "LOCPH_EditHover", hovers, options.CoverHover,
                        value => options.CoverHover = (int)value, true);
                    if (!editing)
                    {
                        AddRowControls(content, true);
                    }
                }
                else if (key == "Suggest")
                {
                    Option(content, "LOCPH_EditInstalledOnly", Switch(options.SuggestInstalledOnly, v => options.SuggestInstalledOnly = v, true));
                }
                else if (key == "GamePass")
                {
                    Option(content, "LOCPH_EditEntries", Stepper(() => options.GamePassCount, v => options.GamePassCount = v, 1, 20, 1, true));
                    Option(content, "LOCPH_SubsGamePass", Switch(options.SubsGamePass, v => options.SubsGamePass = v, true));
                    Option(content, "LOCPH_SubsEa", Switch(options.SubsEa, v => options.SubsEa = v, true));
                    Hint(content, "LOCPH_SubsEaHint");
                    Option(content, "LOCPH_SubsUbisoft", Switch(options.SubsUbisoft, v => options.SubsUbisoft = v, true));
                    Hint(content, "LOCPH_SubsUbisoftHint");
                    Option(content, "LOCPH_SubsPrime", Switch(options.SubsPrime, v => options.SubsPrime = v, true));
                }
                else if (key == "Unlocks")
                {
                    Option(content, "LOCPH_EditEntries", Stepper(() => options.UnlockCount, v => options.UnlockCount = v, 1, 20, 1, true));
                }

                Option(content, "LOCPH_EditShow", Switch(Section(key).Visible, v => Section(key).Visible = v, true));

                if (!editing)
                {
                    var start = Small(Loc.T("LOCPH_EditStart"), false, null, StartEdit);
                    start.HorizontalAlignment = HorizontalAlignment.Stretch;
                    start.Margin = new Thickness(0, 12, 0, 0);
                    content.Children.Add(start);
                }
            });
        }

        // "+ Element": ausgeblendete Kacheln zurueckholen
        private void ShowHidden(FrameworkElement target)
        {
            OpenPopup(target, PlacementMode.Bottom, content =>
            {
                var hidden = settings.Options.MainSections.Concat(settings.Options.SideSections).Where(x => !x.Visible).ToList();
                if (hidden.Count == 0)
                {
                    content.Children.Add(Label(Loc.T("LOCPH_EditNothing"), false, 13));
                    return;
                }

                foreach (var item in hidden)
                {
                    var section = item;
                    var button = Small("+  " + section.Title, false, null, () =>
                    {
                        section.Visible = true;
                        Changed();
                        RefreshPopup();
                    });
                    button.HorizontalAlignment = HorizontalAlignment.Stretch;
                    button.Margin = new Thickness(0, 4, 0, 0);
                    content.Children.Add(button);
                }
            });
        }

        private ScrollViewer PageScroll()
        {
            return (ScrollViewer)((FrameworkElement)Find<FrameworkElement>("LeftColumn").Parent).Parent;
        }

        private void Drag(MouseEventArgs e)
        {
            var position = e.GetPosition(view);
            if (!dragging && Math.Abs(position.X - dragStart.X) < 10 && Math.Abs(position.Y - dragStart.Y) < 10)
            {
                return;
            }

            // Am oberen und unteren Rand mitscrollen
            var scroll = PageScroll();
            var y = e.GetPosition(scroll).Y;
            if (y < 90)
            {
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset - 18);
            }
            else if (y > scroll.ActualHeight - 90)
            {
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset + 18);
            }

            var column = (StackPanel)dragged.Parent;
            var list = ColumnSections(column);
            if (!dragging)
            {
                dragging = true;
                dragged.Opacity = 0.4;
                SetActive(dragged, true);
                var layer = AdornerLayer.GetAdornerLayer(column);
                if (layer != null)
                {
                    dragMark = new DragAdorner(column, Loc.T("LOCPH_EditDrop"));
                    layer.Add(dragMark);
                }
            }

            // Ziel ist die Kachel unter der Maus; die eigene zaehlt nicht
            var mouse = e.GetPosition(column);
            var inside = mouse.X >= 0 && mouse.X <= column.ActualWidth;
            var area = Rect.Empty;
            dropIndex = -1;
            for (var i = 0; inside && i < list.Count; i++)
            {
                var element = Find<FrameworkElement>("Sec_" + list[i].Key);
                if (element == dragged || !list[i].Visible || element.ActualHeight <= 0)
                {
                    continue;
                }

                var bounds = new Rect(element.TranslatePoint(new Point(0, 0), column), element.RenderSize);
                if (mouse.Y >= bounds.Top && mouse.Y <= bounds.Bottom)
                {
                    dropIndex = i;
                    area = bounds;
                    break;
                }
            }

            if (dragMark != null)
            {
                var name = list.First(x => Find<FrameworkElement>("Sec_" + x.Key) == dragged).Title;
                dragMark.Update(mouse, inside ? name : Loc.T("LOCPH_EditColumnOnly"), area);
            }
        }

        private static void SetActive(UIElement element, bool active)
        {
            var layer = AdornerLayer.GetAdornerLayer(element);
            var adorners = layer == null ? null : layer.GetAdorners(element);
            if (adorners == null)
            {
                return;
            }

            foreach (var adorner in adorners.OfType<EditAdorner>())
            {
                adorner.Active = active;
                adorner.InvalidateVisual();
            }
        }

        private ObservableCollection<SectionOption> ColumnSections(StackPanel column)
        {
            return column.Name == "LeftColumn" ? settings.Options.MainSections : settings.Options.SideSections;
        }

        private void Drop(string key)
        {
            var column = (StackPanel)dragged.Parent;
            var target = dragging ? dropIndex : -1;
            ResetDrag();
            if (target < 0)
            {
                return;
            }

            var list = ColumnSections(column);
            var from = list.IndexOf(Section(key));
            if (from >= 0 && target != from && target < list.Count)
            {
                list.Move(from, target);
                Changed();
            }
        }

        private void ResetDrag()
        {
            var element = dragged;
            dragged = null;
            dragging = false;
            if (dragMark != null)
            {
                var layer = AdornerLayer.GetAdornerLayer((UIElement)dragMark.AdornedElement);
                if (layer != null)
                {
                    layer.Remove(dragMark);
                }

                dragMark = null;
            }

            if (element == null)
            {
                return;
            }

            element.Opacity = 1;
            SetActive(element, false);
            if (element.IsMouseCaptured)
            {
                element.ReleaseMouseCapture();
            }
        }
    }
}
