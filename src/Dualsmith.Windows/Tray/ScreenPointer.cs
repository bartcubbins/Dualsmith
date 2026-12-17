// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.Win32;

namespace Dualsmith.Tray;

internal static class ScreenPointer
{
    /// <summary>Horizontal pointer position on the screen, in pixels.</summary>
    public static double X(PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Mouse && PInvoke.GetCursorPos(out var cursor))
        {
            return cursor.X;
        }

        return PInvoke.GetPointerInfo(e.Pointer.PointerId, out var pointer)
            ? pointer.ptPixelLocation.X
            : ((UIElement)e.OriginalSource).XamlRoot.CoordinateConverter
                .ConvertLocalToScreen(e.GetCurrentPoint(null).Position).X;
    }
}
