// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;
using Dualsmith.Pad3D;

namespace Dualsmith.Core.Overlay;

/// <summary>Controller data for the overlay. Members are called on background threads.</summary>
public interface IOverlayPad
{
    /// <summary>Changes when another controller is shown.</summary>
    object Key { get; }
    InputState Input { get; }
    /// <summary>Last output report in USB layout, used for the light colours.</summary>
    byte[] Output { get; }
    PadSkin Skin { get; }
    /// <summary>Custom skins that the overlay can use.</summary>
    IReadOnlyList<PadSkin> OwnSkins { get; }
    /// <summary>Calls back for every report until disposed.</summary>
    IDisposable Listen(Action<InputState, ImuCalibration?> report);
}

/// <summary>A connected controller as the source of the overlay.</summary>
public sealed class OverlayPad(DeviceContext context) : IOverlayPad
{
    public object Key => context;
    public InputState Input => context.Device.State;
    public byte[] Output => context.Device.LastOutputReport;
    public PadSkin Skin => AppServices.GetSkin(context);
    public IReadOnlyList<PadSkin> OwnSkins => AppServices.Settings.Settings.OwnSkins;
    public IDisposable Listen(Action<InputState, ImuCalibration?> report) => new Listener(context.Device, report);

    private sealed class Listener : IDisposable
    {
        private readonly DualSenseDevice _device;
        private readonly Action<InputState, ImuCalibration?> _report;

        public Listener(DualSenseDevice device, Action<InputState, ImuCalibration?> report)
        {
            _device = device;
            _report = report;
            device.InputReceived += On;
        }

        private void On(DualSenseDevice d, InputState s) => _report(s, d.Imu);

        public void Dispose() => _device.InputReceived -= On;
    }
}
