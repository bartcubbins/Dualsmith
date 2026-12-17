// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Dualsmith.Platform;

/// <summary>Notification sound, played at the volume of system sounds.</summary>
internal static class NoticeSound
{
    private const uint Async = 1, NoDefault = 2, Alias = 0x10000, FileName = 0x20000, AsSystemSound = 0x200000;

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern bool PlaySoundW(
        string sound, IntPtr module, uint flags);

    /// <summary>Does nothing if the user has muted notifications of this app.</summary>
    /// <param name="file">Null for the notification sound of the Windows sound scheme.</param>
    public static void Play(string? file)
    {
        if (Registry.GetValue(DesktopNotices.Settings, "SoundFile", null) is "") return;

        PlaySoundW(
            file ?? "Notification.Default",
            IntPtr.Zero,
            (file == null ? Alias : FileName) | Async | NoDefault | AsSystemSound);
    }
}
