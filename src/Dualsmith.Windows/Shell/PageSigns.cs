// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Dualsmith.Core;
using Dualsmith.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace Dualsmith.Shell;

/// <summary>Draws the page icons in the configured style.</summary>
internal sealed class PageSigns
{
    private readonly FrameworkElement _root;
    private readonly Dictionary<string, string> _files = [];
    private readonly AccentColor _accent = new();

    /// <param name="root">Provides theme and DPI scale.</param>
    /// <param name="accentChanged">Raised on a background thread when the accent colour has changed.</param>
    public PageSigns(FrameworkElement root, Action accentChanged)
    {
        _root = root;
        _accent.Changed += accentChanged;
    }

    /// <summary>The image loads asynchronously.</summary>
    public SvgImageSource Draw(string page, bool isChosen, double size)
    {
        var isDark = _root.ActualTheme == ElementTheme.Dark;
        // Same shade as the selection indicator.
        var accent = _accent.For(isDark);
        var color = $"#{accent.R:x2}{accent.G:x2}{accent.B:x2}";
        var svg = NavSigns.Draw(AppServices.Settings.Settings.NavLook, page, isChosen, isDark, color, Read);
        // WinUI does not antialias SVG images, so render at twice the size and scale down.
        var pixels = 2 * size * _root.XamlRoot!.RasterizationScale;
        var picture = new SvgImageSource { RasterizePixelWidth = pixels, RasterizePixelHeight = pixels };

        Fill(picture, svg);
        return picture;
    }

    private static async void Fill(SvgImageSource picture, string svg)
    {
        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(Encoding.UTF8.GetBytes(svg).AsBuffer());
        stream.Seek(0);
        await picture.SetSourceAsync(stream);
    }

    private string Read(string file)
    {
        if (!_files.TryGetValue(file, out var text))
        {
            text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", "Nav", file));
            _files[file] = text;
        }

        return text;
    }
}
