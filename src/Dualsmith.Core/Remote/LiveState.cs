// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Numerics;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Remote;

/// <summary>Raw reports and orientation, as needed for the 3D view.</summary>
public sealed record LiveState(InputState Input, byte[] Output, Quaternion Rotation)
{
    // 1 = simple Bluetooth report, four components of the rotation, length of the input report, followed by the input
    // report and the output report.
    private const int Header = 1 + 16 + 1;

    /// <param name="input">Last raw input report.</param>
    public static byte[] Pack(byte[] input, bool bluetooth, byte[] output, Quaternion rotation)
    {
        var full = bluetooth
            && input.Length >= InputParser.BtFullReportLength
            && input[0] == InputParser.ReportIdBtFull;
        // The state has the same layout, so a full Bluetooth report is sent like one received by cable.
        if (full)
        {
            // Without report id and Bluetooth counter at the start and checksum at the end.
            input = [InputParser.ReportIdUsb, .. input.AsSpan(2, 63)];
        }
        else
        {
            input = input.AsSpan(0, Math.Min(input.Length, 64)).ToArray();
        }

        var b = new byte[Header + input.Length + output.Length];
        b[0] = (byte)(bluetooth && !full ? 1 : 0);
        BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(1), rotation.X);
        BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(5), rotation.Y);
        BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(9), rotation.Z);
        BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(13), rotation.W);
        b[17] = (byte)input.Length;
        input.CopyTo(b, Header);
        output.CopyTo(b, Header + input.Length);

        return b;
    }

    public static LiveState? Unpack(ReadOnlySpan<byte> b)
    {
        if (b.Length < Header || b.Length < Header + b[17]) return null;
        if (InputParser.Parse(b.Slice(Header, b[17]), b[0] == 1) is not { } input) return null;

        float At(ReadOnlySpan<byte> s) => BinaryPrimitives.ReadSingleLittleEndian(s);

        return new(input, b[(Header + b[17])..].ToArray(), new(At(b[1..]), At(b[5..]), At(b[9..]), At(b[13..])));
    }
}
