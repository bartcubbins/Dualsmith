// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Hid;

/// <summary>
/// HID access for <see cref="DualSense.DualSenseDevice"/>, implemented by real and simulated controllers.
/// </summary>
public interface IHidDevice : IDisposable
{
    string Path { get; }
    ushort VendorId { get; }
    ushort ProductId { get; }
    ushort VersionNumber { get; }
    ushort UsagePage { get; }
    ushort Usage { get; }
    int InputReportLength { get; }
    int OutputReportLength { get; }
    int FeatureReportLength { get; }

    /// <summary>Blocks until an input report arrives. Returns its length, or 0 if the device is gone.</summary>
    int Read(byte[] buffer);
    bool Write(ReadOnlySpan<byte> report);
    byte[]? GetFeature(byte reportId);
    bool SetFeature(ReadOnlySpan<byte> report);

    /// <summary>Stops all output until <see cref="Resume"/>.</summary>
    void Pause(bool features = true);
    void Resume();

    /// <summary>
    /// The Linux driver and programs like Steam mistake microphone data for buttons and touches, because it arrives
    /// with the same report id and length. While the microphone is on, this keeps the input exclusive to the app.
    /// </summary>
    /// <returns>False if not supported, in which case the microphone must stay off.</returns>
    bool ReserveInput(bool on) => true;

    /// <summary>Simulated controller for trying the app without a real one.</summary>
    bool IsDemo => false;

    /// <summary>The controller is owned by another process, see <see cref="Background.LinkPad"/>. Read-only.</summary>
    bool IsLinked => false;

    /// <summary>Last output report, if another process sends it.</summary>
    byte[]? RealOutput => null;

    /// <summary>When the owning process received the last report, or 0 for now.</summary>
    long ReadAt => 0;

    /// <summary>Link history from before this device was opened.</summary>
    LinkPoint[] Past => [];

    /// <summary>
    /// Linked devices only: the other process turns on the microphone and forwards its frames. Null stops it.
    /// </summary>
    bool Listen(Action<byte[]>? microphone) => false;

    string GetManufacturer();
    string GetProduct();
    string GetSerial();
}
