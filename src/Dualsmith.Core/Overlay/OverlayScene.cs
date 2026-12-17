// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;

namespace Dualsmith.Core.Overlay;

/// <summary>State of one overlay page: controller, pose and appearance.</summary>
/// <param name="pad">Returns the controller to show, null if there is none.</param>
/// <param name="wake">Called when a report has arrived.</param>
internal sealed class OverlayScene(OverlaySettings settings, Func<IOverlayPad?> pad, Action wake) : IDisposable
{
    private readonly IReadOnlyList<PadPiece> _pieces = OverlayFrame.Pieces;
    private readonly PadPose _pose = new();
    private MotionTracker _motion = new();
    private GentleTilt _tilt = new();
    private OverlayTurn _turn;
    private IOverlayPad? _pad;
    private IDisposable? _listening;
    private bool _hasLooked;

    public bool IsEmpty => _pad == null;

    /// <summary>Returns true if the controller has changed or is gone.</summary>
    public bool FollowPad()
    {
        var found = pad();
        if (_hasLooked && found?.Key == _pad?.Key) return false;

        _listening?.Dispose();
        // The orientation differs between controllers.
        var motion = _motion = new();
        _listening = found?.Listen((s, imu) =>
        {
            motion.Feed(s, imu);
            wake();
        });
        _pad = found;
        _hasLooked = true;
        Restart();

        return true;
    }

    public void FollowSettings()
    {
        if (settings.Turn == _turn) return;

        _turn = settings.Turn;
        Restart();
    }

    private void Restart()
    {
        _tilt = new(settings.Turn == OverlayTurn.Full);
        _pose.Invalidate();
    }

    /// <summary>Advances the animation. Returns true if the picture has changed.</summary>
    /// <param name="passed">Seconds since the last frame.</param>
    public bool Step(float passed)
    {
        if (_pad == null) return false;

        _pose.Skin = OverlayTheme.Skin(settings, _pad.Skin, _pad.OwnSkins);
        _pose.Follow(_pad.Input, _pad.Output, 1 - MathF.Exp(-passed * 30));
        OverlayTheme.Apply(_pose, settings);
        _pose.Rotation = PadOrbit.GetRestRotation(_turn == OverlayTurn.Still
            ? null
            : _tilt.Step(_motion.Relative, passed));

        return _pose.IsNew();
    }

    public ReadOnlyMemory<byte> Pack(float aspect) => OverlayFrame.Pack(_pose, _pieces, aspect);

    public void Dispose() => _listening?.Dispose();
}
