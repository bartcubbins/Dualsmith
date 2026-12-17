// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>
/// Shown above the settings of a profile: its name, whether it is active, and a link back to all profiles.
/// </summary>
public sealed partial class ProfileBar : UserControl
{
    private readonly Action _turnOn, _toProfiles;

    /// <param name="id">The edited profile, empty for the default settings.</param>
    public ProfileBar(DeviceProfile p, string id, Action turnOn, Action toProfiles)
    {
        _turnOn = turnOn;
        _toProfiles = toProfiles;
        InitializeComponent();
        var game = GameProfiles.Find(p, id);
        var now = p.ActiveGame;
        var isOn = id == now;

        Icon.Programs = game?.Programs ?? [];
        Icon.Chosen = game?.Icon ?? p.UsualIcon;
        Heading.Text = Loc.F("games.YouSetUp", MainWindow.GetName(p, id));
        State.Text = isOn
            ? Loc.T(game == null ? "games.UsualIsOn" : "games.IsOnNow")
            : Loc.F("games.AnotherIsOn", MainWindow.GetName(p, now));
        State.Style = Ui.NoteStyle(isOn);
        TurnOn.Visibility = VisibleIf.Not(isOn);
        AutomationProperties.SetName(this, Heading.Text);
    }

    private void Start(object sender, RoutedEventArgs e) => _turnOn();

    private void GoBack(object sender, RoutedEventArgs e) => _toProfiles();
}
