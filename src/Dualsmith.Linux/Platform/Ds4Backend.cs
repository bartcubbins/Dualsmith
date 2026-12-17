// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;
using Microsoft.Win32.SafeHandles;

namespace Dualsmith.Platform;

/// <summary>
/// Virtual DualShock 4. Unlike the Xbox controller it is created as a complete HID device with uhid, because games may
/// read the raw reports. The kernel driver then provides gamepad, touchpad, gyroscope and light.
/// </summary>
internal sealed class Ds4Backend : IVirtualPadBackend
{
    public const string Place = "/dev/uhid";

    public string Name => "uhid";

    /// <summary>Supported by the kernel, but the user lacks permission.</summary>
    public static bool IsForbidden => File.Exists(Place) && !Libc.CanWrite(Place);

    public bool IsAvailable(out string error)
    {
        error = Libc.CanWrite(Place) ? "" : "emulation.NoAccessToUhid";
        return error == "";
    }

    public IVirtualPad Create(EmulationTarget target, DualSenseDevice? device = null) =>
        target == EmulationTarget.DualShock4
            ? new Ds4Pad(new VirtualDualShock4(device?.Pairing, device?.Imu, driverHasLight: true))
            : throw new ArgumentOutOfRangeException(nameof(target));

    public void Dispose() { }
}

internal sealed class Ds4Pad : IVirtualPad
{
    private readonly VirtualDualShock4 _pad;
    private readonly SafeFileHandle _file, _wake = Libc.NewEvent();
    private readonly Thread _listener;
    private byte _counter;
    private volatile bool _disposed;

    public event Action<PadFeedback>? Feedback;
    public event Action<long>? Taken;

    public Ds4Pad(VirtualDualShock4 pad)
    {
        _pad = pad;
        _file = Libc.Open(Ds4Backend.Place, Libc.ReadWrite | Libc.NonBlocking);
        if (_file.IsInvalid) throw new Win32Exception(Marshal.GetLastPInvokeError());

        try
        {
            Send(HidMessages.Create(
                "Sony Computer Entertainment Wireless Controller",
                pad.Address,
                (DualSenseDevice.SonyVid, VirtualDualShock4.Product, VirtualDualShock4.Release),
                VirtualDualShock4.ReportDescriptor));
        }
        catch (Win32Exception)
        {
            _file.Dispose();
            throw;
        }

        // The driver starts with feature requests and waits for the replies.
        _listener = new Thread(Listen) { IsBackground = true, Name = "Virtual DualShock 4" };
        _listener.Start();
    }

    private void Send(byte[] message)
    {
        if (!Libc.Write(_file, message)) throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    public void Submit(VirtualState mapped, InputState source, ImuCalibration? imu)
    {
        Send(HidMessages.Input(VirtualDualShock4.InputReport, Ds4Report.Build(mapped, source, imu, _counter++)));
        // Delivered to the kernel when the call returns.
        Taken?.Invoke(source.ReceivedTicks);
    }

    private void Listen()
    {
        var message = new byte[HidMessages.Longest];
        try
        {
            while (!_disposed)
            {
                if (!Libc.WaitForInput(_file, _wake)) continue;

                while (!_disposed && Libc.Read(_file, message) > 0)
                {
                    Handle(message);
                }
            }
        }
        catch (ObjectDisposedException)
        {
            // Emulation was turned off.
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Virtual DualShock 4", ex);
        }
    }

    private void Handle(byte[] message)
    {
        switch (BinaryPrimitives.ReadUInt32LittleEndian(message))
        {
            case HidMessages.GetReport:
                var (question, report) = HidMessages.Question(message);
                SendReply(HidMessages.Answer(question, _pad.Feature(report)));
                break;

            case HidMessages.SetReport:
                SendReply(HidMessages.Taken(HidMessages.Question(message).Number));
                HandleReport(HidMessages.Sent(message));
                break;

            case HidMessages.Output:
                HandleReport(HidMessages.Sent(message));
                break;
        }
    }

    // Fails if the caller is already gone, which can be ignored.
    private void SendReply(byte[] message) => Libc.Write(_file, message);

    private void HandleReport(ReadOnlySpan<byte> report)
    {
        if (_pad.Output(report) is { } feedback)
        {
            Feedback?.Invoke(feedback);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;

        _disposed = true;
        Libc.Signal(_wake);
        // The next device may use the same address, so this one must be removed first.
        SendReply(HidMessages.Remove());
        _file.Dispose();

        if (Thread.CurrentThread != _listener)
        {
            _listener.Join(500);
        }
    }
}
