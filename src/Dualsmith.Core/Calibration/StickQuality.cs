// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Calibration;

/// <summary>Deviation from an ideal stick, in percent of the travel.</summary>
/// <param name="Center">Distance from the centre at rest.</param>
/// <param name="Circle">Average error of the outer edge.</param>
public readonly record struct StickQuality(double Center, double Circle)
{
    /// <summary>Quality without calibration and with the selected algorithm, based on the measured values.</summary>
    public static (StickQuality Before, StickQuality After) Compare(StickSettings s)
    {
        var c = s.Calibration;
        return (Measure(c, StickProcessor.Normalize), Measure(c, (x, y) => StickProcessor.Calibrate(x, y, s)));
    }

    private static StickQuality Measure(StickCalibrationData c, Func<byte, byte, (double x, double y)> position)
    {
        static byte Raw(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);

        double Radius(double x, double y)
        {
            var p = position(Raw(x), Raw(y));
            return Math.Sqrt(p.x * p.x + p.y * p.y);
        }

        var n = c.RadialCentered.Length;
        var error = Enumerable.Range(0, n).Average(i =>
        {
            var (sin, cos) = Math.SinCos(i * 2 * Math.PI / n - Math.PI);
            var r = c.RadialCentered[i] * 127.5;
            return Math.Abs(1 - Radius(c.CenterX + cos * r, c.CenterY + sin * r));
        });
        return new(Radius(c.CenterX, c.CenterY) * 100, error * 100);
    }
}
