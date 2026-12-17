// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Calibration;

/// <summary>
/// Stateless stick/trigger processing pipeline:
/// raw -> calibration algorithm -> deadzone -> anti-deadzone -> response curve -> sensitivity ->
/// circle-to-square -> invert.
/// Output: X,Y in -1..1 with Y positive = down (same orientation as the raw report).
/// </summary>
public static class StickProcessor
{
    /// <summary>Raw axes go from 0 to 255. This is both the centre and the distance to either end.</summary>
    public const double Half = 127.5;

    // Values may exceed the measured edge up to this limit. The last step clamps them.
    private const double Farthest = 1.5;

    // Too close to the centre to calculate a direction.
    private const double Nothing = 1e-6;

    public static (double x, double y) Normalize(byte rx, byte ry) => ((rx - Half) / Half, (ry - Half) / Half);

    public static (double x, double y) Calibrate(byte rawX, byte rawY, StickSettings s)
    {
        var c = s.Calibration;
        switch (s.Algorithm)
        {
            case CalibrationAlgorithm.None:
                return Normalize(rawX, rawY);
            case CalibrationAlgorithm.CenterOffset:
                return Clamp((rawX - c.CenterX) / Half, (rawY - c.CenterY) / Half);
            case CalibrationAlgorithm.LinearAxis:
                return LinearAxis(rawX, rawY, c);
            case CalibrationAlgorithm.Radial:
            {
                var x = (rawX - c.CenterX) / Half;
                var y = (rawY - c.CenterY) / Half;
                return RadialNormalize(x, y, c.RadialCentered);
            }
            case CalibrationAlgorithm.Hybrid:
            {
                var (x, y) = LinearAxis(rawX, rawY, c);
                return RadialNormalize(x, y, c.RadialLinear);
            }
            default:
                return Normalize(rawX, rawY);
        }
    }

    /// <summary>Scales each half-axis separately so that its measured end maps to 1.</summary>
    public static (double x, double y) LinearAxis(double rawX, double rawY, StickCalibrationData c)
    {
        static double Axis(double v, double center, double min, double max)
        {
            var d = v - center;
            var span = d >= 0 ? max - center : center - min;
            return span <= 1 ? 0 : d / span;
        }

        return Clamp(Axis(rawX, c.CenterX, c.MinX, c.MaxX), Axis(rawY, c.CenterY, c.MinY, c.MaxY));
    }

    /// <summary>Divides by the measured radius in this direction, which makes the range a perfect circle.</summary>
    public static (double x, double y) RadialNormalize(double x, double y, double[] sectors)
    {
        var r = Math.Sqrt(x * x + y * y);
        if (r < Nothing) return (0, 0);

        // Implausibly short: this direction was not measured.
        var max = SectorRadius(Math.Atan2(y, x), sectors);
        if (max < 0.2)
        {
            max = 1;
        }

        var nr = r / max;
        return (x / r * nr, y / r * nr);
    }

    /// <summary>Linearly interpolates the recorded max radius for an angle.</summary>
    public static double SectorRadius(double angle, double[] sectors)
    {
        var n = sectors.Length;
        // 0..n
        var a = (angle + Math.PI) / (2 * Math.PI) * n;
        var i0 = (int)Math.Floor(a) % n;
        var i1 = (i0 + 1) % n;
        var t = a - Math.Floor(a);

        return sectors[i0] * (1 - t) + sectors[i1] * t;
    }

    public static int SectorIndex(double x, double y, int n)
    {
        var a = (Math.Atan2(y, x) + Math.PI) / (2 * Math.PI) * n;
        return Math.Clamp((int)Math.Round(a) % n, 0, n - 1);
    }

    public static (double x, double y) Process(byte rawX, byte rawY, StickSettings s)
    {
        var (x, y) = Calibrate(rawX, rawY, s);
        return PostProcess(x, y, s);
    }

    public static (double x, double y) PostProcess(double x, double y, StickSettings s)
    {
        (x, y) = Deadzone(x, y, s);

        // Curve, sensitivity and anti-deadzone only change the distance, not the direction.
        var distance = Math.Sqrt(x * x + y * y);
        if (distance > Nothing)
        {
            var wanted = Distance(Math.Min(1, distance), s);
            x = x / distance * wanted;
            y = y / distance * wanted;
        }

        if (s.CircleToSquare)
        {
            (x, y) = CircleToSquare(x, y);
        }

        if (s.InvertX)
        {
            x = -x;
        }

        if (s.InvertY)
        {
            y = -y;
        }

        return (Math.Clamp(x, -1, 1), Math.Clamp(y, -1, 1));
    }

    private static double Distance(double distance, StickSettings s)
    {
        distance = Math.Min(1, ApplyCurve(distance, s.Curve, s.CurveStrength) * s.Sensitivity);

        // Starts at the edge of the game's dead zone.
        return s.AntiDeadzone > 0 ? s.AntiDeadzone + (1 - s.AntiDeadzone) * distance : distance;
    }

