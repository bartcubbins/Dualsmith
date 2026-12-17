// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Platform;

/// <summary>
/// Maps Windows virtual key codes (VK_...), which are used in the settings on all platforms, to Linux key codes
/// (KEY_... in linux/input-event-codes.h).
/// </summary>
internal static class KeyCodes
{
    private static readonly Dictionary<int, ushort> Table = CreateTable();

    public static IEnumerable<ushort> All => Table.Values.Distinct();

    /// <summary>Returns 0 for unknown keys.</summary>
    public static ushort FromWindows(int windows) => Table.GetValueOrDefault(windows);

    private static Dictionary<int, ushort> CreateTable()
    {
        var table = new Dictionary<int, ushort>
        {
            [0x08] = 14,  // Backspace
            [0x09] = 15,  // Tab
            [0x0D] = 28,  // Enter
            [0x10] = 42,  // Shift
            [0x11] = 29,  // Ctrl
            [0x12] = 56,  // Alt
            [0x13] = 119, // Pause
            [0x14] = 58,  // Caps Lock
            [0x1B] = 1,   // Esc
            [0x20] = 57,  // space
            [0x21] = 104, // Page Up
            [0x22] = 109, // Page Down
            [0x23] = 107, // End
            [0x24] = 102, // Home
            [0x25] = 105, // arrows: left, up, right, down
            [0x26] = 103,
            [0x27] = 106,
            [0x28] = 108,
            [0x2C] = 99,  // Print Screen
            [0x2D] = 110, // Insert
            [0x2E] = 111, // Delete
            [0x5B] = 125, // Windows key
            [0x5C] = 126,
            [0x5D] = 127, // menu
            [0x6A] = 55,  // numeric keypad: * + - . /
            [0x6B] = 78,
            [0x6D] = 74,
            [0x6E] = 83,
            [0x6F] = 98,
            [0x90] = 69,  // Num Lock
            [0x91] = 70,  // Scroll Lock
            [0xA0] = 42,  // Shift, Ctrl and Alt, left and right
            [0xA1] = 54,
            [0xA2] = 29,
            [0xA3] = 97,
            [0xA4] = 56,
            [0xA5] = 100,
            [0xAD] = 113, // mute, quieter, louder
            [0xAE] = 114,
            [0xAF] = 115,
            [0xB0] = 163, // next, previous, play
            [0xB1] = 165,
            [0xB3] = 164,
            [0xBA] = 39,  // ;
            [0xBB] = 13,  // =
            [0xBC] = 51,  // ,
            [0xBD] = 12,  // -
            [0xBE] = 52,  // .
            [0xBF] = 53,  // /
            [0xC0] = 41,  // `
            [0xDB] = 26,  // [
            [0xDC] = 43,  // \
            [0xDD] = 27,  // ]
            [0xDE] = 40,  // '
            [0xE2] = 86,  // key next to the left Shift
        };

        // Letters and digits in keyboard order, with the code of the first one in each row.
        AddRow("1234567890", 2);
        AddRow("QWERTYUIOP", 16);
        AddRow("ASDFGHJKL", 30);
        AddRow("ZXCVBNM", 44);

        const int firstF = 0x70, firstNumber = 0x60;
        for (var i = 0; i < 24; i++)
        {
            // F1..F10, F11 and F12, F13..F24 are separate ranges.
            table[firstF + i] = (ushort)(i < 10 ? 59 + i
                : i < 12 ? 77 + i
                : 171 + i);
        }

        ushort[] numbers = [82, 79, 80, 81, 75, 76, 77, 71, 72, 73];
        for (var i = 0; i < numbers.Length; i++)
        {
            table[firstNumber + i] = numbers[i];
        }

        return table;

        void AddRow(string keys, ushort first)
        {
            foreach (var key in keys)
            {
                // Letters are their own virtual key codes.
                table[key] = first++;
            }
        }
    }
}
