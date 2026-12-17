// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dualsmith.Core.Calibration;

/// <summary>Contains either the controller's own calibration or the software calibration.</summary>
public sealed class CalibrationBackup
{
    public DateTime CreatedAt { get; set; }
    public ushort[] Values { get; set; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SoftwareCalibration? Software { get; set; }

    /// <summary>Only in exported files. Identifies the controller without revealing its address.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Controller { get; set; }

    public override string ToString() => CreatedAt.ToString("dd.MM.yyyy HH:mm:ss");
}

/// <summary>Backups of both kinds of calibration, one JSON file per controller.</summary>
/// <param name="directory">Null to keep them in memory only.</param>
public sealed class CalibrationBackups(string? directory)
{
    private const int BiggestFile = 1 << 20;
    private readonly Dictionary<string, List<CalibrationBackup>> _kept = [];

    private string FileFor(string key) =>
        Path.Combine(directory!, string.Concat(key.Select(c => char.IsLetterOrDigit(c) ? c : '-')) + ".json");

    private List<CalibrationBackup> LoadAll(string key)
    {
        if (directory == null) return _kept.GetValueOrDefault(key) ?? [];

        var f = FileFor(key);
        return File.Exists(f)
            ? JsonSerializer.Deserialize(File.ReadAllText(f), AppJson.Default.ListCalibrationBackup) ?? []
            : [];
    }

    /// <summary>Oldest first.</summary>
    public List<CalibrationBackup> Load(string key, bool software = false) =>
        [.. LoadAll(key).Where(b => b.Software != null == software)];

    public CalibrationBackup Add(string key, ushort[] values) =>
        Add(key, new CalibrationBackup { CreatedAt = DateTime.Now, Values = values });

    /// <summary>Stores the backup unless an identical one already exists. Throws if it can't be written.</summary>
    /// <returns>The stored backup, which may be an identical older one.</returns>
    public CalibrationBackup Add(string key, CalibrationBackup backup)
    {
        var list = LoadAll(key);
        if (list.Find(b => IsSame(b, backup)) is { } known) return known;

        list.Add(new CalibrationBackup
        {
            CreatedAt = backup.CreatedAt,
            Values = backup.Values,
            Software = backup.Software
        });
        if (directory == null)
        {
            _kept[key] = list;
            return list[^1];
        }

        Directory.CreateDirectory(directory);
        SafeFile.Write(FileFor(key), JsonSerializer.Serialize(list, AppJson.Default.ListCalibrationBackup));

        return list[^1];
    }

    public static bool IsSame(CalibrationBackup a, CalibrationBackup b) =>
        a.Values.SequenceEqual(b.Values) && Text(a.Software) == Text(b.Software);

    private static string Text(SoftwareCalibration? s) =>
        s == null ? "" : JsonSerializer.Serialize(s, AppJson.Default.SoftwareCalibration);

    // Identifies the controller without storing its address. Do not change the prefix, otherwise existing backups can
    // no longer be matched.
    private static string Mark(string key) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("Dualsmith " + key)))[..12];

    public static void Export(string path, string key, CalibrationBackup b) => File.WriteAllText(path,
        JsonSerializer.Serialize(
            new CalibrationBackup
            {
                CreatedAt = b.CreatedAt,
                Values = b.Values,
                Software = b.Software,
                Controller = Mark(key)
            },
            AppJson.Default.CalibrationBackup));

    /// <summary>Adds a file to the backups without applying it.</summary>
    /// <param name="foreign">It was created for another controller.</param>
    public CalibrationBackup Import(string path, string key, bool software, out bool foreign)
    {
        CalibrationBackup? b = null;
        try
        {
            if (new FileInfo(path).Length <= BiggestFile)
            {
                b = JsonSerializer.Deserialize(File.ReadAllText(path), AppJson.Default.CalibrationBackup);
            }
        }
        catch (JsonException)
        {
            // Not a backup file.
        }

        var isSoftware = b?.Software is { IsComplete: true };
        if (b?.Values == null
            || (!isSoftware && (b.Software != null || b.Values.Length != HardwareCalibration.FineTuneCount)))
        {
            throw new CalibrationException("calibration.ThisIsNotACalibrationFile");
        }

        if (isSoftware != software)
        {
            throw new CalibrationException(software
                ? "calibration.ThisFileIsForTheController"
                : "calibration.ThisFileIsForTheComputer");
        }

        foreign = b.Controller != Mark(key);
        return Add(key, b);
    }
}
