// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.RegularExpressions;
using Dualsmith.Core;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

/// <summary>A group of settings in a profile.</summary>
/// <param name="Page">Page with these settings.</param>
/// <param name="Color">Colour of the light, if the effect has one.</param>
public sealed record GamePart(string Page, string Glyph, string Title, string State, Rgb? Color = null)
{
    public bool HasColor => Color != null;
    public Rgb Shade => Color ?? default;

    /// <summary>Screen reader text.</summary>
    public string Spoken => $"{Loc.T(Title)}: {Loc.T(State)}";
}

/// <summary>A profile in the list.</summary>
/// <param name="Id">Empty for the default settings.</param>
/// <param name="State">Short description of when it is active.</param>
/// <param name="Icon">See <see cref="GameProfile.Icon"/>.</param>
public sealed record GameRow(
    string Id,
    Setting<string> Name,
    Setting<string> Icon,
    IReadOnlyList<string> Programs,
    bool IsOn,
    string State,
    IReadOnlyList<GamePart> Parts)
{
    public bool IsUsual => Id == "";

    /// <summary>Screen reader text.</summary>
    public string Spoken => $"{Name.Value}, {Loc.T(State)}";
}

/// <summary>Game profiles: the active one, the selected one and editing.</summary>
public sealed class GamesViewModel : ObservableObject
{
    public const int LongestName = 40;

    /// <summary>Icon codes to choose from.</summary>
    public static readonly string[] Signs =
        [
            "E7FC", "E804", "E709", "E805", "E7C1", "EA18", "E945", "EB51", "E734", "E8D6", "E714", "E774", "E706",
            "E708",
            "EA86", "E80F", "E8F1", "E7F4"
        ];

    /// <summary>Icon code, or null if the profile uses a picture or the icon of its game.</summary>
    public static string? GetSign(string icon) =>
        Signs.Contains(icon) ? ((char)Convert.ToInt32(icon, 16)).ToString() : null;

    private readonly DeviceProfile _p;
    private readonly Func<string, Task> _choose;
    private readonly Action _save;
    private string? _wanted;
    private string _shown = "";

    /// <summary>The first entry stands for the default settings.</summary>
    public (string Id, string Name)[] Choices => [("", "games.Usual"), .. _p.Games.Select(g => (g.Id, g.Name))];

    /// <summary>Active profile, or the one being activated.</summary>
    public Setting<string> Active { get; }
    public bool IsSwitching { get; private set => SetProperty(ref field, value); }
    public bool HasGames => _p.Games.Count > 0;

    public GameRow[] Games => [.. _p.Games.Select(CreateRow)];

    /// <summary>Default settings and all profiles.</summary>
    public GameRow[] All => [CreateDefaultRow(), .. Games];

    /// <summary>Id of the profile shown on the page, which may not be active.</summary>
    public string Selected { get; set => SetProperty(ref field, value); }

    /// <param name="choose">Activates a profile, empty for the default settings.</param>
    public GamesViewModel(DeviceProfile p, Func<string, Task> choose, Action save)
    {
        _p = p;
        _choose = choose;
        _save = save;
        Selected = p.ActiveGame;
        Active = new Setting<string>(() => _wanted ?? p.ActiveGame, v => _ = Choose(v));
        _shown = State();
    }

    private static string Short(string name) =>
        name.Trim() is var n && n.Length > LongestName ? n[..LongestName].TrimEnd() : n;

    /// <summary>
    /// Suggests a profile name from a window title. Long titles usually end with the program name, for example "Page -
    /// Browser".
    /// </summary>
    public static string CleanTitle(string title)
    {
        title = title.Trim();
        if (title.Length <= LongestName) return title;

        var last = title.Split(
            [" - ", " \u2013 ", " \u2014 ", " | "],
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)[^1];
        if (last.Length <= LongestName) return last;

        var end = title.LastIndexOf(' ', LongestName);
        return end > 0 ? title[..end].TrimEnd(' ', ',', ':', '-') : Short(title);
    }

