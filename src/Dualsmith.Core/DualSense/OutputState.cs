// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.DualSense;

public enum MuteLed : byte { Off = 0, On = 1, Breathing = 2 }

/// <summary>
/// Where the controller plays sound. "Both": left channel to the headphones, right channel to the speaker.
/// </summary>
public enum AudioPath : byte { Headphones = 0, Both = 2, Speaker = 3 }

public enum LedBrightness : byte { High = 0, Medium = 1, Low = 2 }

/// <summary>Everything that can be sent in an output report.</summary>
public sealed class OutputState
{
    // Strong / low frequency motor.
    public byte RumbleLeft;
    // Weak / high frequency motor.
    public byte RumbleRight;
    public byte LightR, LightG, LightB = 64;
    // 5 bits, bit 0 = leftmost.
    public byte PlayerLeds;
    public bool PlayerLedsInstant;
    /// <summary>The player LEDs show the configured number, so a game may override it.</summary>
    public bool HasPlayerNumber;
    public LedBrightness PlayerLedBrightness = LedBrightness.High;
    public MuteLed MuteLed;
    public bool MicMute;
    public TriggerEffect LeftTrigger = new();
    public TriggerEffect RightTrigger = new();
    /// <summary>0..7, 0 = full power. Upper nibble trigger power reduction, lower rumble.</summary>
    public byte RumbleReduction, TriggerReduction;
    /// <summary>0..1, null keeps the current value.</summary>
    public double? HeadphoneVolume, SpeakerVolume, MicVolume;
    public AudioPath? AudioPath;
    /// <summary>Without noise cancelling, the speaker is much quieter over Bluetooth.</summary>
    public bool NoiseCanceling;
}

/// <summary>
/// Offsets and flags of the output report. The controller only applies fields whose "valid" bit is set. Flag names
/// follow the Linux driver.
/// </summary>
internal static class OutputLayout
{
    /// <summary>Byte 0, "valid_flag0".</summary>
    public const byte
        Vibrate = 0x01,    // legacy firmware, replaced by VibrateV2 since 02.15
        TakeMotors = 0x02, // overrides the haptics audio
        RightTrigger = 0x04,
        LeftTrigger = 0x08,
        HeadphoneVolume = 0x10,
        SpeakerVolume = 0x20,
        MicVolume = 0x40,
        AudioPath = 0x80;

    /// <summary>Byte 1, "valid_flag1".</summary>
    public const byte MuteLed = 0x01, MicMute = 0x02, Lightbar = 0x04, PlayerLeds = 0x10, MotorPower = 0x40;

    /// <summary>Byte <see cref="Flags2At"/>, "valid_flag2".</summary>
    public const byte PlayerBrightness = 0x01, LightbarSetup = 0x02, VibrateV2 = 0x04;

    public const int
        Flags0At = 0,
        Flags1At = 1,
        RightMotorAt = 2,
        LeftMotorAt = 3,
        HeadphoneVolumeAt = 4,
        SpeakerVolumeAt = 5,
        MicVolumeAt = 6,
        AudioPathAt = 7,
        MuteLedAt = 8,
        MicMuteAt = 9,
        RightTriggerAt = 10,
        LeftTriggerAt = RightTriggerAt + TriggerEffect.Length,
        MotorPowerAt = 36,
        Flags2At = 38,
        LightbarSetupAt = 41,
        PlayerBrightnessAt = 42,
        PlayerLedsAt = 43,
        LightAt = 44; // red, green, blue
}

public static class OutputReportBuilder
{
    public const int CommonLength = 47;
    public const int UsbReportLength = 48;
    public const int BtReportLength = 78;

