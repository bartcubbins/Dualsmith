// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using System.Text.Json.Serialization;
using Dualsmith.Core;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;

namespace Dualsmith.Droid;

/// <summary>Settings stored on the phone. Those of the controllers are stored on the PC.</summary>
internal sealed class PhoneSettings : IUpdateMemory
{
    public string Language { get; set; } = "auto";
    /// <summary>Lighting of the 3D view, see PadScene. Skins come from the PC.</summary>
    public string Scene { get; set; } = PadScene.All[0].Id;
    public ModelTurn ModelTurn { get; set; } = ModelTurn.Tilt;

    /// <summary>Seasonal snow and hat.</summary>
    public bool Snow { get; set; } = true;
    public LinkChartSettings LinkChart { get; set; } = new();

    /// <summary>Notify about low and full batteries while in the background.</summary>
    public bool TellsBattery { get; set; }

    /// <summary>Notify about connected and disconnected controllers.</summary>
    public bool TellsConnection { get; set; }

    /// <summary>Notifications have been offered. This happens only once.</summary>
    public bool WasAskedToTell { get; set; }

    [JsonIgnore]
    public bool Tells => TellsBattery || TellsConnection;

    public UpdateInterval UpdatesEvery { get; set; }
    public DateTime UpdatesLookedAt { get; set; }
    public AppRelease[] Releases { get; set; } = [];
    public string ToldVersion { get; set; } = "";

    /// <summary>Random id without any information about the phone.</summary>
    public string PhoneId { get; set; } = "";

    /// <summary>The paired PC with its key. Stored in the app's private storage and excluded from backups.</summary>
    public KnownPc? Pc { get; set; }
}

internal static class Store
{
    private static readonly string File = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "phone.json");

    public static PhoneSettings Settings { get; } = Load();

    private static PhoneSettings Load()
    {
        PhoneSettings? s = null;
        try
        {
            if (System.IO.File.Exists(File))
            {
                s = JsonSerializer.Deserialize(
                    System.IO.File.ReadAllBytes(File), PhoneJson.Default.PhoneSettings);
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            // Corrupted: start with defaults, the phone has to be paired again.
        }

        s ??= new();
        if (s.PhoneId == "")
        {
            s.PhoneId = Guid.NewGuid().ToString("N");
        }

        return s;
    }

    public static void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        var next = File + ".new";
        System.IO.File.WriteAllBytes(
            next, JsonSerializer.SerializeToUtf8Bytes(Settings, PhoneJson.Default.PhoneSettings));
        System.IO.File.Move(next, File, true);
    }
}

[JsonSourceGenerationOptions(UseStringEnumConverter = true)]
[JsonSerializable(typeof(PhoneSettings))]
internal sealed partial class PhoneJson : JsonSerializerContext;