    private GameRow CreateDefaultRow() => new(
        "",
        new Setting<string>(() => Loc.T("games.Usual"), _ => { }),
        new Setting<string>(() => _p.UsualIcon, v => _p.UsualIcon = v, Saved),
        [],
        _p.ActiveGame == "",
        _p.ActiveGame == "" ? "games.UsualIsOn" : "games.UsualWhen",
        Parts(""));

    private GameRow CreateRow(GameProfile g)
    {
        var isOn = g.Id == _p.ActiveGame;
        var state = isOn ? "games.IsOnNow"
            : g.Programs.Count == 0 ? "games.ByHand"
            : string.Join(", ", g.Programs);
        return new(
            g.Id,
            new Setting<string>(() => g.Name, v => g.Name = Short(v), () =>
            {
                _save();
                // Do not recreate the text box while the user is typing.
                _shown = State();
            }),
            new Setting<string>(() => g.Icon, v => g.Icon = v, Saved),
            g.Programs,
            isOn,
            state,
            Parts(g.Id));
    }

    private GamePart[] Parts(string id)
    {
        var s = GameProfiles.Read(_p, id);
        var light = s.Lighting;
        var now = new EmulationSummary(s.Emulation);
        var parts = new List<GamePart>
        {
            new("lighting", "\uE706", "tray.Light", LightingViewModel.Modes.First(m => m.Value == light.Mode).Text,
                LightEffects.UsesColor(light.Mode) ? new Rgb(light.Color.R, light.Color.G, light.Color.B) : null),
            new(
                "emulation",
                "\uE7FC",
                "tray.GamesSee",
                s.Runs == EmulationTarget.None
                    ? "DualSense"
                    : EmulationViewModel.Choices.First(c => c.Target == s.Runs).Name),
            new("emulation", "\uE8AB", "emulation.Buttons", now.Buttons),
            new("emulation", "\uE7C2", "common.Sticks", now.Sticks),
            new("emulation", "\uE7AD", "emulation.Gyroscope", now.Gyro),
            new("emulation", "\uE9E9", "common.AdaptiveTriggers", now.Triggers),
            new("trackpad", "\uEFA5", "common.TouchpadAsAMouse", s.Trackpad.Enabled ? "games.On" : "common.Off"),
        };

        if (s.LeftStick is { } feel)
        {
            var curve = Loc.T(StickViewModel.Curves.First(c => c.Item1 == feel.Curve).Item2).ToLowerInvariant();
            parts.Insert(
                4,
                new(
                    "calibration",
                    "\uE9D2",
                    "games.StickResponse",
                    Loc.F("games.DeadZoneAndCurve", $"{feel.InnerDeadzone * 100:0}%", curve)));
        }

        return [.. parts];
    }

    public async Task Choose(string id)
    {
        if (IsSwitching) return;

        _wanted = id;
        IsSwitching = true;

        try
        {
            await _choose(id);
        }
        finally
        {
            _wanted = null;
            IsSwitching = false;
        }

        Changed();
    }

    // The visible state of the list, to detect changes.
    private string State() => string.Join('\n', All.Select(g =>
    {
        var programs = string.Join('|', g.Programs);
        var parts = string.Join('|', g.Parts.Select(p => $"{p.State} {p.Color}"));
        return $"{g.Id} {g.Name.Value} {g.IsOn} {g.Icon.Value} {programs} {parts}";
    }));

    private void Changed()
    {
        _shown = State();
        Active.Refresh();
        OnPropertyChanged("");
    }

    /// <summary>Picks up changes made by a game, a shortcut or the phone.</summary>
    public void Update()
    {
        if (!IsSwitching && State() != _shown)
        {
            Changed();
        }
    }

    /// <param name="name">Window title or file name, empty for a numbered name.</param>
    /// <param name="program">File name of the game, or empty for a profile that is only activated manually.</param>
    public void Add(string name, string program = "")
    {
        name = CleanTitle(name);
        var game = GameProfiles.Add(_p, name == "" ? Loc.F("games.NewName", _p.Games.Count + 1) : name);
        Selected = game.Id;

        if (program != "")
        {
            AddProgram(game.Id, program);
        }
        else
        {
            Saved();
        }
    }

