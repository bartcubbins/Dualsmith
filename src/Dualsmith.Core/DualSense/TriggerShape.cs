// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

namespace Dualsmith.Core.DualSense;

/// <summary>Force of a trigger effect along the travel of the trigger, for the chart.</summary>
public static class TriggerShape
{
    private const double Zone = 1.0 / TriggerEffect.Zones;

    /// <summary>
    /// Line from left to right: travel and force, both 0..1. Empty if there is no effect or its mode is unknown.
    /// </summary>
    public static (double Travel, double Force)[] GetLine(TriggerEffect effect)
    {
        // Read back from the report, so that the limits of the controller and raw bytes need no code of their own.
        Span<byte> d = stackalloc byte[TriggerEffect.Length];
        effect.Write(d);

        var zones = (d[1] | d[2] << 8) & ((1 << TriggerEffect.Zones) - 1);
        if (zones == 0) return [];

        var first = BitOperations.TrailingZeroCount(zones);
        var start = first * Zone;
        var end = BitOperations.Log2((uint)zones) * Zone;
        List<(double Travel, double Force)> line = [(0, 0), (start, 0)];

        switch (d[0])
        {
            case TriggerEffect.Mode.Feedback:
                for (var i = first; i < TriggerEffect.Zones; i++)
                {
                    AddBlock(line, i * Zone, (i + 1) * Zone, GetZoneForce(d, zones, i));
                }

                break;

            case TriggerEffect.Mode.Weapon:
                AddBlock(line, start, end, GetForce(d[3]));
                break;

            case TriggerEffect.Mode.Bow:
                AddBlock(line, start, end, GetForce(d[3]));
                line.Add((end, GetForce(d[3] >> 3)));
                line.Add((end + Zone, 0));
                break;

            case TriggerEffect.Mode.Vibration:
            {
                var (count, width) = GetWaves(1 - start, d[9]);
                for (var i = 0; i < count; i++)
                {
                    var from = start + i * width;
                    AddWave(line, from, width, GetZoneForce(d, zones, (int)((from + width / 2) / Zone)));
                }

                break;
            }

            case TriggerEffect.Mode.Machine:
            {
                // Groups of strong and weak waves. A longer period makes the groups longer.
                var (count, width) = GetWaves(end - start, d[4]);
                var group = 1 + d[5] / 4;
                for (var i = 0; i < count; i++)
                {
                    AddWave(line, start + i * width, width, GetForce(i / group % 2 == 0 ? d[3] : d[3] >> 3));
                }

                break;
            }

            case TriggerEffect.Mode.Galloping:
            {
                // Two steps in each period, which is divided into eight parts. The effect has no strength.
                var (count, width) = GetWaves(end - start, d[4] / 8);
                for (var i = 0; i < count; i++)
                {
                    var from = start + i * width;
                    AddWave(line, from + (d[3] >> 3 & 7) * width / 8, width / 8, 0.75);
                    AddWave(line, from + (d[3] & 7) * width / 8, width / 8, 0.75);
                }

                break;
            }

            default:
                return [];
        }

        line.Add((line[^1].Travel, 0));
        line.Add((1, 0));
        return [.. line.Select(p => (Math.Min(p.Travel, 1), p.Force))];
    }

    private static void AddBlock(List<(double, double)> line, double from, double to, double force)
    {
        line.Add((from, force));
        line.Add((to, force));
    }

    private static void AddWave(List<(double, double)> line, double from, double width, double force)
    {
        const int steps = 10;
        for (var i = 0; i <= steps; i++)
        {
            line.Add((from + width * i / steps, force * (1 - Math.Cos(2 * Math.PI * i / steps)) / 2));
        }
    }

    // Vibration depends on time and not on the travel. The number of waves only tells slow from fast.
    private static (int Count, double Width) GetWaves(double span, int frequency)
    {
        var count = Math.Max(1, (int)Math.Round(span * (2 + 1.6 * Math.Sqrt(frequency))));
        return (count, span / count);
    }

    // Three bits in the report, 1/8 to 1.
    private static double GetForce(int bits) => ((bits & 7) + 1) / 8.0;

    private static double GetZoneForce(ReadOnlySpan<byte> d, int zones, int zone) =>
        (zones >> zone & 1) == 0 ? 0 : GetForce((int)(BitConverter.ToUInt32(d[3..]) >> 3 * zone));
}
