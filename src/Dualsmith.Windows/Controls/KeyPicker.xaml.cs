// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI.Core;

namespace Dualsmith.Controls;

/// <summary>Records a key press, or lets the user select a mouse button from a list.</summary>
public sealed partial class KeyPicker : UserControl
{
    private Setting<KeyStroke>? _key;
    // Modifier pressed without another key so far.
    private int _modifier;

    public KeyPicker() => InitializeComponent();

    /// <summary>Screen reader text.</summary>
    public string SpokenName
    {
        get => AutomationProperties.GetName(Open);
        set => AutomationProperties.SetName(Open, value);
    }

    /// <summary>Set once.</summary>
    public Setting<KeyStroke>? Key
    {
        get => _key;
        set
        {
            _key = value;
            if (value != null)
            {
                Ui.Bind(value, nameof(value.Value), () => Chosen.Text = KeyNames.GetName(value.Value));
            }
        }
    }

    private void OnOpened(object? sender, object e)
    {
        if (MouseButtons.Children.Count == 0)
        {
            foreach (var code in KeyNames.Mouse)
            {
                var b = Ui.Button(KeyNames.GetName(code), () => Choose(code));
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                MouseButtons.Children.Add(b);
            }
        }

        _modifier = 0;
        Win.IsChecked = _key?.Value.Modifiers.HasFlag(KeyModifiers.Win) == true;
        Catcher.Focus(FocusState.Programmatic);
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (IsGamepadKey(e.Key))
        {
            // Ignore gamepad keys, which navigate in the app.
            if (e.Key == VirtualKey.GamepadB)
            {
                Question.Hide();
            }

            e.Handled = e.Key == VirtualKey.GamepadB;
            return;
        }

        e.Handled = true;
        if (IsModifier(e.Key))
        {
            _modifier = (int)e.Key;
        }
        else
        {
            Choose((int)e.Key);
        }
    }

    // Shift and Ctrl can also be assigned on their own, because many games use them to run or crouch.
    private void OnKeyUp(object sender, KeyRoutedEventArgs e)
    {
        if (IsGamepadKey(e.Key)) return;

        e.Handled = true;
        if (_modifier != 0 && _modifier == (int)e.Key)
        {
            Set(new KeyStroke(ToGeneralKey(_modifier), Win.IsChecked == true ? KeyModifiers.Win : KeyModifiers.None));
        }
    }

    private static bool IsGamepadKey(VirtualKey k) =>
        k is >= VirtualKey.GamepadA and <= VirtualKey.GamepadRightThumbstickLeft;

    private static bool IsModifier(VirtualKey k) => k is VirtualKey.Shift or VirtualKey.Control or VirtualKey.Menu
        or VirtualKey.LeftShift or VirtualKey.RightShift
            or VirtualKey.LeftControl or VirtualKey.RightControl or VirtualKey.LeftMenu or VirtualKey.RightMenu;

    // Left and right modifiers are treated as the same key.
    private static int ToGeneralKey(int code) => code switch
    {
        0xA0 or 0xA1 => 0x10,
        0xA2 or 0xA3 => 0x11,
        0xA4 or 0xA5 => 0x12,
        _ => code
    };

    private void Choose(int code)
    {
        static bool IsDown(VirtualKey k) =>
            InputKeyboardSource.GetKeyStateForCurrentThread(k).HasFlag(CoreVirtualKeyStates.Down);

        var m = Win.IsChecked == true ? KeyModifiers.Win : KeyModifiers.None;
        if (IsDown(VirtualKey.Control))
        {
            m |= KeyModifiers.Ctrl;
        }

        if (IsDown(VirtualKey.Shift))
        {
            m |= KeyModifiers.Shift;
        }

        if (IsDown(VirtualKey.Menu))
        {
            m |= KeyModifiers.Alt;
        }

        Set(new KeyStroke(code, m));
    }

    private void Set(KeyStroke key)
    {
        if (_key != null)
        {
            _key.Value = key;
        }

        Question.Hide();
    }
}
