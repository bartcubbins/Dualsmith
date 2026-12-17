// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Diagnostics;

namespace Dualsmith.Core.DualSense;

public static class InputParser
{
    /// <summary>USB, 64 bytes.</summary>
    public const byte ReportIdUsb = 0x01;

    /// <summary>Bluetooth before full reports are enabled: 10 bytes with sticks and buttons only.</summary>
    public const byte ReportIdBtSimple = 0x01;

    /// <summary>Bluetooth with all data and a trailing CRC32.</summary>
    public const byte ReportIdBtFull = 0x31;

    public const int BtFullReportLength = 78;

    // The state block is the same over USB and Bluetooth.
    private const int StateLength = 63;

    /// <summary>Parses a raw report, byte 0 is the report id. Returns null for unknown reports.</summary>
    public static InputState? Parse(ReadOnlySpan<byte> report, bool bluetooth)
    {
        if (report.Length < 10)
        {
            return null;
        }

        var s = new InputState { ReceivedTicks = Stopwatch.GetTimestamp() };

        if (!bluetooth && report[0] == ReportIdUsb && report.Length >= 64)
        {
            // Skip the report id.
            ParseCommon(report.Slice(1, StateLength), s);
            return s;
        }

        if (bluetooth && report[0] == ReportIdBtFull && report.Length >= BtFullReportLength)
        {
            s.CrcOk = Crc32.Verify(Crc32.SeedInput, report[..BtFullReportLength]);
            // Skip the report id and the counter.
            ParseCommon(report.Slice(2, StateLength), s);

            // The Bluetooth counter has 4 bits and is part of the header.
            s.SeqNo = (byte)(report[1] >> 4);

            return s;
        }

        if (bluetooth && report[0] == ReportIdBtSimple)
        {
            ParseSimple(report, s);
            return s;
        }

        return null;
    }

    private static void ParseSimple(ReadOnlySpan<byte> r, InputState s)
    {
        s.IsFullReport = false;
        s.LeftX = r[1];
        s.LeftY = r[2];
        s.RightX = r[3];
        s.RightY = r[4];
        // The upper bits are a counter.
        ParseButtons(r[5], r[6], (byte)(r[7] & 0x03), s);
        s.L2 = r[8];
        s.R2 = r[9];
    }

    // Parses the 63 byte state block shared by the USB and BT full reports.
    private static void ParseCommon(ReadOnlySpan<byte> d, InputState s)
    {
        s.IsFullReport = true;
        s.LeftX = d[0];
        s.LeftY = d[1];
        s.RightX = d[2];
        s.RightY = d[3];
        s.L2 = d[4];
        s.R2 = d[5];
        s.SeqNo = d[6];
        ParseButtons(d[7], d[8], d[9], s);

        s.GyroX = BinaryPrimitives.ReadInt16LittleEndian(d[15..]);
        s.GyroY = BinaryPrimitives.ReadInt16LittleEndian(d[17..]);
        s.GyroZ = BinaryPrimitives.ReadInt16LittleEndian(d[19..]);
        s.AccelX = BinaryPrimitives.ReadInt16LittleEndian(d[21..]);
        s.AccelY = BinaryPrimitives.ReadInt16LittleEndian(d[23..]);
        s.AccelZ = BinaryPrimitives.ReadInt16LittleEndian(d[25..]);
        s.SensorTimestamp = BinaryPrimitives.ReadUInt32LittleEndian(d[27..]);
        s.Temperature = d[31];

        s.Touch0 = ParseTouch(d.Slice(32, 4));
        s.Touch1 = ParseTouch(d.Slice(36, 4));
        s.TouchTimestamp = d[40];

        s.R2StopLocation = (byte)(d[41] & 0x0F);
        s.R2Status = (byte)(d[41] >> 4);
        s.L2StopLocation = (byte)(d[42] & 0x0F);
        s.L2Status = (byte)(d[42] >> 4);
        s.HostTimestamp = BinaryPrimitives.ReadUInt32LittleEndian(d[43..]);
        s.R2Effect = (byte)(d[47] & 0x0F);
        s.L2Effect = (byte)(d[47] >> 4);
        s.DeviceTimestamp = BinaryPrimitives.ReadUInt32LittleEndian(d[48..]);

        // Battery level in steps of 10%: 7 means 70-79%, so use the middle of the step.
        var power = d[52];
        s.BatteryPercent = (byte)Math.Min(100, (power & 0x0F) * 10 + 5);

        s.Charging = (ChargingState)(power >> 4);
        if (s.Charging == ChargingState.Full)
        {
            s.BatteryPercent = 100;
        }

        var plug = d[53];
        s.HeadphonesPlugged = (plug & 0x01) != 0;
        s.MicPlugged = (plug & 0x02) != 0;
        s.MicMuted = (plug & 0x04) != 0;
        s.UsbData = (plug & 0x08) != 0;
        s.UsbPower = (plug & 0x10) != 0;
        s.ExternalMic = (d[54] & 0x01) != 0;
        s.HapticLowPass = (d[54] & 0x02) != 0;
    }

