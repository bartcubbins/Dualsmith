// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Core;
using Tmds.DBus.Protocol;

namespace Dualsmith.Platform;

/// <summary>
/// Raises the priority of the calling thread through RealtimeKit, since programs may not do this themselves. Lasts
/// until the thread ends.
/// </summary>
internal sealed partial class HighPriorityThread : IDisposable
{
    private const string Service = "org.freedesktop.RealtimeKit1", Folder = "/org/freedesktop/RealtimeKit1";

    // The highest priority that RealtimeKit grants, also used by PipeWire.
    private const int Nice = -11;

    public HighPriorityThread() => _ = RequestPriority(ThreadId());

    private static async Task RequestPriority(int thread)
    {
        try
        {
            using var bus = new DBusConnection(DBusAddress.System!);
            await bus.ConnectAsync();
            await bus.CallMethodAsync(Message(bus, thread));
        }
        catch (DBusErrorReplyException ex) when (ex.ErrorName == "org.freedesktop.DBus.Error.ServiceUnknown")
        {
            // Minimal systems do not have this service.
        }
        catch (Exception ex)
        {
            // Not essential, only affects timing under load.
            ErrorLog.Once("Thread priority", ex);
        }
    }

    private static MessageBuffer Message(DBusConnection bus, int thread)
    {
        using var writer = bus.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, Folder, Service, "MakeThreadHighPriority", "ti");
        writer.WriteUInt64((ulong)thread);
        writer.WriteInt32(Nice);

        return writer.CreateMessage();
    }

    public void Dispose() { }

    [LibraryImport("libc", EntryPoint = "gettid")]
    private static partial int ThreadId();
}
