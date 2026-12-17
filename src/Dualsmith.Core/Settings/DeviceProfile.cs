// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Calibration;

namespace Dualsmith.Core.Settings;

/// <summary>Stick settings that depend on the game and not on the hardware.</summary>
public sealed record StickFeel(
    DeadzoneType DeadzoneType,
    double InnerDeadzone,
    double OuterDeadzone,
    double AntiDeadzone,
    ResponseCurve Curve,
    double CurveStrength,
    double Sensitivity,
    bool CircleToSquare,
    bool InvertX,
    bool InvertY)
{
    public static StickFeel From(StickSettings s) => new(
        s.DeadzoneType,
        s.InnerDeadzone,
        s.OuterDeadzone,
        s.AntiDeadzone,
        s.Curve,
        s.CurveStrength,
        s.Sensitivity,
        s.CircleToSquare,
        s.InvertX,
        s.InvertY);

    public void CopyTo(StickSettings s)
    {
        s.DeadzoneType = DeadzoneType;
        s.InnerDeadzone = InnerDeadzone;
        s.OuterDeadzone = OuterDeadzone;
        s.AntiDeadzone = AntiDeadzone;
        s.Curve = Curve;
        s.CurveStrength = CurveStrength;
        s.Sensitivity = Sensitivity;
        s.CircleToSquare = CircleToSquare;
        s.InvertX = InvertX;
        s.InvertY = InvertY;
    }
}

public sealed record TriggerFeel(double Deadzone, double OuterDeadzone, ResponseCurve Curve, double CurveStrength)
{
    public static TriggerFeel From(TriggerSettings t) => new(t.Deadzone, t.OuterDeadzone, t.Curve, t.CurveStrength);

    public void CopyTo(TriggerSettings t)
    {
        t.Deadzone = Deadzone;
        t.OuterDeadzone = OuterDeadzone;
        t.Curve = Curve;
        t.CurveStrength = CurveStrength;
    }
}

/// <summary>Settings that can differ per game.</summary>
public sealed class ProfileSettings
{
    public LightingSettings Lighting { get; set; } = new();
    public TrackpadSettings Trackpad { get; set; } = new();
    public EmulationSettings Emulation { get; set; } = new();
    public StickFeel? LeftStick { get; set; }
    public StickFeel? RightStick { get; set; }
    public TriggerFeel? LeftTrigger { get; set; }
    public TriggerFeel? RightTrigger { get; set; }
    /// <summary>Emulation used by this profile, "None" = the real controller.</summary>
    public EmulationTarget Runs { get; set; }
}

public sealed class GameProfile
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>File names like "game.exe" that activate the profile.</summary>
    public List<string> Programs { get; set; } = [];
    /// <summary>Icon code, picture file name, or empty for the icon of the game.</summary>
    public string Icon { get; set; } = "";
    /// <summary>Outdated while the profile is active, since it is edited in place then.</summary>
    public ProfileSettings Settings { get; set; } = new();
}

/// <summary>Gyroscope bias in degrees per second. Belongs to the controller, not to a profile.</summary>
public sealed class GyroCalibration
{
    /// <summary>Recalibrates automatically whenever the controller lies still.</summary>
    public bool Automatic { get; set; } = true;
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    /// <summary>Null if never measured.</summary>
    public DateTime? At { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public System.Numerics.Vector3 Bias => new(X, Y, Z);

    public void Set(System.Numerics.Vector3 bias, DateTime? at)
    {
        X = bias.X;
        Y = bias.Y;
        Z = bias.Z;
        At = at;
    }
}

public sealed class DeviceProfile
{
    public string Name { get; set; } = "";
    /// <summary>Last colour code read from the controller, see BodyColor.</summary>
    public string BodyColor { get; set; } = "";
    /// <summary>Skin chosen for this controller, see <see cref="AppSettings.GetSkinId"/>. Null if not set.</summary>
    public string? Skin { get; set; }
    public LightingSettings Lighting { get; set; } = new();
    public ChargingSettings Charging { get; set; } = new();
    public AudioSettings Audio { get; set; } = new();
    public TrackpadSettings Trackpad { get; set; } = new();
    public StickSettings LeftStick { get; set; } = new();
    public StickSettings RightStick { get; set; } = new();
    /// <summary>Whether both sticks share their settings. Null = not chosen, derived from the settings.</summary>
    public bool? SameSticks { get; set; }
    public TriggerSettings LeftTrigger { get; set; } = new();
    public TriggerSettings RightTrigger { get; set; } = new();
    public EmulationSettings Emulation { get; set; } = new();
    public ShortcutSettings Shortcuts { get; set; } = new();
    public GyroCalibration Gyro { get; set; } = new();

    /// <summary>Selected emulation, see <see cref="ProfileSettings.Runs"/>.</summary>
    public EmulationTarget Runs { get; set; }
    public List<GameProfile> Games { get; set; } = [];
    /// <summary>Id of the active profile, empty for the default settings.</summary>
    public string ActiveGame { get; set; } = "";
    /// <summary>Icon of the default settings, see <see cref="GameProfile.Icon"/>.</summary>
    public string UsualIcon { get; set; } = "";
    /// <summary>Default settings, stored here while a profile is active.</summary>
    public ProfileSettings? Usual { get; set; }
}
