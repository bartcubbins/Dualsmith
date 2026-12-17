// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;

namespace Dualsmith.Core.Settings;

/// <summary>Export format of a single profile. Contains no data about the controller or the computer.</summary>
public sealed class ProfileFile
{
    /// <summary>File name prefix of custom profile pictures.</summary>
    public const string OwnPicture = "own-";

    private const string Mark = "Dualsmith profile";
    private const long MaxBytes = 10_000_000;
    private const int MaxPrograms = 20;
    // Far beyond any valid setting.
    private const double BiggestNumber = 10_000;

    /// <summary>Identifies the file type.</summary>
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public List<string> Programs { get; set; } = [];
    /// <summary>Icon code, empty for a picture or the icon of the game.</summary>
    public string Icon { get; set; } = "";
    public byte[]? Picture { get; set; }
    public ProfileSettings? Settings { get; set; }

    /// <param name="icons">Folder with the profile icons.</param>
    public static void Export(string path, DeviceProfile p, string id, string icons)
    {
        var game = GameProfiles.Find(p, id) ?? throw new ArgumentException(id);
        var file = new ProfileFile
        {
            Kind = Mark,
            Name = game.Name,
            Programs = game.Programs,
            Settings = GameProfiles.Read(p, id)
        };

        if (!game.Icon.StartsWith(OwnPicture, StringComparison.Ordinal))
        {
            file.Icon = game.Icon;
        }
        else if (Path.Combine(icons, Path.GetFileName(game.Icon)) is var picture && File.Exists(picture))
        {
            file.Picture = File.ReadAllBytes(picture);
        }

        SafeFile.Write(path, JsonSerializer.Serialize(file, AppJson.Default.ProfileFile));
    }

    /// <summary>
    /// Reads an exported profile. The file is untrusted, so everything is validated. Throws with a user-facing message
    /// if it is not valid.
    /// </summary>
    /// <returns>A new profile that has not been added to a list yet, and its icon.</returns>
    public static (GameProfile Game, byte[]? Picture) Read(string path)
    {
        try
        {
            var file = new FileInfo(path).Length <= MaxBytes
                ? JsonSerializer.Deserialize(File.ReadAllText(path), AppJson.Default.ProfileFile)
                : null;
            if (file is { Kind: Mark, Name: not null, Programs: not null, Icon: not null, Settings: { } s }
                && IsWhole(s))
            {
                s.Emulation.Normalize();
                var game = new GameProfile
                {
                    Id = GameProfiles.NewId(),
                    Name = file.Name,
                    Icon = file.Icon,
                    Settings = s,
                    Programs = ProgramNames(file.Programs, OperatingSystem.IsLinux())
                };

                return (game, IsPng(file.Picture) ? file.Picture : null);
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException)
        {
            // Same message as for a file of another program.
        }

        throw new InvalidDataException(Loc.T("games.NotAProfileFile"));
    }

    /// <summary>
    /// Strips directories, which could reveal the user's folders, and drops names without letters. Handles both kinds
    /// of slashes, as the file may come from another system.
    /// </summary>
    /// <param name="anyKind">
    /// Accept any file name, because Linux programs have no extension. Windows programs must end with .exe.
    /// </param>
    internal static List<string> ProgramNames(IEnumerable<string?> programs, bool anyKind) =>
    [
        .. programs
            .Select(p => (p ?? "").Split('/', '\\')[^1].Trim())
            .Where(p => p.Length is > 0 and < 200 && !p.Equals(".exe", StringComparison.OrdinalIgnoreCase))
            .Where(p => anyKind || p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxPrograms)
    ];

    private static bool IsPng(byte[]? picture) => picture is [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..];

    // Whether all parts exist and all values are valid.
    private static bool IsWhole(ProfileSettings s)
    {
        var stick = new Calibration.StickSettings();
        var trigger = new Calibration.TriggerSettings();
        var usual = new ProfileSettings
        {
            LeftStick = StickFeel.From(stick),
            RightStick = StickFeel.From(stick),
            LeftTrigger = TriggerFeel.From(trigger),
            RightTrigger = TriggerFeel.From(trigger)
        };
        s.LeftStick ??= usual.LeftStick;
        s.RightStick ??= usual.RightStick;
        s.LeftTrigger ??= usual.LeftTrigger;
        s.RightTrigger ??= usual.RightTrigger;

        using var mine = JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(s, AppJson.Default.ProfileSettings));
        using var model = JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(
            usual, AppJson.Default.ProfileSettings));
        return IsLike(mine.RootElement, model.RootElement)
            && s.Emulation.LeftTriggerEffect.RawBytes.Length == 11
            && s.Emulation.RightTriggerEffect.RawBytes.Length == 11;
    }

    // Unknown enum values are serialised as numbers instead of strings, so this detects them too.
    private static bool IsLike(JsonElement mine, JsonElement model) => model.ValueKind switch
    {
        JsonValueKind.Null => true,
        JsonValueKind.True or JsonValueKind.False => mine.ValueKind is JsonValueKind.True or JsonValueKind.False,
        JsonValueKind.Number => mine.ValueKind == JsonValueKind.Number && Math.Abs(mine.GetDouble()) <= BiggestNumber,
        JsonValueKind.Object => mine.ValueKind == JsonValueKind.Object
            && model.EnumerateObject().All(m => mine.TryGetProperty(m.Name, out var value) && IsLike(value, m.Value)),
        JsonValueKind.Array => mine.ValueKind == JsonValueKind.Array
            && (model.GetArrayLength() == 0 || mine.EnumerateArray().All(one => IsLike(one, model[0]))),
        _ => mine.ValueKind == model.ValueKind,
    };
}
