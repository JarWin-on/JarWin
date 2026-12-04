using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

public partial class MainWindow
{
    /// <summary>One continuous Organizer page; it grows with its content like the original Atoll pages.</summary>
    private Action OrganizerWidget(Grid body)
    {
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            PanningMode = PanningMode.VerticalOnly,
            CanContentScroll = false,
            MaxHeight = 560
        };

        // Slim Atoll-style scrollbar: transparent track and a soft, rounded thumb.
        var scrollResources = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse("""
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <Style TargetType="{x:Type ScrollBar}">
                <Setter Property="Width" Value="7"/>
                <Setter Property="Background" Value="Transparent"/>
                <Setter Property="Template">
                  <Setter.Value>
                    <ControlTemplate TargetType="{x:Type ScrollBar}">
                      <Grid Background="Transparent">
                        <Track x:Name="PART_Track" IsDirectionReversed="True"
                               Minimum="{TemplateBinding Minimum}" Maximum="{TemplateBinding Maximum}"
                               Value="{TemplateBinding Value}" ViewportSize="{TemplateBinding ViewportSize}"
                               Orientation="{TemplateBinding Orientation}">
                          <Track.Thumb>
                            <Thumb>
                              <Thumb.Template>
                                <ControlTemplate TargetType="{x:Type Thumb}">
                                  <Border x:Name="ThumbFace" Background="{DynamicResource Fg3}"
                                          CornerRadius="4" Margin="1,1" Opacity="0.62"/>
                                  <ControlTemplate.Triggers>
                                    <Trigger Property="IsMouseOver" Value="True">
                                      <Setter TargetName="ThumbFace" Property="Background" Value="{DynamicResource Fg2}"/>
                                      <Setter TargetName="ThumbFace" Property="Opacity" Value="0.95"/>
                                    </Trigger>
                                    <Trigger Property="IsDragging" Value="True">
                                      <Setter TargetName="ThumbFace" Property="Opacity" Value="1"/>
                                    </Trigger>
                                  </ControlTemplate.Triggers>
                                </ControlTemplate>
                              </Thumb.Template>
                            </Thumb>
                          </Track.Thumb>
                        </Track>
                      </Grid>
                    </ControlTemplate>
                  </Setter.Value>
                </Setter>
              </Style>
            </ResourceDictionary>
            """);
        scroll.Resources.Add(typeof(ScrollBar), scrollResources[typeof(ScrollBar)]);

        var layout = new StackPanel { Margin = new Thickness(2, 2, 2, 8) };

        scroll.Content = layout;
        body.Children.Add(scroll);

        // Page heading: a clear visual start, separate from the tools and workspace.
        var heading = new StackPanel { Margin = new Thickness(2, 0, 2, 14) };
        var title = new TextBlock
        {
            Text = L.T("Организатор"),
            FontSize = 21,
            FontWeight = FontWeights.SemiBold,
            FontFamily = Display,
            Margin = new Thickness(0, 0, 0, 3)
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "WFg");
        var subtitle = W(L.T("Инструменты на каждый день"), 11.5, null, Dim);
        heading.Children.Add(title);
        heading.Children.Add(subtitle);
        layout.Children.Add(heading);

