// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using Dualsmith.Core.Hid;

namespace Dualsmith.Core.Settings;

/// <summary>Export format of all settings, for backups or another computer.</summary>
public sealed class SettingsFile
{
    private const string Mark = "Dualsmith settings";
    private const long MaxBytes = 20_000_000;

    /// <summary>Identifies the file type.</summary>
    public string Kind { get; set; } = "";
    public DateTime SavedAt { get; set; }
    public AppSettings? Settings { get; set; }
    /// <summary>Custom profile pictures by file name.</summary>
    public Dictionary<string, byte[]> Pictures { get; set; } = [];

    private static AppSettings Copy(AppSettings s) =>
        JsonSerializer.Deserialize(
            JsonSerializer.SerializeToUtf8Bytes(s, AppJson.Default.AppSettings), AppJson.Default.AppSettings)!;

    private static IEnumerable<string> Icons(AppSettings s) =>
        s.Profiles.Values
            .SelectMany(p => p.Games.Select(g => g.Icon).Append(p.UsualIcon))
            .Where(i => i.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(i) == i)
            .Distinct();

    /// <param name="icons">Folder with the profile icons.</param>
    public static void Export(string path, AppSettings settings, string icons)
    {
        var s = Copy(settings);
        // Paired phones and the window position are specific to this computer.
        s.Remote.Phones = [];
        s.Window = null;
        s.DemoPads = 0;
        s.OwnDemoPads = [];
        s.ChosenPad = null;

        foreach (var key in s.Profiles.Keys.Where(DemoPad.IsKey).ToArray())
        {
            s.Profiles.Remove(key);
        }

        var pictures = new Dictionary<string, byte[]>();
        foreach (var icon in Icons(s))
        {
            if (Path.Combine(icons, icon) is var picture && File.Exists(picture))
            {
                pictures[icon] = File.ReadAllBytes(picture);
            }
        }

        Write(path, s, pictures);
    }

    public static void Write(string path, AppSettings settings, Dictionary<string, byte[]>? pictures = null)
    {
        var file = new SettingsFile
        {
            Kind = Mark,
            SavedAt = DateTime.Now,
            Settings = settings,
            Pictures = pictures ?? []
        };
        SafeFile.Write(path, JsonSerializer.Serialize(file, AppJson.Default.SettingsFile));
    }

    /// <summary>Reads an exported settings file. Throws with a user-facing message if it is not valid.</summary>
    /// <param name="now">Current settings, which provide the values specific to this computer.</param>
    public static SettingsFile Read(string path, AppSettings now)
    {
        SettingsFile? file = null;
        if (new FileInfo(path).Length <= MaxBytes)
        {
            try
            {
                file = JsonSerializer.Deserialize(File.ReadAllText(path), AppJson.Default.SettingsFile);
            }
            catch (JsonException)
            {
                // Same message as for a file of another program.
            }
        }

        if (file is not { Kind: Mark, Settings: { } s, Pictures: not null } || !IsWhole(s))
        {
            throw new InvalidDataException(Loc.T("settings.NotASettingsFile"));
        }

        s.Remote.Phones = now.Remote.Phones;
        s.Window = now.Window;
        s.DemoPads = now.DemoPads;
        s.OwnDemoPads = now.OwnDemoPads;
        s.ChosenPad = now.ChosenPad;

        return file;
    }

    // Validates the settings, because the file may have been edited by hand.
    private static bool IsWhole(AppSettings s)
    {
        try
        {
            SettingsStore.PrepareAll(Copy(s));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public void WritePictures(string icons)
    {
        foreach (var (name, picture) in Pictures)
        {
            if (!Icons(Settings!).Contains(name))
            {
                // Also rejects names with a path.
                continue;
            }

            Directory.CreateDirectory(icons);
            File.WriteAllBytes(Path.Combine(icons, name), picture);
        }
    }
}
