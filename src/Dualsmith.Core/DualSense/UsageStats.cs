// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;

namespace Dualsmith.Core.DualSense;

public enum UsageKind { Count, Seconds, Text }

public readonly record struct UsageRow(string Name, uint Value, UsageKind Kind = UsageKind.Count, string Text = "");

/// <summary>
/// Lifetime counters stored in the controller, see <see cref="DualSenseDevice.ReadUsageBlock"/>. Based on the
/// implementations in dualshock-tools and daidr/dualsense-tester.
/// </summary>
public sealed class UsageStats
{
    // Older firmware only provides the total time.
    private const int FullSince = 0x0453, FullSinceEdge = 0x0177;

    public bool IsFull { get; private init; }
    public List<UsageRow> Time { get; } = [];
    public List<UsageRow> Connections { get; } = [];
    public List<UsageRow> Buttons { get; } = [];
    public List<UsageRow> Sticks { get; } = [];

    /// <summary>Reads the counters, which takes a moment. Null if the controller does not answer.</summary>
    public static UsageStats? From(DualSenseDevice device) =>
        Parse(device.ReadUsageBlock(), device.IsEdge, device.Firmware?.UpdateVersion ?? 0);

    public static UsageStats? Parse(byte[]? block, bool edge, int updateVersion)
    {
        // Status byte followed by the data up to the total time, which ends at byte 25.
        if (block == null || block.Length < 1 + 25) return null;

        // The first byte is a status.
        var d = block.AsSpan(1).ToArray();
        var full = updateVersion >= (edge ? FullSinceEdge : FullSince) && d.Length >= (edge ? 256 : 190);
        var s = new UsageStats { IsFull = full };

        void Seconds(string name, int offset) => s.Time.Add(new(name, Time32(d, offset), UsageKind.Seconds));
        void Word(string name, int offset) => s.Connections.Add(new(name, U16(d, offset)));
        void Byte(string name, int offset) => s.Connections.Add(new(name, d[offset] == 0xFF ? 0u : d[offset]));
        void Long(string name, int offset) => s.Connections.Add(new(name, U32(d, offset)));

        Seconds("info.TotalTimeOn", 21);
        if (!full) return s;

        Seconds("info.ChargingTime", 25);
        Seconds("common.Vibration", 29);
        Seconds("info.AdaptiveTriggerL2", 33);
        Seconds("info.AdaptiveTriggerR2", 37);
        var records = U32(d, 17);

        // Counter offset of the Edge.
        if (edge)
        {
            const uint first = 0xEDF00000;
            records = records >= first ? records - first : 0;
        }

        s.Time.Add(new("info.StatisticsRecords", records));

        Word("info.USBConnections", 66);
        Word("info.BluetoothConnections", 68);
        Word("info.BluetoothTimeouts", 70);
        Word("info.Charges", 41);
        Word("info.FullCharges", 60);
        Word("info.ChargerConnections", 55);
        Word("info.HeadphoneConnections", 64);
        Word("info.HeadsetConnections", 62);
        Word("info.USBStandardPortSDP", 43);
        Word("info.USBChargingPortCDP", 45);
        Word("info.USBWallChargerDCP", 47);
        Word("info.USBTypeC15A", 49);
        Word("info.USBTypeC3A", 51);
        Word("info.USBUnknownType", 53);
        Byte("info.ChargingErrorsVoltage", 57);
        Byte("info.ChargingErrorsTemperature", 58);
        Byte("info.ChargingErrorsPowerController", 59);
        Word("info.SecondProcessorStartErrors", 72);
        Long("info.AuthenticationChecks", 74);
        Long("info.AuthenticationChecksPassed", 78);
        Long("info.AuthenticationChecksFailed", 82);

        if (edge)
        {
            s.ParseEdge(d);
        }
        else
        {
            s.ParseStandard(d);
        }

        return s;
    }

