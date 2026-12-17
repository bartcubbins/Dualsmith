// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI.Input.Preview.Injection;

namespace Dualsmith.Platform;

/// <summary>Uno controls handle gamepad keys, but Uno does not read gamepads or move the focus with them.</summary>
internal static class SystemKeys
{
    private static readonly InputInjector? Keyboard = InputInjector.TryCreate();

    public static void Gamepad(int code, bool down)
    {
        if (App.Window?.Content?.XamlRoot is not { } root) return;

        var before = FocusManager.GetFocusedElement(root);
        var direction = down ? GetDirection((VirtualKey)code) : null;
        // Sliders would handle all four directions. Keep left and right, and use up and down for navigation.
        var isAlong = direction is FocusNavigationDirection.Left or FocusNavigationDirection.Right;
        if (before is not Slider || direction == null || isAlong)
        {
            Press(code, down);
        }

        if (direction is not { } way || (before is Slider && isAlong)) return;

        var place = PlaceToMoveIn(root);
        if (before == null)
        {
            (FocusManager.FindFirstFocusableElement(place) as Control)?.Focus(FocusState.Keyboard);
        }
        else if (FocusManager.GetFocusedElement(root) == before)
        {
            // Not handled by the control.
            FocusManager.TryMoveFocus(way, new FindNextElementOptions { SearchRoot = place });
        }
    }

    private static void Press(int code, bool down) => Keyboard?.InjectKeyboardInput(
    [
        new InjectedInputKeyboardInfo
        {
            VirtualKey = (ushort)code,
            KeyOptions = down ? InjectedInputKeyOptions.None : InjectedInputKeyOptions.KeyUp
        }
    ]);

    // Keeps the focus inside an open dialog or drop-down list.
    private static DependencyObject PlaceToMoveIn(XamlRoot root) =>
        VisualTreeHelper.GetOpenPopupsForXamlRoot(root)
            .Select(p => p.Child)
            .FirstOrDefault(c => c is not (null or ToolTip))
        ?? root.Content!;

    private static FocusNavigationDirection? GetDirection(VirtualKey key) => key switch
    {
        VirtualKey.GamepadDPadUp or VirtualKey.GamepadLeftThumbstickUp => FocusNavigationDirection.Up,
        VirtualKey.GamepadDPadDown or VirtualKey.GamepadLeftThumbstickDown => FocusNavigationDirection.Down,
        VirtualKey.GamepadDPadLeft or VirtualKey.GamepadLeftThumbstickLeft => FocusNavigationDirection.Left,
        VirtualKey.GamepadDPadRight or VirtualKey.GamepadLeftThumbstickRight => FocusNavigationDirection.Right,
        _ => null
    };
}
