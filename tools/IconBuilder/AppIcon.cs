// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

/// <summary>A shape of the icon with a vertical gradient.</summary>
sealed record Layer(string Name, GraphicsPath Path, Color Top, Color Low);

/// <summary>
/// The app icon: a dark controller with a blue light around the touchpad. All formats (bitmaps, SVG and PSD) are
/// created from the same layers. The controller is drawn on a grid 16 units wide and has the proportions of the real
/// one, 160 x 106 mm.
/// </summary>
static class AppIcon
{
    private const float Width = 16, Height = 9.8f * Tall;
    // Corrects the perspective of the traced model.
    private const float Tall = 1.085f;
    public const float Canvas = 256;

    private static readonly Color LightColor = Color.FromArgb(70, 150, 255);
    private static readonly Color TouchpadColor = Color.FromArgb(82, 86, 95);

    /// <summary>The complete icon at 256 x 256, back to front.</summary>
    /// <param name="small">For 32 pixels and below: fewer and larger details.</param>
    public static List<Layer> Tile(bool small)
    {
        PointF[] corners = [new(0, 0), new(Canvas, 0), new(Canvas, Canvas), new(0, Canvas)];
        var background = new Layer(
            "Background",
            Rounded(corners, [57, 57, 57, 57]),
            Color.FromArgb(250, 251, 253),
            Color.FromArgb(222, 226, 233));
        var middle = new PointF(Canvas / 2, 131);

        return [background, .. Controller(small ? 230 : 206, middle, small, Color.FromArgb(243, 245, 249))];
    }

    /// <param name="marks">Colour of the buttons.</param>
    public static List<Layer> Controller(float width, PointF middle, bool small, Color marks)
    {
        var layers = new List<Layer>
        {
            new("Body", Body(), Color.FromArgb(66, 69, 77), Color.FromArgb(32, 34, 39)),
            new("D-pad", DPad(small), marks, marks),
            new("Buttons", Buttons(small), marks, marks),
        };
        if (!small)
        {
            layers.Add(new("Sticks", Sticks(), marks, marks));
        }

        layers.Add(new("Light", Touchpad(small ? 0.75f : 0.4f), LightColor, LightColor));
        layers.Add(new("Touchpad", Touchpad(0), TouchpadColor, TouchpadColor));

        foreach (var layer in layers)
        {
            Place(layer.Path, width, middle);
        }

        return layers;
    }

    /// <summary>Monochrome version with cut-out details, for icons coloured by Android.</summary>
    public static GraphicsPath Silhouette(float width, PointF middle)
    {
        var path = Body();
        foreach (var hole in new[] { DPad(true), Buttons(true), Touchpad(0.2f) })
        {
            path.AddPath(hole, false);
        }

        Place(path, width, middle);
        return path;
    }

    /// <summary>Converts from the grid to picture coordinates.</summary>
    public static void Place(GraphicsPath path, float width, PointF middle)
    {
        using var move = new Matrix();
        move.Translate(middle.X, middle.Y);
        move.Scale(width / Width, width / Width);
        move.Translate(-Width / 2, -Height / 2);
        path.Transform(move);
    }

    /// <summary>Renders layers based on 256 x 256 at any size.</summary>
    public static Bitmap Picture(IEnumerable<Layer> layers, int size)
    {
        var picture = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(picture);
        g.ScaleTransform(size / Canvas, size / Canvas);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        foreach (var layer in layers)
        {
            var box = layer.Path.GetBounds();
            // The gradient repeats at its edges.
            box.Inflate(1, 1);
            using Brush brush = layer.Top == layer.Low
                ? new SolidBrush(layer.Top)
                : new LinearGradientBrush(box, layer.Top, layer.Low, 90f);
            g.FillPath(brush, layer.Path);
        }

        return picture;
    }

    /// <summary>Renders a small icon with supersampling.</summary>
    public static Bitmap Sharp(int size)
    {
        using var big = Picture(Tile(size <= 32), size * Pictures.Over);
        return Pictures.Shrink(big, size);
    }

