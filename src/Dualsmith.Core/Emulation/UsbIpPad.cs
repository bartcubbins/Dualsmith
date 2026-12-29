// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Emulation;

/// <summary>A virtual USB controller served by <see cref="UsbIpServer"/>.</summary>
public abstract class UsbIpPad : IVirtualPad
{
    private readonly UsbIpServer _server;
    private Action? _unplug;

    public virtual ISoundCard? SoundCard => null;

    public event Action<PadFeedback>? Feedback;

    public event Action<long>? Taken { add => _server.Taken += value; remove => _server.Taken -= value; }

    protected UsbIpPad(UsbDevice device)
    {
        device.OutputReceived += output =>
        {
            if (ParseOutput(output) is { } feedback)
            {
                Feedback?.Invoke(feedback);
            }
        };
        _server = new UsbIpServer(device);
    }

    /// <param name="source">The physical controller.</param>
    /// <param name="attach">Attaches the device served at this TCP port and returns the number of the USB port.</param>
    public static UsbIpPad PlugIn(
        EmulationTarget target, DualSenseDevice? source, Func<int, int> attach, Action<int> detach)
    {
        UsbIpPad pad = target switch
        {
            EmulationTarget.DualSense when source != null => new UsbIpDualSense(source),
            EmulationTarget.DualShock4 => new UsbIpDualShock4(new VirtualDualShock4(source?.Pairing, source?.Imu)),
            EmulationTarget.Xbox360 => new UsbIpXbox360(new VirtualXbox360()),
            EmulationTarget.XboxSeries => new UsbIpXboxSeries(new VirtualXboxSeries(source?.Key)),
            _ => throw new ArgumentOutOfRangeException(nameof(target)),
        };

        try
        {
            var port = attach(pad._server.Port);
            pad._unplug = () => detach(port);
        }
        catch (Exception)
        {
            pad.Dispose();
            throw;
        }

        return pad;
    }

    /// <summary>Decodes an output report. Returns null if it has nothing relevant.</summary>
    protected abstract PadFeedback? ParseOutput(byte[] output);

    public abstract void Submit(VirtualState mapped, InputState source, ImuCalibration? imu);

    /// <param name="report">Null if there is nothing new for the host.</param>
    protected void Send(byte[]? report, InputState source) => _server.Send(report, source.ReceivedTicks);

    public virtual void Dispose()
    {
        // First, otherwise the driver would try to reconnect.
        Interlocked.Exchange(ref _unplug, null)?.Invoke();
        _server.Dispose();
    }
}

internal sealed class UsbIpDualShock4(VirtualDualShock4 pad) : UsbIpPad(new WiredDualShock4(pad))
{
    private byte _number;

    protected override PadFeedback? ParseOutput(byte[] output) => pad.Output(output);

    public override void Submit(VirtualState mapped, InputState source, ImuCalibration? imu) =>
        Send(WiredDualShock4.InputReport(Ds4Report.Build(mapped, source, imu, _number++)), source);
}

internal sealed class UsbIpXbox360(VirtualXbox360 pad) : UsbIpPad(pad)
{
    protected override PadFeedback? ParseOutput(byte[] output) => pad.Output(output);

    public override void Submit(VirtualState mapped, InputState source, ImuCalibration? imu) =>
        Send(VirtualXbox360.InputReport(mapped), source);
}

internal sealed class UsbIpXboxSeries(VirtualXboxSeries pad) : UsbIpPad(pad)
{
    protected override PadFeedback? ParseOutput(byte[] output) => pad.Output(output);

    public override void Submit(VirtualState mapped, InputState source, ImuCalibration? imu) =>
        Send(pad.Update(mapped), source);

    public override void Dispose()
    {
        base.Dispose();
        pad.Dispose();
    }
}
