// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Core;
using Dualsmith.Platform;
using Dualsmith.ViewModels;
using SkiaSharp;
using Tmds.DBus.Protocol;

namespace Dualsmith.Tray;

/// <summary>
/// Tray icon for desktops that support StatusNotifierItem, see <see cref="TrayItem"/> and <see cref="TrayMenuItems"/>.
/// Runs in the background process without Uno.
/// </summary>
internal sealed class DesktopTray : IDisposable
{
    // All desktops use the KDE names.
    private const string
        Host = "org.kde.StatusNotifierWatcher",
        HostFolder = "/StatusNotifierWatcher",
        Bus = "org.freedesktop.DBus",
        BusFolder = "/org/freedesktop/DBus";

    private readonly DBusConnection _bus = new(DBusAddress.Session ?? "");
    private readonly string _name = $"org.kde.StatusNotifierItem-{Environment.ProcessId}-1";
    private readonly string _folder;
    private readonly TrayItem _item;
    private readonly TrayMenuItems _menu;
    private readonly DesktopColors _colors = new();
    private volatile bool _isShown;

    /// <summary>Not all desktops support tray icons. Without one, a hidden window would be unreachable.</summary>
    public bool IsShown => _isShown;

    /// <summary>
    /// Click position in pixels, null if unknown. Some desktops open the menu on a single click and send this on a
    /// double click. Raised on any thread.
    /// </summary>
    public event Action<System.Drawing.Point?>? Clicked;

    /// <param name="folder">Folder with TrayLight.ico and TrayDark.ico.</param>
    /// <param name="menu">
    /// Items of the right click menu, asked for every time it opens. The first one is the default, null is a line
    /// between two groups.
    /// </param>
    /// <param name="post">See <see cref="TrayMenuItems"/>.</param>
    public DesktopTray(string folder, Func<List<TrayMenuItem?>> menu, Action<Action> post)
    {
        _folder = folder;
        _item = new TrayItem(_bus, 0, Click);
        _menu = new TrayMenuItems(post, menu);
        _colors.Changed += Draw;
        Draw();
        _ = ShowIcon();
    }

    public string? Accent => _colors.Accent;

    public string Tip { set => _item.Tip = value; }

    private void Click(int x, int y)
    {
        // Some desktops do not know the position and send 0.
        Clicked?.Invoke(x != 0 || y != 0 ? new System.Drawing.Point(x, y) : X11.Pointer);
    }

    // A dark icon for light panels. Only KDE uses the window colours for its panel.
    private void Draw()
    {
        var isLight = DesktopSettings.IsKde && _colors.IsLight;
        using var file = SKCodec.Create(Path.Combine(_folder, isLight ? "TrayDark.ico" : "TrayLight.ico"));
        using var icon = SKBitmap.Decode(
            file, file.Info.WithColorType(SKColorType.Bgra8888).WithAlphaType(SKAlphaType.Unpremul));
        var pixels = MemoryMarshal.Cast<byte, uint>(icon.GetPixelSpan()).ToArray();
        foreach (ref var pixel in pixels.AsSpan())
        {
            // ARGB in network byte order.
            pixel = System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(pixel);
        }

        _item.SetPicture(icon.Width, icon.Height, MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray());
    }

    private async Task ShowIcon()
    {
        try
        {
            await _bus.ConnectAsync();
            _bus.AddMethodHandlers([_item, _menu]);
            await _bus.RequestNameAsync(_name);
            await _bus.WatchSignalAsync(
                Bus, BusFolder, Bus, "NameOwnerChanged",
                static (message, _) =>
                {
                    var reader = message.GetBodyReader();
                    return (Name: reader.ReadString(), Before: reader.ReadString(), Now: reader.ReadString());
                },
                signal =>
                {
                    if (signal.HasValue && signal.Value.Name == Host)
                    {
                        // The panel has started, restarted or exited.
                        _isShown = false;
                        _ = Register();
                    }
                },
                ObserverFlags.None);
            await Register();
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Tray", ex);
        }
    }

    private async Task Register()
    {
        try
        {
            await _bus.CallMethodAsync(Registration());
            _isShown = true;
        }
        catch (DBusErrorReplyException)
        {
            // Not supported by this desktop, or not started yet.
        }
    }

    private MessageBuffer Registration()
    {
        using var writer = _bus.GetMessageWriter();
        writer.WriteMethodCallHeader(
            Host, HostFolder, Host, "RegisterStatusNotifierItem", "s", MessageFlags.NoAutoStart);
        writer.WriteString(_name);

        return writer.CreateMessage();
    }

    public void Dispose()
    {
        _colors.Changed -= Draw;
        _colors.Dispose();
        _isShown = false;
        _bus.Dispose();
    }
}
