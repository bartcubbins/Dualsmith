// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Remote;

/// <summary>
/// Copies settings into existing objects, because layers, emulation and pages keep references to them. Uses the
/// generated JSON metadata, as Native AOT has no reflection.
/// </summary>
internal static class SettingsCopy
{
    /// <summary>Shares the settings objects, does not copy them.</summary>
    public static RemoteProfile CreateCopy(DeviceProfile p) =>
        new()
        {
            Lighting = p.Lighting,
            Charging = p.Charging,
            Audio = p.Audio,
            Trackpad = p.Trackpad,
            Emulation = p.Emulation,
            Calibration = SoftwareCalibration.From(p),
            Shortcuts = p.Shortcuts
        };

    public static OverlaySettings CreateCopy(OverlaySettings s) =>
        JsonSerializer.Deserialize(
            JsonSerializer.SerializeToUtf8Bytes(s, RemoteJson.Default.OverlaySettings),
            RemoteJson.Default.OverlaySettings)!;

    public static void CopyTo(OverlaySettings from, OverlaySettings to) =>
        Copy(from, to, RemoteJson.Default.OverlaySettings);

    /// <summary>Serialised groups, for detecting changes.</summary>
    public static Dictionary<string, string> Texts(DeviceProfile p)
    {
        var j = RemoteJson.Default;
        return new()
        {
            [nameof(p.Lighting)] = JsonSerializer.Serialize(p.Lighting, j.LightingSettings),
            [nameof(p.Charging)] = JsonSerializer.Serialize(p.Charging, j.ChargingSettings),
            [nameof(p.Audio)] = JsonSerializer.Serialize(p.Audio, j.AudioSettings),
            [nameof(p.Trackpad)] = JsonSerializer.Serialize(p.Trackpad, j.TrackpadSettings),
            [nameof(p.Emulation)] = JsonSerializer.Serialize(p.Emulation, j.EmulationSettings),
            [nameof(RemoteProfile.Calibration)] = JsonSerializer.Serialize(
                SoftwareCalibration.From(p), j.SoftwareCalibration),
            [nameof(p.Shortcuts)] = JsonSerializer.Serialize(p.Shortcuts, j.ShortcutSettings),
        };
    }

    /// <summary>Keeps only the matching groups.</summary>
    public static RemoteProfile Only(this RemoteProfile p, Func<string, bool> wanted) => new()
    {
        Lighting = wanted(nameof(p.Lighting)) ? p.Lighting : null,
        Charging = wanted(nameof(p.Charging)) ? p.Charging : null,
        Audio = wanted(nameof(p.Audio)) ? p.Audio : null,
        Trackpad = wanted(nameof(p.Trackpad)) ? p.Trackpad : null,
        Emulation = wanted(nameof(p.Emulation)) ? p.Emulation : null,
        Calibration = wanted(nameof(p.Calibration)) ? p.Calibration : null,
        Shortcuts = wanted(nameof(p.Shortcuts)) ? p.Shortcuts : null,
    };

    public static void CopyTo(this RemoteProfile from, DeviceProfile p)
    {
        var j = RemoteJson.Default;
        Copy(from.Lighting, p.Lighting, j.LightingSettings);
        Copy(from.Charging, p.Charging, j.ChargingSettings);
        Copy(from.Audio, p.Audio, j.AudioSettings);
        Copy(from.Trackpad, p.Trackpad, j.TrackpadSettings);

        if (from.Calibration is { IsComplete: true } c)
        {
            c.ApplyTo(p);
        }

        if (from.Shortcuts is { } shortcuts)
        {
            shortcuts.Items = [.. (shortcuts.Items ?? []).Where(i => i != null)];
            shortcuts.Normalize();
            Copy(shortcuts, p.Shortcuts, j.ShortcutSettings);
        }

        if (from.Emulation is not { } e) return;

        // Enforce the invariants required by emulation, since the data comes from the network.
        e.Mappings = [.. (e.Mappings ?? []).Where(m => m != null).DistinctBy(m => m.Source)];
        e.Normalize();

        foreach (var (effect, old) in new[]
        {
            (e.LeftTriggerEffect, p.Emulation.LeftTriggerEffect),
            (e.RightTriggerEffect, p.Emulation.RightTriggerEffect)
        })
        {
            if (effect != null && effect.RawBytes is not { Length: 11 })
            {
                effect.RawBytes = old.RawBytes;
            }
        }

        Copy(e, p.Emulation, j.EmulationSettings);
    }

    private static void Copy(object? from, object to, JsonTypeInfo type)
    {
        if (from == null) return;

        foreach (var p in type.Properties)
        {
            if (p.Get == null || p.Set == null) continue;

            var value = p.Get(from);
            var inner = type.Options.GetTypeInfo(p.PropertyType);
            if (inner.Kind == JsonTypeInfoKind.Object)
            {
                if (p.Get(to) is { } old)
                {
                    Copy(value, old, inner);
                }
            }
            else if (value != null || p.IsSetNullable)
            {
                p.Set(to, value);
            }
        }
    }
}
