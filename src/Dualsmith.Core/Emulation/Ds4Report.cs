// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Emulation;

/// <summary>Builds the USB input report of a DualShock 4: 63 bytes without the report id.</summary>
public static class Ds4Report
{
    public const int Length = 63;
    private const int Ds4TouchHeight = 943;

    public static byte[] Build(VirtualState v, InputState s, ImuCalibration? imu, byte counter)
    {
        var r = new byte[Length];
        r[0] = Axis(v.LX);
        r[1] = Axis(v.LY);
        r[2] = Axis(v.RX);
        r[3] = Axis(v.RY);
        BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(4), ButtonBits(v));

        bool Has(VirtualButton b) => v.Buttons.Contains(b);

        r[6] = (byte)((Has(VirtualButton.Guide) ? 1 : 0) | (Has(VirtualButton.TouchpadClick) ? 2 : 0) | (counter << 2));
        r[7] = Trigger(v.LT);
        r[8] = Trigger(v.RT);

        // DualSense counts 1/3 us, DS4 counts 16/3 us.
        BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(9), (ushort)(s.SensorTimestamp / 16));
        r[11] = s.Temperature;

        short Unbias(short raw, short bias) => (short)Math.Clamp(raw - bias, short.MinValue, short.MaxValue);

        BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(12), Unbias(s.GyroX, imu?.GyroPitchBias ?? 0));
        BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(14), Unbias(s.GyroY, imu?.GyroYawBias ?? 0));
        BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(16), Unbias(s.GyroZ, imu?.GyroRollBias ?? 0));
        BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(18), s.AccelX);
        BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(20), s.AccelY);
        BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(22), s.AccelZ);

        r[29] = (byte)(s.BatteryPercent / 10 | (s.UsbPower ? 0x10 : 0));

        // One touch packet.
        r[32] = 1;
        r[33] = s.TouchTimestamp;
        WriteTouch(r.AsSpan(34), v.Touches ? s.Touch0 : default);
        WriteTouch(r.AsSpan(38), v.Touches ? s.Touch1 : default);
        // The report has room for two older touch packets. The bit 0x80 means "no touch".
        r[43] = r[47] = r[52] = r[56] = 0x80;

        return r;
    }

    /// <summary>D-pad and 12 buttons, laid out the same way on DualShock 4 and DualSense.</summary>
    public static ushort ButtonBits(VirtualState v)
    {
        bool Has(VirtualButton b) => v.Buttons.Contains(b);

        static int Bit(bool pressed, int bit) => pressed ? 1 << bit : 0;

        var hat = InputParser.HatFromButtons(
            Has(VirtualButton.DPadUp),
            Has(VirtualButton.DPadRight),
            Has(VirtualButton.DPadDown),
            Has(VirtualButton.DPadLeft));

        // The lowest four bits are the D-pad. Triggers also count as buttons once touched.
        return (ushort)((int)hat
            | Bit(Has(VirtualButton.X), 4)
            | Bit(Has(VirtualButton.A), 5)
            | Bit(Has(VirtualButton.B), 6)
            | Bit(Has(VirtualButton.Y), 7)
            | Bit(Has(VirtualButton.LeftShoulder), 8)
            | Bit(Has(VirtualButton.RightShoulder), 9)
            | Bit(v.LT > 0, 10)
            | Bit(v.RT > 0, 11)
            | Bit(Has(VirtualButton.Back), 12)
            | Bit(Has(VirtualButton.Start), 13)
            | Bit(Has(VirtualButton.LeftThumb), 14)
            | Bit(Has(VirtualButton.RightThumb), 15));
    }

    public static byte Trigger(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);

    public static byte Axis(double v) =>
        (byte)Math.Clamp((int)Math.Floor((Math.Clamp(v, -1, 1) + 1) * 127.5 + 0.5), 0, 255);

    // The same four bytes as in a DualSense report, but the DS4 touchpad has a lower vertical resolution.
    private static void WriteTouch(Span<byte> d, TouchPoint p)
    {
        var y = Math.Min(p.Y * Ds4TouchHeight / InputState.TouchpadHeight, Ds4TouchHeight - 1);
        d[0] = (byte)((p.Active ? 0 : 0x80) | p.Id);
        d[1] = (byte)p.X;
        d[2] = (byte)(((p.X >> 8) & 0x0F) | ((y & 0x0F) << 4));
        d[3] = (byte)(y >> 4);
    }
}
