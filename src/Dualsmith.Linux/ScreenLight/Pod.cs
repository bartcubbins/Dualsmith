// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Dualsmith.ScreenLight;

/// <summary>
/// Builds SPA POD objects, the format PipeWire uses to negotiate media formats. The official implementation only
/// consists of C headers. Each value has a size, a type and data padded to 8 bytes.
/// </summary>
/// <param name="kind">Object type, such as a video format.</param>
/// <param name="id">Parameter id, such as a list of supported formats.</param>
internal sealed class Pod(uint kind, uint id)
{
    public const uint Id = 3, Int = 4, Rectangle = 10, Fraction = 11;
    private const uint Object = 15, Choice = 19;
    private const int HeaderSize = 8, ObjectStart = 16, ChoiceStart = 16;

    /// <summary>Kinds of property choices. The first value is always the preferred one.</summary>
    public enum ChoiceKind : uint
    {
        Range = 1, // followed by minimum and maximum
        Any = 3,
        Flags = 4
    }

    private readonly List<uint> _body = [kind, id];

    /// <summary>Property with a single value. Rectangles and fractions consist of two numbers.</summary>
    public Pod With(uint key, uint type, params ReadOnlySpan<uint> value)
    {
        _body.AddRange([key, 0, (uint)value.Length * sizeof(uint), type]);
        return Add(value);
    }

    /// <summary>Property with alternatives.</summary>
    /// <param name="values">All values in sequence.</param>
    public Pod With(uint key, uint type, ChoiceKind choice, params ReadOnlySpan<uint> values)
    {
        var size = type is Rectangle or Fraction ? 2u : 1u;
        _body.AddRange(
            [
                key,
                0,
                (uint)(ChoiceStart + values.Length * sizeof(uint)),
                Choice,
                (uint)choice,
                0,
                size * sizeof(uint),
                type
            ]);
        return Add(values);
    }

    private Pod Add(ReadOnlySpan<uint> numbers)
    {
        _body.AddRange(numbers);
        if (numbers.Length % 2 != 0)
        {
            _body.Add(0);
        }

        return this;
    }

    public byte[] ToBytes()
    {
        uint[] all = [(uint)_body.Count * sizeof(uint), Object, .. _body];
        return MemoryMarshal.AsBytes<uint>(all).ToArray();
    }

    /// <summary>Value of a negotiated property, empty if missing.</summary>
    /// <param name="pod">The complete object.</param>
    public static uint[] Find(ReadOnlySpan<byte> pod, uint key)
    {
        for (var at = ObjectStart; at + 2 * HeaderSize <= pod.Length;)
        {
            var name = Number(pod, at);
            var size = (int)Number(pod, at + HeaderSize);
            var value = pod.Slice(at + 2 * HeaderSize, size);

            if (name == key)
            {
                // A negotiated value may still be wrapped in a choice. Its first value applies, the others are
                // leftovers.
                if (Number(pod, at + HeaderSize + sizeof(uint)) == Choice)
                {
                    value = value.Slice(ChoiceStart, (int)Number(value, ChoiceStart - HeaderSize));
                }

                return MemoryMarshal.Cast<byte, uint>(value).ToArray();
            }

            at += 2 * HeaderSize + (size + HeaderSize - 1) / HeaderSize * HeaderSize;
        }

        return [];
    }

    public static int GetSize(ReadOnlySpan<byte> header) => HeaderSize + (int)Number(header, 0);

    private static uint Number(ReadOnlySpan<byte> pod, int at) => BinaryPrimitives.ReadUInt32LittleEndian(pod[at..]);
}
