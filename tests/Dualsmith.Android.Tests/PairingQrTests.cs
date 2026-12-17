// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Remote;
using Xunit;

namespace Dualsmith.Tests;

public sealed class PairingQrTests
{
    [Fact]
    public void RoundTrip()
    {
        // The simulated camera cannot read every pattern.
        const string code = "ABCDEFGH";
        var text = PairingQr.Text(["192.168.1.5", "10.0.0.7"], RemoteProtocol.Port, code);
        var squares = PairingQr.Draw(text);
        var n = squares.GetLength(0);

        // Simulates a camera picture: greyscale, slightly rotated and not filling the frame.
        const int width = 640, height = 480, stride = 672;
        const double size = 6.5, angle = 0.3;
        var picture = new byte[stride * height];

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                double dx = x - 330, dy = y - 235;
                var col = (dx * Math.Cos(angle) + dy * Math.Sin(angle)) / size + n / 2.0;
                var row = (dy * Math.Cos(angle) - dx * Math.Sin(angle)) / size + n / 2.0;
                var black = col >= 0 && row >= 0 && col < n && row < n && squares[(int)row, (int)col];
                picture[y * stride + x] = (byte)((black ? 60 : 190) + (x * 7 + y * 13) % 11);
            }
        }

        Assert.Equal(text, PairingQr.Find(picture, stride, width, height));
        var read = PairingQr.Read(text)!.Value;
        Assert.Equal((RemoteProtocol.Port, code), (read.Port, read.Code));
        Assert.Equal(["192.168.1.5", "10.0.0.7"], read.Addresses);
    }

    [Fact]
    public void EmptyPicture() => Assert.Null(PairingQr.Find(new byte[320 * 240], 320, 320, 240));

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("dualsmith://pair/")]
    [InlineData("dualsmith://pair/ABCDEFGH/47620")]
    [InlineData("dualsmith://pair/ABCDEFGH/47620/8.8.8.8")] // not a local address
    [InlineData("dualsmith://pair/ABCDEFGH/99999/192.168.1.5")]
    [InlineData("dualsmith://pair/ABC/47620/192.168.1.5")]
    [InlineData("dualsmith://pair/ABCDEFGH/47620/example.com")]
    public void RejectsOtherCodes(string text) => Assert.Null(PairingQr.Read(text));
}
