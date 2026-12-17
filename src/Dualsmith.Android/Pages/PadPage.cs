// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Remote;
using Dualsmith.ViewModels;

namespace Dualsmith.Droid;

/// <summary>Start page with the 3D model and links to the pages of the controller.</summary>
internal sealed class PadPage(RemoteClient client, Action<string> open) : Page(client)
{
    /// <summary>Section names of this tab.</summary>
    public const string
        Health = "app.AboutTheController",
        Profiles = "games.Title",
        Tester = "app.Tester",
        Calibration = "app.Calibration",
        Shortcuts = "shortcuts.Title",
        Overlay = "app.Overlay",
        Paint = "paint.Title";

    private readonly IconSign _sign = new(Ui.OnChosen, 24), _bars = new(Ui.Muted, 16);
    private TextView _battery = null!, _profile = null!, _calibration = null!, _shortcuts = null!;

    public override View Build()
    {
        Segment Tile(string part, int icon, string name, out TextView state) =>
            Ui.Tile(icon, name, out state, () => open(part));

        var rows = new List<View>
        {
            Ui.Tiles(
                Ui.Tile(_sign, "app.AboutTheController", out _battery, () => open(Health)),
                Tile(Profiles, Resource.Drawable.ic_profile, "games.Profile", out _profile)),
            Ui.Tiles(
                Tile(Tester, Resource.Drawable.ic_tester, "app.Tester", out var tester),
                Tile(Calibration, Resource.Drawable.ic_calibration, "app.Calibration", out _calibration)),
            Ui.Tiles(
                Tile(Shortcuts, Resource.Drawable.ic_button, "android.PsButton", out _shortcuts),
                Tile(Overlay, Resource.Drawable.ic_overlay, "android.OverlayForObs", out var overlay)),
        };
        tester.Text = Loc.T("android.TryEverything");
        overlay.Text = Loc.T("android.OnTheStream");
        // Replaced by the battery level with the first report.
        _battery.Text = Connection;
        _battery.CompoundDrawablePadding = Ui.Dp(4);
        _sign.Sign = "\uE859";

        if (Client.Pads.Count > 1)
        {
            rows.Add(Ui.Columns(
                Ui.Button("android.AnotherController", ChoosePad, icon: Resource.Drawable.ic_pad),
                Ui.Button("app.Find", () => Client.Send(new FromPhone { Identify = true }),
                    icon: Resource.Drawable.ic_vibration)));
        }

        StateChanged();
        return Ui.Stack(10, [.. rows]);
    }

    private string Connection => Client.Pad?.IsBluetooth == true ? "Bluetooth" : "USB";

    private void ChoosePad()
    {
        var pads = Client.Pads;
        Ui.Choose(
            "app.SelectedController",
            [.. pads.Select(p => p.Name)],
            pads.ToList().FindIndex(p => p.Id == Client.Pad?.Id),
            i => Client.Choose(pads[i].Id));
    }

    public override void Refresh() => StateChanged();

    public override void StateChanged()
    {
        _profile.Show(Client.Games.FirstOrDefault(g => g.Id == Client.State.Game)?.Name ?? Loc.T("games.Usual"));
        var calibration = Profile.LeftStick.Calibration;
        _calibration.Show(calibration is { IsCalibrated: true, CalibratedAt: var at }
            ? $"{at:dd.MM.yyyy}"
            : Loc.T("android.NotCalibrated"));
        _shortcuts.Show(Loc.T(Profile.Shortcuts.Enabled ? "android.ShortcutsAreOn" : "android.ShortcutsAreOff"));

        var bars = Battery.Bars(Client.State.Link);
        if (_bars.Sign == bars) return;

        _bars.Sign = bars;
        _battery.SetCompoundDrawablesRelativeWithIntrinsicBounds(null, null, bars == "" ? null : _bars, null);
    }

    public override void Frame(InputState s)
    {
        if (!s.IsFullReport) return;

        _battery.Show($"{Battery.ShortText(s)}, {Connection}");
        var look = Battery.GetLook(s);
        _sign.Sign = look.Sign;
        _sign.Glowing = look.Charges ? Battery.Lightning : "";
    }
}
