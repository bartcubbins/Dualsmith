// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using Dualsmith.Core.Remote;

namespace Dualsmith.Core.Settings;

/// <summary>
/// Switches between the default settings and game profiles. The active settings objects are updated in place, so there
/// is a single place to change them. Inactive profiles are edited using <see cref="ProfileDraft"/>.
/// </summary>
public static class GameProfiles
{
    public static GameProfile? Find(DeviceProfile p, string id) =>
        id == "" ? null : p.Games.FirstOrDefault(g => g.Id == id);

    // The settings in use. Not a copy, so only for reading.
    private static ProfileSettings InUse(DeviceProfile p) => new()
    {
        Lighting = p.Lighting,
        Trackpad = p.Trackpad,
        Emulation = p.Emulation,
        LeftStick = StickFeel.From(p.LeftStick),
        RightStick = StickFeel.From(p.RightStick),
        LeftTrigger = TriggerFeel.From(p.LeftTrigger),
        RightTrigger = TriggerFeel.From(p.RightTrigger),
        Runs = p.Runs,
    };

    /// <summary>Copies the active settings.</summary>
    public static ProfileSettings GetCopy(DeviceProfile p) => Copy(InUse(p));

    /// <summary>Settings of a profile, active or not. Read-only.</summary>
    public static ProfileSettings Read(DeviceProfile p, string id) => GetSettings(p, id) ?? InUse(p);

    private static ProfileSettings Copy(ProfileSettings s) =>
        JsonSerializer.Deserialize(
            JsonSerializer.SerializeToUtf8Bytes(s, AppJson.Default.ProfileSettings), AppJson.Default.ProfileSettings)!;

    internal static void Assign(ProfileSettings settings, DeviceProfile p)
    {
        var s = Copy(settings);
        new RemoteProfile { Lighting = s.Lighting, Trackpad = s.Trackpad, Emulation = s.Emulation }.CopyTo(p);
        s.LeftStick?.CopyTo(p.LeftStick);
        s.RightStick?.CopyTo(p.RightStick);
        s.LeftTrigger?.CopyTo(p.LeftTrigger);
        s.RightTrigger?.CopyTo(p.RightTrigger);
        p.Runs = s.Runs;
    }

    public static ProfileSettings? GetSettings(DeviceProfile p, string id) =>
        id == p.ActiveGame ? null
            : Find(p, id) is { } game ? game.Settings
            : p.Usual;

    /// <param name="id">Empty for the default settings.</param>
    /// <returns>False if it is already active.</returns>
    public static bool Activate(DeviceProfile p, string id)
    {
        if (Find(p, id) == null)
        {
            id = "";
        }

        if (id == p.ActiveGame) return false;

        var now = GetCopy(p);
        if (p.ActiveGame == "")
        {
            p.Usual = now;
        }
        else if (Find(p, p.ActiveGame) is { } old)
        {
            old.Settings = now;
        }

        if ((Find(p, id)?.Settings ?? p.Usual) is { } next)
        {
            Assign(next, p);
        }

        p.ActiveGame = id;
        if (id == "")
        {
            p.Usual = null;
        }

        return true;
    }

    internal static string NewId() => Guid.NewGuid().ToString("N")[..8];

    /// <summary>Creates a profile from the active settings.</summary>
    public static GameProfile Add(DeviceProfile p, string name)
    {
        var game = new GameProfile { Id = NewId(), Name = name, Settings = GetCopy(p) };
        // Copy on write, another thread may be reading the list.
        p.Games = [.. p.Games, game];
        return game;
    }

    /// <summary>
    /// Copies a profile and inserts it after the original. Assigned games are not copied, since a game can only
    /// activate one profile.
    /// </summary>
    /// <param name="id">Empty to copy the default settings, even while another profile is active.</param>
    public static GameProfile Duplicate(DeviceProfile p, string id, string name)
    {
        var game = new GameProfile { Id = NewId(), Name = name, Settings = Copy(Read(p, id)) };
        // Copy on write, another thread may be reading the list.
        var games = p.Games.ToList();
        games.Insert(games.FindIndex(g => g.Id == id) + 1, game);
        p.Games = games;

        return game;
    }

    public static void Remove(DeviceProfile p, string id)
    {
        if (p.ActiveGame == id)
        {
            Activate(p, "");
        }

        p.Games = [.. p.Games.Where(g => g.Id != id)];
    }

    /// <summary>Profile activated by this program, or null.</summary>
    public static GameProfile? For(IEnumerable<GameProfile> games, string program) =>
        program == ""
            ? null
            : games.FirstOrDefault(g => g.Programs.Contains(program, StringComparer.OrdinalIgnoreCase));
}

/// <summary>A program with a window. The default value means none.</summary>
public readonly record struct FrontProgram(int Process, string Name)
{
    /// <summary>Never null, also in the default value.</summary>
    public string Name { get => field ?? ""; init; } = Name;
}

/// <summary>
/// Selects the active profile: the one of the running game or the user's choice. A game keeps its profile until it
/// exits, even if it loses focus.
/// </summary>
public sealed class GameSwitch
{
    // Some games restart themselves.
    private const double GoneSeconds = 4;

    private FrontProgram _game;
    private string _gameId = "";
    // Selected manually while the game is running.
    private string? _instead;
    private string _usual = "";
    private double? _goneAt;

    /// <summary>Selected by the user. While a game is running, it only applies until the game exits.</summary>
    public void Choose(string id)
    {
        if (_gameId != "")
        {
            _instead = id;
        }
        else
        {
            _usual = id;
        }
    }

    /// <returns>Id of the profile that should be active, empty for the default settings.</returns>
    public string Step(double time, FrontProgram front, Func<int, bool> isRunning, IReadOnlyList<GameProfile> games)
    {
        if (_gameId != "" && games.All(g => g.Id != _gameId))
        {
            ClearChoices();
        }

        if (GameProfiles.For(games, front.Name) is { } game && (front.Process != _game.Process || game.Id != _gameId))
        {
            // The same game with a new process.
            if (game.Id != _gameId)
            {
                _instead = null;
            }

            _game = front;
            _gameId = game.Id;
            _goneAt = null;
        }

        if (_gameId != "")
        {
            // Its programs may have changed in the meantime.
            var mine = GameProfiles.For(games, _game.Name)?.Id == _gameId;
            if (mine && isRunning(_game.Process))
            {
                _goneAt = null;
            }
            else if (time - (_goneAt ??= time) >= GoneSeconds || !mine)
            {
                ClearChoices();
            }
        }

        var id = _gameId == "" ? _usual : _instead ?? _gameId;
        return games.Any(g => g.Id == id) ? id : "";
    }

    private void ClearChoices()
    {
        _game = default;
        _gameId = "";
        _instead = null;
        _goneAt = null;
    }
}
