// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;

/// <summary>Writes the data of a font table in big-endian order.</summary>
sealed class FontData
{
    private readonly List<byte> _bytes = [];
    public int Length => _bytes.Count;
    public byte[] ToArray() => [.. _bytes];

    public FontData U8(int value)
    {
        _bytes.Add((byte)value);
        return this;
    }

    public FontData U16(int value) => U8(value >> 8).U8(value);
    public FontData U32(int value) => U16(value >> 16).U16(value);

    public FontData Bytes(byte[] bytes)
    {
        _bytes.AddRange(bytes);
        return this;
    }

    public FontData Zeros(int count) => Bytes(new byte[count]);

    /// <summary>Writes each value as the difference from the previous one.</summary>
    public FontData Steps(IEnumerable<int> values)
    {
        var previous = 0;
        foreach (var value in values)
        {
            U16(value - previous);
            previous = value;
        }

        return this;
    }

    /// <summary>
    /// Writes searchRange, entrySelector and rangeShift, which older programs use for binary searches.
    /// </summary>
    public FontData SearchHelp(int count, int entrySize)
    {
        var power = (int)Math.Log2(count);
        var range = entrySize << power;
        return U16(range).U16(power).U16(entrySize * count - range);
    }

    /// <summary>Tables and glyphs must be aligned to four bytes.</summary>
    public FontData Pad() => Zeros(-Length & 3);

    /// <summary>The checksum of a font: the sum of all 32-bit values.</summary>
    public static uint Sum(byte[] bytes)
    {
        var sum = 0u;
        for (var i = 0; i < bytes.Length; i += 4)
        {
            sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(i)));
        }

        return sum;
    }
}
