// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Numerics;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Pad3D;
using Dualsmith.Platform;
using Windows.Foundation;
using Rectangle = System.Drawing.Rectangle;

namespace Dualsmith.Tray;

/// <summary>
/// Borderless window at the edge of the screen. The window stays in place while the card slides inside it, because many
/// desktops do not move windows smoothly. Without support for transparency the card appears without an animation.
/// </summary>
internal abstract partial class EdgeWindow : Window
{
    // Distance to the screen edges.
    private const double Gap = 12;
    private const double DrawSeconds = 0.15;

    // Uno creates the window with a default size and it is resized immediately. In rare cases the GPU keeps rendering
    // at the old size, which stretches the picture until the next resize. To avoid this, the window is briefly one
    // pixel larger the first time, once rendering has started.
    private const long ChangeMs = 250, ChangeBackMs = 350;

    private const int FramesOnTheWay = 4, FramesPerSecond = 60;

    private readonly Grid _root = new();
    private readonly TranslateTransform _shift = new();
    private readonly Stopwatch _clock = new();
    private readonly FrameLimit _limit = new();

    // Of the card in recent frames.
    private readonly Queue<Rectangle> _places = [];
    private readonly bool _isClear = X11.CanSeeThrough;
    private Vector2 _from, _to, _at;
    private SlideMotion _motion = SlideMotion.PopupIn;
    private Action? _then;
    private long _shownAt;
    // Number of size changes, see ChangeMs.
    private int _changes;
    private bool _isSliding, _isBlurred, _wasShown;

    protected IntPtr Handle { get; }
    protected Border Card { get; }
    public bool IsOpen { get; private set; }

    protected EdgeWindow(double width)
    {
        Title = "Dualsmith";
        // Removes the frame.
        ExtendsContentIntoTitleBar = true;
        Handle = WindowBackdrop.GetHandle(this);

        Card = new Border
        {
            Width = width,
            Margin = new Thickness(_isClear ? Gap : 0),
            BorderThickness = new Thickness(1),
            // The border is semi-transparent.
            BackgroundSizing = BackgroundSizing.OuterBorderEdge,
            BorderBrush = (Brush)Application.Current.Resources["SurfaceStrokeColorFlyoutBrush"],
            CornerRadius = new CornerRadius(_isClear ? 8 : 0),
            RenderTransform = _shift
        };
        // Size the card to its content instead of the window.
        _root.Children.Add(new StackPanel { Children = { Card } });
        Content = _root;
        WindowBackdrop.ApplyClear(this, _root);
        Card.SizeChanged += (_, _) => Place();
        Closed += (_, _) => CompositionTarget.Rendering -= OnFrame;
    }

    protected static bool IsSimple => AppServices.Settings.Settings.SimpleMode;

    /// <summary>Root element, receives the theme.</summary>
    protected FrameworkElement Root => _root;

    /// <summary>Current offset of the card from its final position.</summary>
    protected Vector2 At
    {
        get => _at;
        set
        {
            _at = value;
            (_shift.X, _shift.Y) = (value.X, value.Y);
        }
    }

    /// <summary>Draws animated content.</summary>
    protected abstract void DrawCard();

    private void OnFrame(object? sender, object e)
    {
        Slide();
        RenewSurface();
        UpdateBlur();
        if (IsOpen && !IsSimple && _limit.IsDue(FramesPerSecond))
        {
            DrawCard();
        }
    }

    /// <summary>Shows a blurred background, or a solid colour if blur is not supported.</summary>
    protected void ShowBackdrop(bool isLight)
    {
        _isBlurred = !IsSimple && X11.CanBlur;
        Card.Background =
            WindowBackdrop.Acrylic(isLight, _isBlurred ? AppServices.Settings.Settings.AcrylicClarity : 0);
        if (!_isBlurred)
        {
            X11.Blur(Handle, []);
        }
    }

