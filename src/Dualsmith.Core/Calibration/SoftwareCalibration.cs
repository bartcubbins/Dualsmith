// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json.Serialization;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Calibration;

/// <summary>Calibration of sticks and triggers that is applied on the PC.</summary>
public sealed class SoftwareCalibration
{
    public StickSettings LeftStick { get; set; } = new();
    public StickSettings RightStick { get; set; } = new();
    public bool? SameSticks { get; set; }
    public TriggerSettings LeftTrigger { get; set; } = new();
    public TriggerSettings RightTrigger { get; set; } = new();

    public static SoftwareCalibration From(DeviceProfile p) => new()
    {
        LeftStick = p.LeftStick.Clone(),
        RightStick = p.RightStick.Clone(),
        SameSticks = p.SameSticks,
        LeftTrigger = p.LeftTrigger.Clone(),
        RightTrigger = p.RightTrigger.Clone(),
    };

    /// <summary>Copies into the existing objects, because the page and the emulation keep references to them.</summary>
    public void ApplyTo(DeviceProfile p)
    {
        p.SameSticks = SameSticks;
        foreach (var (to, from) in new[] { (p.LeftStick, LeftStick), (p.RightStick, RightStick) })
        {
            to.CopyProcessing(from);
            to.Calibration = from.Calibration.Clone();
        }

        p.LeftTrigger.CopyFrom(LeftTrigger);
        p.RightTrigger.CopyFrom(RightTrigger);
    }

    [JsonIgnore]
    public bool IsComplete => LeftTrigger != null
        && RightTrigger != null
        && new[] { LeftStick, RightStick }.All(s => s?.Calibration is
        {
            RadialCentered.Length: StickCalibrationData.Sectors,
            RadialLinear.Length: StickCalibrationData.Sectors
        });

    /// <summary>True if the sticks or the triggers have been calibrated.</summary>
    public static bool IsMeasured(DeviceProfile p) =>
        p.LeftStick.Calibration.IsCalibrated
            || p.RightStick.Calibration.IsCalibrated
            || GetTravel(p.LeftTrigger) != (0, 255)
            || GetTravel(p.RightTrigger) != (0, 255);

    /// <summary>Compares only measured values, not how they are used.</summary>
    public bool HasSameMeasurements(DeviceProfile p) =>
        IsSame(LeftStick.Calibration, p.LeftStick.Calibration)
            && IsSame(RightStick.Calibration, p.RightStick.Calibration)
            && GetTravel(LeftTrigger) == GetTravel(p.LeftTrigger)
            && GetTravel(RightTrigger) == GetTravel(p.RightTrigger);

    private static bool IsSame(StickCalibrationData a, StickCalibrationData b) =>
        (a.IsCalibrated, a.CenterX, a.CenterY) == (b.IsCalibrated, b.CenterX, b.CenterY)
            && a.RadialCentered.SequenceEqual(b.RadialCentered);

    private static (double, double) GetTravel(TriggerSettings t) => (t.RawMin, t.RawMax);
}