    private static TouchPoint ParseTouch(ReadOnlySpan<byte> p)
    {
        // The highest bit is set while there is no touch. The others are the touch id.
        var active = (p[0] & 0x80) == 0;
        var id = (byte)(p[0] & 0x7F);

        // Two 12-bit values packed into three bytes.
        var x = (ushort)(p[1] | ((p[2] & 0x0F) << 8));
        var y = (ushort)((p[2] >> 4) | (p[3] << 4));

        return new TouchPoint(active, id, x, y);
    }

    private static void ParseButtons(byte b0, byte b1, byte b2, InputState s)
    {
        // The D-pad is a hat value: 0 is up, then clockwise to 7. 8 means released.
        var hat = b0 & 0x0F;
        s.DPad = hat > 7 ? DPad.None : (DPad)hat;

        static Buttons Bit(byte from, int bit, Buttons button) => (from & 1 << bit) != 0 ? button : Buttons.None;

        var b = Bit(b0, 4, Buttons.Square)
            | Bit(b0, 5, Buttons.Cross)
            | Bit(b0, 6, Buttons.Circle)
            | Bit(b0, 7, Buttons.Triangle);

        b |= Bit(b1, 0, Buttons.L1)
            | Bit(b1, 1, Buttons.R1)
            | Bit(b1, 2, Buttons.L2)
            | Bit(b1, 3, Buttons.R2)
            | Bit(b1, 4, Buttons.Create)
            | Bit(b1, 5, Buttons.Options)
            | Bit(b1, 6, Buttons.L3)
            | Bit(b1, 7, Buttons.R3);

        // Bit 3 is unused, 4 to 7 only exist on the Edge.
        b |= Bit(b2, 0, Buttons.PS)
            | Bit(b2, 1, Buttons.Touchpad)
            | Bit(b2, 2, Buttons.Mute)
            | Bit(b2, 4, Buttons.LeftFn)
            | Bit(b2, 5, Buttons.RightFn)
            | Bit(b2, 6, Buttons.LeftPaddle)
            | Bit(b2, 7, Buttons.RightPaddle);

        b |= s.DPad switch
        {
            DPad.North => Buttons.DPadUp,
            DPad.NorthEast => Buttons.DPadUp | Buttons.DPadRight,
            DPad.East => Buttons.DPadRight,
            DPad.SouthEast => Buttons.DPadDown | Buttons.DPadRight,
            DPad.South => Buttons.DPadDown,
            DPad.SouthWest => Buttons.DPadDown | Buttons.DPadLeft,
            DPad.West => Buttons.DPadLeft,
            DPad.NorthWest => Buttons.DPadUp | Buttons.DPadLeft,
            _ => Buttons.None,
        };
        s.Buttons = b;
    }

    /// <summary>Converts D-pad booleans back into a hat value.</summary>
    public static DPad HatFromButtons(bool up, bool right, bool down, bool left)
    {
        if (up && right) return DPad.NorthEast;
        if (down && right) return DPad.SouthEast;
        if (down && left) return DPad.SouthWest;
        if (up && left) return DPad.NorthWest;
        if (up) return DPad.North;
        if (right) return DPad.East;
        if (down) return DPad.South;
        if (left) return DPad.West;
        return DPad.None;
    }
}
