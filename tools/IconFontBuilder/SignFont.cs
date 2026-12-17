// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Text;

/// <summary>
/// Builds a TrueType icon font. Each method writes one table, field by field in the order of the specification:
/// https://learn.microsoft.com/typography/opentype/spec/
/// </summary>
/// <param name="signs">Sorted by their codes.</param>
sealed class SignFont(string family, Sign[] signs)
{
    /// <summary>Units per em.</summary>
    public const int Em = 2048;

    // Version 1.0 as a 16.16 fixed-point number.
    private const int One = 0x10000;

    // The platform, encoding and language ids of the name and cmap tables.
    private const int Windows = 3, Unicode = 1, English = 0x409;

    // Bits 32 and up of the Unicode ranges: arrows, geometric shapes, symbols, dingbats, private use.
    private const int Blocks = 1 << 5 | 1 << 13 | 1 << 14 | 1 << 15 | 1 << 28;

    // Glyph 0 is reserved for missing characters and stays empty.
    private int GlyphCount => signs.Length + 1;

    public byte[] ToBytes()
    {
        var (glyf, loca, hmtx) = Glyphs();
        (string Tag, FontData Data)[] tables =
        [
            ("OS/2", Os2()), ("cmap", Cmap()), ("glyf", glyf), ("head", CreateHead()), ("hhea", Hhea()), ("hmtx", hmtx),
            ("loca", loca), ("maxp", Maxp()), ("name", Names()), ("post", CreatePost()),
        ];

        var font = new FontData().U32(One).U16(tables.Length).SearchHelp(tables.Length, 16);
        var offset = 12 + 16 * tables.Length;
        var headAt = 0;

        foreach (var (tag, data) in tables)
        {
            // Without the padding.
            var length = data.Length;
            data.Pad();

            if (tag == "head")
            {
                headAt = offset;
            }

            font.Bytes(Encoding.ASCII.GetBytes(tag)).U32((int)FontData.Sum(data.ToArray())).U32(offset).U32(length);
            offset += data.Length;
        }

        foreach (var (_, data) in tables)
        {
            font.Bytes(data.ToArray());
        }

        // The checksum of the whole font must have this value, which is achieved with a field in "head".
        var bytes = font.ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(
            bytes.AsSpan(headAt + 8), unchecked(0xB1B0AFBA - FontData.Sum(bytes)));
        return bytes;
    }

    // The glyph outlines, their offsets and the horizontal metrics.
    private (FontData Glyf, FontData Loca, FontData Hmtx) Glyphs()
    {
        var glyf = new FontData();
        var loca = new FontData().U32(0).U32(0);
        var hmtx = new FontData().U16(Em).U16(0);

        foreach (var sign in signs)
        {
            var points = sign.Contours.SelectMany(c => c).ToArray();
            var left = (int)points.Min(p => p.X);

            glyf.U16(sign.Contours.Count);
            glyf.U16(left).U16((int)points.Min(p => p.Y));
            glyf.U16((int)points.Max(p => p.X)).U16((int)points.Max(p => p.Y));

            var end = -1;
            foreach (var contour in sign.Contours)
            {
                glyf.U16(end += contour.Length);
            }

            // No instructions.
            glyf.U16(0);
            foreach (var _ in points)
            {
                // On-curve point with 16-bit deltas.
                glyf.U8(1);
            }

            glyf.Steps(points.Select(p => (int)p.X)).Steps(points.Select(p => (int)p.Y)).Pad();
            loca.U32(glyf.Length);
            hmtx.U16(sign.Width).U16(left);
        }

        return (glyf, loca, hmtx);
    }

    // Maps characters to glyphs, with one segment per character. The format requires a final empty segment.
    private FontData Cmap()
    {
        const int format = 4;
        var segments = signs.Length + 1;
        var map = new FontData()
            .U16(0).U16(1)                             // version, number of tables
            .U16(Windows).U16(Unicode).U32(12)
            .U16(format).U16(16 + 8 * segments).U16(0) // length, language
            .U16(2 * segments).SearchHelp(segments, 2);

        foreach (var sign in signs)
        {
            // endCode
            map.U16(sign.Code);
        }

        map.U16(0xFFFF).U16(0);
        foreach (var sign in signs)
        {
            // startCode
            map.U16(sign.Code);
        }

        map.U16(0xFFFF);
        for (var i = 0; i < signs.Length; i++)
        {
            // idDelta
            map.U16(i + 1 - signs[i].Code);
        }

        // idRangeOffset
        return map.U16(1).Zeros(2 * segments);
    }

    private FontData Names()
    {
        (int Id, string Text)[] names =
        [
            (1, family), (2, "Regular"), (3, family + " 1.0"), (4, family), (5, "Version 1.0"),
            (6, family.Replace(" ", "")),
        ];

        var data = new FontData().U16(0).U16(names.Length).U16(6 + 12 * names.Length);
        var offset = 0;

        foreach (var (id, text) in names)
        {
            var length = text.Length * 2;
            data.U16(Windows).U16(Unicode).U16(English).U16(id).U16(length).U16(offset);
            offset += length;
        }

        foreach (var (_, text) in names)
        {
            data.Bytes(Encoding.BigEndianUnicode.GetBytes(text));
        }

        return data;
    }

    private static FontData CreateHead() => new FontData()
        .U32(One).U32(One)             // version, font revision
        .U32(0)                        // checksum adjustment, written at the end
        .U32(0x5F0F3CF5)               // magic number
        .U16(0b11)                     // baseline at y = 0, left side bearing at x = 0
        .U16(Em)
        .Zeros(16)                     // created and modified, fixed for reproducible builds
        .U16(0).U16(0).U16(Em).U16(Em) // bounding box
        .U16(0).U16(8)                 // regular, minimum size of 8 pixels
        .U16(2).U16(1).U16(0);         // direction hint, 32-bit "loca", glyph data format

    private FontData Hhea() => new FontData()
        .U32(One)
        .U16(Em).U16(0).U16(0)         // ascender, descender, line gap
        .U16(Em).U16(0).U16(0).U16(Em) // maximum advance width, minimum side bearings, maximum extent
        .U16(1).U16(0).U16(0)          // upright caret
        .Zeros(8)
        .U16(0).U16(GlyphCount);       // metric format, number of widths

    private FontData Maxp() => new FontData()
        .U32(One).U16(GlyphCount)
        .U16(signs.Max(s => s.Contours.Sum(c => c.Length))).U16(signs.Max(s => s.Contours.Count))
        .U16(0).U16(0)     // no composite glyphs
        .U16(2).Zeros(16); // no instructions

    private FontData Os2() => new FontData()
        .U16(4)                                           // the version of the table
        .U16(Em).U16(400).U16(5).U16(0)                   // average width, weight, width class, embedding allowed
        .Zeros(16).U16(100).U16(100)                      // no subscript, superscript or strikeout metrics
        .U16(0).Zeros(10)                                 // no family class
        .U32(0).U32(Blocks).U32(0).U32(0)
        .Bytes("DSHI"u8.ToArray())                        // vendor id
        .U16(0x40).U16(signs[0].Code).U16(signs[^1].Code) // regular, first and last code point
        .U16(Em).U16(0).U16(0).U16(Em).U16(0)             // typographic and Windows line metrics
        .U32(1).U32(0)                                    // Latin 1 code page
        .U16(0).U16(0).U16(0).U16(32).U16(0);             // the space is the break character

    // Version 3: no glyph names. All glyphs have the same width.
    private static FontData CreatePost() => new FontData()
        .U32(3 * One).U32(0).U16(0).U16(0).U32(1).Zeros(16);
}
