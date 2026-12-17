// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Core;

namespace Dualsmith.Platform;

/// <summary>Notification sound. Silent if the library is missing.</summary>
internal static unsafe partial class NoticeSound
{
    private const string Library = "libcanberra.so.0";
    private const int Success = 0;

    private static IntPtr _context;

    /// <param name="file">Null for the message sound of the desktop theme.</param>
    public static void Play(string? file)
    {
        try
        {
            if (_context == 0 && ca_context_create(out _context) != Success) return;
            if (ca_proplist_create(out var what) != Success) return;

            ca_proplist_sets(what, file == null ? "event.id" : "media.filename", file ?? "message-new-instant");
            ca_proplist_sets(what, "event.description", "Dualsmith");
            var error = ca_context_play_full(_context, 0, what, null, null);
            ca_proplist_destroy(what);

            if (error != Success)
            {
                Journal.Note($"No sound for the notification: {error}");
            }
        }
        catch (DllNotFoundException)
        {
            // The notification is shown anyway.
        }
    }

    [LibraryImport(Library)]
    private static partial int ca_context_create(out IntPtr context);

    [LibraryImport(Library)]
    private static partial int ca_proplist_create(out IntPtr list);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int ca_proplist_sets(IntPtr list, string key, string value);

    [LibraryImport(Library)]
    private static partial int ca_proplist_destroy(IntPtr list);

    [LibraryImport(Library)]
    private static partial int ca_context_play_full(
        IntPtr context, uint id, IntPtr list, void* finished, void* data);
}
