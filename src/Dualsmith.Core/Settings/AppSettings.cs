// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json.Serialization;
using Dualsmith.Pad3D;

namespace Dualsmith.Core.Settings;

/// <summary>Input that rotates the 3D model on the tester page, besides the mouse.</summary>
public enum ModelTurn { None, Tilt, Stick }

public enum NoticeCorner { BottomRight, BottomLeft, TopRight, TopLeft }

/// <summary>Direction from which notifications slide in.</summary>
public enum NoticeWay { Side, Edge }

/// <summary>Notification sound: the app's own or the system default.</summary>
public enum NoticeTone { Own, System }

/// <summary>Window position in screen pixels.</summary>
public sealed record WindowPlace(int X, int Y, int Width, int Height, bool Maximized)
{
    /// <summary>Moves the window so that its title bar is reachable on this monitor.</summary>
    /// <param name="area">Work area of the monitor.</param>
    public WindowPlace Fit((int X, int Y, int Width, int Height) area)
    {
        // Invisible window borders extend slightly beyond the screen.
        const int grip = 200, title = 48, edge = 12;
        var w = Math.Min(Width, area.Width + 2 * edge);
        var h = Math.Min(Height, area.Height + 2 * edge);

        return this with
        {
            Width = w,
            Height = h,
            X = Math.Clamp(X, area.X - Math.Max(edge, w - grip), area.X + area.Width - grip),
            Y = Math.Clamp(Y, area.Y - edge, area.Y + area.Height - title),
        };
    }
}

/// <summary>A paired phone.</summary>
public sealed class RemotePhone
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Stored as a hash, so the settings file does not grant access.</summary>
    public byte[] KeyHash { get; set; } = [];
}

public sealed class RemoteSettings
{
    /// <summary>Off until the user enables it.</summary>
    public bool Enabled { get; set; }
    public int Port { get; set; } = Ports.Phones;
    public List<RemotePhone> Phones { get; set; } = [];
}

/// <summary>Settings of the connection chart.</summary>
public sealed class LinkChartSettings
{
    public const int UsualPointMs = 1000, UsualSeconds = 120;

    /// <summary>Interval between two points.</summary>
    public int PointMs { get; set; } = UsualPointMs;
    /// <summary>Visible time span.</summary>
    public int Seconds { get; set; } = UsualSeconds;
}

/// <summary>How the overlay model follows the controller.</summary>
public enum OverlayTurn { Still, Gentle, Full }

/// <summary>Highlight colour of pressed buttons in the overlay.</summary>
public enum OverlayHighlight { Usual, Lightbar, Own }

/// <summary>Settings of the OBS overlay.</summary>
public sealed class OverlaySettings
{
    public bool Enabled { get; set; }
    /// <summary>Only changed on the PC, see <see cref="Remote.RemotePads.EditOverlay"/>.</summary>
    public int Port { get; set; } = Ports.Overlay;
    public OverlayTurn Turn { get; set; } = OverlayTurn.Gentle;
    /// <summary>Skin of the model, see OverlayTheme. "app" = same as in the app.</summary>
    public string Theme { get; set; } = "app";
    public const int UsualHighlight = 0x0078F2;
    public OverlayHighlight Highlight { get; set; }
    /// <summary>0xRRGGBB, for <see cref="OverlayHighlight.Own"/>.</summary>
    public int HighlightColor { get; set; } = 0xFF8A1F;
    /// <summary>Glow and shadow behind the controller.</summary>
    public bool Glow { get; set; } = true;
    /// <summary>Lightbar and player LEDs of the model.</summary>
    public bool Lights { get; set; } = true;
}

/// <summary>A demo controller. Changing the connection type or colour reconnects it.</summary>
public sealed class DemoPadSettings
{
    /// <summary>Value of the setting that means "custom list".</summary>
    public const int Own = -1;

    public bool IsBluetooth { get; set; }
    /// <summary>See BodyColor.</summary>
    public string Color { get; set; } = "05";
    /// <summary>In percent. The controller only reports steps of ten.</summary>
    public int Battery { get; set; } = 75;
    public bool IsCharging { get; set; } = true;
    /// <summary>Whether it moves its sticks and presses buttons.</summary>
    public bool Moves { get; set; } = true;
    /// <summary>Resting offset of the sticks, 1 = at the edge.</summary>
    public double Drift { get; set; } = 0.02;

    /// <summary>Defaults without a custom list.</summary>
    public static readonly DemoPadSettings[] Usual =
    [
        new(), new() { IsBluetooth = true, Color = "02", Battery = 45, IsCharging = false }
    ];

    public DemoPadSettings Copy() => (DemoPadSettings)MemberwiseClone();
}

/// <summary>State of <see cref="Updates"/>. The phone stores it separately from the PC settings.</summary>
public interface IUpdateMemory
{
    /// <summary>How often to check GitHub for updates.</summary>
    UpdateInterval UpdatesEvery { get; }

    /// <summary>UTC.</summary>
    DateTime UpdatesLookedAt { get; set; }

    /// <summary>Result of the last check: this version and all newer ones, newest first.</summary>
    AppRelease[] Releases { get; set; }

    /// <summary>Last version the user was notified about.</summary>
    string ToldVersion { get; set; }
}

