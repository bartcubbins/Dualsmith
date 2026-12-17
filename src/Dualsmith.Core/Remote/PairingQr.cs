// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Net;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;
using ZXing.QrCode.Internal;

namespace Dualsmith.Core.Remote;

/// <summary>
/// Pairing link with the address of the PC and the pairing code. It opens the app on the phone. The link does not
/// contain the key, so it is useless once a phone has paired or the code has expired after three minutes.
/// </summary>
public static class PairingQr
{
    /// <summary>URI scheme, also declared in the Android manifest.</summary>
    public const string Scheme = "dualsmith", Host = "pair";

    private const string Start = $"{Scheme}://{Host}/";
    private const int MaxAddresses = 6;

    /// <param name="addresses">All addresses of the PC, because the network of the phone is unknown.</param>
    public static string Text(IEnumerable<string> addresses, int port, string code) =>
        $"{Start}{code}/{port}/{string.Join('/', addresses.Take(MaxAddresses))}";

    /// <summary>Null for unrelated QR codes.</summary>
    public static (string[] Addresses, int Port, string Code)? Read(string text)
    {
        if (!text.StartsWith(Start, StringComparison.OrdinalIgnoreCase)) return null;

        var parts = text[Start.Length..].Split('/');
        if (parts.Length is < 3 or > 2 + MaxAddresses || PairingCode.Read(parts[0]) is not { } code)
        {
            return null;
        }

        if (!int.TryParse(parts[1], out var port) || port is < 1 or > 65535) return null;

        var addresses = parts[2..];
        return addresses.All(a => IPAddress.TryParse(a, out var ip) && RemoteProtocol.IsLocal(ip))
            ? (addresses, port, code)
            : null;
    }

    /// <summary>True = black, indexed by row first. Needs a quiet zone of four modules.</summary>
    public static bool[,] Draw(string text)
    {
        var m = Encoder.encode(text, ErrorCorrectionLevel.M).Matrix;
        var squares = new bool[m.Height, m.Width];

        for (var y = 0; y < m.Height; y++)
        {
            for (var x = 0; x < m.Width; x++)
            {
                squares[y, x] = m[x, y] == 1;
            }
        }

        return squares;
    }

    /// <summary>Looks for a QR code in a camera frame.</summary>
    /// <param name="brightness">One byte per pixel.</param>
    /// <param name="stride">Row pitch in bytes.</param>
    public static string? Find(byte[] brightness, int stride, int width, int height)
    {
        try
        {
            var picture = new PlanarYUVLuminanceSource(brightness, stride, height, 0, 0, width, height, false);
            return new QRCodeReader().decode(new BinaryBitmap(new HybridBinarizer(picture)))?.Text;
        }
        catch (Exception ex) when (ex is ReaderException or IndexOutOfRangeException or ArgumentException)
        {
            // Incomplete or not a pairing code.
            return null;
        }
    }
}
