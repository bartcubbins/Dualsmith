// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Pad3D;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace Dualsmith.Controls;

/// <summary>Lets an element float gently. The compositor moves the rendered picture, so nothing is redrawn.</summary>
public static class Floating
{
    private static readonly Windows.UI.ViewManagement.UISettings System = new();

    /// <summary>Animations are enabled in the app and in Windows.</summary>
    public static bool IsAllowed => !AppServices.Settings.Settings.SimpleMode && System.AnimationsEnabled;

    /// <param name="x">Amplitude in pixels, like <paramref name="y"/>.</param>
    /// <param name="angle">Amplitude in degrees.</param>
    /// <param name="seconds">Duration of half a cycle.</param>
    /// <returns>Restarts the animation from the centre.</returns>
    public static Action Start(FrameworkElement element, float x, float y, float angle, double seconds)
    {
        if (!IsAllowed) return () => { };

        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var visual = ElementCompositionPreview.GetElementVisual(element);
        if (angle != 0)
        {
            element.SizeChanged += (_, e) => visual.CenterPoint = new Vector3(
                (float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
        }

        // Different durations per axis, so that the path does not visibly repeat.
        (string Name, float Far, double Time)[] ways =
        [
            ("Translation.Y", y, seconds), ("Translation.X", x, seconds * 1.37),
            ("RotationAngleInDegrees", angle, seconds * 1.71)
        ];
        var isOn = false;
        Sight.Follow(element, on =>
        {
            isOn = on;
            UpdateAnimations();
        });

        return UpdateAnimations;

        void UpdateAnimations()
        {
            foreach (var (name, far, time) in ways.Where(w => w.Far != 0))
            {
                if (isOn)
                {
                    Swing(name, far, time);
                }
                else
                {
                    visual.StopAnimation(name);
                }
            }
        }

        void Swing(string property, float far, double time)
        {
            var c = visual.Compositor;
            var swing = c.CreateScalarKeyFrameAnimation();

            CompositionEasingFunction Sine(CompositionEasingFunctionMode mode) =>
                CompositionEasingFunction.CreateSineEasingFunction(c, mode);

            swing.InsertKeyFrame(0, 0);
            swing.InsertKeyFrame(0.25f, far, Sine(CompositionEasingFunctionMode.Out));
            swing.InsertKeyFrame(0.75f, -far, Sine(CompositionEasingFunctionMode.InOut));
            swing.InsertKeyFrame(1, 0, Sine(CompositionEasingFunctionMode.In));
            swing.Duration = TimeSpan.FromSeconds(time * 2);
            swing.IterationBehavior = AnimationIterationBehavior.Forever;
            visual.StartAnimation(property, swing);
        }
    }
}

/// <summary>The unselected controllers, small and pale behind the main one. Clicking one selects it.</summary>
public sealed class FloatingPads
{
    private const double Shape = 700.0 / 1050, Pale = 0.5, MinSide = 90;

    // The vertical position is relative to the height. The selected controller is in the middle, so the others are at
    // the sides.
    private static readonly (bool IsLeft, double Y)[] Places =
    [
        (false, 0.27), (true, 0.3), (true, 0.74), (false, 0.72)
    ];

    private static readonly (bool IsLeft, double Y)[] Corners = [(false, 0.2), (true, 0.2), (true, 0.8), (false, 0.8)];
    private const double NarrowWidth = 104;
    private readonly bool _isNarrow;

    // All controllers, the selected one first. Selecting another one swaps the two, the rest keep their places. Shared
    // by the window and the popup.
    private static readonly List<DualSenseDevice> Order = [];

    private sealed record Pad(DualSenseDevice Device, Image Picture, Border Floats, Border Target, Action Float)
    {
        public Vector2 Middle { get; set; }
        public double Width { get; set; }
        public bool IsHovered { get; set; }

        /// <summary>The controller is currently drawn by the main view while moving here.</summary>
        public bool IsAway { get; set; }

        public void Show() => Picture.Opacity = IsAway ? 0
            : IsHovered ? 1
            : Pale;
    }

    private readonly List<Pad> _pads = [];

    /// <summary>Pictures behind the main controller.</summary>
    public Grid Pictures { get; } = new();
    /// <summary>Click targets in front of it, because the 3D view captures the mouse.</summary>
    public Grid Targets { get; } = new();

    /// <param name="isNarrow">
    /// Used in the popup: there is little space at the sides, so the controllers are placed behind the corners of the
    /// main one.
    /// </param>
    public FloatingPads(bool isNarrow = false)
    {
        _isNarrow = isNarrow;
        Pictures.SizeChanged += (_, _) => Place();
    }

    private static void Sort(List<DualSenseDevice> all, DualSenseDevice? chosen)
    {
        Order.RemoveAll(d => !all.Contains(d));
        Order.AddRange(all.Except(Order).ToList());

        var at = chosen == null ? -1 : Order.IndexOf(chosen);
        if (at > 0)
        {
            (Order[0], Order[at]) = (Order[at], Order[0]);
        }
    }

    public void Show(IReadOnlyList<(DualSenseDevice Device, string Name)> all, DualSenseDevice? chosen)
    {
        Sort(all.Select(d => d.Device).ToList(), chosen);
        Pictures.Children.Clear();
        Targets.Children.Clear();
        _pads.Clear();

        foreach (var (device, name) in all
            .Where(d => d.Device != chosen)
            .OrderBy(d => Order.IndexOf(d.Device))
            .Take(Places.Length))
        {
            if (AppServices.GetContext(device) is not { } ctx) continue;

            var picture = new Image
            {
                Opacity = Pale,
                OpacityTransition = new ScalarTransition(),
            };
            picture.Follow(() => AppServices.GetSkin(ctx), 280);
            // WinUI does not support both on the same element.
            var floats = new Border
            {
                Child = picture,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            };
            var target = new Border
            {
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            };
            ToolTipService.SetToolTip(target, name);
            target.Tapped += (_, _) => AppServices.Devices.Choose(device);

            var far = _isNarrow ? 0.4f : 1;
            var seconds = 5.5 + _pads.Count * 1.3;

            var restart = Floating.Start(floats, 9 * far, 13 * far, 4, seconds);
            Pictures.Children.Add(floats);
            Targets.Children.Add(target);

            var pad = new Pad(device, picture, floats, target, restart);
            target.PointerEntered += (_, _) => Hover(true);
            target.PointerExited += (_, _) => Hover(false);
            _pads.Add(pad);

            void Hover(bool on)
            {
                pad.IsHovered = on;
                pad.Show();
            }
        }

        Place();
    }

    private void Place()
    {
        var w = Pictures.ActualWidth;
        var h = Pictures.ActualHeight;
        if (w <= 0 || h <= 0) return;

        // Space left by the main controller.
        var side = (w - Math.Min(w * 0.7, h * 0.95)) / 2;

        for (var i = 0; i < _pads.Count; i++)
        {
            var pad = _pads[i];
            var (picture, target) = (pad.Floats, pad.Target);
            var fits = _isNarrow || side >= MinSide;
            picture.Visibility = target.Visibility = fits ? Visibility.Visible : Visibility.Collapsed;
            if (!fits) continue;

            var width = _isNarrow ? NarrowWidth : Math.Min(side * 1.05, 280);
            var (isLeft, y) = (_isNarrow ? Corners : Places)[i];
            var far = _isNarrow ? width * 0.55 : side * 0.52;
            var middle = isLeft ? far : w - far;
            var top = Math.Max(0, h * y - width * Shape / 2);

            pad.Middle = new Vector2((float)middle, (float)(top + width * Shape / 2));
            pad.Width = width;
            picture.Width = width;
            picture.Margin = new Thickness(middle - width / 2, top, -width, 0);
            target.Width = width * 0.85;
            target.Height = width * Shape;
            target.Margin = new Thickness(middle - width * (isLeft ? 0.5 : 0.35), top, -width, 0);
        }
    }

    /// <summary>
    /// Hides the small picture while the main view animates the controller. Null if it has no place here.
    /// </summary>
    /// <param name="view">Element whose coordinate system is used.</param>
    /// <param name="front">Pose of the main controller.</param>
    internal PadPlace? TakePicture(DualSenseDevice device, FrameworkElement view, PadPose front)
    {
        if (_pads.Find(p => p.Device == device) is not { Width: > 0 } pad
            || pad.Floats.Visibility != Visibility.Visible)
        {
            return null;
        }

        // No transition.
        pad.Picture.OpacityTransition = null;
        pad.IsAway = true;
        pad.Show();

        var at = Pictures
            .TransformToVisual(view)
            .TransformPoint(new Windows.Foundation.Point(pad.Middle.X, pad.Middle.Y));
        var picture = new PadPose { Distance = PadPicture.Distance, Rotation = PadOrbit.GetRestRotation(null) }
            .PointsPerCm(new Vector2((float)pad.Width, (float)(pad.Width * Shape)));
        var big = new PadPose { Distance = front.Distance, Rotation = PadOrbit.GetRestRotation(null) }
            .PointsPerCm(new Vector2((float)view.ActualWidth, (float)view.ActualHeight));

        return new PadPlace(new Vector2((float)at.X, (float)at.Y), picture / big, (float)Pale);
    }

    /// <summary>The animation has finished.</summary>
    internal void ReturnPicture(DualSenseDevice device)
    {
        if (_pads.Find(p => p.Device == device) is not { } pad) return;

        pad.IsAway = false;
        // Initial state.
        pad.Picture.Opacity = Pale;
        pad.Picture.OpacityTransition = new ScalarTransition();
        pad.Show();
        // From the centre, where the main view has released it.
        pad.Float();
    }
}
