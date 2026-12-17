// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Windows.UI;

namespace Dualsmith.Platform;

/// <summary>The accent colour set by <see cref="DesktopLook.ApplyAccent"/>.</summary>
internal sealed class AccentColor
{
    /// <summary>Never raised, as the colour is only read at startup.</summary>
    public event Action? Changed { add { } remove { } }

    /// <summary>Accent shade for this theme.</summary>
    public Color For(bool isDark) =>
        (Color)Application.Current.Resources[isDark ? "SystemAccentColorLight2" : "SystemAccentColorDark1"];
}
