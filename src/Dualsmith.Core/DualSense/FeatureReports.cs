// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Text;

namespace Dualsmith.Core.DualSense;

public sealed class FirmwareInfo
{
    public string BuildDate = "";
    public string BuildTime = "";
    public ushort FwType;
    public ushort SwSeries;
    public uint HardwareInfo;
    public uint FirmwareVersion;
    public string DeviceInfo = "";
    public ushort UpdateVersion;
    public byte UpdateImageInfo;
    public uint SblFwVersion;
    public uint VenomFwVersion;
    public uint SpiderDspFwVersion;

    public static string FormatVersion(uint v) => $"{(v >> 24) & 0xFF:X2}.{(v >> 16) & 0xFF:X2}.{v & 0xFFFF:X4}";
    public string UpdateVersionText => $"{UpdateVersion >> 8:X2}.{UpdateVersion & 0xFF:X2}";

    public string Board => (HardwareInfo >> 8 & 0xFF) switch
    {
        0x03 => "BDM-010",
        0x04 => "BDM-020",
        0x05 => "BDM-030",
        0x06 => "BDM-040",
        0x07 or 0x08 => "BDM-050",
        0x09 => "BDM-060R",
        0x11 => "BDM-060M",
        0x13 => "BDM-060X",
        var x => Loc.F("info.Unknown0x", x),
    };

    public static FirmwareInfo? Parse(byte[]? b)
    {
        if (b == null || b.Length < 60 || b[0] != 0x20)
        {
            return null;
        }

        var s = b.AsSpan();
        return new FirmwareInfo
        {
            // "Jul  4 2025"
            BuildDate = Ascii(s.Slice(1, 11)),
            // "10:12:47"
            BuildTime = Ascii(s.Slice(12, 8)),
            FwType = BinaryPrimitives.ReadUInt16LittleEndian(s[20..]),
            SwSeries = BinaryPrimitives.ReadUInt16LittleEndian(s[22..]),
            HardwareInfo = BinaryPrimitives.ReadUInt32LittleEndian(s[24..]),
            FirmwareVersion = BinaryPrimitives.ReadUInt32LittleEndian(s[28..]),
            DeviceInfo = BitConverter.ToString(b, 32, 12).Replace("-", " "),
            UpdateVersion = BinaryPrimitives.ReadUInt16LittleEndian(s[44..]),
            UpdateImageInfo = b[46],
            SblFwVersion = BinaryPrimitives.ReadUInt32LittleEndian(s[48..]),
            VenomFwVersion = BinaryPrimitives.ReadUInt32LittleEndian(s[52..]),
            SpiderDspFwVersion = BinaryPrimitives.ReadUInt32LittleEndian(s[56..]),
        };
    }

    internal static string Ascii(ReadOnlySpan<byte> s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
        {
            if (c == 0) break;
            sb.Append(c is >= 0x20 and < 0x7F ? (char)c : '?');
        }

        return sb.ToString().Trim();
    }
}

public sealed class PairingInfo
{
    public byte[] DeviceMac = new byte[6];
    public byte[] HostMac = new byte[6];

    /// <summary>"Locally administered" bit, never set in addresses assigned by a manufacturer.</summary>
    public const byte VirtualBit = 0x02;

    /// <summary>True for the virtual DualSense created by this app.</summary>
    public bool IsVirtual => (DeviceMac[0] & VirtualBit) != 0;

    public string DeviceMacText => FormatMac(DeviceMac);
    public string HostMacText => FormatMac(HostMac);

    public static string FormatMac(byte[] m) => string.Join(":", m.Select(x => x.ToString("X2")));

    public static PairingInfo? Parse(byte[]? b)
    {
        if (b == null || b.Length < 16 || b[0] != 0x09)
        {
            return null;
        }

        var p = new PairingInfo();
        // Stored little endian (right to left).
        for (var i = 0; i < 6; i++)
        {
            p.DeviceMac[i] = b[6 - i];
            p.HostMac[i] = b[15 - i];
        }

        return p;
    }
}

/// <summary>
/// IMU calibration from feature report 0x05. The scale of each axis is derived from the readings at a known speed (or 1
/// g) in both directions.
/// </summary>
public sealed class ImuCalibration
{
    // Default without calibration data: 16 bits cover about ±2000 degrees per second and ±4 g.
    private const double RawPerDegree = 16.4, RawPerG = 8192;

