// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using System.Diagnostics;
using System.Security;
using Dualsmith.Core;
using Dualsmith.Pad3D;
using Tmds.DBus.Protocol;

namespace Dualsmith.Platform;

/// <summary>
/// Desktop notifications. Used while "Do Not Disturb" is active, because the desktop keeps them for later.
/// </summary>
/// <param name="clicked">Called on a background thread when a notification is clicked.</param>
internal sealed class DesktopNotices(Action<Notice> clicked) : IDisposable
{
    private const string
        Service = "org.freedesktop.Notifications",
        Folder = "/org/freedesktop/Notifications",
        Properties = "org.freedesktop.DBus.Properties",
        Open = "default"; // action id for clicking the notification itself

    // Commands that report "Do not disturb" for each desktop. KDE has a D-Bus property for it.
    private static readonly (string Desktop, string Program, string[] Arguments, string Quiet)[] Settings =
    [
        ("GNOME", "gsettings", ["get", "org.gnome.desktop.notifications", "show-banners"], "false"),
        ("Cinnamon", "gsettings", ["get", "org.cinnamon.desktop.notifications", "display-notifications"], "false"),
        ("XFCE", "xfconf-query", ["-c", "xfce4-notifyd", "-p", "/do-not-disturb"], "true")
    ];

    private readonly Lock _lock = new();
    private readonly Dictionary<(string Key, NoticeKind Kind), uint> _shown = [];
    private readonly Dictionary<uint, Notice> _notices = [];
    private DBusConnection? _bus;

    // If the notification service cannot be started, the desktop only replies after half a minute.
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(1);

    // Whether "Do not disturb" is on. A running game does not count.
    private async Task<bool> IsQuietNow()
    {
        try
        {
            return await IsDoNotDisturb().WaitAsync(LongestWait);
        }
        catch (Exception ex)
        {
            // Not supported or not responding.
            ErrorLog.Once("Desktop notifications", ex);
            return false;
        }
    }

    private async Task<bool> IsDoNotDisturb() => await IsInhibited() || await IsQuiet();

    private async Task<DBusConnection> Connect()
    {
        if (_bus != null) return _bus;

        var bus = new DBusConnection(DBusAddress.Session!);
        await bus.ConnectAsync();
        _bus = bus;
        await bus.WatchSignalAsync(
            Service, Folder, Service, "ActionInvoked", static (message, _) => message.GetBodyReader().ReadUInt32(),
            Click, ObserverFlags.None);

        return bus;
    }

    private void Click(Notification<uint> signal)
    {
        if (!signal.HasValue) return;

        Notice? notice;
        lock (_lock)
        {
            notice = _notices.GetValueOrDefault(signal.Value);
        }

        if (notice != null)
        {
            clicked(notice);
        }
    }

    // Only supported by KDE. Also set while a game is running.
    private async Task<bool> IsInhibited()
    {
        try
        {
            var bus = await Connect();
            var isOn = await bus.CallMethodAsync(
                CreateRequest(bus), static (message, _) => message.GetBodyReader().ReadVariantValue().GetBool());

            return isOn && PlasmaNotices.IsQuietWanted();
        }
        catch (DBusErrorReplyException)
        {
            return false;
        }
    }

    private static MessageBuffer CreateRequest(DBusConnection bus)
    {
        using var writer = bus.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, Folder, Properties, "Get", "ss");
        writer.WriteString(Service);
        writer.WriteString("Inhibited");

        return writer.CreateMessage();
    }

    private static async Task<bool> IsQuiet()
    {
        var desktop = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "";
        var (name, program, arguments, quiet) =
            Settings.FirstOrDefault(s => desktop.Contains(s.Desktop, StringComparison.OrdinalIgnoreCase));
        if (name == null) return false;

        try
        {
            using var process = Process.Start(new ProcessStartInfo(program, arguments)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            })!;
            return (await process.StandardOutput.ReadToEndAsync()).Trim() == quiet;
        }
        catch (Win32Exception)
        {
            // Not a Plasma desktop.
            return false;
        }
    }

    /// <summary>Passes the notification to the desktop if "Do Not Disturb" is active.</summary>
    /// <returns>True if the notification does not need to be shown by the app.</returns>
    public async Task<bool> Archive(Notice notice, PadSkin skin)
    {
        if (!await IsQuietNow()) return false;

        var bus = await Connect();
        var id = await bus.CallMethodAsync(
            Message(bus, notice, skin), static (message, _) => message.GetBodyReader().ReadUInt32());

        lock (_lock)
        {
            _shown[(notice.Key, notice.Kind)] = id;
            _notices[id] = notice;
        }

        return true;
    }

    private MessageBuffer Message(DBusConnection bus, Notice n, PadSkin skin)
    {
        uint before;
        lock (_lock)
        {
            // Replaces the previous notification of the same kind.
            before = _shown.GetValueOrDefault((n.Key, n.Kind));
        }

        var picture = PadStills.Find(skin, isNotice: true);
        using var writer = bus.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, Folder, Service, "Notify", "susssasa{sv}i");
        writer.WriteString("Dualsmith");
        writer.WriteUInt32(before);
        writer.WriteString(picture);
        writer.WriteString(n.Title);
        // The body may contain markup.
        writer.WriteString(SecurityElement.Escape(n.More)!);
        writer.WriteArray(new[] { Open, Loc.T("common.Open") });

        var hints = writer.WriteDictionaryStart();
        writer.WriteDictionaryEntryStart();
        writer.WriteString("image-path");
        writer.WriteVariantString(picture);
        writer.WriteDictionaryEntryStart();
        writer.WriteString("suppress-sound");
        writer.WriteVariantBool(true);
        writer.WriteDictionaryEnd(hints);
        // Default timeout.
        writer.WriteInt32(-1);

        return writer.CreateMessage();
    }

    /// <summary>Removes notifications that would be outdated after the app is closed.</summary>
    public void Dispose()
    {
        if (_bus is not { } bus) return;

        try
        {
            Task.Run(() => Task.WhenAll(_shown.Values.Select(id => bus.CallMethodAsync(Removal(bus, id))))).Wait(500);
        }
        catch (AggregateException)
        {
            // Already gone, or the desktop has closed.
        }

        bus.Dispose();
    }

    private static MessageBuffer Removal(DBusConnection bus, uint id)
    {
        using var writer = bus.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, Folder, Service, "CloseNotification", "u");
        writer.WriteUInt32(id);

        return writer.CreateMessage();
    }
}
