// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core;
using Dualsmith.Core.Emulation;
using Dualsmith.Platform;
using Dualsmith.Shell;
using Dualsmith.Views;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Dualsmith;

// Navigation with the controller.
public sealed partial class MainWindow
{
    // Pixels a second.
    private const double ScrollSpeed = 2200;

    private readonly DispatcherQueueTimer _padTimer;
    private readonly PadNavigator _navigator = new(SystemKeys.Gamepad);
    private long _padSeen;

    // True if a dialog, drop-down list or flyout is open. Tooltips do not count.
    private bool HasPopup => Root.XamlRoot is { } root
        && VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Any(p =>
            p.Child is { } child and not ToolTip && child.ActualSize.X > 0);

    private bool FocusItem() => Nav.SelectedItem is Control item && item.Focus(FocusState.Keyboard);

    // Circle goes from the page to the navigation pane, and from there to the previous page.
    private bool FocusNavigation()
    {
        if (FocusManager.GetFocusedElement(Root.XamlRoot!) is not NavigationViewItem)
        {
            return FocusItem();
        }

        if (!GoBack()) return false;

        FocusItem();
        return true;
    }

    private void StopPadNavigation()
    {
        _padTimer.Stop();
        _navigator.Stop();
        AppServices.AppHasPad = false;
    }

    // Navigates the window with the selected controller while it is in the foreground.
    private void FollowPad()
    {
        // Read once, because it can disconnect at any time.
        var pad = AppServices.Selected;
        var isHere = pad is { Device.IsDemo: false } && IsInFront;
        var on = AppServices.Settings.Settings.PadControlsApp && isHere;
        // The game receives no input during calibration anyway.
        AppServices.AppHasPad = on || (isHere && StepDialog.IsOpen);
        var passed = Math.Min(Stopwatch.GetElapsedTime(_padSeen).TotalSeconds, 0.1);

        _padSeen = Stopwatch.GetTimestamp();
        // Calibration dialogs handle the buttons themselves.
        if (!on || StepDialog.IsOpen || OpenPage is { KeepsButtons: true })
        {
            _navigator.Stop();
            OpenPage?.ShowLeaving(0);
            return;
        }

        var s = pad!.Device.State;
        var popup = HasPopup;
        var page = OpenPage;
        var testing = !popup && page is { NeedsButtons: true };

        var sticks = popup || page is not { NeedsSticks: true };
        switch (_navigator.Feed(s, _padSeen / (double)Stopwatch.Frequency, testing, sticks))
        {
            case PadStep.NextPage when !popup: SwitchPage(1); break;
            case PadStep.PreviousPage when !popup: SwitchPage(-1); break;
            case PadStep.Leave:
                Open("home");
                FocusItem();
                break;
        }

        page?.ShowLeaving(_navigator.Leaving);
        var speed = sticks && !popup ? PadNavigator.Scroll(s) : 0;
        if (speed != 0 && PageHost.Content is UserControl { Content: ScrollViewer view })
        {
            view.ChangeView(null, view.VerticalOffset + speed * ScrollSpeed * passed, null, true);
        }
    }

    private void SwitchPage(int by)
    {
        List<object> pages = [.. Nav.MenuItems.OfType<NavigationViewItem>(), Guide, Nav.SettingsItem];
        Nav.SelectedItem = pages[(pages.IndexOf(Nav.SelectedItem) + by + pages.Count) % pages.Count];
        FocusItem();
    }

    // The PS button shows the window over the game and hides it again.
    private void ToggleByPad()
    {
        if (!_inTray && !IsMinimized && IsInFront)
        {
            if (StepDialog.IsOpen || OpenPage is { NeedsButtons: true })
            {
                // The button is being tested.
                return;
            }

            if (AppServices.Settings.Settings.CloseToTray && HasTray)
            {
                HideToTray();
            }
            else
            {
                _frame.Minimize();
            }

            return;
        }

        WindowFrame.ClaimForeground();
        ShowFromTray();
        FocusItem();
    }
}
