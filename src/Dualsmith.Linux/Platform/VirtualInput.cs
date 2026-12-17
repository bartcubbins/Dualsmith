// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Dualsmith.Platform;

/// <summary>Event types and codes from linux/input-event-codes.h.</summary>
internal static class Event
{
    public const ushort Sync = 0, Key = 1, Relative = 2, Absolute = 3, Force = 0x15, FromSystem = 0x101;

    public const ushort MoveX = 0, MoveY = 1, WheelSideways = 6, Wheel = 8, WheelFine = 11, WheelSidewaysFine = 12;

    public const ushort Rumble = 0x50;
}

/// <summary>Axis of a virtual device.</summary>
/// <param name="Fuzz">Smaller changes are filtered as noise.</param>
/// <param name="Flat">Programs treat values this close to the centre as centred.</param>
internal readonly record struct VirtualAxis(ushort Code, int Min, int Max, int Fuzz = 0, int Flat = 0);

/// <summary>Virtual input device created through /dev/uinput. Other programs see it as a physical one.</summary>
internal sealed class VirtualInput : IDisposable
{
    public const string Place = "/dev/uinput";

    private const char Driver = 'U';
    private const int NameLength = 80, SetupLength = 92, AxisLength = 28, EventLength = 24;
    private const ushort UsbBus = 3;

    private readonly SafeFileHandle _file;
    private readonly Lock _lock = new();
    private readonly byte[] _events = new byte[EventLength * 32];
    private int _waiting;
    private bool _disposed;

    public SafeFileHandle File => _file;

    public static bool IsAllowed => Libc.CanWrite(Place);

    /// <param name="effects">Maximum number of force feedback effects, 0 = no motors.</param>
    public VirtualInput(
        string name,
        (ushort Vendor, ushort Product, ushort Version) id,
        IEnumerable<ushort> keys,
        IEnumerable<ushort>? movements = null,
        IEnumerable<VirtualAxis>? axes = null,
        int effects = 0)
    {
        _file = Libc.Open(Place, Libc.ReadWrite | Libc.NonBlocking);
        if (_file.IsInvalid) throw new Win32Exception(Marshal.GetLastPInvokeError());

        try
        {
            Allow(Event.Key, 101, keys);
            Allow(Event.Relative, 102, movements ?? []);
            Allow(Event.Absolute, 103, (axes ?? []).Select(a => a.Code));
            Allow(Event.Force, 107, effects > 0 ? [Event.Rumble] : []);

            foreach (var axis in axes ?? [])
            {
                Describe(axis);
            }

            Create(name, id, effects);
        }
        catch (Win32Exception)
        {
            _file.Dispose();
            throw;
        }
    }

    private static void Check(int answer)
    {
        if (answer < 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    // Declares the codes that the device can send. Does nothing if there are none.
    private void Allow(ushort kind, uint order, IEnumerable<ushort> codes)
    {
        const uint kinds = 100;
        var any = false;

        foreach (var code in codes)
        {
            if (!any)
            {
                Check(Libc.Control(_file, Order.WriteCode(Driver, kinds, sizeof(int)), kind));
                any = true;
            }

            Check(Libc.Control(_file, Order.WriteCode(Driver, order, sizeof(int)), code));
        }
    }

    private void Describe(VirtualAxis axis)
    {
        // struct uinput_abs_setup: the code, then value, minimum, maximum, fuzz, flat, resolution.
        var data = new byte[AxisLength];
        BinaryPrimitives.WriteUInt16LittleEndian(data, axis.Code);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), axis.Min);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(12), axis.Max);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(16), axis.Fuzz);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(20), axis.Flat);
        Check(Libc.Control(_file, Order.WriteCode(Driver, 4, data.Length), data));
    }

    private void Create(string name, (ushort Vendor, ushort Product, ushort Version) id, int effects)
    {
        // struct uinput_setup: bus, vendor, product, version, name, number of effects.
        var data = new byte[SetupLength];
        BinaryPrimitives.WriteUInt16LittleEndian(data, UsbBus);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(2), id.Vendor);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(4), id.Product);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(6), id.Version);
        Encoding.ASCII.GetBytes(name, data.AsSpan(8, NameLength - 1));
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8 + NameLength), effects);
        Check(Libc.Control(_file, Order.WriteCode(Driver, 3, data.Length), data));
        Check(Libc.Control(_file, Order.NoDataCode(Driver, 1), 0));
    }

    /// <summary>Sends events as a single frame. Throws on failure.</summary>
    public void Send(ReadOnlySpan<(ushort Kind, ushort Code, int Value)> events)
    {
        lock (_lock)
        {
            if (_disposed) return;

            foreach (var (kind, code, value) in events)
            {
                Add(kind, code, value);
            }

            Add(Event.Sync, 0, 0);
            var sent = Libc.Write(_file, _events.AsSpan(0, _waiting));
            var error = Marshal.GetLastPInvokeError();
            _waiting = 0;
            if (!sent) throw new Win32Exception(error);
        }
    }

    // struct input_event: time (set by the kernel), type, code, value.
    private void Add(ushort kind, ushort code, int value)
    {
        var data = _events.AsSpan(_waiting, EventLength);
        data.Clear();
        BinaryPrimitives.WriteUInt16LittleEndian(data[16..], kind);
        BinaryPrimitives.WriteUInt16LittleEndian(data[18..], code);
        BinaryPrimitives.WriteInt32LittleEndian(data[20..], value);
        _waiting += EventLength;
    }

    /// <summary>Reads an event sent to the device, null if there is none.</summary>
    public (ushort Kind, ushort Code, int Value)? Receive()
    {
        Span<byte> data = stackalloc byte[EventLength];
        if (Libc.Read(_file, data) != EventLength) return null;

        return (BinaryPrimitives.ReadUInt16LittleEndian(
            data[16..]), BinaryPrimitives.ReadUInt16LittleEndian(data[18..]),
            BinaryPrimitives.ReadInt32LittleEndian(data[20..]));
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;

            _disposed = true;
            Libc.Control(_file, Order.NoDataCode(Driver, 2), 0);
            _file.Dispose();
        }
    }
}
