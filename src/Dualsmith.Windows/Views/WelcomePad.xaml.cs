// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Pad3D;
using Dualsmith.Platform;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Dualsmith.Views;

/// <summary>Controller step of the first-run wizard: instructions for connecting it, then a live 3D view.</summary>
public sealed partial class WelcomePad : UserControl
{
    private readonly FrameLimit _limit = new();
    private readonly GentleTilt _tilt = new();
    private MotionTracker _motion = new();
    private DeviceContext? _pad;
    private long _lastFrame;

    public WelcomePad()
    {
        InitializeComponent();
        Refresh();
        Ui.RunEvery(this, 200, Refresh);
        Sight.OnEachFrame(this, OnFrame);
        Unloaded += (_, _) => Follow(null);
    }

    private void Refresh()
    {
        Follow(AppServices.Selected);
        BoundText.SetMessage(Problem, _pad == null ? AppServices.Devices.Problem : "");
        Found.Visibility = _pad == null ? Visibility.Collapsed : Visibility.Visible;
        Missing.Visibility = _pad == null ? Visibility.Visible : Visibility.Collapsed;
        Pad.Opacity = _pad == null ? 0.28 : 1;
        if (_pad is not { } pad) return;

        var s = pad.Device.State;
        var connection = pad.Device.IsBluetooth ? "Bluetooth" : "USB";
        PadName.Text = AppServices.GetPlainName(pad.Device);
        State.Text = s.IsFullReport ? $"{connection} \u00B7 {Battery.Text(s)}" : connection;
    }

    private void Follow(DeviceContext? pad)
    {
        if (pad == _pad) return;

        if (_pad != null)
        {
            _pad.Device.InputReceived -= OnReport;
        }

        _pad = pad;
        _motion = new MotionTracker();

        if (pad != null)
        {
            pad.Device.InputReceived += OnReport;
        }
    }

    // Called on the input thread.
    private void OnReport(DualSenseDevice device, InputState s) => _motion.Feed(s, device.Imu);

    private void OnFrame(object? sender, object e)
    {
        if (!_limit.IsDue(60)) return;

        var passed = (float)Math.Min(Stopwatch.GetElapsedTime(_lastFrame).TotalSeconds, 0.1);
        _lastFrame = Stopwatch.GetTimestamp();

        if (_pad is { } pad)
        {
            Pad.Update(pad, pad.Device.State, _tilt.Step(_motion.Relative, passed));
        }
        else
        {
            Pad.UpdateIdle();
        }
    }

    private bool HasSettings { get; } = DesktopSettings.Bluetooth != null;

    private void OpenBluetooth(object sender, RoutedEventArgs e) => DesktopSettings.Bluetooth?.Open();
}
