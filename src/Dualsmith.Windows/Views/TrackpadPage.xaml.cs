// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;

namespace Dualsmith.Views;

/// <summary>Touchpad as a mouse, and button shortcuts in combination with PS.</summary>
public sealed partial class TrackpadPage : DevicePage
{
    // Preserved while the app runs.
    private static int _tab;

    private TrackpadViewModel Vm { get; }
    private ShortcutsViewModel Shortcuts { get; }

    private InfoRow[] Gestures { get; } =
    [
        new("touchpad.OneFinger", "touchpad.MovesThePointer"),
        new("touchpad.ShortTap", "touchpad.LeftClickTwiceForADouble"),
        new("touchpad.TapThenTouchAgainAtOnce", "touchpad.DraggingSelecting"),
        new("touchpad.TapWithTwoFingers", "touchpad.RightClick"),
    ];

    private InfoRow[] MoreGestures { get; } =
    [
        new("touchpad.TwoFingersUpDownSideways", "touchpad.Scrolling"),
        new("common.TouchpadPress", "touchpad.LeftButtonHoldItToDrag"),
        new("touchpad.PressAtTheBottomRightOr", "touchpad.RightButton"),
    ];

    // Only Windows blocks clicks on windows that run as administrator.
    private string GesturesHint { get; } = "touchpad.GamesSeeTheTouchpadTooIf"
        + (OperatingSystem.IsWindows() ? ", " + "touchpad.InWindowsRunningAsAdministratorThe" : "");

    private int Half => (Shortcuts.Rows.Length + 1) / 2;
    private ShortcutRow[] FirstRows => Shortcuts.Rows[..Half];
    private ShortcutRow[] OtherRows => Shortcuts.Rows[Half..];

    internal TrackpadPage(PageFrame frame, DeviceContext ctx) : base(frame, ctx)
    {
        Vm = new TrackpadViewModel(ctx.Shown.Trackpad, ctx.SaveShown);
        Shortcuts = new ShortcutsViewModel(ctx.Profile.Shortcuts, AppServices.Settings.Save);
        InitializeComponent();

        if (!IsDemo)
        {
            Sections.Chosen = _tab;
        }
    }

    private void Remember(int tab)
    {
        if (!IsDemo)
        {
            _tab = tab;
        }
    }

    public override void RefreshSettings()
    {
        Vm.Refresh();
        Shortcuts.Refresh();
    }

    protected internal override void OnSmoothFrame(InputState s) => Plot.Update(s);

    protected internal override void OnFrame(InputState s) =>
        Vm.Update(s, taken: Context.Emulation != null && Context.Profile.Emulation.TouchpadIsTaken);
}
