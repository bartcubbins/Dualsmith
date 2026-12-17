// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Graphics.Drawables;
using Android.Views;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;

namespace Dualsmith.Droid;

/// <summary>Picker for keyboard keys and mouse buttons. The PC app records a key press instead.</summary>
internal static class KeySheet
{
    private static readonly (KeyModifiers Value, string Name)[] Modifiers =
    [
        (KeyModifiers.Ctrl, "Ctrl"), (KeyModifiers.Shift, "Shift"), (KeyModifiers.Alt, "Alt"), (KeyModifiers.Win, "Win")
    ];

    // Windows virtual key codes, as in KeyNames.
    private static readonly (string Name, int[] Codes)[] Groups =
    [
        ("android.KeysMouse", KeyNames.Mouse),
        ("android.KeysLetters", Range('A', 'Z')),
        ("android.KeysDigitsAndSigns",
            [.. Range('0', '9'), 0xBD, 0xBB, 0xDB, 0xDD, 0xBA, 0xDE, 0xC0, 0xDC, 0xBC, 0xBE, 0xBF]),
        // Enter, space, Tab, Esc, Backspace, modifiers, arrows and navigation keys.
        ("android.KeysControl",
        [
            0x0D, 0x20, 0x09, 0x1B, 0x08, 0x10, 0x11, 0x12, 0x25, 0x26, 0x27, 0x28,
            0x2D, 0x2E, 0x24, 0x23, 0x21, 0x22, 0x14, 0x2C, 0x13, 0x5D
        ]),
        ("android.KeysFunction", Range(0x70, 0x7B)),
        ("android.KeysNumberPad", [.. Range(0x60, 0x69), 0x6F, 0x6A, 0x6D, 0x6B, 0x6E]),
        ("android.KeysMedia", [0xB3, 0xB1, 0xB0, 0xAE, 0xAF, 0xAD]),
    ];

    private static int[] Range(int first, int last) => [.. Enumerable.Range(first, last - first + 1)];

    /// <summary>The selection applies immediately. The sheet stays open for the modifiers.</summary>
    /// <param name="title">Name of the button being mapped.</param>
    public static void Open(string title, Setting<KeyStroke> key)
    {
        var chips = new List<(TextView Text, GradientDrawable Shape, Func<bool> IsChosen)>();

        TextView Chip(string name, Func<bool> isChosen, Action click)
        {
            var text = Ui.Chip(name, out var shape);
            text.Click += (_, _) => click();
            chips.Add((text, shape, isChosen));

            return text;
        }

        var shown = Ui.Text();
        var parts = new List<View>
        {
            Ui.Stack(4, Ui.Heading(title), shown),
            Ui.Stack(8, Ui.Caption("android.KeysTogetherWith"), Ui.Flow([.. Modifiers.Select(m => Chip(
                m.Name,
                () => key.Value.Modifiers.HasFlag(m.Value),
                () => key.Value = key.Value with { Modifiers = key.Value.Modifiers ^ m.Value }))])),
        };

        foreach (var (name, codes) in Groups)
        {
            parts.Add(Ui.Stack(8, Ui.Caption(name), Ui.Flow([.. codes.Select(code => Chip(
                KeyNames.GetName(code), () => key.Value.Code == code,
                    () => key.Value = key.Value with { Code = code }))])));
        }

        void Show()
        {
            shown.Show(KeyNames.GetName(key.Value));
            foreach (var (text, shape, isChosen) in chips)
            {
                var chosen = isChosen();
                // Announced by screen readers.
                text.Selected = chosen;
                text.SetTextColor(chosen ? Ui.OnAccent : Ui.OnSurface);
                shape.SetColor(chosen ? Ui.Accent : Ui.Inset);
            }
        }

        Ui.Bind(key, Show);
        Ui.Sheet(true, [.. parts]);
    }
}
