// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;

namespace Dualsmith.ViewModels;

/// <summary>A numeric parameter of a trigger effect.</summary>
public sealed record TriggerParameter(string Name, double Min, double Max, Setting<double> Value);

/// <summary>Edits a <see cref="TriggerEffect"/> in place and exposes the parameters of the selected effect.</summary>
public sealed class TriggerEffectViewModel : SettingsGroup
{
    public static readonly (TriggerEffectType, string)[] Types =
    [
        (TriggerEffectType.Off, "common.Off"), (TriggerEffectType.Feedback, "triggers.Resistance"),
        (TriggerEffectType.SlopeFeedback, "triggers.RisingResistance"),
        (TriggerEffectType.Weapon, "triggers.GunTrigger"),
        (TriggerEffectType.Bow, "triggers.Bowstring"), (TriggerEffectType.Galloping, "triggers.Galloping"),
        (TriggerEffectType.Vibration, "common.Vibration"), (TriggerEffectType.Machine, "triggers.MachineGun"),
        (TriggerEffectType.Raw, "triggers.RawBytes"),
    ];

    private readonly TriggerEffect _e;
    private readonly Setting<double> _start, _end, _strength, _strengthEnd, _snap, _amplitude, _frequency, _period;

    /// <summary>L2 or R2.</summary>
    public string Name { get; }
    public Setting<TriggerEffectType> Type { get; }

    public TriggerEffectViewModel(string name, TriggerEffect e, Action changed) : base(changed)
    {
        Name = name;
        _e = e;

        Setting<double> Number(Func<int> read, Action<int> write) =>
            Edit<double>(() => read(), v => write((int)Math.Round(v)));

        Type = Edit(() => e.Type, v => e.Type = v);
        _start = Number(() => e.Start, v => e.Start = v);
        _end = Number(() => e.End, v => e.End = v);
        _strength = Number(() => e.Strength, v => e.Strength = v);
        _strengthEnd = Number(() => e.StrengthEnd, v => e.StrengthEnd = v);
        _snap = Number(() => e.SnapForce, v => e.SnapForce = v);
        _amplitude = Number(() => e.Amplitude, v => e.Amplitude = v);
        _frequency = Number(() => e.Frequency, v => e.Frequency = v);
        _period = Number(() => e.Period, v => e.Period = v);
    }

    public bool IsRaw => _e.Type == TriggerEffectType.Raw;

    /// <summary>Parameters used by the selected effect, in display order.</summary>
    public TriggerParameter[] Parameters
    {
        get
        {
            TriggerParameter start = new("triggers.Start", 0, 9, _start), end = new("triggers.End", 1, 9, _end);
            TriggerParameter
                strength = new("triggers.Strength", 1, 8, _strength),
                second = new("triggers.SecondStrength", 1, 8, _strengthEnd);
            TriggerParameter rate = new("common.RateHz", 1, 40, _frequency);

            return _e.Type switch
            {
                TriggerEffectType.Feedback => [start, strength],
                TriggerEffectType.SlopeFeedback => [start, end, strength, second],
                TriggerEffectType.Weapon => [start, end, strength],
                TriggerEffectType.Bow => [start, end, strength, new("triggers.SnapStrength", 1, 8, _snap)],
                TriggerEffectType.Vibration =>
                [
                    start, new("triggers.Amplitude", 1, 8, _amplitude), rate with { Max = 255 }
                ],
                TriggerEffectType.Machine =>
                [
                    start, end, strength, second, rate, new("triggers.Period", 0, 20, _period)
                ],
                TriggerEffectType.Galloping =>
                [
                    start, end, rate, new("triggers.FirstStep", 0, 6, _period),
                    new("triggers.SecondStep", 1, 7, _amplitude)
                ],
                _ => [],
            };
        }
    }

    /// <summary>Force along the travel, both 0..1.</summary>
    public (double Travel, double Force)[] Shape => TriggerShape.GetLine(_e);

    public string Bytes => Convert.ToHexString(_e.RawBytes);

    /// <summary>Ignored until the user has entered all eleven bytes.</summary>
    public void SetBytes(string text)
    {
        byte[] bytes;
        try
        {
            bytes = Convert.FromHexString(text.Replace(" ", ""));
        }
        catch (FormatException)
        {
            return;
        }

        if (bytes.Length != 11 || bytes.AsSpan().SequenceEqual(_e.RawBytes)) return;

        _e.RawBytes = bytes;
        Changed();
    }
}