    /// <summary>Creates a copy with the same settings and icon, without activating it.</summary>
    /// <param name="id">Empty for the default settings.</param>
    /// <param name="icons">Folder with the profile icons.</param>
    public void Duplicate(string id, string icons)
    {
        var from = GameProfiles.Find(_p, id);
        var icon = from?.Icon ?? _p.UsualIcon;

        // The icon is deleted with its profile, so the copy needs its own file.
        if (icon.StartsWith(ProfileFile.OwnPicture, StringComparison.Ordinal))
        {
            var picture = Path.Combine(icons, Path.GetFileName(icon));
            icon = "";

            if (File.Exists(picture))
            {
                icon = $"{ProfileFile.OwnPicture}{Guid.NewGuid():N}.png";
                File.Copy(picture, Path.Combine(icons, icon));
            }
        }

        var copy = GameProfiles.Duplicate(_p, id, GetCopyName(from?.Name ?? Loc.T("games.Usual")));
        copy.Icon = icon;
        Selected = copy.Id;
        Saved();
    }

    // "Race - copy", then "Race - copy 2", also for a copy of a copy. Long names are truncated before the suffix.
    private string GetCopyName(string name)
    {
        var mark = " - " + Loc.T("games.CopyMark");
        name = Regex.Replace(name, $@"(?<=.)({Regex.Escape(mark)}( \d+)?)+$", "");

        for (var i = 1; ; i++)
        {
            var end = mark + (i == 1 ? "" : " " + i);
            var one = name[..Math.Min(name.Length, LongestName - end.Length)].TrimEnd() + end;
            if (_p.Games.All(g => g.Name != one)) return one;
        }
    }

    /// <param name="icons">Folder with the profile icons.</param>
    public void Export(string id, string path, string icons) => ProfileFile.Export(path, _p, id, icons);

    /// <summary>Imports a profile without activating it.</summary>
    /// <returns>Games that already belong to another profile and therefore stay there.</returns>
    public string[] Import(string path, string icons)
    {
        var (game, picture) = ProfileFile.Read(path);
        string[] taken = [.. game.Programs.Where(p => GameProfiles.For(_p.Games, p) != null)];
        game.Programs = [.. game.Programs.Except(taken)];
        game.Name = Short(game.Name.ReplaceLineEndings(" ")) is { Length: > 0 } name
            ? name
            : Loc.F("games.NewName", _p.Games.Count + 1);

        if (GetSign(game.Icon) == null)
        {
            game.Icon = "";
        }

        if (picture != null)
        {
            game.Icon = $"{ProfileFile.OwnPicture}{Guid.NewGuid():N}.png";
            Directory.CreateDirectory(icons);
            File.WriteAllBytes(Path.Combine(icons, game.Icon), picture);
        }

        // Copy on write, another thread may be reading the list.
        _p.Games = [.. _p.Games, game];
        Selected = game.Id;
        Saved();

        return taken;
    }

    public void AddProgram(string id, string program)
    {
        // A game can only activate one profile.
        foreach (var g in _p.Games)
        {
            var others = g.Programs.Where(p => !p.Equals(program, StringComparison.OrdinalIgnoreCase));
            g.Programs = g.Id == id ? [.. others, program] : [.. others];
        }

        Saved();
    }

    public void RemoveProgram(string id, string program)
    {
        if (GameProfiles.Find(_p, id) is not { } game) return;

        game.Programs = [.. game.Programs.Where(p => p != program)];
        Saved();
    }

    public async Task Remove(string id)
    {
        if (_p.ActiveGame == id)
        {
            await Choose("");
        }

        GameProfiles.Remove(_p, id);
        if (Selected == id)
        {
            Selected = "";
        }

        Saved();
    }

    private void Saved()
    {
        _save();
        Changed();
    }
}
