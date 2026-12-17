// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Dualsmith.Tray;

/// <summary>
/// Content of the popup: the selected controller with the others behind it, or instructions for connecting one. Created
/// anew each time, so that language and theme are current.
/// </summary>
public sealed partial class PopupView : UserControl
{
    private List<(DualSenseDevice Device, string Name)> _known = [];
    // Currently displayed.
    private DualSenseDevice? _device;
    private PopupCard? _card;
    // From cards that no longer exist.
    private bool _hadEdits;

    public PopupView() => InitializeComponent();

    /// <summary>Settings were changed here, so an open page has to be refreshed.</summary>
    public bool HasEdits => _hadEdits || _card?.HasEdits == true;

    public event Action? CloseWanted;
    public event Action? OpenWanted;

    public void Refresh()
    {
        _known = AppServices.NamedDevices().Where(d => AppServices.GetContext(d.Device) != null).ToList();
        var selected = AppServices.Devices.Selected;
        var device = _known.Any(d => d.Device == selected) ? selected : _known.FirstOrDefault().Device;

        if (device != _device || Place.Child == null)
        {
            ReleaseDevice();
            Show(device);
        }

        _card?.Update(_known);
    }

    private void Show(DualSenseDevice? device)
    {
        _device = device;
        if (device == null || AppServices.GetContext(device) is not { } ctx)
        {
            Place.Child = NoController.Small(Behind);
            return;
        }

        var someHaveProfiles = _known.Any(d => AppServices.GetContext(d.Device)?.Profile.Games.Count > 0);
        _card = new PopupCard(ctx, someHaveProfiles);
        _card.Turned += SwitchPad;
        Place.Child = _card;
    }

    public void Draw()
    {
        _card?.Draw();
        (Place.Child as NoController)?.Draw();
    }

    /// <summary>Releases the controller and its picture.</summary>
    public void ReleaseDevice()
    {
        _hadEdits = HasEdits;
        _card?.Detach();
        _card = null;
        _device = null;
        Place.Child = null;
    }

    // Selects the previous or next controller, also for the main window. Wraps around.
    private void SwitchPad(int by)
    {
        if (_known.Count < 2) return;

        var byKeyboard = _card?.HasKeyboardOn(by) == true;
        var at = _known.FindIndex(d => d.Device == _device) + by;
        AppServices.Devices.Choose(_known[(at + _known.Count) % _known.Count].Device);
        Refresh();
        UpdateLayout();

        // The arrows were recreated, so restore the keyboard focus.
        if (!byKeyboard || _card?.FocusArrow(by) != true)
        {
            Focus(FocusState.Programmatic);
        }
    }

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            CloseWanted?.Invoke();
        }
        else if (!e.Handled && e.Key is VirtualKey.Left or VirtualKey.Right)
        {
            SwitchPad(e.Key == VirtualKey.Left ? -1 : 1);
        }
    }

    private void OpenApp(object sender, RoutedEventArgs e) => OpenWanted?.Invoke();
}
