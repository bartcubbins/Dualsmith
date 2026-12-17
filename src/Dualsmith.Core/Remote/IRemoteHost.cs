// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Remote;

/// <summary>Controller data for the remote server. Members are called on background threads.</summary>
public interface IRemotePad
{
    RemotePad About { get; }
    DeviceProfile Profile { get; }
    RemoteState State { get; }
    byte[] LiveState(Quaternion rotation);
    /// <summary>Calls back for every report until disposed.</summary>
    IDisposable Listen(Action<InputState, ImuCalibration?> report);
    /// <summary>Applies and saves the profile.</summary>
    /// <param name="hidingChanged">Called when settings that affect hiding have changed.</param>
    void SettingsChanged(bool hidingChanged);
    void SwitchEmulation(EmulationTarget target);
    /// <summary>Activates a profile from the list in <see cref="Profile"/>, empty for the default settings.</summary>
    void SwitchGame(string id);
    /// <summary>Shows a preview until it is replaced or <see cref="LightPreview.None"/> is set.</summary>
    void Show(LightPreview light);
    void Identify();
    void ResetLight();

    /// <summary>Backs up the current calibration before a new one replaces it.</summary>
    void BackUpCalibration();
    void Test(RemoteTest test);
    void Play(TestTone tone);
    /// <summary>Stops running tests, sounds and measurements when the phone no longer shows them.</summary>
    void StopTest();

    RemoteGyro Gyro { get; }
    void Calibrate(GyroAction action);
    RemoteHealth Health { get; }

    /// <summary>Result of <see cref="ReadUsage"/>, null before that.</summary>
    RemoteUsage? Usage { get; }
    void ReadUsage();
    LinkHistory Link { get; }

    /// <summary>Adds, renames, copies or removes a profile.</summary>
    void EditProfiles(ProfileEdit edit);
    void Switch(RemotePower power);

    RemotePaint Paint { get; }
    void EditPaint(RemotePaint paint);
}

public interface IRemoteHost
{
    string Name { get; }
    IReadOnlyList<IRemotePad> Pads { get; }
    /// <summary>Default controller until the phone selects another one.</summary>
    IRemotePad? Selected { get; }

    /// <summary>The OBS overlay, shared by all controllers.</summary>
    RemoteOverlay Overlay { get; }
    void EditOverlay(OverlaySettings settings);
}
