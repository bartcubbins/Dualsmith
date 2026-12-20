// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.DualSense;

public enum TriggerEffectType
{
    Off,
    Feedback,      // constant resistance from a start position
    Weapon,        // resistance between start and end, then a "click"
    Bow,           // resistance that snaps back
    Galloping,     // rhythmic two-step vibration
    Vibration,     // vibration from start position
    Machine,       // alternating two-amplitude vibration
    SlopeFeedback, // resistance ramp from start to end strength
    Raw,           // 11 raw bytes, for debugging
}

/// <summary>
/// Adaptive trigger effect description. Parameters follow the Sony "zone" based effects (positions 0..9, strengths
/// 1..8). Unused parameters are ignored for a given type.
/// </summary>
public sealed class TriggerEffect
{
    /// <summary>Size in the output report: mode and parameters.</summary>
    public const int Length = 11;

    // The trigger travel is divided into zones, one bit each in the report.
    internal const int Zones = 10;

    // Effect ids of the controller.
    internal static class Mode
    {
        public const byte
            Off = 0x05,
            Feedback = 0x21,
            Bow = 0x22,
            Galloping = 0x23,
            Weapon = 0x25,
            Vibration = 0x26,
            Machine = 0x27;
    }

    public TriggerEffectType Type { get; set; } = TriggerEffectType.Off;
    public int Start { get; set; } = 2;
    public int End { get; set; } = 7;
    public int Strength { get; set; } = 5;
    public int StrengthEnd { get; set; } = 8;
    public int Amplitude { get; set; } = 5;
    public int Frequency { get; set; } = 20;
    public int Period { get; set; } = 3;
    public int SnapForce { get; set; } = 5;
    public byte[] RawBytes { get; set; } = [Mode.Off, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    public TriggerEffect Clone() => new()
    {
        Type = Type,
        Start = Start,
        End = End,
        Strength = Strength,
        StrengthEnd = StrengthEnd,
        Amplitude = Amplitude,
        Frequency = Frequency,
        Period = Period,
        SnapForce = SnapForce,
        RawBytes = (byte[])RawBytes.Clone(),
    };

    /// <summary>Copies the values and keeps the instance, which others hold a reference to.</summary>
    public void CopyFrom(TriggerEffect from)
    {
        Type = from.Type;
        Start = from.Start;
        End = from.End;
        Strength = from.Strength;
        StrengthEnd = from.StrengthEnd;
        Amplitude = from.Amplitude;
        Frequency = from.Frequency;
        Period = from.Period;
        SnapForce = from.SnapForce;
        RawBytes = (byte[])from.RawBytes.Clone();
    }

    /// <summary>True if both effects produce the same output.</summary>
    public bool FeelsLike(TriggerEffect other)
    {
        Span<byte> mine = stackalloc byte[Length], its = stackalloc byte[Length];
        Write(mine);
        other.Write(its);

        return mine.SequenceEqual(its);
    }

    /// <summary>
    /// Writes the effect block. Effects with a strength per zone use three bits for each, the others mark a start and
    /// an end zone. The controller rejects some zone combinations, so each effect has its own limits.
    /// </summary>
    public void Write(Span<byte> d)
    {
        d[..Length].Clear();
        var start = Math.Clamp(Start, 0, Zones - 1);
        var end = Math.Clamp(End, 0, Zones - 1);

        switch (Type)
        {
            case TriggerEffectType.Off:
                d[0] = Mode.Off;
                break;

            case TriggerEffectType.Feedback:
            {
                var force = Force(Strength);
                uint zones = 0, forces = 0;

                for (var i = start; i < Zones; i++)
                {
                    zones |= 1u << i;
                    forces |= force << (3 * i);
                }

                d[0] = Mode.Feedback;
                WriteZonesAndForces(d, zones, forces);
                break;
            }

            case TriggerEffectType.SlopeFeedback:
            {
                if (end <= start)
                {
                    end = Math.Min(Zones - 1, start + 1);
                }

                var s0 = Math.Clamp(Strength, 1, 8);
                var s1 = Math.Clamp(StrengthEnd, 1, 8);
                uint zones = 0, forces = 0;

                // Ramps between the strengths and holds the last one.
                for (var i = start; i < Zones; i++)
                {
                    var t = i >= end ? 1.0 : (i - start) / (double)(end - start);
                    var f = (uint)(Math.Round(s0 + (s1 - s0) * t) - 1);
                    zones |= 1u << i;
                    forces |= (f & 7) << (3 * i);
                }

                d[0] = Mode.Feedback;
                WriteZonesAndForces(d, zones, forces);
                break;
            }

            case TriggerEffectType.Weapon:
            {
                start = Math.Clamp(start, 2, 7);
                end = Math.Clamp(end, start + 1, 8);
                d[0] = Mode.Weapon;
                WriteEnds(d, start, end);
                d[3] = (byte)Force(Strength);
                break;
            }

            case TriggerEffectType.Bow:
            {
                start = Math.Min(start, 7);
                end = Math.Clamp(end, start + 1, 8);
                d[0] = Mode.Bow;
                WriteEnds(d, start, end);
                d[3] = (byte)(Force(Strength) | Force(SnapForce) << 3);
                break;
            }

            case TriggerEffectType.Galloping:
            {
                start = Math.Min(start, 8);
                end = Math.Clamp(end, start + 1, 9);
                d[0] = Mode.Galloping;
                WriteEnds(d, start, end);

                // First foot / second foot timing (0..6), stored in Period / Amplitude.
                var first = Math.Clamp(Period, 0, 6);
                var second = Math.Clamp(Amplitude, first + 1, 7);
                d[3] = (byte)((second & 7) | ((first & 7) << 3));
                d[4] = (byte)Math.Clamp(Frequency, 1, 255);
                break;
            }

            case TriggerEffectType.Vibration:
            {
                var amp = Force(Amplitude);
                uint zones = 0, amps = 0;

                for (var i = start; i < Zones; i++)
                {
                    zones |= 1u << i;
                    amps |= amp << (3 * i);
                }

                d[0] = Mode.Vibration;
                WriteZonesAndForces(d, zones, amps);
                d[9] = (byte)Math.Clamp(Frequency, 1, 255);
                break;
            }

            case TriggerEffectType.Machine:
            {
                start = Math.Min(start, 8);
                end = Math.Clamp(end, start + 1, 9);
                d[0] = Mode.Machine;
                WriteEnds(d, start, end);
                d[3] = (byte)(Force(Strength) | Force(StrengthEnd) << 3);
                d[4] = (byte)Math.Clamp(Frequency, 1, 255);
                d[5] = (byte)Math.Clamp(Period, 0, 255);
                break;
            }

            case TriggerEffectType.Raw:
                RawBytes.AsSpan(0, Math.Min(Length, RawBytes.Length)).CopyTo(d);
                break;
        }
    }

    // 1 to 8 in the UI, 0 to 7 in the report.
    private static uint Force(int strength) => (uint)(Math.Clamp(strength, 1, 8) - 1);

    private static void WriteEnds(Span<byte> d, int start, int end)
    {
        var zones = (1 << start) | (1 << end);
        d[1] = (byte)zones;
        d[2] = (byte)(zones >> 8);
    }

    private static void WriteZonesAndForces(Span<byte> d, uint zones, uint forces)
    {
        d[1] = (byte)zones;
        d[2] = (byte)(zones >> 8);
        d[3] = (byte)forces;
        d[4] = (byte)(forces >> 8);
        d[5] = (byte)(forces >> 16);
        d[6] = (byte)(forces >> 24);
    }
}

/// <summary>Preset for both triggers.</summary>
public sealed record TriggerSet(string Name, TriggerEffect Left, TriggerEffect Right)
{
    public static readonly TriggerSet[] All =
    [
        new("triggers.SetNone", new(), new()),
        // Heavy brake, light throttle.
        new(
            "triggers.SetRacing",
            new() { Type = TriggerEffectType.SlopeFeedback, Start = 1, End = 8, Strength = 2, StrengthEnd = 8 },
            new() { Type = TriggerEffectType.SlopeFeedback, Start = 0, End = 9, Strength = 1, StrengthEnd = 4 }),
        // Light resistance for aiming, a trigger break for shooting.
        new("triggers.SetShooting", new() { Type = TriggerEffectType.Feedback, Start = 4, Strength = 2 },
            new() { Type = TriggerEffectType.Weapon, Start = 3, End = 6, Strength = 6 }),
        new("triggers.SetAutomatic", new() { Type = TriggerEffectType.Feedback, Start = 4, Strength = 2 },
            new() { Type = TriggerEffectType.Vibration, Start = 4, Amplitude = 5, Frequency = 11 }),
        new("triggers.SetBow", new() { Type = TriggerEffectType.Feedback, Start = 4, Strength = 2 },
            new() { Type = TriggerEffectType.Bow, Start = 1, End = 7, Strength = 5, SnapForce = 7 }),
        // Short travel with a click, like a mouse button.
        new("triggers.SetClick", new() { Type = TriggerEffectType.Weapon, Start = 2, End = 3, Strength = 5 },
            new() { Type = TriggerEffectType.Weapon, Start = 2, End = 3, Strength = 5 }),
        new("triggers.SetHorse", new() { Type = TriggerEffectType.Feedback, Start = 2, Strength = 3 },
            new() { Type = TriggerEffectType.Galloping, Start = 1, End = 9, Period = 2, Amplitude = 5, Frequency = 3 }),
    ];

    /// <summary>Index of the matching preset, or -1.</summary>
    public static int IndexOf(TriggerEffect left, TriggerEffect right) =>
        Array.FindIndex(All, s => s.Left.FeelsLike(left) && s.Right.FeelsLike(right));
}