    public static GraphicsPath Body()
    {
        // The left half, which is mirrored.
        PointF[] half =
        [
            new(8, 0.4f), new(6.8f, 0.4f), new(5.4f, 0.45f), new(4.5f, 0.55f), // edge above the touchpad
            new(4.1f, 0.1f), new(3.4f, 0), new(2.9f, 0),                       // trigger
            new(1.9f, 0), new(1.4f, 0.5f), new(1.15f, 1.2f), new(0.5f, 2.9f), new(0, 4.3f), new(0, 6), // side
            new(0, 8), new(0.5f, 9.8f), new(1.75f, 9.8f), new(2.9f, 9.8f), new(3.1f, 8.9f), new(3.6f, 8.2f), // grip
            new(4, 7.6f), new(4.6f, 7.5f), new(5.2f, 7.5f),                    // towards the centre
        ];
        var left = half.Select(p => new PointF(p.X, p.Y * Tall)).ToArray();
        var right = left.Reverse().Select(p => new PointF(Width - p.X, p.Y)).ToArray();

        var path = new GraphicsPath(FillMode.Alternate);
        path.AddBeziers(left);
        path.AddBeziers(right);
        path.CloseFigure();

        return path;
    }

    private static GraphicsPath DPad(bool small)
    {
        // Half of its length, half of the arm width, and its centre.
        var (r, t, x, y) = small ? (1.35f, 0.5f, 2.35f, 4.2f * Tall) : (1.05f, 0.36f, 2.55f, 3.6f * Tall);
        var path = new GraphicsPath(FillMode.Alternate);
        path.AddPolygon(
        [
            new PointF(x - t, y - r), new(x + t, y - r), new(x + t, y - t), // top
            new(x + r, y - t), new(x + r, y + t), new(x + t, y + t),        // right
            new(x + t, y + r), new(x - t, y + r), new(x - t, y + t),        // bottom
            new(x - r, y + t), new(x - r, y - t), new(x - t, y - t),        // left
        ]);

        return path;
    }

    private static GraphicsPath Buttons(bool small)
    {
        var (radius, away, x, y) = small
            ? (0.55f, 1.15f, Width - 2.35f, 4.2f * Tall)
            : (0.4f, 0.95f, Width - 2.55f, 3.6f * Tall);
        var path = new GraphicsPath(FillMode.Alternate);

        foreach (var (dx, dy) in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) })
        {
            AddCircle(path, x + dx * away, y + dy * away, radius);
        }

        return path;
    }

    private static GraphicsPath Sticks()
    {
        var path = new GraphicsPath(FillMode.Alternate);
        foreach (var x in new[] { 5.35f, Width - 5.35f })
        {
            AddCircle(path, x, 6.15f * Tall, 1.05f);
            // Cuts out the centre.
            AddCircle(path, x, 6.15f * Tall, 0.7f);
        }

        return path;
    }

    private static void AddCircle(GraphicsPath path, float x, float y, float radius) =>
        path.AddEllipse(x - radius, y - radius, 2 * radius, 2 * radius);

    // Wider: extends the shape to the sides and down. The light is an enlarged touchpad behind the touchpad.
    private static GraphicsPath Touchpad(float wider)
    {
        const float top = 0.95f * Tall, bottom = 4.15f * Tall;
        PointF[] corners =
        [
            new(4.75f - wider, top), new(11.25f + wider, top),
            new(10.75f + wider, bottom + wider), new(5.25f - wider, bottom + wider),
        ];
        return Rounded(corners, [0.12f, 0.12f, 0.8f + wider, 0.8f + wider]);
    }

    private static GraphicsPath Rounded(PointF[] corners, float[] radius)
    {
        // Bezier approximation of a quarter circle.
        const float round = 0.4477f;

        var path = new GraphicsPath(FillMode.Alternate);
        for (var i = 0; i < corners.Length; i++)
        {
            var before = corners[(i + corners.Length - 1) % corners.Length];
            var corner = corners[i];
            var after = corners[(i + 1) % corners.Length];

            PointF Toward(PointF to, float part)
            {
                var dx = to.X - corner.X;
                var dy = to.Y - corner.Y;
                var k = radius[i] * part / MathF.Sqrt(dx * dx + dy * dy);

                return new(corner.X + dx * k, corner.Y + dy * k);
            }

            path.AddBezier(Toward(before, 1), Toward(before, round), Toward(after, round), Toward(after, 1));
        }

        path.CloseFigure();
        return path;
    }
}
