// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Dualsmith.Controls;

/// <summary>Creates its content when opened for the first time.</summary>
internal sealed partial class LazyFlyout : Flyout
{
    public Func<UIElement> Create { get; }

    public LazyFlyout(Func<UIElement> make)
    {
        Create = make;
        Opening += (_, _) => Content ??= make();
    }
}

/// <summary>
/// Picture of the controller with a label for every button. Labels show the assigned action. Clicking a label or a
/// button changes it.
/// </summary>
public sealed partial class ButtonMap : UserControl
{
    // Columns of labels on both sides of the picture, usually with eight labels each. The DualSense Edge has more.
    private const double FullWidth = 800, SideWidth = 150;
    private const double LabelHeight = 40, TopHeight = 44, Gap = 6, UsualHeight = 8 * (LabelHeight + Gap) - Gap;

    // The picture is 1050 x 700, with the controller centred at 525.
    private const double PictureWidth = 1050, PictureScale = 0.6;
    private const double ShadowOffset = 10;

    private static readonly SourceButton[] Left =
    [
        SourceButton.L2Digital, SourceButton.L1, SourceButton.Create, SourceButton.DPadUp,
        SourceButton.DPadLeft, SourceButton.DPadRight, SourceButton.DPadDown, SourceButton.L3,
        SourceButton.LeftFn, SourceButton.LeftPaddle,
    ];

    private static readonly SourceButton[] Right =
    [
        SourceButton.R2Digital, SourceButton.R1, SourceButton.Options, SourceButton.Triangle,
        SourceButton.Square, SourceButton.Circle, SourceButton.Cross, SourceButton.R3,
        SourceButton.RightFn, SourceButton.RightPaddle,
    ];

    private static readonly (SourceButton, double Width)[] Top =
        [
            (SourceButton.TouchpadLeftHalf, 138), (SourceButton.TouchpadClick, 186),
            (SourceButton.TouchpadRightHalf, 138)
        ];

    private static readonly (SourceButton, double Width)[] Bottom = [(SourceButton.Mute, 130), (SourceButton.PS, 130)];

    private enum Side { Left, Right, Middle }

    // A button: its outline, label and connecting line.
    private sealed class Part
    {
        public required EmulationViewModel.ButtonRow Row { get; init; }
        public required Path Outline { get; init; }
        public required Path Shade { get; init; }
        public required Path Link { get; init; }
        public required Button Label { get; init; }
        public required bool IsInPicture { get; init; }
        public bool IsPointedAt { get; set; }
        public bool IsPressed { get; set; }

        public void Show()
        {
            var isLit = IsPointedAt || IsPressed;
            Outline.Style = Ui.Style(isLit ? "PadPartHeldStyle"
                : Row.IsChanged ? "PadPartChangedStyle"
                : IsInPicture ? "PadPartStyle"
                : "PadPartDrawnStyle");
            Shade.Visibility = isLit || Row.IsChanged ? Visibility.Visible : Visibility.Collapsed;
            Link.Visibility = IsPointedAt ? Visibility.Visible : Visibility.Collapsed;
            Label.Style = Ui.Style(isLit ? "PadLabelHeldStyle"
                : Row.IsChanged ? "PadLabelMarkedStyle"
                : "PadLabelStyle");
        }
    }

    private Dictionary<VirtualButton, string> _names = [];
    private readonly List<Part> _parts = [];
    private Canvas _canvas = new();
    private readonly Image _picture = new() { Width = PictureWidth * PictureScale, IsHitTestVisible = false };
    // Of the picture and the adjacent rows.
    private double _top;
    private string _shown = "";

    /// <summary>
    /// While the mouse is over the picture, controller buttons only highlight their entry and do not navigate.
    /// </summary>
    public bool IsPointedAt { get; private set; }

    public ButtonMap()
    {
        IsTabStop = false;
        // Only react to mouse movement, because the pointer may rest there while the controller is used.
        PointerMoved += (_, _) => IsPointedAt = true;
        PointerExited += (_, _) => IsPointedAt = false;
        Unloaded += (_, _) => IsPointedAt = false;
    }

