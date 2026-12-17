// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Emulation;

/// <summary>
/// An Xbox 360 controller connected by cable. Not a HID device: it uses its own protocol, and the driver recognises it
/// by its interface numbers.
/// </summary>
public sealed class VirtualXbox360() : UsbDevice(
    About, Configuration, "Microsoft Corporation", "Controller", "1")
{
    private const int InputLength = 20, OutputEndpoint = 1;

    private static readonly byte[] About =
    [
        18, 1,                  // length, type
        0x00, 0x02,             // USB 2.0
        0xFF, 0xFF, 0xFF,       // vendor-specific class
        8,                      // maximum packet size of endpoint 0
        0x5E, 0x04, 0x8E, 0x02, // vendor 045E, product 028E
        0x14, 0x01,             // release 1.14
        1, 2, 3,                // string indexes: manufacturer, product, serial number
        1,                      // configurations
    ];

    // The configuration descriptor of the real controller: interface 0 has the buttons, 1 the headset, 2 is unknown and
    // 3 is the security chip of the console. Only the first one is implemented.
    private static readonly byte[] Configuration = Convert.FromHexString(
        "09029900040100A0FA"
            + "0904000002FF5D0100" + "1121000101258114000000001301080000" + "07058103200004" + "07050103200008"
            + "0904010004FF5D0300" + "1B2100010101824001022016830000000000001603000000000000"
            + "07058203200002" + "07050203200004" + "07058303200040" + "07050303200010"
            + "0904020001FF5D0200" + "092100010122840700" + "07058403200010"
            + "0904030000FFFD1304" + "064100010103");

    // The bits of the two button bytes.
    private static readonly (VirtualButton Button, ushort Bit)[] Buttons =
    [
        (VirtualButton.DPadUp, 0x0001), (VirtualButton.DPadDown, 0x0002),
        (VirtualButton.DPadLeft, 0x0004), (VirtualButton.DPadRight, 0x0008),
        (VirtualButton.Start, 0x0010), (VirtualButton.Back, 0x0020),
        (VirtualButton.TouchpadClick, 0x0020), // there is no touchpad, so its click is mapped to Back
        (VirtualButton.LeftThumb, 0x0040), (VirtualButton.RightThumb, 0x0080),
        (VirtualButton.LeftShoulder, 0x0100), (VirtualButton.RightShoulder, 0x0200), (VirtualButton.Guide, 0x0400),
        (VirtualButton.A, 0x1000), (VirtualButton.B, 0x2000), (VirtualButton.X, 0x4000), (VirtualButton.Y, 0x8000),
    ];

    private PadFeedback _last = new(0, 0, null, null);

    public static byte[] InputReport(VirtualState v)
    {
        // Byte 0 is the message type, the last six bytes are always zero.
        var r = new byte[InputLength];
        r[1] = InputLength;

        ushort buttons = 0;
        foreach (var (button, bit) in Buttons)
        {
            if (v.Buttons.Contains(button))
            {
                buttons |= bit;
            }
        }

        BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(2), buttons);
        r[4] = Ds4Report.Trigger(v.LT);
        r[5] = Ds4Report.Trigger(v.RT);

        // The Y axis is inverted compared to a DualSense.
        BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(6), Axis(v.LX));
        BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(8), Axis(-v.LY));
        BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(10), Axis(v.RX));
        BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(12), Axis(-v.RY));

        return r;
    }

    private static short Axis(double v) => (short)Math.Round(Math.Clamp(v, -1, 1) * short.MaxValue);

    /// <summary>Handles vibration and the player number.</summary>
    /// <returns>Null for any other message.</returns>
    public PadFeedback? Output(ReadOnlySpan<byte> message)
    {
        // Message type and length, followed by the data.
        switch (message)
        {
            case [0x00, 0x08, _, var large, var small, ..]:
                return _last = _last with { LargeMotor = large, SmallMotor = small };

            // Ring of light: 2 to 5 blink before staying on, 6 to 9 stay on. All others are animations.
            case [0x01, 0x03, >= 2 and <= 9 and var light, ..]:
                return _last = _last with { PlayerIndex = (light - 2) % 4 };

            default: return null;
        }
    }

    public override bool Receive(int endpoint, ReadOnlySpan<byte> data)
    {
        if (!CanReceive(endpoint)) return false;

        if (endpoint == OutputEndpoint)
        {
            RaiseOutput(data);
        }

        return true;
    }

    /// <summary>The only vendor request that the Windows driver needs an answer to: the serial number.</summary>
    protected override byte[]? HandleSpecial(ReadOnlySpan<byte> setup, ReadOnlySpan<byte> data) =>
        (setup[0], setup[1]) is (0xC0, 1) ? [0x31, 0x3F, 0xCF, 0xDC] : null;
}
