// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Settings;

/// <summary>
/// Edits a profile while another one is active. Has the same structure as the active settings, so all pages can work
/// with it, but nothing is sent to the controller. Settings shared by all profiles (charging, sound, shortcuts,
/// gyroscope) are edited directly.
/// </summary>
public sealed class ProfileDraft
{
    private readonly DeviceProfile _owner;
    private readonly Action _save;

    /// <summary>Empty for the default settings.</summary>
    public string Id { get; }

    /// <summary>Profile the pages show and edit.</summary>
    public DeviceProfile Profile { get; }

    public ProfileDraft(DeviceProfile owner, string id, Action save)
    {
        _owner = owner;
        _save = save;
        Id = id;
        Profile = new DeviceProfile
        {
            Name = owner.Name,
            BodyColor = owner.BodyColor,
            Charging = owner.Charging,
            Audio = owner.Audio,
            Shortcuts = owner.Shortcuts,
            Gyro = owner.Gyro,
            SameSticks = owner.SameSticks,
            LeftStick = owner.LeftStick.Clone(),
            RightStick = owner.RightStick.Clone(),
            LeftTrigger = owner.LeftTrigger.Clone(),
            RightTrigger = owner.RightTrigger.Clone(),
        };
        GameProfiles.Assign(GameProfiles.Read(owner, id), Profile);
        Profile.Emulation.Normalize();
    }

    /// <summary>
    /// Writes the changes back. They apply immediately if a game has activated the profile meanwhile.
    /// </summary>
    public void Save()
    {
        // Calibration data belongs to the controller, not to a profile.
        foreach (var (from, to) in new[]
        {
            (Profile.LeftStick, _owner.LeftStick),
            (Profile.RightStick, _owner.RightStick)
        })
        {
            (to.Algorithm, to.Calibration) = (from.Algorithm, from.Calibration);
        }

        foreach (var (from, to) in new[]
        {
            (Profile.LeftTrigger, _owner.LeftTrigger),
            (Profile.RightTrigger, _owner.RightTrigger)
        })
        {
            (to.RawMin, to.RawMax) = (from.RawMin, from.RawMax);
        }

        _owner.SameSticks = Profile.SameSticks;

        var now = GameProfiles.GetCopy(Profile);
        if (Id == _owner.ActiveGame)
        {
            GameProfiles.Assign(now, _owner);
        }
        else if (GameProfiles.Find(_owner, Id) is { } game)
        {
            game.Settings = now;
        }
        else if (Id == "")
        {
            _owner.Usual = now;
        }

        _save();
    }
}
