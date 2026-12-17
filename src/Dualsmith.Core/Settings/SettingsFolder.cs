// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Dualsmith.Core.Settings;

/// <summary>
/// Settings on disk. Each file holds a part of <see cref="AppSettings"/>: user settings, app state, custom skins,
/// phones, and one file per controller. Only changed parts are written, and a damaged file does not affect the others.
/// </summary>
internal sealed class SettingsFolder(string folder)
{
    private const string Main = "settings.json", Controllers = "controllers", Profiles = nameof(AppSettings.Profiles);

    // Everything else is stored in the main file.
    private static readonly (string File, string[] Names)[] Parts =
    [
        ("state.json",
        [
            nameof(AppSettings.Window), nameof(AppSettings.ChosenPad), nameof(AppSettings.KnowsPadMenu),
            nameof(AppSettings.UpdatesLookedAt), nameof(AppSettings.Releases), nameof(AppSettings.ToldVersion),
            nameof(AppSettings.DriversLookedAt), nameof(AppSettings.NewestDrivers)
        ]),
        ("colors.json", [nameof(AppSettings.OwnSkins)]),
        ("phones.json", [nameof(AppSettings.Remote)])
    ];

    // File -> content.
    private readonly Dictionary<string, string> _onDisk = [];

    public bool Exists => File.Exists(At(Main));

    private string At(string file) => Path.Combine(folder, file);

    private IEnumerable<string> Files()
    {
        string[] controllers = Directory.Exists(At(Controllers))
            ? [.. Directory.GetFiles(At(Controllers), "*.json").Select(f => Path.GetRelativePath(folder, f))]
            : [];

        return Parts.Select(p => p.File).Prepend(Main).Concat(controllers).Where(f => File.Exists(At(f)));
    }

    /// <summary>Throws an <see cref="IOException"/> if a file is locked by another program.</summary>
    public AppSettings Read()
    {
        var all = new JsonObject();
        foreach (var file in Files().ToArray())
        {
            var text = _onDisk[file] = ReadPatiently(At(file));
            try
            {
                var part = JsonNode.Parse(text)!.AsObject();
                Merge(part);
                Join(all, part);
            }
            catch (Exception ex)
            {
                ErrorLog.Once("Settings", ex);
                // The copy is only for troubleshooting.
                try { File.Copy(At(file), At(file) + ".broken", true); } catch { }
            }
        }

        return Merge(all);
    }

    // Another program, such as a virus scanner, may lock the file for a moment.
    private static string ReadPatiently(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (Exception ex) when (attempt < 10 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }

    private static AppSettings Merge(JsonObject all)
    {
        var s = all.Deserialize(AppJson.Default.AppSettings)!;
        SettingsStore.PrepareAll(s);
        return s;
    }

    private static void Join(JsonObject all, JsonObject part)
    {
        foreach (var (name, value) in ExtractPart(part))
        {
            if (name == Profiles && all[Profiles] is JsonObject known)
            {
                foreach (var (key, profile) in ExtractPart(value!.AsObject()))
                {
                    known[key] = profile;
                }
            }
            else
            {
                all[name] = value;
            }
        }
    }

    // A node can only have one parent, so it must be removed first.
    private static KeyValuePair<string, JsonNode?>[] ExtractPart(JsonObject from)
    {
        var all = from.ToArray();
        from.Clear();
        return all;
    }

    public void Write(IReadOnlyList<(string File, string Text)> files)
    {
        foreach (var (file, text) in files)
        {
            if (_onDisk.GetValueOrDefault(file) == text) continue;

            Directory.CreateDirectory(Path.GetDirectoryName(At(file))!);
            SafeFile.Write(At(file), text);
            _onDisk[file] = text;
        }

        foreach (var gone in _onDisk.Keys.Except(files.Select(f => f.File)).ToArray())
        {
            File.Delete(At(gone));
            _onDisk.Remove(gone);
        }
    }

    /// <summary>Splits the settings into the contents of each file. Does not write anything.</summary>
    public static List<(string File, string Text)> Split(AppSettings s)
    {
        var all = JsonSerializer.SerializeToNode(s, AppJson.Default.AppSettings)!.AsObject();
        var files = new List<(string, string)>();
        var profiles = ExtractPart(all[Profiles]!.AsObject());
        all.Remove(Profiles);

        foreach (var (key, profile) in profiles)
        {
            Add(Path.Combine(Controllers, GetName(key)), new() { [Profiles] = new JsonObject { [key] = profile } });
        }

        foreach (var (file, names) in Parts)
        {
            var part = new JsonObject();
            foreach (var name in names)
            {
                all.Remove(name, out var value);
                part[name] = value;
            }

            Add(file, part);
        }

        // Properties not claimed by any other file.
        Add(Main, all);
        return files;

        void Add(string file, JsonObject part) => files.Add((file, part.ToJsonString(AppJson.Default.Options)));
    }

    // Key: address of the controller, or its Windows device path if the address is unknown.
    private static string GetName(string key)
    {
        var name = key.Replace(':', '-');
        return name.Length <= 40 && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            ? name + ".json"
            : $"path-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..16]}.json";
    }

    public void Clear()
    {
        foreach (var file in Files().ToArray())
        {
            File.Delete(At(file));
        }

        _onDisk.Clear();
    }
}
