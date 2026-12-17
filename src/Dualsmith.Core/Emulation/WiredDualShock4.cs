// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Emulation;

/// <summary>USB device for <see cref="VirtualDualShock4"/>.</summary>
public sealed class WiredDualShock4(VirtualDualShock4 pad) : HidUsbDevice(
    About,
    OneInterface(VirtualDualShock4.ReportDescriptor, 5),
    VirtualDualShock4.ReportDescriptor,
    InputReport(Ds4Report.Build(new VirtualState(), new InputState(), null, 0)),
    ["Sony Computer Entertainment", "Wireless Controller"])
{
    private static readonly byte[] About =
    [
        18, 1,      // length, type
        0x00, 0x02, // USB 2.0
        0, 0, 0,    // class is defined by the interface
        64,         // maximum packet size of endpoint 0
        DualSenseDevice.SonyVid & 0xFF, DualSenseDevice.SonyVid >> 8,
        VirtualDualShock4.Product & 0xFF, VirtualDualShock4.Product >> 8,
        VirtualDualShock4.Release & 0xFF, VirtualDualShock4.Release >> 8,
        1, 2, 0,    // string indexes: manufacturer, product, no serial number
        1,          // configurations
    ];

    /// <param name="state">See <see cref="Ds4Report"/>.</param>
    public static byte[] InputReport(byte[] state) => [VirtualDualShock4.InputReport, .. state];

    protected override byte[]? Answer(byte id) => pad.Feature(id);
}
