// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Overlay;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Dualsmith.Views;

/// <summary>Preview of the overlay, also while it is off. Shows a white controller if none is connected.</summary>
public sealed partial class OverlayPreview : UserControl
{
    private static readonly byte[] Light = NoticeColors.GetReport(NoticeLight.Blue);

    private readonly FrameLimit _limit = new();
    private OverlaySettings _settings = new();
    private MotionTracker _motion = new();
    private GentleTilt _tilt = new();
    private OverlayTurn _turn;
    private DeviceContext? _pad;
    private IDisposable? _listening;
    private long _lastFrame;

    public OverlayPreview()
    {
        InitializeComponent();
        Pad.ConfigurePose = pose => OverlayTheme.Apply(pose, _settings);
        Sight.OnEachFrame(this, OnFrame);
        Unloaded += (_, _) => SetPad(null);
    }

    /// <summary>Call after every change of the settings.</summary>
    internal void Show(OverlaySettings settings) => _settings = settings;

    private void SetPad(DeviceContext? pad)
    {
        if (pad == _pad) return;

        _listening?.Dispose();
        // The orientation differs between controllers.
        var motion = _motion = new MotionTracker();
        _listening = pad == null ? null : new OverlayPad(pad).Listen(motion.Feed);
        _pad = pad;
    }

    private void OnFrame(object? sender, object e)
    {
        if (!_limit.IsDue(60)) return;

        SetPad(AppServices.Selected);
        if (_turn != _settings.Turn)
        {
            _turn = _settings.Turn;
            _tilt = new GentleTilt(_turn == OverlayTurn.Full);
        }

        var passed = (float)Math.Min(Stopwatch.GetElapsedTime(_lastFrame).TotalSeconds, 0.1);
        _lastFrame = Stopwatch.GetTimestamp();

        Pad.Update(
            OverlayTheme.Skin(
                _settings,
                _pad is { } pad ? AppServices.GetSkin(pad) : PadSkin.All[0],
                AppServices.Settings.Settings.OwnSkins),
            _pad?.Device.State,
            _pad?.Device.LastOutputReport is { Length: > 0 } output ? output : Light,
            _turn == OverlayTurn.Still ? null : _tilt.Step(_motion.Relative, passed));
    }
}