public sealed class AppSettings : IUpdateMemory
{
    public string Theme { get; set; } = "Default";
    /// <summary>"acrylic" or "mica".</summary>
    public string Backdrop { get; set; } = "acrylic";
    /// <summary>Transparency of the acrylic, 0 to 1.</summary>
    public double AcrylicClarity { get; set; } = 0.5;
    /// <summary>"auto" or the name of a file in Locales.</summary>
    public string Language { get; set; } = "auto";
    /// <summary>For slow PCs: a static picture instead of the 3D model, no animations, fewer updates.</summary>
    public bool SimpleMode { get; set; }
    /// <summary>Seasonal decoration on the home page, see Snow.</summary>
    public bool Snow { get; set; } = true;

    public UpdateInterval UpdatesEvery { get; set; }
    public DateTime UpdatesLookedAt { get; set; }
    public AppRelease[] Releases { get; set; } = [];
    public string ToldVersion { get; set; } = "";
    /// <summary>Last check for driver updates. The versions are stored by driver name.</summary>
    public DateTime DriversLookedAt { get; set; }
    public Dictionary<string, string> NewestDrivers { get; set; } = new();

    // Notifications.
    public bool NotifyConnection { get; set; } = true;
    public bool NotifyBattery { get; set; } = true;
    public bool NotifyGames { get; set; } = true;
    public bool NotifyPhones { get; set; } = true;
    public bool NotifyMicrophone { get; set; } = true;
    /// <summary>Master switch, on if any notification is enabled.</summary>
    [JsonIgnore]
    public bool Notifies
    {
        get => NotifyConnection || NotifyBattery || NotifyGames || NotifyPhones || NotifyMicrophone;
        set => NotifyConnection = NotifyBattery = NotifyGames = NotifyPhones = NotifyMicrophone = value;
    }

    public bool NotifySound { get; set; } = true;
    public NoticeTone NoticeTone { get; set; }
    public NoticeCorner NoticeCorner { get; set; }
    public NoticeWay NoticeWay { get; set; }

    /// <summary>While the window is in front, the controller navigates the app and not the game.</summary>
    public bool PadControlsApp { get; set; } = true;
    /// <summary>A short press of PS shows or hides the window and is not passed on to the game.</summary>
    public bool PsOpensApp { get; set; }

    /// <summary>Minutes without use before a Bluetooth controller is switched off, 0 = never.</summary>
    public int IdleMinutes { get; set; } = 15;

    /// <summary>Frame rate limit of the 3D view, 0 = monitor refresh rate.</summary>
    public int PadFps { get; set; }

    public ModelTurn ModelTurn { get; set; } = ModelTurn.Tilt;
    public LinkChartSettings LinkChart { get; set; } = new();

    /// <summary>The user has clicked a part of the controller, so the hint is no longer needed.</summary>
    public bool KnowsPadMenu { get; set; }

    /// <summary>
    /// Default skin for controllers without one in <see cref="DeviceProfile.Skin"/>. "auto" = closest to the real
    /// controller.
    /// </summary>
    public string PadSkin { get; set; } = "auto";
    /// <summary>Lighting of the 3D view, see PadScene.</summary>
    public string Scene { get; set; } = "studio";
    /// <summary>Custom skins. The list is replaced and never modified, because other threads read it.</summary>
    public List<PadSkin> OwnSkins { get; set; } = [];

    /// <summary>Looks in the custom and built-in skins, falls back to white.</summary>
    public PadSkin FindSkin(string? id) =>
        OwnSkins.FirstOrDefault(s => s.Id == id)
            ?? Pad3D.PadSkin.Find(id);

    /// <summary>Skin id of this controller, or "auto". The id may refer to a custom skin that was deleted.</summary>
    /// <param name="pad">Null if no controller is connected.</param>
    public string GetSkinId(DeviceProfile? pad)
    {
        var id = pad?.Skin ?? PadSkin;
        return OwnSkins.Any(s => s.Id == id) || Pad3D.PadSkin.All.Any(s => s.Id == id) ? id : Pad3D.PadSkin.Auto;
    }

    /// <param name="real">Skin closest to the real colour, for "auto".</param>
    public PadSkin GetSkin(DeviceProfile? pad, PadSkin real) =>
        GetSkinId(pad) is var id && id == Pad3D.PadSkin.Auto ? real : FindSkin(id);

    /// <summary>Icon style of the navigation pane, see NavSigns.</summary>
    public string NavLook { get; set; } = "lines";
    /// <summary>Key of the controller the user selected last. It is selected again when it connects.</summary>
    public string? ChosenPad { get; set; }
    /// <summary>
    /// Number of demo controllers. <see cref="DemoPadSettings.Own"/> uses the custom list, which is replaced and never
    /// modified.
    /// </summary>
    public int DemoPads { get; set; }
    public List<DemoPadSettings> OwnDemoPads { get; set; } = [];
    /// <summary>Start minimised to the tray when launched by Windows.</summary>
    public bool StartInTray { get; set; } = true;
    /// <summary>Closing the window keeps the app running in the tray.</summary>
    public bool CloseToTray { get; set; } = true;
    /// <summary>Null before the window was first shown.</summary>
    public WindowPlace? Window { get; set; }
    public RemoteSettings Remote { get; set; } = new();
    public OverlaySettings Overlay { get; set; } = new();
    /// <summary>Keeps the haptics of games out of recordings and streams, see <see cref="IRecorders"/>.</summary>
    public bool MuteHapticsInRecordings { get; set; }
    public Dictionary<string, DeviceProfile> Profiles { get; set; } = new();
}