    private static (double x, double y) Deadzone(double x, double y, StickSettings s)
    {
        var inner = Math.Clamp(s.InnerDeadzone, 0, 0.9);
        var outer = Math.Clamp(s.OuterDeadzone, inner + 0.05, 1.0);
        var distance = Math.Sqrt(x * x + y * y);

        switch (s.DeadzoneType)
        {
            case DeadzoneType.Axial:
                return (AxisDeadzone(x, inner, outer), AxisDeadzone(y, inner, outer));

            case DeadzoneType.Radial:
                // Cut off without rescaling: the value jumps at the edge of the zone.
                if (distance < inner || distance == 0) return (0, 0);

                var wanted = Math.Min(1, distance / outer);
                return (x / distance * wanted, y / distance * wanted);

            case DeadzoneType.ScaledRadial:
                return ScaledRadial(x, y, inner, outer);

            case DeadzoneType.Hybrid:
                // Scaled radial dead zone, then a small axial snap that makes straight lines easier.
                (x, y) = ScaledRadial(x, y, inner, outer);
                return (AxisDeadzone(x, inner * 0.5, 1), AxisDeadzone(y, inner * 0.5, 1));

            default:
                return distance > 1 ? (x / distance, y / distance) : (x, y);
        }
    }

    private static double AxisDeadzone(double v, double dz, double outer)
    {
        var a = Math.Abs(v);
        if (a < dz) return 0;
        return Math.Sign(v) * Math.Min(1, (a - dz) / (outer - dz));
    }

    private static (double, double) ScaledRadial(double x, double y, double inner, double outer)
    {
        var r = Math.Sqrt(x * x + y * y);
        if (r < inner || r < Nothing) return (0, 0);

        var nr = Math.Min(1, (r - inner) / (outer - inner));
        return (x / r * nr, y / r * nr);
    }

    /// <param name="v">Input 0..1, like the result.</param>
    /// <param name="k">Strength of the curve, 1 = linear.</param>
    public static double ApplyCurve(double v, ResponseCurve curve, double k)
    {
        v = Math.Clamp(v, 0, 1);
        k = Math.Max(0.1, k);
        var steps = Math.Max(2, Math.Round(k * 2));

        return curve switch
        {
            ResponseCurve.Exponential => Math.Pow(v, k),
            ResponseCurve.Aggressive => 1 - Math.Pow(1 - v, k),
            ResponseCurve.SCurve => v < 0.5 ? 0.5 * Math.Pow(2 * v, k) : 1 - 0.5 * Math.Pow(2 * (1 - v), k),
            ResponseCurve.Steps => Math.Round(v * steps) / steps,
            _ => v,
        };
    }

    /// <summary>
    /// Elliptical grid mapping from disc to square: diagonals reach the corners, the axes stay unchanged. Rounding can
    /// make a term slightly negative, hence the Max.
    /// </summary>
    public static (double x, double y) CircleToSquare(double u, double v)
    {
        // 2*sqrt(2)
        const double s2 = 2.8284271247461903;
        var u2 = u * u;
        var v2 = v * v;
        var tx1 = Math.Max(0, 2 + u2 - v2 + s2 * u);
        var tx2 = Math.Max(0, 2 + u2 - v2 - s2 * u);
        var ty1 = Math.Max(0, 2 - u2 + v2 + s2 * v);
        var ty2 = Math.Max(0, 2 - u2 + v2 - s2 * v);
        var x = 0.5 * Math.Sqrt(tx1) - 0.5 * Math.Sqrt(tx2);
        var y = 0.5 * Math.Sqrt(ty1) - 0.5 * Math.Sqrt(ty2);

        return (Math.Clamp(x, -1, 1), Math.Clamp(y, -1, 1));
    }

    private static (double, double) Clamp(double x, double y) =>
        (Math.Clamp(x, -Farthest, Farthest), Math.Clamp(y, -Farthest, Farthest));

    public static double ProcessTrigger(byte raw, TriggerSettings t)
    {
        var span = Math.Max(1, t.RawMax - t.RawMin);
        return TriggerResponse(Math.Clamp((raw - t.RawMin) / span, 0, 1), t);
    }

    /// <summary>Output for a horizontal tilt, both 0..1.</summary>
    public static double StickResponse(double tilt, StickSettings s) => Math.Abs(PostProcess(tilt, 0, s).x);

    /// <param name="v">Trigger position, 0..1.</param>
    public static double TriggerResponse(double v, TriggerSettings t)
    {
        var outer = Math.Clamp(t.OuterDeadzone, t.Deadzone + 0.05, 1);
        if (v < t.Deadzone) return 0;

        v = Math.Min(1, (v - t.Deadzone) / (outer - t.Deadzone));
        return ApplyCurve(v, t.Curve, t.CurveStrength);
    }
}
