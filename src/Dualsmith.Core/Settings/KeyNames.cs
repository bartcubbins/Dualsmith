// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Settings;

/// <summary>Display names of keys.</summary>
public static class KeyNames
{
    // Windows virtual key codes (VK_...).
    private static readonly Dictionary<int, string> Names = new()
    {
        [1] = "keys.LeftButton",
        [2] = "keys.RightButton",
        [4] = "keys.MiddleButton",
        [5] = "keys.BackButton",
        [6] = "keys.ForwardButton",
        [KeyStroke.WheelUp] = "keys.WheelUp",
        [KeyStroke.WheelDown] = "keys.WheelDown",
        [0x08] = "Backspace",
        [0x09] = "Tab",
        [0x0D] = "Enter",
        [0x10] = "Shift",
        [0x11] = "Ctrl",
        [0x12] = "Alt",
        [0x13] = "Pause",
        [0x14] = "Caps Lock",
        [0x1B] = "Esc",
        [0x20] = "keys.Space",
        [0x21] = "Page Up",
        [0x22] = "Page Down",
        [0x23] = "End",
        [0x24] = "Home",
        [0x25] = "←",
        [0x26] = "↑",
        [0x27] = "→",
        [0x28] = "↓",
        [0x2C] = "Print Screen",
        [0x2D] = "Insert",
        [0x2E] = "Delete",
        [0x5B] = "Win",
        [0x5C] = "Win",
        [0x5D] = "keys.Menu",
        [0x6A] = "Num *",
        [0x6B] = "Num +",
        [0x6D] = "Num -",
        [0x6E] = "Num .",
        [0x6F] = "Num /",
        [0x90] = "Num Lock",
        [0x91] = "Scroll Lock",
        [0xA0] = "Shift",
        [0xA1] = "Shift",
        [0xA2] = "Ctrl",
        [0xA3] = "Ctrl",
        [0xA4] = "Alt",
        [0xA5] = "Alt",
        [0xAD] = "shortcuts.Mute",
        [0xAE] = "shortcuts.VolumeDown",
        [0xAF] = "shortcuts.VolumeUp",
        [0xB0] = "shortcuts.NextTrack",
        [0xB1] = "shortcuts.PreviousTrack",
        [0xB3] = "shortcuts.PlayPause",
        [0xBA] = ";",
        [0xBB] = "=",
        [0xBC] = ",",
        [0xBD] = "-",
        [0xBE] = ".",
        [0xBF] = "/",
        [0xC0] = "`",
        [0xDB] = "[",
        [0xDC] = "\\",
        [0xDD] = "]",
        [0xDE] = "'",
        [0xE2] = "\\",
    };

    /// <summary>Mouse buttons, listed separately because they cannot be captured from the keyboard.</summary>
    public static readonly int[] Mouse = [1, 2, 4, 5, 6, KeyStroke.WheelUp, KeyStroke.WheelDown];

    public static string GetName(int code) => code switch
    {
        0 => Loc.T("keys.NotChosen"),
        >= '0' and <= '9' or >= 'A' and <= 'Z' => ((char)code).ToString(),
        // From VK_NUMPAD0.
        >= 0x60 and <= 0x69 => $"Num {code - 0x60}",
        // From VK_F1.
        >= 0x70 and <= 0x87 => $"F{code - 0x6F}",
        _ => Names.TryGetValue(code, out var name) ? Loc.T(name) : $"0x{code:X2}",
    };

    public static string GetName(KeyStroke key)
    {
        var name = GetName(key.Code);
        if (key.Modifiers.HasFlag(KeyModifiers.Shift))
        {
            name = "Shift + " + name;
        }

        if (key.Modifiers.HasFlag(KeyModifiers.Alt))
        {
            name = "Alt + " + name;
        }

        if (key.Modifiers.HasFlag(KeyModifiers.Ctrl))
        {
            name = "Ctrl + " + name;
        }

        if (key.Modifiers.HasFlag(KeyModifiers.Win))
        {
            name = "Win + " + name;
        }

        return name;
    }
}
