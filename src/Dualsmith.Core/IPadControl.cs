// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core;

/// <summary>
/// Commands for a controller. State is read from <see cref="DeviceContext"/>, but commands have to go through here to
/// reach the process that owns the controller.
/// </summary>
public interface IPadControl
{
    /// <summary>Applies and saves the profile.</summary>
    void SettingsChanged();

    /// <summary>The setting for hiding the real controller has changed.</summary>
    void HidingChanged();

    /// <summary>Selects the emulation, now and for the next connection.</summary>
    Task SwitchEmulation(EmulationTarget target);

    /// <summary>Stops emulation without changing the user's choice.</summary>
    void StopEmulation();

    /// <summary>Activates a profile, empty for the default settings.</summary>
    Task SwitchGame(string id);

    /// <summary>Shows a preview until it is replaced or <see cref="LightPreview.None"/> is set.</summary>
    void Show(LightPreview light);

    /// <summary>Blinks to show which controller this is.</summary>
    void Identify();

    /// <summary>Takes the lightbar back from another program.</summary>
    void ResetLight();

    /// <summary>Applies <see cref="DeviceContext.Tester"/> to the motors and triggers.</summary>
    void TesterChanged();

    /// <summary>Plays the test melody until the result is disposed. Null if not supported on this system.</summary>
    Task<IDisposable?> PlayMelody(AudioPath path);

    /// <summary>Starts or stops the haptics test, Bluetooth only.</summary>
    void Vibrate(bool on);
}
