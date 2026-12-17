// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices.WindowsRuntime;
using Dualsmith.Core.Remote;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Dualsmith.Controls;

/// <summary>
/// QR code on a white background, also in the dark theme, because not all scanners support inverted codes.
/// </summary>
public sealed partial class QrPicture : UserControl
{
    private readonly Image _picture = new()
    {
        Stretch = Stretch.Fill,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };

    public string Text
    {
        get;
        set
        {
            field = value;
            Draw();
        }
    } = "";

    /// <summary>Screen reader text.</summary>
    public string SpokenName
    {
        get => AutomationProperties.GetName(_picture);
        set => AutomationProperties.SetName(_picture, value);
    }

    public QrPicture()
    {
        IsTabStop = false;
        VerticalAlignment = VerticalAlignment.Top;
        Content = new Border
        {
            Background = new SolidColorBrush(Colors.White),
            CornerRadius = new CornerRadius(8),
            Child = _picture
        };
        Loaded += (_, _) => Draw();
    }

    // Modules are aligned to whole pixels, so the code is sharp at any scale.
    private void Draw()
    {
        _picture.Source = null;
        if (Text == "" || XamlRoot == null) return;

        const int edge = 4;
        var squares = PairingQr.Draw(Text);
        var scale = XamlRoot.RasterizationScale;
        var n = squares.GetLength(0) + 2 * edge;
        var one = Math.Max(1, (int)(Width * scale / n));
        var size = n * one;
        var pixels = new byte[size * size * 4];

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var row = y / one - edge;
                var column = x / one - edge;
                var black = row >= 0
                    && column >= 0
                    && row < n - 2 * edge
                    && column < n - 2 * edge
                    && squares[row, column];
                pixels.AsSpan((y * size + x) * 4, 4).Fill(black ? (byte)0 : (byte)255);
                pixels[(y * size + x) * 4 + 3] = 255;
            }
        }

        var picture = new WriteableBitmap(size, size);
        pixels.CopyTo(picture.PixelBuffer);
        _picture.Source = picture;
        _picture.Width = _picture.Height = size / scale;
    }
}
