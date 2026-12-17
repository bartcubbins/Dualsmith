// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Dualsmith.Platform;

/// <summary>System calls that .NET does not provide, mostly for device files.</summary>
internal static unsafe partial class Libc
{
    private const string Name = "libc";

    public const int ReadOnly = 0, WriteOnly = 1, ReadWrite = 2, NonBlocking = 0x800, CloseOnExec = 0x80000;

    // errno
    public const int NoSuchFile = 2, NotConnected = 6, NoAccess = 13, NoSuchDevice = 19;

    public const short HasInput = 1;

    [StructLayout(LayoutKind.Sequential)]
    public struct PollEntry
    {
        public int File;
        public short Wanted, Happened;
    }

    [LibraryImport(Name, EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int OpenFile(string path, int flags);

    [LibraryImport(Name, EntryPoint = "read", SetLastError = true)]
    private static partial nint Read(SafeFileHandle file, byte* data, nint length);

    [LibraryImport(Name, EntryPoint = "write", SetLastError = true)]
    private static partial nint Write(SafeFileHandle file, byte* data, nint length);

    [LibraryImport(Name, EntryPoint = "ioctl", SetLastError = true)]
    private static partial int Control(SafeFileHandle file, nuint order, void* data);

    [LibraryImport(Name, EntryPoint = "ioctl", SetLastError = true)]
    public static partial int Control(SafeFileHandle file, nuint order, nint value);

    [LibraryImport(Name, EntryPoint = "poll", SetLastError = true)]
    private static partial int Poll(PollEntry* files, nuint count, int milliseconds);

    [LibraryImport(Name, EntryPoint = "eventfd", SetLastError = true)]
    private static partial int EventFile(uint start, int flags);

    [LibraryImport(Name, EntryPoint = "nanosleep")]
    private static partial int Sleep(nint* secondsAndNanoseconds, nint* rest);

    [LibraryImport(Name, EntryPoint = "access", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Access(string path, int mode);

    /// <summary>Returns an invalid handle on failure, with the reason in errno.</summary>
    public static SafeFileHandle Open(string path, int flags) => new(OpenFile(path, flags | CloseOnExec), true);

    /// <summary>Creates an eventfd for waking up a waiting thread.</summary>
    public static SafeFileHandle NewEvent() => new(EventFile(0, CloseOnExec | NonBlocking), true);

    public static void Signal(SafeFileHandle handle)
    {
        ulong one = 1;
        Write(handle, new ReadOnlySpan<byte>(&one, sizeof(ulong)));
    }

    /// <summary>More precise than Thread.Sleep, which only supports milliseconds.</summary>
    public static void Sleep(double seconds)
    {
        var time = stackalloc nint[] { (nint)seconds, (nint)(seconds % 1 * 1e9) };
        _ = Sleep(time, null);
    }

    public static bool CanWrite(string path) => Access(path, 2) == 0;

    /// <returns>Number of bytes, -1 = error.</returns>
    public static int Read(SafeFileHandle file, Span<byte> data)
    {
        fixed (byte* p = data)
        {
            return (int)Read(file, p, data.Length);
        }
    }

    public static bool Write(SafeFileHandle file, ReadOnlySpan<byte> data)
    {
        fixed (byte* p = data)
        {
            return Write(file, p, data.Length) == data.Length;
        }
    }

    /// <returns>Result of the ioctl, -1 = error.</returns>
    public static int Control(SafeFileHandle file, nuint order, Span<byte> data)
    {
        fixed (byte* p = data)
        {
            return Control(file, order, p);
        }
    }

    /// <summary>Polls both files. Returns true if there is input to read.</summary>
    /// <param name="milliseconds">-1 = no timeout.</param>
    /// <returns>True if there is input, false on wake-up or timeout.</returns>
    public static bool WaitForInput(SafeFileHandle file, SafeFileHandle wake, int milliseconds = -1)
    {
        var files = stackalloc PollEntry[2];
        files[0] = new PollEntry { File = (int)file.DangerousGetHandle(), Wanted = HasInput };
        files[1] = new PollEntry { File = (int)wake.DangerousGetHandle(), Wanted = HasInput };

        // Treat errors as input, because reading then returns the actual error.
        return Poll(files, 2, milliseconds) > 0 && files[1].Happened == 0 && files[0].Happened != 0;
    }
}

/// <summary>ioctl request codes, built as in asm-generic/ioctl.h.</summary>
internal static class Order
{
    private const uint Write = 1, Read = 2;

    private static nuint MakeCode(uint way, char driver, uint number, int length) =>
        way << 30 | (uint)length << 16 | (uint)driver << 8 | number;

    public static nuint NoDataCode(char driver, uint number) => MakeCode(0, driver, number, 0);
    public static nuint WriteCode(char driver, uint number, int length) => MakeCode(Write, driver, number, length);
    public static nuint ReadCode(char driver, uint number, int length) => MakeCode(Read, driver, number, length);
    public static nuint ReadWriteCode(char driver, uint number, int length) =>
        MakeCode(Read | Write, driver, number, length);
}