    /// <summary>Call once.</summary>
    public void Show(EmulationViewModel vm, PadSkin skin)
    {
        _names = vm.Targets.ToDictionary(t => t.Item1, t => t.Item2);
        _names[VirtualButton.None] = "emulation.NoButton";
        var rows = vm.Buttons.ToDictionary(b => b.Source);
        var left = Left.Where(rows.ContainsKey).ToArray();
        var right = Right.Where(rows.ContainsKey).ToArray();
        var height = Math.Max(left.Length, right.Length) * (LabelHeight + Gap) - Gap;

        _top = (height - UsualHeight) / 2;
        _canvas = new Canvas
        {
            Width = FullWidth,
            Height = height,
            // Also receives mouse events between the labels.
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
        };
        Paint(skin);
        var shadow = new Image
        {
            Width = _picture.Width,
            IsHitTestVisible = false,
            Source = MainWindow.Picture(PadStills.Shadow, (int)_picture.Width),
        };
        var corner = InPicture(0, 0);
        PlaceAt(shadow, corner.X, corner.Y + ShadowOffset);
        PlaceAt(_picture, corner.X, corner.Y);

        PlaceInColumn(left, Side.Left, 0, SideWidth);
        PlaceInColumn(right, Side.Right, FullWidth - SideWidth, FullWidth - SideWidth);
        PlaceInRow(Top, _top, _top + TopHeight);
        // Between the grips.
        var bottom = _top + UsualHeight - TopHeight;
        PlaceInRow(Bottom, bottom, bottom);
        Content = new Viewbox
        {
            Child = _canvas,
            StretchDirection = StretchDirection.DownOnly,
            MaxWidth = FullWidth,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        void PlaceInColumn(SourceButton[] buttons, Side side, double x, double lineX)
        {
            for (var i = 0; i < buttons.Length; i++)
            {
                var y = i * (LabelHeight + Gap);
                Add(
                    rows[buttons[i]],
                    side,
                    new Rect(x, y, SideWidth, LabelHeight),
                    new Point(lineX, y + LabelHeight / 2));
            }
        }

        void PlaceInRow((SourceButton Button, double Width)[] labels, double y, double lineY)
        {
            var known = labels.Where(l => rows.ContainsKey(l.Button)).ToArray();
            var x = (FullWidth - known.Sum(l => l.Width + Gap) + Gap) / 2;

            foreach (var (button, width) in known)
            {
                Add(rows[button], Side.Middle, new Rect(x, y, width, TopHeight), new Point(x + width / 2, lineY));
                x += width + Gap;
            }
        }
    }

    /// <summary>Highlights the buttons that are currently pressed.</summary>
    public void Update(InputState s, PadSkin skin)
    {
        Paint(skin);
        foreach (var p in _parts)
        {
            var pressed = InputMapper.IsSourcePressed(p.Row.Source, s);
            if (pressed == p.IsPressed) continue;

            p.IsPressed = pressed;
            p.Show();
        }
    }

    private void Paint(PadSkin skin)
    {
        var file = PadStills.Find(skin);
        if (_shown == file) return;

        _shown = file;
        _picture.Source = MainWindow.Picture(file, (int)(PictureWidth * PictureScale));
    }

    private void PlaceAt(UIElement e, double x, double y, int above = 0)
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        Canvas.SetZIndex(e, above);
        _canvas.Children.Add(e);
    }

    private void Add(EmulationViewModel.ButtonRow row, Side side, Rect place, Point lineFrom)
    {
        var name = Loc.T(row.Name);
        var target = new TextBlock();
        var turbo = new TextBlock
        {
            Text = Loc.T("emulation.Turbo"),
            Style = Ui.Style("AccentNoteStyle"),
            FontSize = 11
        };
        LazyFlyout flyout = null!;
        flyout = new LazyFlyout(() => Choices(row, name, flyout));

        var label = new Button
        {
            Width = place.Width,
            Height = place.Height,
            Flyout = flyout,
            Content = side == Side.Middle
                ? LabelAbove(name, target, turbo)
                : SignBeside(ShortName(row), target, turbo, side),
        };

        var (outline, x, y) = ButtonOutlines.GetOutline(row.Source);
        var center = new Point(x, y);
        var part = new Part
        {
            Row = row,
            Label = label,
            Outline = new Path { Data = InPicture(outline) },
            Shade = new Path { Data = InPicture(outline), Style = Ui.Style("PadShadeStyle") },
            Link = new Path { Data = Line(lineFrom, center), Style = Ui.Style("PadLinkStyle") },
            IsInPicture = row.Source is not (SourceButton.LeftFn or SourceButton.RightFn or SourceButton.LeftPaddle
                or SourceButton.RightPaddle),
        };
        _parts.Add(part);
        // On top of the two halves.
        var above = row.Source == SourceButton.TouchpadClick ? 1 : 0;

        PlaceAt(part.Shade, 0, 0, above);
        PlaceAt(part.Outline, 0, 0, above);
        PlaceAt(part.Link, 0, 0, 2);
        PlaceAt(label, place.X, place.Y);

        void Show()
        {
            var isNothing = !row.IsKey && row.Target.Value == VirtualButton.None;
            target.Text = row.IsKey ? row.KeyName : Loc.T(_names[row.Target.Value]);
            target.Style = Ui.Style(row.IsChanged ? "PadTargetChangedStyle"
                : isNothing ? "PadTargetNoneStyle"
                : "PadTargetStyle");
            turbo.Visibility = row.Repeats ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetName(label, $"{name}: {target.Text}{(row.Repeats ? ", " + turbo.Text : "")}");
            part.Show();
        }

        Ui.Bind(row.Target, nameof(row.Target.Value), Show);
        Ui.Bind(row.Turbo, nameof(row.Turbo.Value), Show);
        Ui.Bind(row.UsesTurbo, nameof(row.UsesTurbo.Value), Show);
        Ui.Bind(row.Key, nameof(row.Key.Value), Show);

        void Highlight(bool on)
        {
            part.IsPointedAt = on || flyout.IsOpen;
            part.Show();
        }

        foreach (var e in new FrameworkElement[] { label, part.Outline })
        {
            e.PointerEntered += (_, _) => Highlight(true);
            e.PointerExited += (_, _) => Highlight(false);
        }

        label.GotFocus += (_, _) => Highlight(label.FocusState == FocusState.Keyboard);
        label.LostFocus += (_, _) => Highlight(false);
        part.Outline.Tapped += (_, _) => flyout.ShowAt(label);
        flyout.Opened += (_, _) => Highlight(true);
        flyout.Closed += (_, _) => Highlight(false);
    }

