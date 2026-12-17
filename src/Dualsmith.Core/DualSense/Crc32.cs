// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.DualSense;

/// <summary>
/// CRC32 used by DualSense Bluetooth reports. Each report CRC is calculated over a one byte "seed" (the Bluetooth HID
/// header: 0xA1 input, 0xA2 output, 0xA3 feature read, 0x53 feature write) followed by the report bytes.
/// </summary>
public static class Crc32
{
    public const byte SeedInput = 0xA1;
    public const byte SeedOutput = 0xA2;
    public const byte SeedSetFeature = 0x53;

    private static readonly uint[] Table = BuildTable();

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var c = i;
            for (var k = 0; k < 8; k++)
            {
                // Reversed CRC-32 polynomial, as used by zip and Ethernet.
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }

            table[i] = c;
        }

        return table;
    }

    public static uint Compute(byte seed, ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        crc = Table[(crc ^ seed) & 0xFF] ^ (crc >> 8);

        foreach (var b in data)
        {
            crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return ~crc;
    }

    /// <summary>Writes CRC of buffer[0..length-4] into the last four bytes of the span.</summary>
    public static void Append(byte seed, Span<byte> report)
    {
        var crc = Compute(seed, report[..^4]);
        report[^4] = (byte)crc;
        report[^3] = (byte)(crc >> 8);
        report[^2] = (byte)(crc >> 16);
        report[^1] = (byte)(crc >> 24);
    }

    public static bool Verify(byte seed, ReadOnlySpan<byte> report)
    {
        if (report.Length < 5)
        {
            return false;
        }

        var crc = Compute(seed, report[..^4]);
        var stored = (uint)(report[^4] | (report[^3] << 8) | (report[^2] << 16) | (report[^1] << 24));
        return crc == stored;
    }
}