    /// <summary>Fills the 47 byte common block.</summary>
    public static void WriteCommon(Span<byte> c, OutputState o, bool vibrationV2, bool lightbarSetup)
    {
        c[..CommonLength].Clear();
        var flags0 = OutputLayout.RightTrigger | OutputLayout.LeftTrigger;
        int flags2 = OutputLayout.PlayerBrightness;

        // Only set while rumble is active, because these bits override the haptics audio of a game.
        if ((o.RumbleLeft | o.RumbleRight) != 0)
        {
            flags0 |= OutputLayout.TakeMotors;
            if (vibrationV2)
            {
                flags2 |= OutputLayout.VibrateV2;
            }
            else
            {
                flags0 |= OutputLayout.Vibrate;
            }
        }

        // Limits above which the volume no longer increases.
        if (o.HeadphoneVolume is { } headphones)
        {
            flags0 |= OutputLayout.HeadphoneVolume;
            c[OutputLayout.HeadphoneVolumeAt] = Level(headphones, 0x7F);
        }

        if (o.SpeakerVolume is { } speaker)
        {
            flags0 |= OutputLayout.SpeakerVolume;
            c[OutputLayout.SpeakerVolumeAt] = Level(speaker, 0x64, 0x3D);
        }

        if (o.MicVolume is { } mic)
        {
            flags0 |= OutputLayout.MicVolume;
            c[OutputLayout.MicVolumeAt] = Level(mic, 0x40);
        }

        if (o.AudioPath is { } path)
        {
            flags0 |= OutputLayout.AudioPath;
            c[OutputLayout.AudioPathAt] = (byte)((byte)path << 4 | (o.NoiseCanceling ? 0x08 : 0));
        }

        c[OutputLayout.RightMotorAt] = o.RumbleRight;
        c[OutputLayout.LeftMotorAt] = o.RumbleLeft;
        c[OutputLayout.MuteLedAt] = (byte)o.MuteLed;
        c[OutputLayout.MicMuteAt] = (byte)(o.MicMute ? 0x10 : 0);

        o.RightTrigger.Write(c.Slice(OutputLayout.RightTriggerAt, TriggerEffect.Length));
        o.LeftTrigger.Write(c.Slice(OutputLayout.LeftTriggerAt, TriggerEffect.Length));

        // Three bits each.
        c[OutputLayout.MotorPowerAt] = (byte)((o.RumbleReduction & 0x07) | ((o.TriggerReduction & 0x07) << 4));

        if (lightbarSetup)
        {
            // Fades out the default blue light after connecting.
            flags2 |= OutputLayout.LightbarSetup;
            c[OutputLayout.LightbarSetupAt] = 0x02;
        }

        // Five LEDs, and a bit that disables fading.
        c[OutputLayout.PlayerLedsAt] = (byte)((o.PlayerLeds & 0x1F) | (o.PlayerLedsInstant ? 0x20 : 0));
        c[OutputLayout.PlayerBrightnessAt] = (byte)o.PlayerLedBrightness;

        c[OutputLayout.LightAt] = o.LightR;
        c[OutputLayout.LightAt + 1] = o.LightG;
        c[OutputLayout.LightAt + 2] = o.LightB;

        c[OutputLayout.Flags0At] = (byte)flags0;
        c[OutputLayout.Flags1At] = OutputLayout.MuteLed
            | OutputLayout.MicMute
            | OutputLayout.Lightbar
            | OutputLayout.PlayerLeds
            | OutputLayout.MotorPower;
        c[OutputLayout.Flags2At] = (byte)flags2;
    }

    // Min: lower values are inaudible, so the slider starts here.
    private static byte Level(double volume, int max, int min = 0) =>
        volume <= 0 ? (byte)0 : (byte)Math.Round(min + Math.Min(volume, 1) * (max - min));

    public static byte[] Build(OutputState o, bool bluetooth, byte btSequence, bool vibrationV2, bool lightbarSetup)
    {
        if (!bluetooth)
        {
            var r = new byte[UsbReportLength];
            // Report id.
            r[0] = 0x02;
            WriteCommon(r.AsSpan(1), o, vibrationV2, lightbarSetup);

            return r;
        }

        var b = new byte[BtReportLength];
        b[0] = 0x31; // report id
        b[1] = (byte)((btSequence & 0x0F) << 4);
        b[2] = 0x10; // tag for the common output block
        WriteCommon(b.AsSpan(3), o, vibrationV2, lightbarSetup);
        Crc32.Append(Crc32.SeedOutput, b);

        return b;
    }

    /// <summary>LED pattern that a PS5 uses for this player.</summary>
    public static byte PlayerPattern(int player) => player switch
    {
        1 => 0b00100,
        2 => 0b01010,
        3 => 0b10101,
        4 => 0b11011,
        5 => 0b11111,
        _ => 0,
    };
}
