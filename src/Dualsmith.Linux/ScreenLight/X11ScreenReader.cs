// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using System.Runtime.InteropServices;
using Dualsmith.Core.Effects;
using Dualsmith.Platform;

namespace Dualsmith.ScreenLight;

/// <summary>
/// Reads the monitor with the active window on X11. The GPU repeatedly halves the picture and only the smallest one is
/// read back.
/// </summary>
internal sealed unsafe partial class X11ScreenReader : IScreenReader
{
    private const string Render = "libXrender.so.1", Main = "libX11.so.6";
    private const int MaxWidth = 48;

    private readonly nint _display, _root, _format, _screen;
    private readonly List<Step> _steps = [];
    private Rectangle _monitor;

    // A picture half the size of the previous one.
    private readonly record struct Step(nint Pixmap, nint Picture, Size Size);

    /// <summary>Always true, as it follows the monitor by itself.</summary>
    public bool IsCurrent => true;

    public X11ScreenReader()
    {
        // Separate connection, so that slow replies do not block the UI.
        _display = XOpenDisplay(0);
        if (_display == 0) throw new InvalidOperationException("There is no X11 display.");

        const int rgb24 = 1, subwindowMode = 1 << 8, withWindows = 1;
        _root = XDefaultRootWindow(_display);
        _format = XRenderFindStandardFormat(_display, rgb24);
        var about = new PictureAttributes { SubwindowMode = withWindows };
        var visual = XRenderFindVisualFormat(_display, XDefaultVisual(_display, XDefaultScreen(_display)));
        _screen = XRenderCreatePicture(_display, _root, visual, subwindowMode, &about);
    }

    public void Read(SeeScreen see)
    {
        var monitor = X11.FrontMonitor(_display);
        if (monitor.Width == 0) return;

        if (monitor != _monitor)
        {
            Prepare(monitor);
        }

        var from = _screen;
        foreach (var step in _steps)
        {
            const int replace = 1;
            XRenderComposite(
                _display, replace, from, 0, step.Picture, 0, 0, 0, 0, 0, 0,
                (uint)step.Size.Width, (uint)step.Size.Height);
            from = step.Picture;
        }

        const int wholePixels = 2;
        var (pixmap, _, size) = _steps[^1];
        var image = XGetImage(
            _display, pixmap, 0, 0, (uint)size.Width, (uint)size.Height, nuint.MaxValue, wholePixels);
        if (image == null) return;

        try
        {
            if (image->BitsPerPixel != 32)
            {
                throw new NotSupportedException($"{image->BitsPerPixel} bits for a pixel");
            }

            see(
                new ReadOnlySpan<byte>(image->Data, image->BytesPerLine * size.Height), size.Width, size.Height,
                image->BytesPerLine);
        }
        finally
        {
            XDestroyImage(image);
        }
    }

    private void Prepare(Rectangle monitor)
    {
        ReleaseImage();
        _monitor = monitor;

        var from = _screen;
        var (place, size) = (monitor.Location, monitor.Size);

        do
        {
            var half = new Size(Math.Max(1, size.Width / 2), Math.Max(1, size.Height / 2));
            Shrink(from, place, size, half);

            const int depth = 24;
            var pixmap = XCreatePixmap(_display, _root, (uint)half.Width, (uint)half.Height, depth);
            var picture = XRenderCreatePicture(_display, pixmap, _format, 0, null);
            _steps.Add(new Step(pixmap, picture, half));
            (from, place, size) = (picture, default, half);
        }
        while (size.Width > MaxWidth);
    }

    // Samples between four pixels, which averages them.
    private void Shrink(nint picture, Point place, Size size, Size half)
    {
        // 16.16 fixed point.
        const double one = 65536;
        var matrix = stackalloc int[9];
        matrix[0] = (int)(size.Width * one / half.Width);
        matrix[2] = (int)(place.X * one);
        matrix[4] = (int)(size.Height * one / half.Height);
        matrix[5] = (int)(place.Y * one);
        matrix[8] = (int)one;

        XRenderSetPictureTransform(_display, picture, matrix);
        XRenderSetPictureFilter(_display, picture, "bilinear", null, 0);
    }

    private void ReleaseImage()
    {
        foreach (var step in _steps)
        {
            XRenderFreePicture(_display, step.Picture);
            XFreePixmap(_display, step.Pixmap);
        }

        _steps.Clear();
    }

    public void Dispose()
    {
        ReleaseImage();
        XRenderFreePicture(_display, _screen);
        XCloseDisplay(_display);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PictureAttributes
    {
        public int Repeat;
        public nint AlphaMap;
        public int AlphaX, AlphaY, ClipX, ClipY;
        public nint ClipMask;
        public int GraphicsExposures, SubwindowMode, PolyEdge, PolyMode;
        public nint Dither;
        public int ComponentAlpha;
    }

    // The first fields of XImage, which is allocated and freed by Xlib.
    [StructLayout(LayoutKind.Sequential)]
    private struct Image
    {
        public int Width, Height, OffsetX, Format;
        public byte* Data;
        public int ByteOrder, BitmapUnit, BitmapBitOrder, BitmapPad, Depth, BytesPerLine, BitsPerPixel;
    }

    [LibraryImport(Main)]
    private static partial nint XOpenDisplay(nint name);

    [LibraryImport(Main)]
    private static partial int XCloseDisplay(nint display);

    [LibraryImport(Main)]
    private static partial nint XDefaultRootWindow(nint display);

    [LibraryImport(Main)]
    private static partial int XDefaultScreen(nint display);

    [LibraryImport(Main)]
    private static partial nint XDefaultVisual(nint display, int screen);

    [LibraryImport(Main)]
    private static partial nint XCreatePixmap(nint display, nint drawable, uint width, uint height, uint depth);

    [LibraryImport(Main)]
    private static partial int XFreePixmap(nint display, nint pixmap);

    [LibraryImport(Main)]
    private static partial Image* XGetImage(
        nint display, nint drawable, int x, int y, uint width, uint height, nuint planes, int format);

    [LibraryImport(Main)]
    private static partial int XDestroyImage(Image* image);

    [LibraryImport(Render)]
    private static partial nint XRenderFindStandardFormat(nint display, int format);

    [LibraryImport(Render)]
    private static partial nint XRenderFindVisualFormat(nint display, nint visual);

    [LibraryImport(Render)]
    private static partial nint XRenderCreatePicture(
        nint display, nint drawable, nint format, nuint mask, PictureAttributes* attributes);

    [LibraryImport(Render)]
    private static partial void XRenderFreePicture(nint display, nint picture);

    [LibraryImport(Render)]
    private static partial void XRenderSetPictureTransform(nint display, nint picture, int* matrix);

    [LibraryImport(Render, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void XRenderSetPictureFilter(
        nint display, nint picture, string filter, int* parameters, int count);

    [LibraryImport(Render)]
    private static partial void XRenderComposite(
        nint display, int operation, nint source, nint mask, nint target, int sourceX, int sourceY, int maskX,
        int maskY, int targetX, int targetY, uint width, uint height);
}
