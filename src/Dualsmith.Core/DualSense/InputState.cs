// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.DualSense;

public enum DPad : byte
{
    North = 0, NorthEast = 1, East = 2, SouthEast = 3, South = 4, SouthWest = 5, West = 6, NorthWest = 7, None = 8
}

public enum ChargingState : byte
{
    Discharging = 0x0,
    Charging = 0x1,
    Full = 0x2,
    AbnormalVoltage = 0xA,
    AbnormalTemperature = 0xB,
    ChargingError = 0xF,
}

[Flags]
public enum Buttons : uint
{
    None = 0,
    Square = 1 << 0,
    Cross = 1 << 1,
    Circle = 1 << 2,
    Triangle = 1 << 3,
    L1 = 1 << 4,
    R1 = 1 << 5,
    L2 = 1 << 6,
    R2 = 1 << 7,
    Create = 1 << 8,
    Options = 1 << 9,
    L3 = 1 << 10,
    R3 = 1 << 11,
    PS = 1 << 12,
    Touchpad = 1 << 13,
    Mute = 1 << 14,
    // DualSense Edge only.
    LeftFn = 1 << 15,
    RightFn = 1 << 16,
    LeftPaddle = 1 << 17,
    RightPaddle = 1 << 18,
    // D-pad as individual bits (derived from hat).
    DPadUp = 1 << 20,
    DPadRight = 1 << 21,
    DPadDown = 1 << 22,
    DPadLeft = 1 << 23,
}

public readonly record struct TouchPoint(bool Active, byte Id, ushort X, ushort Y);

/// <summary>Immutable snapshot of one parsed input report.</summary>
public sealed class InputState
{
    public const int TouchpadWidth = 1920;
    public const int TouchpadHeight = 1080;

    // Raw stick/trigger values 0..255 (Y: 0 = up).
    public byte LeftX, LeftY, RightX, RightY;
    public byte L2, R2;
    public byte SeqNo;
    public DPad DPad = DPad.None;
    public Buttons Buttons;

    // Motion (raw signed 16 bit).
    // Pitch, yaw, roll.
    public short GyroX, GyroY, GyroZ;
    public short AccelX, AccelY, AccelZ;
    // 0.333 us units.
    public uint SensorTimestamp;
    public byte Temperature;

    public TouchPoint Touch0, Touch1;
    public byte TouchTimestamp;

    // Adaptive trigger feedback.
    public byte R2StopLocation, R2Status, L2StopLocation, L2Status, R2Effect, L2Effect;
    public uint HostTimestamp, DeviceTimestamp;

    // Power / peripherals.
    public byte BatteryPercent;
    public ChargingState Charging;
    public bool HeadphonesPlugged, MicPlugged, MicMuted, UsbData, UsbPower, ExternalMic, HapticLowPass;

    // Meta.
    // False for Bluetooth "simple" 0x01 report (no motion/touch/battery).
    public bool IsFullReport;
    public bool CrcOk = true;
    // Stopwatch ticks when received.
    public long ReceivedTicks;

    public bool IsPressed(Buttons b) => (Buttons & b) != 0;

    public InputState Copy() => (InputState)MemberwiseClone();
}

/// <summary>Button symbols that many fonts lack or draw at a different size.</summary>
public static class ButtonSigns
{
    /// <summary>
    /// The square in most fonts is much smaller than the cross, circle and triangle. This one matches their size.
    /// </summary>
    public const string Square = "▢";
}
