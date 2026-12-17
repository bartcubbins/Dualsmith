// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Text;

namespace Dualsmith.Platform;

/// <summary>
/// Messages of the uhid interface, see linux/uhid.h. Each starts with a 32-bit type. Shorter messages are allowed, the
/// kernel fills the rest with zeros.
/// </summary>
internal static class HidMessages
{
    // From the kernel.
    public const uint Output = 6, GetReport = 9, SetReport = 13;

    // Sent to the kernel.
    private const uint Destroy = 1, GetReportAnswer = 10, Create2 = 11, Input2 = 12, SetReportAnswer = 14;

    private const int KindLength = 4, NameLength = 128, PlaceLength = 64, AddressLength = 64, MaxData = 4096;
    private const int NumbersOffset = KindLength + NameLength + PlaceLength + AddressLength;
    private const int DescriptorOffset = NumbersOffset + 20;
    private const ushort UsbBus = 3;

    /// <summary>Size of the largest message, UHID_CREATE2.</summary>
    public const int Longest = DescriptorOffset + MaxData;

    private static byte[] Message(uint kind, int length)
    {
        var message = new byte[KindLength + length];
        BinaryPrimitives.WriteUInt32LittleEndian(message, kind);
        return message;
    }

    /// <param name="address">Must be unique for each device.</param>
    public static byte[] Create(
        string name, string address, (ushort Vendor, ushort Product, ushort Version) id, ReadOnlySpan<byte> descriptor)
    {
        var message = Message(Create2, DescriptorOffset - KindLength + descriptor.Length);

        // Strings must be null-terminated.
        Encoding.ASCII.GetBytes(name, message.AsSpan(KindLength, NameLength - 1));
        Encoding.ASCII.GetBytes("dualsmith", message.AsSpan(KindLength + NameLength, PlaceLength - 1));
        Encoding.ASCII.GetBytes(address, message.AsSpan(NumbersOffset - AddressLength, AddressLength - 1));

        // Two 16-bit values followed by 32-bit ones; the last one is the country code.
        var numbers = message.AsSpan(NumbersOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(numbers, (ushort)descriptor.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(numbers[2..], UsbBus);
        BinaryPrimitives.WriteUInt32LittleEndian(numbers[4..], id.Vendor);
        BinaryPrimitives.WriteUInt32LittleEndian(numbers[8..], id.Product);
        BinaryPrimitives.WriteUInt32LittleEndian(numbers[12..], id.Version);
        descriptor.CopyTo(message.AsSpan(DescriptorOffset));

        return message;
    }

    public static byte[] Remove() => Message(Destroy, 0);

    /// <summary>Input report.</summary>
    public static byte[] Input(byte id, ReadOnlySpan<byte> report)
    {
        var message = Message(Input2, 3 + report.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(message.AsSpan(KindLength), (ushort)(1 + report.Length));
        message[KindLength + 2] = id;
        report.CopyTo(message.AsSpan(KindLength + 3));

        return message;
    }

    /// <summary>The kernel requests a feature report and waits up to five seconds for the reply.</summary>
    public static (uint Number, byte Report) Question(ReadOnlySpan<byte> message) =>
        (BinaryPrimitives.ReadUInt32LittleEndian(message[KindLength..]), message[KindLength + 4]);

    /// <param name="report">Null if the report is not supported.</param>
    public static byte[] Answer(uint number, byte[]? report)
    {
        const ushort inputOutputError = 5;
        var message = Message(GetReportAnswer, 8 + (report?.Length ?? 0));
        BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(KindLength), number);
        BinaryPrimitives.WriteUInt16LittleEndian(
            message.AsSpan(KindLength + 4), report == null ? inputOutputError : (ushort)0);
        BinaryPrimitives.WriteUInt16LittleEndian(message.AsSpan(KindLength + 6), (ushort)(report?.Length ?? 0));
        report?.CopyTo(message, KindLength + 8);

        return message;
    }

    /// <summary>Acknowledges a written report.</summary>
    public static byte[] Taken(uint number)
    {
        var message = Message(SetReportAnswer, 6);
        BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(KindLength), number);
        return message;
    }

    /// <summary>Output report including its id. Handles both message types, empty for all others.</summary>
    public static ReadOnlySpan<byte> Sent(ReadOnlySpan<byte> message)
    {
        const byte outputKind = 1;
        var body = message[KindLength..];

        switch (BinaryPrimitives.ReadUInt32LittleEndian(message))
        {
            case Output:
                return Part(body, BinaryPrimitives.ReadUInt16LittleEndian(body[MaxData..]));

            case SetReport when body[5] == outputKind:
                return Part(body[8..], BinaryPrimitives.ReadUInt16LittleEndian(body[6..]));

            default:
                return [];
        }

        static ReadOnlySpan<byte> Part(ReadOnlySpan<byte> data, int length) => data[..Math.Min(length, data.Length)];
    }
}
