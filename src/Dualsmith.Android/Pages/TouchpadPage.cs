// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Views;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;

namespace Dualsmith.Droid;

/// <summary>Settings for using the touchpad as a mouse.</summary>
internal sealed class TouchpadPage(RemoteClient client) : Page(client)
{
    private readonly TouchpadPlot _plot = new();
    private TrackpadViewModel _vm = null!;

    public override View Build()
    {
        var vm = _vm = new TrackpadViewModel(Profile.Trackpad, Edited(nameof(Profile.Trackpad)));
        var gestures = new InfoList();
        gestures.Set("touchpad.OneFinger", "touchpad.MovesThePointer");
        gestures.Set("touchpad.ShortTap", "touchpad.LeftClickTwiceForADouble");
        gestures.Set("touchpad.TapThenTouchAgainAtOnce", "touchpad.DraggingSelecting");
        gestures.Set("touchpad.TapWithTwoFingers", "touchpad.RightClick");
        gestures.Set("touchpad.TwoFingersUpDownSideways", "touchpad.Scrolling");
        gestures.Set("common.TouchpadPress", "touchpad.LeftButtonHoldItToDrag");
        gestures.Set("touchpad.PressAtTheBottomRightOr", "touchpad.RightButton");

        return Ui.Groups(
            Ui.ShowWhen(
                vm,
                () => vm.IsTaken,
                Ui.Group("touchpad.TheTouchpadIsUsedByEmulation", Ui.NoteSegment("touchpad.ItIsPassedToTheGame"))),
            _plot,
            Ui.Group("common.TouchpadAsAMouse", [
                Ui.Toggle("touchpad.ControlThePointer", vm.Enabled),
                Ui.Slider("touchpad.PointerSpeed", 0.2, 3, 0.05, vm.Speed, Ui.Percent),
                Ui.Toggle("touchpad.AccelerationOnFastMovement", vm.Acceleration),
                Ui.Toggle("touchpad.TapToClick", vm.TapToClick),
                Ui.Toggle("touchpad.ScrollWithTwoFingers", vm.Scroll),
                .. Ui.ShowAllWhen(
                    vm,
                    () => vm.Scroll.Value,
                    Ui.Slider("touchpad.ScrollingSpeed", 0.2, 3, 0.05, vm.ScrollSpeed, Ui.Percent),
                    Ui.Toggle("touchpad.ThePageFollowsTheFingers", vm.NaturalScroll))]),
            Ui.Group("touchpad.Gestures", gestures));
    }

    public override void Refresh() => _vm.Refresh();

    public override void Frame(InputState s)
    {
        _vm.Update(s, Client.State.Emulation != EmulationTarget.None && Profile.Emulation.TouchpadIsTaken);
        _plot.Update(s);
    }
}
