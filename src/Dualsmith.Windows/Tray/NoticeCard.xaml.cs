// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Dualsmith.Tray;

/// <summary>Content of a notification: the 3D controller, the text and the battery level.</summary>
public sealed partial class NoticeCard : UserControl
{
    private Pad3DView? _view;
    private PadSkin _skin = PadSkin.Find("white");
    private DualSenseDevice? _device;
    private byte[] _light = [];

    public NoticeCard() => InitializeComponent();

    public event Action? Closed;

    /// <summary>
    /// Raised with the horizontal screen position in pixels when the pointer is pressed, moved or released.
    /// </summary>
    public event Action<double>? Pressed, Dragged;
    public event Action? Released, Interrupted;

    /// <summary>Two-finger scrolling on a touchpad, positive to the right.</summary>
    public event Action<double>? Scrolled;

    public bool IsUnderMouse { get; private set; }

    /// <param name="device">Its live input is shown too. Null if it has disconnected.</param>
    public void Show(Notice n, PadSkin skin, DualSenseDevice? device)
    {
        _skin = skin;
        _device = device;
        _light = NoticeColors.GetReport(n.Light);
        IsUnderMouse = false;
        CloseButton.Opacity = 0;

        Heading.Text = n.Title;
        More.Text = n.More;
        LeftGlow.Fill = RightGlow.Fill = GetGlow(n.Light);
        ShowCharge(n);

        _view = new Pad3DView { Distance = 1.05, HasEntrance = true };
        Pad.Child = _view;
        Draw();
    }

    private void ShowCharge(Notice n)
    {
        Charge.Visibility = n.Battery == null ? Visibility.Collapsed : Visibility.Visible;
        if (n.Battery is not { } b) return;

        ChargeBar.Value = b.Percent;

        var state = new InputState { BatteryPercent = (byte)b.Percent, Charging = b.Charging };
        ChargeText.Text = Battery.Text(state);
        ChargeSign.Look = Battery.GetLook(state);

        if (n.Light == NoticeLight.Red)
        {
            ChargeBar.Foreground = ChargeSign.Foreground = new SolidColorBrush(GetColor(n.Light));
        }
        else
        {
            ChargeBar.ClearValue(ForegroundProperty);
            ChargeSign.ClearValue(ForegroundProperty);
        }
    }

    /// <summary>Releases the 3D view.</summary>
    public void Clear()
    {
        Pad.Child = null;
        _view = null;
        _device = null;
    }

    public void Draw() => _view?.Update(_skin, _device?.State, _light);

    /// <summary>Notifies screen readers, since the window never receives focus.</summary>
    public void Announce() =>
        FrameworkElementAutomationPeer.CreatePeerForElement(Heading)?.RaiseNotificationEvent(
            AutomationNotificationKind.Other,
            AutomationNotificationProcessing.ImportantMostRecent,
            $"{Heading.Text}. {More.Text}",
            "Notice");

    private static Color GetColor(NoticeLight light, double part = 1)
    {
        var (r, g, b) = NoticeColors.GetGlowColor(light);
        return Color.FromArgb((byte)(255 * part), r, g, b);
    }

    private RadialGradientBrush GetGlow(NoticeLight light)
    {
        var max = NoticeColors.GlowStrength(ActualTheme == ElementTheme.Light);
        var glow = new RadialGradientBrush();

        foreach (var (at, part) in NoticeColors.Fading)
        {
            glow.GradientStops.Add(new GradientStop { Offset = at, Color = GetColor(light, max * part) });
        }

        return glow;
    }

    private void OnPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        IsUnderMouse = true;
        CloseButton.Opacity = 1;
    }

    private void OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        IsUnderMouse = false;
        CloseButton.Opacity = 0;
    }

    private void OnClose(object sender, RoutedEventArgs e) => Closed?.Invoke();

    // The window moves with the pointer, so use screen coordinates.

    private uint? _held;

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var isMain = e.Pointer.PointerDeviceType != PointerDeviceType.Mouse
            || e.GetCurrentPoint(null).Properties.IsLeftButtonPressed;
        if (_held != null || !isMain || !((UIElement)sender).CapturePointer(e.Pointer)) return;

        _held = e.Pointer.PointerId;
        Pressed?.Invoke(ScreenPointer.X(e));
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_held == e.Pointer.PointerId)
        {
            Dragged?.Invoke(ScreenPointer.X(e));
        }
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_held != e.Pointer.PointerId) return;

        // Set before releasing the capture, which would otherwise count as an interruption.
        _held = null;
        ((UIElement)sender).ReleasePointerCapture(e.Pointer);
        Released?.Invoke();
    }

    private void OnPointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        if (_held != e.Pointer.PointerId) return;

        _held = null;
        Interrupted?.Invoke();
    }

    private void OnPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        var p = e.GetCurrentPoint(null).Properties;
        if (!p.IsHorizontalMouseWheel) return;

        // The delta describes the scroll direction, while the content moves the opposite way.
        Scrolled?.Invoke(-p.MouseWheelDelta);
        e.Handled = true;
    }
}
