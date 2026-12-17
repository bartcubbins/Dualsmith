// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Emulation;

/// <summary>
/// Base of the emulated Sony controllers. Feature reports can be read, but writes are ignored so that games cannot
/// change the real controller.
/// </summary>
/// <param name="reports">HID report descriptor.</param>
/// <param name="rest">Input report to send before the first one arrives.</param>
public abstract class HidUsbDevice(byte[] about, byte[] configuration, byte[] reports, byte[] rest, string[] names)
    : UsbDevice(about, configuration, names)
{
    protected const byte InputLength = 64;
    private const byte InputAddress = 0x84, OutputEndpoint = 3;
    // Report types.
    private const byte Input = 1, Output = 2, Feature = 3;

    private volatile byte[] _lastInput = rest;

    /// <summary>Reply to a GET_REPORT request with the id in byte 0, null if there is no such report.</summary>
    protected abstract byte[]? Answer(byte id);

    /// <summary>Keeps the last report for programs that poll the state.</summary>
    public void Remember(byte[] report) => _lastInput = report;

    /// <summary>Descriptor of a controller without audio: one interface with an IN and an OUT endpoint.</summary>
    /// <param name="interval">Polling interval: milliseconds at full speed, a power of two at high speed.</param>
    protected static byte[] OneInterface(byte[] reports, byte interval) =>
    [
        9, 2, 41, 0, 1, 1, 0, 0xC0, 250, // configuration: 41 bytes, one interface, self-powered, up to 500 mA
        9, 4, 0, 0, 2, 3, 0, 0, 0,       // interface: two endpoints, class 3 = HID
        .. HidDescriptor(reports),
        7, 5, InputAddress, 3, InputLength, 0, interval,
        7, 5, OutputEndpoint, 3, InputLength, 0, interval,
    ];

    private static byte[] HidDescriptor(byte[] reports) =>
        [9, 0x21, 0x11, 0x01, 0, 1, 0x22, (byte)reports.Length, (byte)(reports.Length >> 8)];

    public override bool Receive(int endpoint, ReadOnlySpan<byte> data)
    {
        if (endpoint != OutputEndpoint) return false;

        RaiseOutput(data);
        return true;
    }

    /// <summary>Handles HID class requests. wValue holds the report type (high byte) and id (low byte).</summary>
    protected override byte[]? HandleSpecial(ReadOnlySpan<byte> setup, ReadOnlySpan<byte> data)
    {
        var id = setup[2];
        var kind = setup[3];

        switch (setup[0], setup[1])
        {
            case (0xA1, 1) when kind == Input && id == _lastInput[0]: return _lastInput;
            case (0xA1, 1) when kind == Feature: return Answer(id);
            // Idle rate.
            case (0xA1, 2): return [0];
            case (0x21, 9):
                if (kind == Output)
                {
                    RaiseOutput(data);
                }

                return [];
            // Set the idle rate.
            case (0x21, 10): return [];
            default: return null;
        }
    }

    protected override byte[]? Descriptor(byte type, byte index) => type switch
    {
        0x21 => HidDescriptor(reports),
        0x22 => reports,
        _ => base.Descriptor(type, index),
    };
}
