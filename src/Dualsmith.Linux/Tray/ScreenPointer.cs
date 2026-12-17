// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.UI.Xaml.Input;

namespace Dualsmith.Tray;

internal static class ScreenPointer
{
    /// <summary>Relative to the window, which is enough because only the card moves.</summary>
    public static double X(PointerRoutedEventArgs e) => e.GetCurrentPoint(null).Position.X;
}
