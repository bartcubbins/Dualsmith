// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Emulation;

/// <summary>Reports of a DualShock 4 connected by cable. Input reports are built by <see cref="Ds4Report"/>.</summary>
/// <param name="pairing">Pairing information of the physical controller, used to derive a stable address.</param>
/// <param name="imu">Calibration of the physical controller, whose sensor data is forwarded unchanged.</param>
/// <param name="driverHasLight">The Linux driver sets a colour for every new controller.</param>
public sealed class VirtualDualShock4(PairingInfo? pairing, ImuCalibration? imu, bool driverHasLight = false)
{
    // The first revision, supported by every game.
    public const ushort Product = 0x05C4, Release = 0x0100;

    public const byte InputReport = 0x01;
    private const byte OutputReport = 0x05, CalibrationReport = 0x02, PairingReport = 0x12, FirmwareReport = 0xA3;
    private const int CalibrationLength = 37, PairingLength = 16, FirmwareLength = 49;

    /// <summary>Only the reports used by drivers and games. The real one has many more for factory use.</summary>
    public static readonly byte[] ReportDescriptor = Convert.FromHexString(
        "05010905A101"                                                 // gamepad
        + "85010930093109320935150026FF00750895048102"                 // input 1: the sticks
        + "0939150025073500463B016514750495018142" + "6500"            // the D-pad
        + "05091901290E150025017501950E8102"                           // 14 buttons
        + "0600FF0920750695011500253F8102"                             // a counter
        + "050109330934150026FF00750895028102"                         // the triggers
        + "0600FF092195368102"                                         // sensors, battery and touchpad
        + "85050922951F9102"                                           // output 5: the motors and the light
        + "850209249524B102" + "85120925950FB102" + "85A309269530B102" // feature reports, see Feature
        + "C0");

    private readonly byte[] _address = AddressFor(pairing);
    private (byte R, byte G, byte B)? _lightOfDriver;
    private bool _hasLight;
    private PadFeedback _last = new(0, 0, null, null);

    // Linux rejects a second controller with the same address, so this one differs from both the real controller and
    // its virtual DualSense, see PairingInfo.VirtualBit.
    private static byte[] AddressFor(PairingInfo? pairing)
    {
        const byte different = 0x04;
        var address = pairing?.DeviceMac.ToArray() ?? RandomNumberGenerator.GetBytes(6);
        address[0] = (byte)((address[0] | PairingInfo.VirtualBit) ^ different);
        // Unicast address.
        address[0] &= 0xFE;

        return address;
    }

    public string Address => PairingInfo.FormatMac(_address);

    /// <summary>Reply to a feature report request with the id in byte 0, null if there is no such report.</summary>
    public byte[]? Feature(byte id) => id switch
    {
        CalibrationReport => Calibration(),
        PairingReport => Pairing(),
        FirmwareReport => Firmware(),
        _ => null
    };

    // The layout matches the calibration report of the DualSense. The gyroscope bias is already removed from the input
    // reports, so it is zero here.
    private byte[] Calibration()
    {
        // Default without calibration data: 16.4 per degree/s, 8192 per g.
        const short speed = 500, plus = 8200, g = 8192;
        var c = imu ?? new ImuCalibration
        {
            GyroPitchPlus = plus,
            GyroPitchMinus = -plus,
            GyroYawPlus = plus,
            GyroYawMinus = -plus,
            GyroRollPlus = plus,
            GyroRollMinus = -plus,
            GyroSpeedPlus = speed,
            GyroSpeedMinus = speed,
            AccXPlus = g,
            AccXMinus = -g,
            AccYPlus = g,
            AccYMinus = -g,
            AccZPlus = g,
            AccZMinus = -g
        };
        int[] numbers =
        [
            0, 0, 0,
            c.GyroPitchPlus - c.GyroPitchBias, c.GyroPitchMinus - c.GyroPitchBias,
            c.GyroYawPlus - c.GyroYawBias, c.GyroYawMinus - c.GyroYawBias,
            c.GyroRollPlus - c.GyroRollBias, c.GyroRollMinus - c.GyroRollBias,
            c.GyroSpeedPlus, c.GyroSpeedMinus,
            c.AccXPlus, c.AccXMinus, c.AccYPlus, c.AccYMinus, c.AccZPlus, c.AccZMinus
        ];

        var r = new byte[CalibrationLength];
        r[0] = CalibrationReport;

        for (var i = 0; i < numbers.Length; i++)
        {
            var number = (short)Math.Clamp(numbers[i], short.MinValue, short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(1 + 2 * i), number);
        }

        return r;
    }

    private byte[] Pairing()
    {
        // The address of the host follows, which is empty here.
        var r = new byte[PairingLength];
        r[0] = PairingReport;
        _address.AsEnumerable().Reverse().ToArray().CopyTo(r, 1);

        return r;
    }

    private static byte[] Firmware()
    {
        const int time = 17, hardware = 35, software = 41;
        var r = new byte[FirmwareLength];
        r[0] = FirmwareReport;
        Encoding.ASCII.GetBytes("Jan  1 2026", r.AsSpan(1));
        Encoding.ASCII.GetBytes("00:00:00", r.AsSpan(time));
        BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(hardware), Release);
        BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(software), Release);

        return r;
    }

    /// <summary>Handles vibration and light.</summary>
    /// <param name="report">Including the id in byte 0.</param>
    /// <returns>Null for any other message.</returns>
    public PadFeedback? Output(ReadOnlySpan<byte> report)
    {
        // Flags for the valid parts of the report.
        const int min = 9, motors = 1, light = 2;
        if (report.Length < min || report[0] != OutputReport) return null;

        if ((report[1] & motors) != 0)
        {
            _last = _last with { SmallMotor = report[4], LargeMotor = report[5] };
        }

        if ((report[1] & light) != 0)
        {
            // The driver repeats its colour with every rumble report, so only a different colour counts as a change.
            var color = (report[6], report[7], report[8]);
            _lightOfDriver ??= color;
            _hasLight |= !driverHasLight || color != _lightOfDriver;
            _last = _last with { Lightbar = _hasLight ? color : null };
        }

        return _last;
    }
}
