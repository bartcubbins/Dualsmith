// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Text;

namespace Dualsmith.Core.Emulation;

/// <summary>
/// The metadata of an Xbox controller: which messages it knows and which interfaces games may use. The meaning of the
/// fields is in 2.2.2 of [MS-GIPUSB], see <see cref="VirtualXboxSeries"/> for the link.
/// </summary>
internal static class GipMetadata
{
    private const string Gamepad = "Windows.Xbox.Input.Gamepad";

    // Offset table of the device part: its length, the offsets of the six parts and four reserved fields.
    private const int HeaderLength = 16, TableLength = 22;
    private const byte Upstream = 0x10, Downstream = 0x08;

    /// <summary>Interfaces of every gamepad, from the example in 2.2.2.</summary>
    public static readonly Guid[] Standard =
    [
        new("9776FF56-9BFD-4581-AD45-B645BBA526D6"), // IController
        new("082E402C-07DF-45E1-A5AB-A3127AF197B5"), // IGamepad
        new("B8F31FE7-7386-40E9-A9F8-2F21263ACFB7"), // INavigationController
    ];

    /// <summary>
    /// Opts out of the security handshake, which needs a chip from Microsoft (5.1). Consoles do not accept that.
    /// </summary>
    public static readonly Guid NoSecurity = new("7A34CE77-7DE2-45C6-8CA4-0042C08BD94A");

    /// <summary>The input report ends with the Share button (3.1.5.6.1.3.1).</summary>
    public static readonly Guid ShareButton = new("ECDDD2FE-D387-4294-BD96-1A712E3DC77D");

    /// <param name="inputLength">Length of the input report without its header.</param>
    public static byte[] Build(ushort major, ushort minor, IReadOnlyList<Guid> interfaces, byte inputLength)
    {
        // In the order of the offset table.
        byte[][] parts =
        [
            [1, (byte)major, (byte)(major >> 8), (byte)minor, (byte)(minor >> 8)], // supported firmware versions
            [0],                   // audio formats
            [6, 1, 2, 3, 4, 6, 7], // system messages to the host, see 2.2.2.4.1
            [5, 1, 4, 5, 6, 10],   // system messages from the host, see 2.2.2.4.2
            [1, (byte)Gamepad.Length, 0, .. Encoding.ASCII.GetBytes(Gamepad)],
            [(byte)interfaces.Count, .. interfaces.SelectMany(i => i.ToByteArray())],
        ];

        var table = new byte[TableLength];
        var end = TableLength;
        for (var i = 0; i < parts.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(table.AsSpan(2 + i * 2), (ushort)end);
            end += parts[i].Length;
        }

        BinaryPrimitives.WriteUInt16LittleEndian(table, (ushort)end);

        byte[] all =
        [
            HeaderLength, 0, 1, .. new byte[HeaderLength - 3], // version 1.0
            .. table,
            .. parts.SelectMany(p => p),
            2,                                                 // number of messages
            .. Message(VirtualXboxSeries.Input, inputLength, Upstream),
            .. Message(VirtualXboxSeries.Motors, VirtualXboxSeries.MotorsLength, Downstream),
        ];
        BinaryPrimitives.WriteUInt16LittleEndian(all.AsSpan(HeaderLength - 2), (ushort)all.Length);

        return all;
    }

    // A message of the gamepad itself (2.2.2.5). The period and the timeout stay 0.
    private static byte[] Message(byte type, byte length, byte direction)
    {
        // Data type.
        const byte custom = 1;
        var m = new byte[23];
        (m[0], m[2], m[3], m[5], m[7]) = ((byte)m.Length, type, length, custom, direction);

        return m;
    }
}