    public short GyroPitchBias, GyroYawBias, GyroRollBias;
    public short GyroPitchPlus, GyroPitchMinus, GyroYawPlus, GyroYawMinus, GyroRollPlus, GyroRollMinus;
    public short GyroSpeedPlus, GyroSpeedMinus;
    public short AccXPlus, AccXMinus, AccYPlus, AccYMinus, AccZPlus, AccZMinus;

    public byte[] Raw = [];

    public static ImuCalibration? Parse(byte[]? b)
    {
        if (b == null || b.Length < 35 || b[0] != 0x05)
        {
            return null;
        }

        short R(int o) => BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(o));

        return new ImuCalibration
        {
            GyroPitchBias = R(1),
            GyroYawBias = R(3),
            GyroRollBias = R(5),
            GyroPitchPlus = R(7),
            GyroPitchMinus = R(9),
            GyroYawPlus = R(11),
            GyroYawMinus = R(13),
            GyroRollPlus = R(15),
            GyroRollMinus = R(17),
            GyroSpeedPlus = R(19),
            GyroSpeedMinus = R(21),
            AccXPlus = R(23),
            AccXMinus = R(25),
            AccYPlus = R(27),
            AccYMinus = R(29),
            AccZPlus = R(31),
            AccZMinus = R(33),
            Raw = b.Take(41).ToArray(),
        };
    }

    private static double GyroScale(short plus, short minus, short bias, short speedPlus, short speedMinus)
    {
        var denom = Math.Abs(plus - bias) + Math.Abs(minus - bias);
        return denom == 0 ? 1 / RawPerDegree : (speedPlus + speedMinus) / (double)denom;
    }

    /// <summary>Converts raw gyro to degrees per second.</summary>
    public (double pitch, double yaw, double roll) GyroDps(short x, short y, short z) => (
        (x - GyroPitchBias) * GyroScale(GyroPitchPlus, GyroPitchMinus, GyroPitchBias, GyroSpeedPlus, GyroSpeedMinus),
        (y - GyroYawBias) * GyroScale(GyroYawPlus, GyroYawMinus, GyroYawBias, GyroSpeedPlus, GyroSpeedMinus),
        (z - GyroRollBias) * GyroScale(GyroRollPlus, GyroRollMinus, GyroRollBias, GyroSpeedPlus, GyroSpeedMinus));

    private static double Acc(short raw, short plus, short minus)
    {
        var range = plus - minus;
        if (range == 0) return raw / RawPerG;

        // -1 g to 1 g, so the range is 2 g.
        var bias = plus - range / 2.0;
        return (raw - bias) * 2.0 / range;
    }

    /// <summary>Converts raw accelerometer to g.</summary>
    public (double x, double y, double z) AccelG(short x, short y, short z) =>
        (Acc(x, AccXPlus, AccXMinus), Acc(y, AccYPlus, AccYMinus), Acc(z, AccZPlus, AccZMinus));

    public static (double, double, double) DefaultGyro(short x, short y, short z) =>
        (x / RawPerDegree, y / RawPerDegree, z / RawPerDegree);

    public static (double, double, double) DefaultAccel(short x, short y, short z) =>
        (x / RawPerG, y / RawPerG, z / RawPerG);
}

/// <summary>
/// Factory "test command" interface (feature 0x80 set / 0x81 get). Used by Sony tools to read serial number, board
/// ids etc. Not documented officially, so everything here is best-effort.
/// </summary>
public static class TestCommands
{
    /// <summary>Feature report ids: commands are written to the first one, replies are read from the second.</summary>
    public const byte Request = 0x80, Answer = 0x81;

    /// <summary>Status byte: completed, or more data to read.</summary>
    public const byte Finished = 2, MoreFollows = 3;

    public static readonly (string Name, byte Device, byte Action, int Length, bool Text)[] Known =
    [
        ("info.SerialNumber", 1, 19, 17, true),
        ("MCU Unique ID", 1, 9, 9, false),
        ("PCBA ID", 1, 17, 14, true), // stored reversed
        ("info.BatteryBarcode", 1, 24, 23, true),
        ("info.LeftStickModuleBarcode", 1, 26, 16, true),
        ("info.RightStickModuleBarcode", 1, 28, 16, true),
        ("Touchpad ID", 5, 2, 8, false),
        ("Touchpad FW", 5, 4, 8, false),
    ];
}
