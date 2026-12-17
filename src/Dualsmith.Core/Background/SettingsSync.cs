// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Background;

/// <summary>
/// Synchronises settings between both processes by sending only the changes. Existing objects are updated in place,
/// because pages, layers and the emulation keep references to them. A patch has the same structure as the settings,
/// null marks removed values.
/// </summary>
internal static class SettingsPatch
{
    public static JsonObject Read(AppSettings settings) =>
        JsonSerializer.SerializeToNode(settings, AppJson.Default.AppSettings)!.AsObject();

    /// <summary>Creates the patch that turns <paramref name="before"/> into <paramref name="now"/>.</summary>
    public static JsonObject GetChanges(JsonObject before, JsonObject now)
    {
        var patch = new JsonObject();
        foreach (var name in before.Select(p => p.Key).Union(now.Select(p => p.Key)).ToArray())
        {
            var (old, value) = (before[name], now[name]);
            if (JsonNode.DeepEquals(old, value)) continue;

            patch[name] = old is JsonObject a && value is JsonObject b ? GetChanges(a, b) : value?.DeepClone();
        }

        return patch;
    }

    public static void ApplyTo(JsonObject patch, JsonObject target)
    {
        foreach (var (name, value) in patch)
        {
            if (value is JsonObject part && target[name] is JsonObject inner)
            {
                ApplyTo(part, inner);
            }
            else
            {
                target[name] = value?.DeepClone();
            }
        }
    }

    /// <summary>Removes everything from a patch that a newer patch also changes.</summary>
    public static void RemoveNewer(JsonObject patch, JsonObject newer)
    {
        foreach (var (name, value) in newer)
        {
            if (!patch.TryGetPropertyValue(name, out var mine)) continue;

            if (mine is JsonObject part && value is JsonObject inner)
            {
                RemoveNewer(part, inner);
            }
            else
            {
                patch.Remove(name);
            }
        }
    }

    public static void ApplyTo(JsonObject patch, AppSettings settings) =>
        ApplyTo(patch, settings, AppJson.Default.Options.GetTypeInfo(typeof(AppSettings)));

    private static void ApplyTo(JsonObject patch, object target, JsonTypeInfo type)
    {
        foreach (var property in type.Properties)
        {
            if (property.Get == null
                || property.Set == null
                || !patch.TryGetPropertyValue(property.Name, out var value))
            {
                continue;
            }

            var inner = type.Options.GetTypeInfo(property.PropertyType);
            var old = property.Get(target);
            if (!TryInPlace(value, old, inner))
            {
                property.Set(target, Deserialize(value, old, inner));
            }
        }
    }

    private static bool TryInPlace(JsonNode? value, object? old, JsonTypeInfo type)
    {
        switch (value)
        {
            case JsonObject patch when old is Dictionary<string, DeviceProfile> profiles:
                ApplyTo(patch, profiles, type.Options.GetTypeInfo(typeof(DeviceProfile)));
                return true;
            case JsonObject patch when old != null && CanChange(type):
                ApplyTo(patch, old, type);
                return true;
            // Same count: most likely only values have changed, so update the objects that a page may be showing.
            case JsonArray items when old is IList list and not Array
                && list.Count == items.Count
                && type.ElementType is { } element
                && type.Options.GetTypeInfo(element) is var one
                && CanChange(one)
                && items.All(i => i is JsonObject):
                for (var i = 0; i < items.Count; i++)
                {
                    ApplyTo(items[i]!.AsObject(), list[i]!, one);
                }

                return true;
            default:
                return false;
        }
    }

    private static void ApplyTo(JsonObject patch, Dictionary<string, DeviceProfile> profiles, JsonTypeInfo type)
    {
        foreach (var (key, value) in patch)
        {
            if (value is not JsonObject profile)
            {
                profiles.Remove(key);
            }
            else if (profiles.TryGetValue(key, out var known))
            {
                ApplyTo(profile, known, type);
            }
            else
            {
                profiles[key] = (DeviceProfile)profile.Deserialize(type)!;
            }
        }
    }

    // Records are immutable, so they are replaced as a whole.
    private static bool CanChange(JsonTypeInfo type) =>
        type is { Kind: JsonTypeInfoKind.Object, CreateObject: not null };

    private static object? Deserialize(JsonNode? value, object? old, JsonTypeInfo type)
    {
        if (value is JsonObject patch && old != null && JsonSerializer.SerializeToNode(old, type) is JsonObject whole)
        {
            ApplyTo(patch, whole);
            foreach (var gone in whole.Where(p => p.Value == null && type.Kind == JsonTypeInfoKind.Dictionary)
                .Select(p => p.Key).ToArray())
            {
                whole.Remove(gone);
            }

            value = whole;
        }

        return value.Deserialize(type);
    }
}

/// <summary>
/// Settings on the window side. Local changes take precedence until the background process has confirmed them, so that
/// sliders do not jump back.
/// </summary>
/// <param name="read">Returns the current settings of this side.</param>
/// <param name="merge">Applies a patch to them.</param>
/// <param name="send">Must preserve the order.</param>
internal sealed class SettingsSync(
    JsonObject shared, Func<JsonObject> read, Action<JsonObject> merge, Action<SettingsNews> send)
{
    private readonly Lock _lock = new();
    private readonly List<SettingsNews> _onTheWay = [];
    private long _number;

    /// <summary>Sends pending local changes.</summary>
    public void Flush()
    {
        lock (_lock)
        {
            var now = read();
            var patch = SettingsPatch.GetChanges(shared, now);
            if (patch.Count == 0) return;

            var news = new SettingsNews(++_number, patch);
            shared = now;
            _onTheWay.Add(news);
            send(news);
        }
    }

    /// <param name="done">Last number acknowledged by the other side.</param>
    public void ApplyPatch(JsonObject patch, long done)
    {
        lock (_lock)
        {
            Flush();
            _onTheWay.RemoveAll(n => n.Number <= done);
            foreach (var mine in _onTheWay)
            {
                SettingsPatch.RemoveNewer(patch, mine.Patch);
            }

            SettingsPatch.ApplyTo(patch, shared);
            merge(patch);
        }
    }
}