        // Actions are presented as three distinct compact tiles rather than a row of identical buttons.
        var toolsPanel = new Border
        {
            Style = (Style)FindResource("Tile"),
            Background = new SolidColorBrush(Color.FromArgb(0x12, 0x8A, 0x9A, 0xB8)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x28, 0xB8, 0xC7, 0xE0)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10),
            Margin = new Thickness(0, 0, 0, 12)
        };
        var toolsStack = new StackPanel();
        var toolsHeading = new DockPanel { Margin = new Thickness(2, 0, 2, 8) };
        var toolsTitle = W(L.T("БЫСТРЫЕ ИНСТРУМЕНТЫ"), 10, FontWeights.Bold, Dim);
        toolsTitle.VerticalAlignment = VerticalAlignment.Center;
        toolsHeading.Children.Add(toolsTitle);
        toolsStack.Children.Add(toolsHeading);

        TextBlock CenteredGlyph(string glyph, double size, Brush brush)
        {
            var icon = Glyph(glyph, size, brush);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.TextAlignment = TextAlignment.Center;
            return icon;
        }

        var toolsGrid = new UniformGrid { Columns = 3, Rows = 1 };
        foreach (var (id, label, glyph, tint) in new[]
        {
            ("region", L.T("Захват"), "\uE7A8", Color.FromRgb(0xFF, 0x9F, 0x0A)),
            ("ocr", L.T("Распознать"), "\uE8D2", Color.FromRgb(0x0A, 0x84, 0xFF)),
            ("qr", L.T("QR-код"), "\uED14", Color.FromRgb(0x30, 0xD1, 0x58))
        })
        {
            var accent = new SolidColorBrush(tint);
            var iconTile = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(Color.FromArgb(0x25, tint.R, tint.G, tint.B)),
                Child = CenteredGlyph(glyph, 16, accent),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 7)
            };
            var tileContent = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            tileContent.Children.Add(iconTile);
            var tileLabel = W(label, 10.5, FontWeights.SemiBold);
            tileLabel.TextAlignment = TextAlignment.Center;
            tileLabel.TextWrapping = TextWrapping.Wrap;
            tileLabel.MaxWidth = 76;
            tileLabel.MaxHeight = 28;
            tileContent.Children.Add(tileLabel);
            var action = new Button
            {
                Content = tileContent,
                Background = new SolidColorBrush(Color.FromArgb(0x0D, tint.R, tint.G, tint.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x35, tint.R, tint.G, tint.B)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4, 7, 4, 7),
                Margin = new Thickness(3, 0, 3, 0),
                MinHeight = 76,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Cursor = Cursors.Hand,
                Focusable = false
            };
            action.Click += async (_, _) => await RunAction(id);
            toolsGrid.Children.Add(action);
        }
        toolsStack.Children.Add(toolsGrid);
        toolsPanel.Child = toolsStack;
        layout.Children.Add(toolsPanel);

        var sections = new (string Id, string Title, string Glyph, Func<Grid, Action> Build, double Height)[]
        {
            ("timer", L.T("Таймер"), "\uE823", OrganizerTimerWidget, 160),
            ("stopwatch", L.T("Секундомер"), "\uE916", page => StopwatchWidget(page, big: true), 96),
        };
        var updates = new List<Action>();
        var cards = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cards.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.Children.Add(cards);

        foreach (var section in sections)
        {
            var content = new Grid { MinHeight = section.Height };
            var inner = new StackPanel();
            var sectionColor = section.Id switch
            {
                "timer" => Color.FromRgb(0xFF, 0x9F, 0x0A),
                _ => Color.FromRgb(0x30, 0xD1, 0x58)
            };
            var sectionBrush = new SolidColorBrush(sectionColor);
            var sectionHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var sectionGlyph = Glyph(section.Glyph, 13, sectionBrush);
            sectionGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            sectionGlyph.VerticalAlignment = VerticalAlignment.Center;
            sectionGlyph.TextAlignment = TextAlignment.Center;
            var iconBadge = new Border
            {
                Width = 27,
                Height = 27,
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.FromArgb(0x24, sectionColor.R, sectionColor.G, sectionColor.B)),
                Margin = new Thickness(0, 0, 8, 0),
                Child = sectionGlyph
            };
            DockPanel.SetDock(iconBadge, Dock.Left);
            sectionHeader.Children.Add(iconBadge);
            var headingText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            headingText.Children.Add(W(section.Title, 12.5, FontWeights.SemiBold, sectionBrush));
            headingText.Children.Add(W(section.Id == "timer" ? L.T("Обратный отсчёт") : L.T("Измерение времени"), 9.5, null, Dim));
            headingText.VerticalAlignment = VerticalAlignment.Center;

            sectionHeader.Children.Add(headingText);
            inner.Children.Add(sectionHeader);
            inner.Children.Add(content);

            var panel = new Border
            {
                Style = (Style)FindResource("Tile"),
                Background = new SolidColorBrush(Color.FromArgb(0x12, sectionColor.R, sectionColor.G, sectionColor.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x42, sectionColor.R, sectionColor.G, sectionColor.B)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11),
                Margin = section.Id == "timer" ? new Thickness(0, 0, 5, 0)
                    : new Thickness(5, 0, 0, 0),
                Child = inner
            };

            int cardColumn = section.Id == "stopwatch" ? 1 : 0;
            Grid.SetColumn(panel, cardColumn);
            cards.Children.Add(panel);

            try
            {
                updates.Add(section.Build(content));
            }
            catch (Exception ex)
            {
                Log.Write($"organizer: build {section.Id}: {ex}");
                content.Children.Clear();
                var error = new TextBlock
                {
                    Text = L.T("Не удалось загрузить раздел. Подробности записаны в журнал."),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 4)
                };
                error.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
                content.Children.Add(error);
                updates.Add(() => { });
            }
        }

        return () =>
        {
            foreach (var update in updates)
                try { update(); }
                catch (Exception ex) { Log.Write("organizer: refresh: " + ex); }
        };
    }

    /// <summary>A configurable duration timer; the date-based countdown feature is intentionally removed.</summary>
    private Action OrganizerTimerWidget(Grid body)
    {
        var accent = Acc(0xFF, 0x9F, 0x0A);
        var display = W("05:00", 27, FontWeights.Light, null, big: true);
        display.TextAlignment = TextAlignment.Center;
        display.HorizontalAlignment = HorizontalAlignment.Center;
        var face = new Grid { Width = 72, Height = 72, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 1, 0, 4) };
        var track = new System.Windows.Shapes.Ellipse
        {
            StrokeThickness = 4,
            Margin = new Thickness(3)
        };
        track.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "WTrack");
        face.Children.Add(track);
        var ring = new System.Windows.Shapes.Path
        {
            StrokeThickness = 4,
            Data = _timer.Progress > 0 ? RingGeometry(72, 4, _timer.Progress) : null,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        ring.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "WFg");
        face.Children.Add(ring);
        display.SetResourceReference(TextBlock.ForegroundProperty, "WFg");
        face.Children.Add(display);

        var status = W(L.T("Готов к запуску"), 9, FontWeights.Medium, Dim);
        status.SetResourceReference(TextBlock.ForegroundProperty, "WDim");
        status.TextAlignment = TextAlignment.Center;
        var (minutesBox, minutes) = Field(L.T("Минуты"));
        var (secondsBox, seconds) = Field(L.T("Секунды"));
        minutesBox.Width = 58;
        secondsBox.Width = 58;
        minutesBox.Margin = new Thickness(0, 0, 4, 4);
        secondsBox.Margin = new Thickness(0, 0, 4, 4);
        minutes.Text = "5";
        seconds.Text = "0";

        Button start = null!;
        start = Pill(L.T("Старт"), Toggle, accent, 46, 21);
        start.MinWidth = 0;
        start.MinHeight = 0;
        start.Padding = new Thickness(2, 0, 2, 0);
        var reset = Pill(L.T("Сбросить"), ResetTimer, null, 52, 21);
        reset.MinWidth = 0;
        reset.MinHeight = 0;
        reset.Padding = new Thickness(2, 0, 2, 0);
        var quick = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var m in new[] { 5, 10, 25 })
            quick.Children.Add(Pill($"{m} мин", () => SetDuration(TimeSpan.FromMinutes(m)), null, double.NaN, 19));

        var controls = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
        // Keep the timer's dial visible: it is also the progress indicator, not decoration.
        controls.Children.Add(face);
        status.HorizontalAlignment = HorizontalAlignment.Center;
        status.Margin = new Thickness(0, 0, 0, 5);
        controls.Children.Add(status);
        var fields = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        minutesBox.Width = 42;
        secondsBox.Width = 42;
        minutesBox.Height = 25;
        secondsBox.Height = 25;
        minutesBox.Margin = new Thickness(0, 0, 4, 0);
        secondsBox.Margin = new Thickness(0);
        fields.Children.Add(minutesBox);
        fields.Children.Add(secondsBox);
        controls.Children.Add(fields);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 7, 0, 0) };
        buttons.Children.Add(start);
        reset.Margin = new Thickness(5, 0, 0, 0);
        buttons.Children.Add(reset);
        controls.Children.Add(buttons);
        quick.HorizontalAlignment = HorizontalAlignment.Center;
        quick.Margin = new Thickness(0, 5, 0, 0);
        controls.Children.Add(quick);
        body.Children.Add(controls);

        void SetDuration(TimeSpan duration)
        {
            if (Settings.ReadOnly) return;
            if (_timer.Running) _timer.Pause();
            if (_timer.Kind != TimerKind.Timer) _timer.SetKind(TimerKind.Timer);
            _timer.SetDuration(duration);
            minutes.Text = ((int)duration.TotalMinutes).ToString(Loc.Culture);
            seconds.Text = duration.Seconds.ToString(Loc.Culture);
            Refresh();
        }

        void ResetTimer()
        {
            if (Settings.ReadOnly) return;
            if (_timer.Kind != TimerKind.Timer)
            {
                _timer.SetKind(TimerKind.Timer);
                _timer.SetDuration(TimeSpan.FromMinutes(5));
                minutes.Text = "5";
                seconds.Text = "0";
            }
            else _timer.Reset();
            Refresh();
        }

        void Toggle()
        {
            if (Settings.ReadOnly) return;
            if (_timer.Kind != TimerKind.Timer)
            {
                _timer.SetKind(TimerKind.Timer);
                _timer.SetDuration(TimeSpan.FromMinutes(5));
                minutes.Text = "5";
                seconds.Text = "0";
            }

            if (_timer.Running) _timer.Pause();
            else if (_timer.Active) _timer.Start();
            else
            {
                if (!int.TryParse(minutes.Text, out var mm) || !int.TryParse(seconds.Text, out var ss) ||
                    mm < 0 || ss < 0 || ss > 59 || mm > 999 || mm == 0 && ss == 0)
                {
                    status.Text = L.T("Проверьте время");
                    return;
                }
                SetDuration(TimeSpan.FromMinutes(mm) + TimeSpan.FromSeconds(ss));
                _timer.Start();
            }
            Refresh();
        }

        void Refresh()
        {
            bool mine = _timer.Kind == TimerKind.Timer;
            display.Text = mine ? _timer.Display : "05:00";
            ring.Data = mine && _timer.Progress > 0 ? RingGeometry(92, 5, _timer.Progress) : null;
            status.Text = mine && _timer.Running ? L.T("Идёт отсчёт")
                : mine && _timer.Active ? L.T("На паузе") : L.T("Готов к запуску");
            start.Content = mine && _timer.Running ? L.T("Пауза") : mine && _timer.Active ? L.T("Продолжить") : L.T("Старт");
            minutes.IsEnabled = !Settings.ReadOnly && !_timer.Running;
            seconds.IsEnabled = !Settings.ReadOnly && !_timer.Running;
        }

        Refresh();
        return Refresh;
    }
}
