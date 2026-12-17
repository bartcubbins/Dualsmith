// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Tmds.DBus.Protocol;

namespace Dualsmith.Platform;

/// <summary>Reads the desktop colours in the background process, which has no windows.</summary>
internal sealed class DesktopColors : IDisposable
{
    private const string
        Service = "org.freedesktop.portal.Desktop",
        Folder = "/org/freedesktop/portal/desktop",
        Settings = "org.freedesktop.portal.Settings",
        Appearance = "org.freedesktop.appearance",
        Scheme = "color-scheme",
        AccentName = "accent-color";

    private readonly DBusConnection _bus = new(DBusAddress.Session ?? "");
    private volatile bool _isLight;

    /// <summary>Passed to the window process, see <see cref="ReadAccent"/>. Null if not known yet.</summary>
    public string? Accent { get; private set; }

    /// <summary>Raised on any thread.</summary>
    public event Action? Changed;

    public DesktopColors() => _ = WatchChanges();

    public bool IsLight
    {
        get => _isLight;
        private set
        {
            if (value == _isLight) return;

            _isLight = value;
            Changed?.Invoke();
        }
    }

    private async Task WatchChanges()
    {
        try
        {
            await _bus.ConnectAsync();
            await _bus.WatchSignalAsync(
                Service, Folder, Settings, "SettingChanged",
                static (message, _) =>
                {
                    var reader = message.GetBodyReader();
                    return (Group: reader.ReadString(), Name: reader.ReadString(), Value: reader.ReadVariantValue());
                },
                signal =>
                {
                    if (signal.HasValue && signal.Value is (Appearance, Scheme, var value))
                    {
                        IsLight = IsLightScheme(value);
                    }
                    else if (signal.HasValue && signal.Value is (Appearance, AccentName, var accent))
                    {
                        Accent = GetAccent(accent);
                    }
                },
                ObserverFlags.None);
            IsLight = IsLightScheme(await ReadSetting(_bus, Scheme));
            Accent = GetAccent(await ReadSetting(_bus, AccentName));
        }
        catch (Exception ex) when (ex is DBusExceptionBase or ObjectDisposedException)
        {
            // Not supported by this desktop: keep the icon for dark panels.
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Colours of the desktop", ex);
        }
    }

    // 1 is dark, 2 is light, 0 is no preference.
    private static bool IsLightScheme(VariantValue value) => value.GetUInt32() != 1;


    private const string NoAccent = "none";

    /// <summary>Fallback for a window process started without it.</summary>
    public static async Task<string> QueryAccent()
    {
        using var bus = new DBusConnection(DBusAddress.Session!);
        await bus.ConnectAsync();
        return GetAccent(await ReadSetting(bus, AccentName));
    }

    // Three components from 0 to 1. Values outside this range mean that no accent colour is set.
    private static string GetAccent(VariantValue value)
    {
        double[] parts = [.. Enumerable.Range(0, 3).Select(i => value.GetItem(i).GetDouble())];
        return parts.All(p => p is >= 0 and <= 1)
            ? string.Concat(parts.Select(p => ((byte)Math.Round(p * 255)).ToString("X2")))
            : NoAccent;
    }

    /// <returns>Null if the user has not selected one.</returns>
    public static (byte R, byte G, byte B)? ReadAccent(string text) =>
        int.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out var c) && text.Length == 6
            ? ((byte)(c >> 16), (byte)(c >> 8), (byte)c)
            : null;

    // The settings portal is available on every desktop.
    private static Task<VariantValue> ReadSetting(DBusConnection bus, string name)
    {
        return bus.CallMethodAsync(CreateRequest(), static (message, _) => message.GetBodyReader().ReadVariantValue());

        MessageBuffer CreateRequest()
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(Service, Folder, Settings, "ReadOne", "ss");
            writer.WriteString(Appearance);
            writer.WriteString(name);

            return writer.CreateMessage();
        }
    }

    public void Dispose() => _bus.Dispose();
}