    private void ParseStandard(byte[] d)
    {
        Presses(
            d,
            110,
            "D-pad ↑",
            "D-pad ↓",
            "D-pad ←",
            "D-pad →",
            "△",
            "✕",
            ButtonSigns.Square,
            "○",
            "L1",
            "L2",
            "L3",
            "R1",
            "R2",
            "R3",
            "info.TouchpadTouches",
            "common.TouchpadPress",
            "Options",
            "Create",
            "PS",
            "Mute");
        Axes(d, 86, "common.LeftStick");
        Axes(d, 98, "common.RightStick");
    }

    private void ParseEdge(byte[] d)
    {
        void Stroke(string name, int offset)
        {
            // The low half starts at 0xFF00.
            var v = U32(d, offset);
            var low = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(offset));
            Buttons.Add(new(name, low >= 0xFF00 && v != 0 ? low == 0xFFFF ? 0u : low - 0xFF00u : v));
        }

        Presses(d, 86, "D-pad ↑", "D-pad ↓", "D-pad ←", "D-pad →", "△", "✕", ButtonSigns.Square, "○", "L1");
        Stroke("info.L2ShortTravel", 122);
        Stroke("info.L2MediumTravel", 126);
        Stroke("info.L2FullTravel", 130);
        Presses(d, 134, "R1");
        Stroke("info.R2ShortTravel", 138);
        Stroke("info.R2MediumTravel", 142);
        Stroke("info.R2FullTravel", 146);
        Presses(d, 150, "info.TouchpadTouches", "common.TouchpadPress", "Options", "Create", "PS");
        // These three use the high half.
        Buttons.Add(new("Mute", U16(d, 172)));
        Buttons.Add(new("info.LeftBackButton", U16(d, 176)));
        Buttons.Add(new("info.RightBackButton", U16(d, 180)));

        Module(182, "common.LeftStick", "L3", "info.LeftFnButton");
        Module(219, "common.RightStick", "R3", "info.RightFnButton");

        // Stick module: 17 characters of serial number, 12 bytes of axis data, then the press counter.
        void Module(int offset, string stick, string press, string fn)
        {
            var serial = new string(d
                .AsSpan(offset, 17)
                .ToArray()
                .TakeWhile(c => char.IsAsciiLetterOrDigit((char)c))
                .Select(c => (char)c)
                .ToArray());
            Sticks.Add(new(Loc.F("info.SerialNumberOf", Loc.T(stick)), 0, UsageKind.Text, serial == "" ? "-" : serial));
            Axes(d, offset + 17, stick);
            Presses(d, offset + 29, press, fn);
        }
    }

    private void Presses(byte[] d, int offset, params string[] names)
    {
        foreach (var name in names)
        {
            Buttons.Add(new(name, U32(d, offset)));
            offset += 4;
        }
    }

    private void Axes(byte[] d, int offset, string stick)
    {
        Sticks.Add(new(Loc.F("info.XCycles", Loc.T(stick)), U32(d, offset)));
        Sticks.Add(new(Loc.F("info.XRange", Loc.T(stick)), U16(d, offset + 4)));
        Sticks.Add(new(Loc.F("info.YCycles", Loc.T(stick)), U32(d, offset + 6)));
        Sticks.Add(new(Loc.F("info.YRange", Loc.T(stick)), U16(d, offset + 10)));
    }

    // Unwritten memory reads as FF, sometimes only in the upper half of a counter. Any other upper half is valid:
    // counters above 65535 are common, although dualsense-tester ignores it.
    private static uint U32(byte[] d, int offset)
    {
        var v = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(offset));
        if (v < 0xFF000000) return v;

        v &= 0xFFFF;
        return v >= 0xFF00 ? 0 : v;
    }

    // Times are larger, so only the top byte can be unwritten.
    private static uint Time32(byte[] d, int offset)
    {
        var v = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(offset));
        if (v < 0xFF000000) return v;

        v &= 0xFFFFFF;
        return v >= 0xFFFF00 ? 0 : v;
    }

    private static uint U16(byte[] d, int offset)
    {
        var v = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(offset));
        return v == 0xFFFF ? 0u : v;
    }
}
