// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Settings;

[Flags]
public enum KeyModifiers { None = 0, Ctrl = 1, Shift = 2, Alt = 4, Win = 8 }

/// <summary>A key or mouse button with modifiers.</summary>
/// <param name="Code">
/// Windows virtual key code, which includes the mouse buttons (1, 2, 4, 5 and 6). The wheel uses custom codes. 0 =
/// none.
/// </param>
public readonly record struct KeyStroke(int Code, KeyModifiers Modifiers = KeyModifiers.None)
{
    public const int WheelUp = 0x100, WheelDown = 0x101;
}

/// <summary>Actions available as shortcuts with PS.</summary>
public enum PadAction
{
    None, VolumeUp, VolumeDown, Mute, PlayPause, NextTrack, PreviousTrack, Screenshot, ShowBattery, NextProfile,
    LightOnOff, Brighter, Darker, TouchpadMouse, Emulation, GameBar, TaskView, ScreenKeyboard, TurnOff, Key,
}

public sealed class Shortcut
{
    public SourceButton Button { get; set; }
    public PadAction Action { get; set; }
    /// <summary>For <see cref="PadAction.Key"/>.</summary>
    public KeyStroke Key { get; set; }
}

public sealed class ShortcutSettings
{
    public bool Enabled { get; set; }
    public List<Shortcut> Items { get; set; } = Standard();

    /// <summary>Buttons that can be combined with PS.</summary>
    public static List<Shortcut> Standard() =>
    [
        new() { Button = SourceButton.DPadUp, Action = PadAction.VolumeUp },
        new() { Button = SourceButton.DPadDown, Action = PadAction.VolumeDown },
        new() { Button = SourceButton.DPadLeft, Action = PadAction.PreviousTrack },
        new() { Button = SourceButton.DPadRight, Action = PadAction.NextTrack },
        new() { Button = SourceButton.Cross, Action = PadAction.PlayPause },
        new() { Button = SourceButton.Circle, Action = PadAction.LightOnOff },
        new() { Button = SourceButton.Square, Action = PadAction.ShowBattery },
        new() { Button = SourceButton.Triangle, Action = PadAction.NextProfile },
        new() { Button = SourceButton.L1, Action = PadAction.Darker },
        new() { Button = SourceButton.R1, Action = PadAction.Brighter },
        new() { Button = SourceButton.L3 },
        new() { Button = SourceButton.R3 },
        new() { Button = SourceButton.Create, Action = PadAction.Screenshot },
        new() { Button = SourceButton.Options, Action = PadAction.TaskView },
        new() { Button = SourceButton.TouchpadClick, Action = PadAction.TouchpadMouse },
    ];

    /// <summary>Makes sure that there is exactly one entry per button.</summary>
    public void Normalize()
    {
        var known = Items;
        Items = [.. Standard().Select(s => known.FirstOrDefault(k => k.Button == s.Button)
            ?? new Shortcut { Button = s.Button })];
    }
}
