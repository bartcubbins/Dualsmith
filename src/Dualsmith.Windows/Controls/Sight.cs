// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Dualsmith.Controls;

/// <summary>
/// Tracks whether the main window is visible. Endless animations must stop while it is minimised or in the tray,
/// because Uno would keep redrawing the whole window.
/// </summary>
internal static class Sight
{
    private static event Action? Changed;

    public static bool IsSeen { get; private set; } = true;

    public static void SetVisible(bool isSeen)
    {
        if (isSeen == IsSeen) return;

        IsSeen = isSeen;
        Changed?.Invoke();
    }

    /// <summary>
    /// Runs a callback when the element becomes visible or hidden. Takes the main window into account for elements
    /// inside it.
    /// </summary>
    public static void Follow(FrameworkElement element, Action<bool> turn)
    {
        var isLoaded = false;
        var isOn = false;
        element.Loaded += (_, _) =>
        {
            if (!isLoaded)
            {
                isLoaded = true;
                Changed += Refresh;
            }

            Refresh();
        };
        element.Unloaded += (_, _) =>
        {
            isLoaded = false;
            Changed -= Refresh;
            Refresh();
        };

        void Refresh()
        {
            var on = isLoaded && (IsSeen || element.XamlRoot != App.Window?.Content?.XamlRoot);
            if (on == isOn) return;

            isOn = on;
            turn(on);
        }
    }

    /// <summary>Runs a callback for every frame while the element is visible.</summary>
    public static void OnEachFrame(FrameworkElement element, EventHandler<object> draw) => Follow(element, on =>
    {
        if (on)
        {
            CompositionTarget.Rendering += draw;
        }
        else
        {
            CompositionTarget.Rendering -= draw;
        }
    });
}
