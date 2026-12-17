// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using System.Runtime.InteropServices;
using HarfBuzzSharp;
using SkiaSharp;
using Uno.UI.Composition.Drawing;
using Windows.UI.Text;

namespace Dualsmith.Platform;

/// <summary>
/// Font rendering that matches Windows: subpixel positioning and real bold weights instead of synthesised ones.
/// </summary>
internal sealed class TextFonts : IFontProvider
{
    /// <summary>Dark theme is active, see <see cref="TextFont"/>.</summary>
    public static bool IsOnDark { get; set; }

    private readonly Dictionary<(string? Family, int Weight, bool Italic), TextFace?> _installed = [];
    private readonly object _lock = new();

    public IFontFile LoadFontFile(Stream stream) => new FontFile(SKData.Create(stream));

    public IFont? CreateFont(
        byte[] data, string? familyNameHint, FontWeight weight, FontStretch stretch, FontStyle style, float fontSize) =>
        new FontFile(SKData.CreateCopy(data)).CreateFont(familyNameHint, weight, stretch, style, fontSize);

    public IFont? MatchFamily(
        string familyName, FontWeight weight, FontStretch stretch, FontStyle style, float fontSize) =>
        Installed(familyName, weight, style)?.OfSize(fontSize);

    public ValueTask<IFont?> MatchFamilyAsync(
        string familyName, FontWeight weight, FontStretch stretch, FontStyle style, float fontSize) =>
        new(MatchFamily(familyName, weight, stretch, style, fontSize));

    /// <summary>Fallback for characters missing in the app fonts.</summary>
    public ValueTask<IFont?> MatchCharacterAsync(
        int codepoint, FontWeight weight, FontStretch stretch, FontStyle style, float fontSize)
    {
        using var found = SKFontManager.Default.MatchCharacter(codepoint);
        return new(found == null ? null : MatchFamily(found.FamilyName, weight, stretch, style, fontSize));
    }

    public IFont GetDefaultFont(FontWeight weight, FontStretch stretch, FontStyle style, float fontSize) =>
        Installed(null, weight, style)!.OfSize(fontSize);

    private TextFace? Installed(string? family, FontWeight weight, FontStyle style)
    {
        var key = (family, (int)weight.Weight, style != FontStyle.Normal);
        lock (_lock)
        {
            if (_installed.TryGetValue(key, out var known)) return known;

            var slant = key.Item3 ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright;
            var typeface = SKTypeface.FromFamilyName(family, key.Item2, (int)SKFontStyleWidth.Normal, slant);

            return _installed[key] = typeface == null ? null : new TextFace(typeface);
        }
    }

    // A font file with one or more weights of a family.
    private sealed class FontFile : IFontFile
    {
        private readonly SKData _data;
        private readonly TextFace[] _faces;

        public FontFile(SKData data) => (_data, _faces) = (data, [.. Read(data)]);

        private static IEnumerable<TextFace> Read(SKData data)
        {
            for (var i = 0; SKTypeface.FromData(data, i) is { } face; i++)
            {
                yield return new TextFace(face);
            }
        }

        /// <summary>Picks the closest available weight.</summary>
        public IFont? CreateFont(
            string? familyNameHint, FontWeight weight, FontStretch stretch, FontStyle style, float fontSize) => _faces
            .OrderBy(f => familyNameHint == null || f.Family == familyNameHint ? 0 : 1)
            .ThenBy(f => Math.Abs(f.Weight - weight.Weight))
            .FirstOrDefault()?.OfSize(fontSize);

        public void Dispose() => _data.Dispose();
    }
}

/// <summary>A typeface at any size.</summary>
internal sealed class TextFace(SKTypeface typeface)
{
    private readonly Dictionary<float, TextFont> _sizes = [];
    private readonly Font _shaper = Shaper(typeface);

    public string Family => typeface.FamilyName;
    public int Weight => typeface.FontWeight;

    /// <summary>Scale of the shaping results.</summary>
    public float UnitsPerEm => typeface.UnitsPerEm;

    public TextFont OfSize(float size)
    {
        lock (_sizes)
        {
            return _sizes.TryGetValue(size, out var font) ? font : _sizes[size] = new TextFont(this, typeface, size);
        }
    }

    public void Shape(HarfBuzzSharp.Buffer text, params Feature[] features) => _shaper.Shape(text, features);

    private static Font Shaper(SKTypeface typeface)
    {
        var face = new Face((_, tag) => Table(typeface, tag)) { UnitsPerEm = typeface.UnitsPerEm };
        var font = new Font(face);
        font.SetScale(typeface.UnitsPerEm, typeface.UnitsPerEm);
        font.SetFunctionsOpenType();

        return font;
    }

    private static Blob? Table(SKTypeface typeface, uint tag)
    {
        if (!typeface.TryGetTableData(tag, out var data)) return null;

        var held = GCHandle.Alloc(data, GCHandleType.Pinned);
        return new Blob(held.AddrOfPinnedObject(), data.Length, MemoryMode.ReadOnly, held.Free);
    }
}

