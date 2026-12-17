// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json.Serialization;

namespace Dualsmith.Core.Calibration;

public enum CalibrationAlgorithm
{
    /// <summary>Raw values, no correction.</summary>
    None,
    /// <summary>Only removes the centre offset (drift at rest).</summary>
    CenterOffset,
    /// <summary>Centre + independent min/max for each half-axis (fixes asymmetric range).</summary>
    LinearAxis,
    /// <summary>Centre + per-angle maximum radius: makes the outer gate a perfect circle.</summary>
    Radial,
    /// <summary>LinearAxis first, then Radial normalisation on top.</summary>
    Hybrid,
}

public enum DeadzoneType { None, Axial, Radial, ScaledRadial, Hybrid }

public enum ResponseCurve { Linear, Exponential, Aggressive, SCurve, Steps }

public sealed class StickCalibrationData
{
    // 5 degrees each.
    public const int Sectors = 72;

    public bool IsCalibrated { get; set; }
    public double CenterX { get; set; } = 127.5;
    public double CenterY { get; set; } = 127.5;
    public double MinX { get; set; } = 0;
    public double MaxX { get; set; } = 255;
    public double MinY { get; set; } = 0;
    public double MaxY { get; set; } = 255;
    /// <summary>Measured noise at rest (normalised units). Used to suggest a deadzone.</summary>
    public double RestNoise { get; set; }

    /// <summary>Per-sector max radius measured in centre-offset space.</summary>
    [JsonConverter(typeof(CompactNumbersConverter))]
    public double[] RadialCentered { get; set; } = Enumerable.Repeat(1.0, Sectors).ToArray();

    /// <summary>Per-sector max radius measured in linear-axis space.</summary>
    [JsonConverter(typeof(CompactNumbersConverter))]
    public double[] RadialLinear { get; set; } = Enumerable.Repeat(1.0, Sectors).ToArray();

    public DateTime CalibratedAt { get; set; }

    /// <summary>False if only the centre was measured.</summary>
    public bool HasEdge => RadialCentered.Any(r => r != 1);

    /// <summary>Same calibration with a different centre. The outer edge stays where it is.</summary>
    public StickCalibrationData WithCenter(double x, double y)
    {
        var moved = Clone();
        moved.CenterX = x;
        moved.CenterY = y;
        if (!HasEdge) return moved;

        for (var i = 0; i < Sectors; i++)
        {
            var (sin, cos) = Math.SinCos(i * 2 * Math.PI / Sectors - Math.PI);
            moved.RadialCentered[i] -= ((x - CenterX) * cos + (y - CenterY) * sin) / 127.5;
        }

        return moved;
    }

    public StickCalibrationData Clone() => new()
    {
        IsCalibrated = IsCalibrated,
        CenterX = CenterX,
        CenterY = CenterY,
        MinX = MinX,
        MaxX = MaxX,
        MinY = MinY,
        MaxY = MaxY,
        RestNoise = RestNoise,
        RadialCentered = (double[])RadialCentered.Clone(),
        RadialLinear = (double[])RadialLinear.Clone(),
        CalibratedAt = CalibratedAt,
    };
}

public sealed class StickSettings
{
    public CalibrationAlgorithm Algorithm { get; set; } = CalibrationAlgorithm.None;
    public StickCalibrationData Calibration { get; set; } = new();

    public DeadzoneType DeadzoneType { get; set; } = DeadzoneType.ScaledRadial;
    public double InnerDeadzone { get; set; } = 0.05;
    public double OuterDeadzone { get; set; } = 0.98;
    public double AntiDeadzone { get; set; } = 0.0;

    public ResponseCurve Curve { get; set; } = ResponseCurve.Linear;
    /// <summary>Exponent / strength for the curve (1 = linear).</summary>
    public double CurveStrength { get; set; } = 2.0;
    public double Sensitivity { get; set; } = 1.0;

    /// <summary>Maps the circular gate to a square (some XInput games expect full corners).</summary>
    public bool CircleToSquare { get; set; }
    public bool InvertX { get; set; }
    public bool InvertY { get; set; }

    /// <summary>Copies everything except the measured values, which belong to a single stick.</summary>
    public void CopyProcessing(StickSettings from)
    {
        Algorithm = from.Algorithm;
        DeadzoneType = from.DeadzoneType;
        InnerDeadzone = from.InnerDeadzone;
        OuterDeadzone = from.OuterDeadzone;
        AntiDeadzone = from.AntiDeadzone;
        Curve = from.Curve;
        CurveStrength = from.CurveStrength;
        Sensitivity = from.Sensitivity;
        CircleToSquare = from.CircleToSquare;
        InvertX = from.InvertX;
        InvertY = from.InvertY;
    }

    public bool HasSameProcessing(StickSettings other) =>
        (Algorithm, DeadzoneType) == (other.Algorithm, other.DeadzoneType)
            && (InnerDeadzone, OuterDeadzone) == (other.InnerDeadzone, other.OuterDeadzone)
            && AntiDeadzone == other.AntiDeadzone
            && (Curve, CurveStrength, Sensitivity) == (other.Curve, other.CurveStrength, other.Sensitivity)
            && (CircleToSquare, InvertX, InvertY) == (other.CircleToSquare, other.InvertX, other.InvertY);

    public StickSettings Clone() => new()
    {
        Algorithm = Algorithm,
        Calibration = Calibration.Clone(),
        DeadzoneType = DeadzoneType,
        InnerDeadzone = InnerDeadzone,
        OuterDeadzone = OuterDeadzone,
        AntiDeadzone = AntiDeadzone,
        Curve = Curve,
        CurveStrength = CurveStrength,
        Sensitivity = Sensitivity,
        CircleToSquare = CircleToSquare,
        InvertX = InvertX,
        InvertY = InvertY,
    };
}

public sealed class TriggerSettings
{
    public double RawMin { get; set; } = 0;
    public double RawMax { get; set; } = 255;
    public double Deadzone { get; set; } = 0.0;
    public double OuterDeadzone { get; set; } = 1.0;
    public ResponseCurve Curve { get; set; } = ResponseCurve.Linear;
    public double CurveStrength { get; set; } = 2.0;

    public TriggerSettings Clone() => (TriggerSettings)MemberwiseClone();

    public void CopyFrom(TriggerSettings from)
    {
        RawMin = from.RawMin;
        RawMax = from.RawMax;
        Deadzone = from.Deadzone;
        OuterDeadzone = from.OuterDeadzone;
        Curve = from.Curve;
        CurveStrength = from.CurveStrength;
    }
}
