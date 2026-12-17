// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Emulation;

/// <summary>
/// Accumulated output state set by a game. Each report only updates the fields whose "valid" bits are set. Volume and
/// audio routing are left to the user's settings.
/// </summary>
public sealed record GameOutput
{
    public const byte ReportId = 0x02;

    public (byte Strong, byte Weak) Rumble { get; private init; }
    public TriggerEffect? LeftTrigger { get; private init; }
    public TriggerEffect? RightTrigger { get; private init; }
    public (byte R, byte G, byte B)? Light { get; private init; }
    public (byte Leds, bool Instant)? Player { get; private init; }
    public LedBrightness? PlayerBrightness { get; private init; }
    public MuteLed? MuteLed { get; private init; }
    public (byte Rumble, byte Trigger)? Reduction { get; private init; }

    /// <param name="report">Output report of a wired DualSense including its id. Others are ignored.</param>
    public GameOutput Merge(ReadOnlySpan<byte> report)
    {
        if (report.Length < OutputReportBuilder.UsbReportLength || report[0] != ReportId)
        {
            return this;
        }

        var c = report.Slice(1, OutputReportBuilder.CommonLength);
        var flags0 = c[OutputLayout.Flags0At];
        var flags1 = c[OutputLayout.Flags1At];
        var flags2 = c[OutputLayout.Flags2At];
        var next = this;

        // Selecting the motors without any rumble hands them over to the audio, so stop the rumble.
        if ((flags0 & OutputLayout.Vibrate) != 0 || (flags2 & OutputLayout.VibrateV2) != 0)
        {
            next = next with { Rumble = (c[OutputLayout.LeftMotorAt], c[OutputLayout.RightMotorAt]) };
        }
        else if ((flags0 & OutputLayout.TakeMotors) != 0)
        {
            next = next with { Rumble = default };
        }

        if ((flags0 & OutputLayout.RightTrigger) != 0)
        {
            next = next with { RightTrigger = Raw(c.Slice(OutputLayout.RightTriggerAt, TriggerEffect.Length)) };
        }

        if ((flags0 & OutputLayout.LeftTrigger) != 0)
        {
            next = next with { LeftTrigger = Raw(c.Slice(OutputLayout.LeftTriggerAt, TriggerEffect.Length)) };
        }

        var mute = c[OutputLayout.MuteLedAt];
        if ((flags1 & OutputLayout.MuteLed) != 0 && mute <= (byte)DualSense.MuteLed.Breathing)
        {
            next = next with { MuteLed = (MuteLed)mute };
        }

        if ((flags1 & OutputLayout.Lightbar) != 0)
        {
            var light = c.Slice(OutputLayout.LightAt, 3);
            next = next with { Light = (light[0], light[1], light[2]) };
        }

        if ((flags1 & OutputLayout.PlayerLeds) != 0)
        {
            var leds = c[OutputLayout.PlayerLedsAt];
            next = next with { Player = ((byte)(leds & 0x1F), (leds & 0x20) != 0) };
        }

        if ((flags1 & OutputLayout.MotorPower) != 0)
        {
            var power = c[OutputLayout.MotorPowerAt];
            next = next with { Reduction = ((byte)(power & 0x07), (byte)(power >> 4 & 0x07)) };
        }

        var brightness = c[OutputLayout.PlayerBrightnessAt];
        if ((flags2 & OutputLayout.PlayerBrightness) != 0 && brightness <= (byte)LedBrightness.Low)
        {
            next = next with { PlayerBrightness = (LedBrightness)brightness };
        }

        return next;
    }

    private static TriggerEffect Raw(ReadOnlySpan<byte> effect) =>
        new() { Type = TriggerEffectType.Raw, RawBytes = effect.ToArray() };

    /// <summary>Applies only what the game has set and keeps the rest.</summary>
    public void Apply(OutputState o, EmulationSettings e)
    {
        o.LeftTrigger = LeftTrigger ?? o.LeftTrigger;
        o.RightTrigger = RightTrigger ?? o.RightTrigger;

        if (Reduction is { } power)
        {
            (o.RumbleReduction, o.TriggerReduction) = power;
        }

        if (!e.UseGameLightbar) return;

        if (Light is { } light)
        {
            (o.LightR, o.LightG, o.LightB) = light;
        }

        if (Player is { } player)
        {
            (o.PlayerLeds, o.PlayerLedsInstant) = player;
        }

        o.PlayerLedBrightness = PlayerBrightness ?? o.PlayerLedBrightness;
        o.MuteLed = MuteLed ?? o.MuteLed;
    }
}
