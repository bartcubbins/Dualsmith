// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Windows.UI;
using Windows.UI.ViewManagement;

namespace Dualsmith.Platform;

/// <summary>The Windows accent colour.</summary>
internal sealed class AccentColor
{
    private readonly UISettings _colors = new();

    /// <summary>Raised on a background thread.</summary>
    public event Action? Changed;

    public AccentColor() => _colors.ColorValuesChanged += (_, _) => Changed?.Invoke();

    /// <summary>Accent shade used by WinUI for this theme.</summary>
    public Color For(bool isDark) =>
        _colors.GetColorValue(isDark ? UIColorType.AccentLight2 : UIColorType.AccentDark1);
}