    // The label printed on the button.
    private static string ShortName(EmulationViewModel.ButtonRow row) => row.Source switch
    {
        SourceButton.L2Digital => "L2",
        SourceButton.R2Digital => "R2",
        SourceButton.DPadUp => "↑",
        SourceButton.DPadDown => "↓",
        SourceButton.DPadLeft => "←",
        SourceButton.DPadRight => "→",
        SourceButton.LeftFn or SourceButton.RightFn => "Fn",
        SourceButton.LeftPaddle or SourceButton.RightPaddle => "Paddle",
        _ => Loc.T(row.Name),
    };

    // The button symbol is on the side of the picture, with its mapping next to it.
    private static Grid SignBeside(string sign, TextBlock target, TextBlock turbo, Side side)
    {
        var isLeft = side == Side.Left;
        var cap = new Border
        {
            Style = Ui.Style("PadCapStyle"),
            Child = new TextBlock { Text = sign, Style = Ui.Style("PadCapTextStyle") }
        };
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { target, turbo } };
        target.HorizontalAlignment = turbo.HorizontalAlignment = isLeft
            ? HorizontalAlignment.Right
            : HorizontalAlignment.Left;
        Grid.SetColumn(cap, isLeft ? 1 : 0);
        Grid.SetColumn(words, isLeft ? 0 : 1);

        var forCap = new ColumnDefinition { Width = GridLength.Auto };
        var forWords = new ColumnDefinition();
        var content = new Grid { ColumnSpacing = 10, Children = { cap, words } };
        content.ColumnDefinitions.Add(isLeft ? forWords : forCap);
        content.ColumnDefinitions.Add(isLeft ? forCap : forWords);

        return content;
    }

    private static StackPanel LabelAbove(string name, TextBlock target, TextBlock turbo)
    {
        var small = new TextBlock
        {
            Text = name,
            Style = Ui.Style("NoteStyle"),
            FontSize = 11,
            TextWrapping = TextWrapping.NoWrap
        };
        var line = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children = { small, turbo }
        };
        target.HorizontalAlignment = HorizontalAlignment.Center;

        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { line, target } };
    }

    // All possible mappings, each one click away.
    private StackPanel Choices(EmulationViewModel.ButtonRow row, string name, Flyout flyout)
    {
        var grid = new Grid { ColumnSpacing = 6, RowSpacing = 6 };
        for (var i = 0; i < 4; i++)
        {
            grid.ColumnDefinitions.Add(new() { Width = new GridLength(88) });
        }

        var place = 0;
        foreach (var (button, places) in EmulationViewModel.TargetGrid)
        {
            var text = Loc.T(_names[button]);
            var b = new ToggleButton
            {
                Content = new TextBlock { Text = text, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(6, 6, 6, 7),
            };
            AutomationProperties.SetName(b, text);

            void Show() => b.IsChecked = row.Target.Value == button;

            b.Click += (_, _) =>
            {
                row.Target.Value = button;
                // Restores the check mark after clicking the selected item.
                Show();

                if (button != VirtualButton.Keyboard)
                {
                    flyout.Hide();
                }
            };
            Ui.Bind(row.Target, nameof(row.Target.Value), Show);

            if (place % 4 == 0)
            {
                grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
            }

            Grid.SetRow(b, place / 4);
            Grid.SetColumn(b, place % 4);
            Grid.SetColumnSpan(b, places);
            place += places;
            grid.Children.Add(b);
        }

        return Ui.Stack(
            Ui.Heading(name),
            grid,
            Ui.ShowWhen(row.Target, () => row.IsKey, new KeyPicker { SpokenName = name, Key = row.Key }),
            Ui.ShowWhen(row.UsesTurbo, () => row.UsesTurbo.Value, Ui.Check("emulation.Turbo", row.Turbo)));
    }

    private Point InPicture(double x, double y) =>
        new(FullWidth / 2 + (x - ButtonOutlines.Middle) * PictureScale, _top + y * PictureScale);

    private Geometry InPicture(string outline)
    {
        var data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), outline);
        var zero = InPicture(0, 0);
        data.Transform = new CompositeTransform
        {
            ScaleX = PictureScale,
            ScaleY = PictureScale,
            TranslateX = zero.X,
            TranslateY = zero.Y
        };

        return data;
    }

    private PathGeometry Line(Point from, Point center)
    {
        var line = new PathFigure { StartPoint = from };
        line.Segments.Add(new LineSegment { Point = InPicture(center.X, center.Y) });
        return new PathGeometry { Figures = { line } };
    }
}
