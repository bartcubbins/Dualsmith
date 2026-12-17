// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

/// <summary>A button and its shortcut.</summary>
/// <param name="Key">Only used if the action is a key.</param>
public sealed record ShortcutRow(string Name, Setting<PadAction> Action, Setting<KeyStroke> Key)
{
    public string Title => $"PS + {Loc.T(Name)}";
}

/// <summary>Settings of the PS button shortcuts.</summary>
public sealed class ShortcutsViewModel : SettingsGroup
{
    public static readonly (PadAction, string)[] Actions =
    [
        (PadAction.None, "-"), (PadAction.VolumeUp, "shortcuts.VolumeUp"),
        (PadAction.VolumeDown, "shortcuts.VolumeDown"),
        (PadAction.Mute, "shortcuts.Mute"),
        (PadAction.PlayPause, "shortcuts.PlayPause"), (PadAction.NextTrack, "shortcuts.NextTrack"),
        (PadAction.PreviousTrack, "shortcuts.PreviousTrack"),
        (PadAction.Screenshot, "shortcuts.Screenshot"), (PadAction.GameBar, "Game Bar"),
        (PadAction.TaskView, "shortcuts.TaskView"),
        (PadAction.ScreenKeyboard, "shortcuts.ScreenKeyboard"),
        (PadAction.ShowBattery, "shortcuts.ShowBattery"), (PadAction.NextProfile, "shortcuts.NextProfile"),
        (PadAction.Emulation, "shortcuts.Emulation"),
        (PadAction.LightOnOff, "shortcuts.LightOnOff"), (PadAction.Brighter, "shortcuts.Brighter"),
        (PadAction.Darker, "shortcuts.Darker"),
        (PadAction.TouchpadMouse, "shortcuts.TouchpadMouse"), (PadAction.TurnOff, "shortcuts.TurnOff"),
        (PadAction.Key, "shortcuts.Key"),
    ];

    private static readonly PadAction[] OfTheDesktop =
        [PadAction.Screenshot, PadAction.GameBar, PadAction.TaskView, PadAction.ScreenKeyboard];

    /// <summary>Actions available on this computer.</summary>
    public static (PadAction, string)[] Possible { get; } =
    [
        .. Actions.Where(a => !OfTheDesktop.Contains(a.Item1) || AppPlatform.Current.KeysFor(a.Item1) != null)
    ];

    private readonly ShortcutSettings _s;

    public Setting<bool> Enabled { get; }
    public ShortcutRow[] Rows { get; }
    public RelayCommand Restore { get; }

    public ShortcutsViewModel(ShortcutSettings s, Action save) : base(save)
    {
        _s = s;
        Enabled = Edit(() => s.Enabled, v => s.Enabled = v);
        Rows = [.. ShortcutSettings.Standard().Select(standard =>
        {
            // Look it up every time, because the list may be replaced.
            Shortcut Item() => _s.Items.First(i => i.Button == standard.Button);

            return new ShortcutRow(
                EmulationViewModel.GetName(standard.Button),
                Edit(() => Item().Action, v => Item().Action = v),
                Edit(() => Item().Key, v => Item().Key = v));
        })];
        Restore = new RelayCommand(() =>
        {
            _s.Items = ShortcutSettings.Standard();
            save();
            Refresh();
        });
    }
}
