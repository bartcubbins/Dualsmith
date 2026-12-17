// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;

namespace Dualsmith.Core.DualSense;

/// <summary>
/// Audio over Bluetooth. The controller is not a Bluetooth headset, it receives Opus frames in HID reports. Based on
/// the implementations in DS5Dongle and SAxense. A report is a list of blocks: type with bit 0x80 set, length, data.
/// </summary>
public static class SoundReports
{
    /// <summary>A frame has 480 samples, but the controller consumes one every 512 samples at 48 kHz.</summary>
    public const int FrameSamples = 480, BlockSamples = 512, SampleRate = 48000;

    /// <summary>160 kbit/s, 10 ms.</summary>
    public const int FrameBytes = 200;

    /// <summary>Mono, 480 samples.</summary>
    public const int MicrophoneFrameBytes = 71;

    // Each report id has a fixed length. Use the smallest one that fits.
    private const byte SetupReport = 0x32, SoundReport = 0x36, PairReport = 0x39;
    public const int SetupLength = 142, SoundLength = 398, PairLength = 547;

    // Block types.
    private const byte Setup = 0x11 | 0x80, Vibration = 0x12 | 0x80, Speaker = 0x13 | 0x80, Headphones = 0x16 | 0x80;

    // Flag of a block type: contains two frames.
    private const byte Two = 0x40;

    /// <summary>Haptics are audio too: 32 stereo samples per frame, 3 kHz.</summary>
    public const int VibrationBytes = 64, VibrationRate = 3000;

    // The audio buffer of the controller. Larger values survive more interference, smaller ones reduce latency.
    private const byte Buffer = 96;

    /// <param name="sequence">Shared by all Bluetooth reports.</param>
    /// <param name="number">Counter of the audio frames.</param>
    /// <param name="frame">An Opus frame, empty if only haptics are sent.</param>
    /// <param name="vibration">Haptics samples, empty = silence.</param>
    /// <param name="microphone">Whether the microphone stays on.</param>
    public static byte[] Sound(
        byte sequence,
        byte number,
        ReadOnlySpan<byte> frame,
        ReadOnlySpan<sbyte> vibration,
        bool headphones,
        bool microphone)
    {
        var r = new byte[frame.IsEmpty ? SetupLength : SoundLength];
        r[0] = frame.IsEmpty ? SetupReport : SoundReport;
        r[1] = (byte)(sequence << 4);

        r[2] = Setup;
        r[3] = 7;                                // length
        r[4] = (byte)(microphone ? 0xFF : 0xFE); // the lowest bit is the microphone
        r.AsSpan(5, 5).Fill(Buffer);
        r[10] = number;

        r[11] = Vibration;
        r[12] = VibrationBytes;
        MemoryMarshal.AsBytes(vibration).CopyTo(r.AsSpan(13, VibrationBytes));

        if (!frame.IsEmpty)
        {
            const int sound = 13 + VibrationBytes;
            r[sound] = headphones ? Headphones : Speaker;
            r[sound + 1] = FrameBytes;
            frame[..FrameBytes].CopyTo(r.AsSpan(sound + 2));
        }

        Crc32.Append(Crc32.SeedOutput, r);
        return r;
    }

    /// <summary>
    /// Packs two frames with their vibration into one report. It needs as much airtime as a single frame, which halves
    /// the bandwidth of the audio.
    /// </summary>
    /// <param name="number">Counter of the second frame.</param>
    public static byte[] Pair(byte sequence, byte number, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second,
        ReadOnlySpan<sbyte> firstVibration, ReadOnlySpan<sbyte> secondVibration, bool headphones, bool microphone)
    {
        var r = new byte[PairLength];
        r[0] = PairReport;
        r[1] = (byte)(sequence << 4);

        r[2] = Setup;
        r[3] = 6;                                // length, one byte less than for a single frame
        r[4] = (byte)(microphone ? 0x7F : 0x7E); // the lowest bit is the microphone
        r.AsSpan(5, 4).Fill(Buffer);
        r[9] = number;

        r[10] = Vibration | Two;
        // Length of a haptics block.
        r[11] = VibrationBytes;
        MemoryMarshal.AsBytes(firstVibration).CopyTo(r.AsSpan(12, VibrationBytes));
        MemoryMarshal.AsBytes(secondVibration).CopyTo(r.AsSpan(12 + VibrationBytes, VibrationBytes));

        const int sound = 12 + 2 * VibrationBytes;
        r[sound] = (byte)((headphones ? Headphones : Speaker) | Two);
        r[sound + 1] = FrameBytes;
        first[..FrameBytes].CopyTo(r.AsSpan(sound + 2));
        second[..FrameBytes].CopyTo(r.AsSpan(sound + 2 + FrameBytes));

        Crc32.Append(Crc32.SeedOutput, r);
        return r;
    }

    /// <summary>Turns the microphone on or off.</summary>
    public static byte[] Microphone(byte sequence, bool on)
    {
        var r = new byte[SetupLength];
        r[0] = SetupReport;
        r[1] = (byte)(sequence << 4);
        r[2] = Setup;
        // Length.
        r[3] = 1;
        r[4] = (byte)(on ? 3 : 2);

        Crc32.Append(Crc32.SeedOutput, r);
        return r;
    }

    /// <summary>Opus frame of an input report, empty for regular reports with buttons and sticks.</summary>
    /// <remarks>The driver of Linux does not tell them apart, see the notice in EventGrab.cs of the Linux
    /// app.</remarks>
    public static ReadOnlySpan<byte> MicrophoneFrame(ReadOnlySpan<byte> report) =>
        report.Length >= InputParser.BtFullReportLength
            && report[0] == InputParser.ReportIdBtFull
            // Audio frame instead of input state.
            && (report[1] & 2) != 0
            ? report.Slice(3, MicrophoneFrameBytes)
            : [];
}