    // Moves the blurred region with the card. The desktop applies the new region a few frames before the picture, so
    // only the area covered by both positions is blurred.
    private void UpdateBlur()
    {
        if (!_isBlurred || !IsOpen) return;

        var scale = Root.XamlRoot?.RasterizationScale ?? 1;
        var edge = Card.Margin.Left;
        var place = new Rectangle(
            (int)((edge + At.X) * scale), (int)((edge + At.Y) * scale), (int)(Card.ActualWidth * scale),
            (int)(Card.ActualHeight * scale));
        if (_places.Count == FramesOnTheWay && _places.All(p => p == place)) return;

        _places.Enqueue(place);
        while (_places.Count > FramesOnTheWay)
        {
            _places.Dequeue();
        }

        var radius = (int)Math.Round(Card.CornerRadius.TopLeft * scale);
        X11.Blur(Handle, BlurRegion.Create(_places.Aggregate(Rectangle.Intersect), radius, X11.GetPlace(Handle).Size));
    }

    /// <summary>Target monitor.</summary>
    protected abstract X11.Monitor Where { get; }

    /// <param name="area">Work area in pixels.</param>
    protected abstract System.Drawing.Point PlaceIn(X11.Monitor screen, Rectangle area, System.Drawing.Size size);

    /// <summary>Offset that moves the card completely out of view.</summary>
    protected Vector2 Far => new((float)(Card.ActualWidth + 2 * Gap), (float)(Card.ActualHeight + 2 * Gap));

    protected void Place()
    {
        var scale = Root.XamlRoot?.RasterizationScale ?? 1;
        _root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = new System.Drawing.Size(
            (int)Math.Ceiling(_root.DesiredSize.Width * scale), (int)Math.Ceiling(_root.DesiredSize.Height * scale));
        if (size.Height == 0) return;

        var screen = Where;
        var gap = _isClear ? 0 : (int)(Gap * scale);
        X11.MoveAndResize(
            Handle, new Rectangle(PlaceIn(screen, Rectangle.Inflate(screen.Free, -gap, -gap), size), size));
    }

    private void RenewSurface()
    {
        if (_changes == 2 || Environment.TickCount64 - _shownAt < (_changes == 0 ? ChangeMs : ChangeBackMs)) return;

        if (_changes++ == 0)
        {
            var place = X11.GetPlace(Handle);
            X11.MoveAndResize(Handle, place with { Height = place.Height + 1 });
        }
        else
        {
            Place();
        }
    }

    /// <summary>Shows the window with the card still off-screen.</summary>
    /// <param name="takesFocus">Activate the window.</param>
    protected void ShowHidden(bool takesFocus)
    {
        // The height is only known after layout.
        const float outside = 10_000;
        At = new Vector2(0, outside);
        IsOpen = true;
        Place();
        X11.RequestPosition(Handle, X11.GetPlace(Handle).Location);

        if (!_wasShown)
        {
            _wasShown = true;
            _shownAt = Environment.TickCount64;
            Activate();
        }

        X11.Show(Handle, takesFocus);
        CompositionTarget.Rendering += OnFrame;
    }

    public void HideNow()
    {
        if (!IsOpen) return;

        IsOpen = _isSliding = false;
        CompositionTarget.Rendering -= OnFrame;
        X11.Hide(Handle);
        _places.Clear();
    }

    /// <summary>Animates from the current position.</summary>
    protected void SlideTo(Vector2 to, SlideMotion motion, Action? then = null)
    {
        (_from, _to, _motion, _then) = (_at, to, motion, then);
        _clock.Reset();
        _isSliding = true;
    }

    protected void StopSlide() => _isSliding = false;

    private void Slide()
    {
        if (!_isSliding) return;

        var passed = _clock.Elapsed.TotalSeconds;
        // Starts with the first frame, which may take a moment.
        _clock.Start();
        // Even without an animation the card stays hidden until its content has been drawn.
        var part = !IsSimple && _isClear ? Math.Min(1, passed / _motion.Seconds)
            : _then != null || passed > DrawSeconds ? 1
            : 0;
        At = Vector2.Lerp(_from, _to, (float)_motion.Ease(part));
        if (part < 1) return;

        _isSliding = false;
        _then?.Invoke();
    }
}
