// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Platform;

/// <summary>
/// Reads report ids and lengths from the HID report descriptor. Windows provides them through its API.
/// </summary>
internal sealed class HidReports
{
    private enum Kind { Input, Output, Feature }

    // Item tags of the report descriptor, without the two size bits.
    private const int
        UsagePageItem = 0x04,
        UsageItem = 0x08,
        SizeItem = 0x74,
        IdItem = 0x84,
        CountItem = 0x94,
        PushItem = 0xA4,
        PopItem = 0xB4,
        InputItem = 0x80,
        OutputItem = 0x90,
        FeatureItem = 0xB0,
        LongItem = 0xFE;

    private readonly Dictionary<(Kind, byte Id), int> _bits = [];

    public ushort UsagePage { get; }
    public ushort Usage { get; }

    public HidReports(ReadOnlySpan<byte> description)
    {
        int size = 0, count = 0, page = 0;
        byte id = 0;
        var kept = new Stack<(int, int, int, byte)>();

        for (var at = 0; at < description.Length;)
        {
            var first = description[at];
            if (first == LongItem)
            {
                // Long item: unused, but its length is needed to skip it.
                at += 3 + (at + 1 < description.Length ? description[at + 1] : 0);
                continue;
            }

            var length = (first & 3) == 3 ? 4 : first & 3;
            if (at + 1 + length > description.Length) break;

            var value = 0;
            for (var i = 0; i < length; i++)
            {
                value |= description[at + 1 + i] << 8 * i;
            }

            at += 1 + length;

            switch (first & 0xFC)
            {
                case UsagePageItem: page = value; break;
                case UsageItem when Usage == 0: (UsagePage, Usage) = ((ushort)page, (ushort)value); break;
                case SizeItem: size = value; break;
                case CountItem: count = value; break;
                case IdItem: id = (byte)value; break;
                case PushItem: kept.Push((size, count, page, id)); break;
                case PopItem when kept.Count > 0: (size, count, page, id) = kept.Pop(); break;
                case InputItem: Add(Kind.Input); break;
                case OutputItem: Add(Kind.Output); break;
                case FeatureItem: Add(Kind.Feature); break;
            }

            void Add(Kind kind) => _bits[(kind, id)] = _bits.GetValueOrDefault((kind, id)) + size * count;
        }
    }

    // The size in bytes including the report id, 0 = no such report.
    private static int Bytes(int bits) => bits == 0 ? 0 : (bits + 7) / 8 + 1;

    private int Longest(Kind kind) => _bits.Where(r => r.Key.Item1 == kind).Select(r => Bytes(r.Value))
        .DefaultIfEmpty().Max();

    public int LongestInput => Longest(Kind.Input);
    public int LongestOutput => Longest(Kind.Output);
    public int LongestFeature => Longest(Kind.Feature);

    public int FeatureLength(byte id) => Bytes(_bits.GetValueOrDefault((Kind.Feature, id)));
}