/// <summary>A typeface at a specific size.</summary>
internal sealed class TextFont : IFont
{
    // In pixels. Light text on a dark background looks thinner than on Windows, which compensates for this when
    // blending.
    private const float Bolder = 0.24f;

    private readonly TextFace _face;
    private readonly SKFont _font;
    private readonly SKFontMetrics _metrics;
    private readonly GlyphRunCache _known = new();
    private readonly Dictionary<(ushort Glyph, bool IsBolder), IGeometry?> _letters = [];

    public TextFont(TextFace face, SKTypeface typeface, float size)
    {
        _face = face;
        _font = new SKFont(typeface, size) { Hinting = SKFontHinting.None, Subpixel = true, LinearMetrics = true };
        _metrics = _font.Metrics;
    }

    public float Ascent => _metrics.Ascent;
    public float Descent => _metrics.Descent;
    public float CapHeight => _metrics.CapHeight;
    public float? UnderlinePosition => _metrics.UnderlinePosition;
    public float? UnderlineThickness => _metrics.UnderlineThickness;
    public float? StrikeoutPosition => _metrics.StrikeoutPosition;
    public float? StrikeoutThickness => _metrics.StrikeoutThickness;
    public string FamilyName => _face.Family;

    public ushort GetGlyphIndex(int codepoint) => _font.GetGlyph(codepoint);
    public bool ContainsGlyph(int codepoint) => _font.ContainsGlyph(codepoint);
    public float GetGlyphAdvance(ushort glyph) => _font.MeasureText([glyph]);

    public GlyphRun Shape(ReadOnlySpan<char> text, TextDirection direction, bool enableLigatures = true)
    {
        if (_known.TryGet(text, direction, enableLigatures, out var run)) return run;

        using var buffer = new HarfBuzzSharp.Buffer();
        buffer.AddUtf16(text);
        buffer.GuessSegmentProperties();
        buffer.Direction = direction == TextDirection.RightToLeft ? Direction.RightToLeft : Direction.LeftToRight;
        _face.Shape(buffer, new Feature(Tag.Parse("liga"), enableLigatures ? 1u : 0u));

        run = Read(buffer);
        _known.Add(text, direction, enableLigatures, in run);
        return run;
    }

    private GlyphRun Read(HarfBuzzSharp.Buffer buffer)
    {
        var letters = buffer.GlyphInfos;
        var places = buffer.GlyphPositions;
        var size = _font.Size / _face.UnitsPerEm;

        return new GlyphRun(
            [.. letters.Select(l => (ushort)l.Codepoint)],
            [.. places.Select(p => new Vector2(p.XOffset * size, p.YOffset * size))],
            [.. places.Select(p => p.XAdvance * size)],
            [.. letters.Select(l => (int)l.Cluster)]);
    }

    public void BuildGlyphRun(
        IGeometryFactory geometry, ReadOnlySpan<ushort> glyphs, ReadOnlySpan<Vector2> positions, float baselineY,
        IList<GlyphRunElement> elements)
    {
        // Align the baseline to whole pixels, otherwise the bottom edges are blurred.
        var line = MathF.Round(baselineY);
        for (var i = 0; i < glyphs.Length; i++)
        {
            if (Letter(geometry, glyphs[i]) is { } letter)
            {
                elements.Add(new GlyphOutlineRef(letter, positions[i] with { Y = positions[i].Y + line }));
            }
        }
    }

    private IGeometry? Letter(IGeometryFactory factory, ushort glyph)
    {
        var key = (glyph, TextFonts.IsOnDark);
        if (_letters.TryGetValue(key, out var known)) return known;

        using var path = _font.GetGlyphPath(glyph);
        if (path is not { IsEmpty: false }) return _letters[key] = null;

        using var bolder = TextFonts.IsOnDark ? Embolden(path) : null;
        return _letters[key] = Copy(bolder ?? path, factory.CreatePathBuilder());
    }

    private static SKPath Embolden(SKPath path)
    {
        using var pen = new SKPaint
        {
            Style = SKPaintStyle.StrokeAndFill,
            StrokeWidth = Bolder,
            StrokeJoin = SKStrokeJoin.Miter
        };
        using var wide = pen.GetFillPath(path);
        return wide.Simplify();
    }

    // Copies the fill rule too, otherwise the holes of some letters would be filled.
    private static IGeometry Copy(SKPath path, IPathBuilder to)
    {
        to.FillRule = path.FillType == SKPathFillType.EvenOdd ? GeometryFillRule.EvenOdd : GeometryFillRule.NonZero;
        using var parts = path.CreateRawIterator();
        var p = new SKPoint[4];
        for (var part = parts.Next(p); part != SKPathVerb.Done; part = parts.Next(p))
        {
            switch (part)
            {
                case SKPathVerb.Move: to.MoveTo(At(0)); break;
                case SKPathVerb.Line: to.LineTo(At(1)); break;
                case SKPathVerb.Quad: to.QuadraticTo(At(1), At(2)); break;
                case SKPathVerb.Cubic: to.CubicTo(At(1), At(2), At(3)); break;
                case SKPathVerb.Close: to.Close(); break;
            }
        }

        return to.Build();

        Vector2 At(int i) => new(p[i].X, p[i].Y);
    }
}
