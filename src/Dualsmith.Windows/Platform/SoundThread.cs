// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;

namespace Dualsmith.Platform;

/// <summary>
/// Registers the current thread with MMCSS until disposed. This guarantees CPU time even while a game uses all cores,
/// unlike a high thread priority.
/// </summary>
internal sealed partial class SoundThread : IDisposable
{
    private readonly nint _handle;

    public SoundThread()
    {
        uint group = 0;
        // 0 on failure, which keeps the normal priority.
        _handle = AvSetMmThreadCharacteristicsW("Pro Audio", ref group);
    }

    public void Dispose()
    {
        if (_handle != 0)
        {
            AvRevertMmThreadCharacteristics(_handle);
        }
    }

    [LibraryImport("avrt.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint AvSetMmThreadCharacteristicsW(string task, ref uint group);

    [LibraryImport("avrt.dll")]
    private static partial int AvRevertMmThreadCharacteristics(nint handle);
}
