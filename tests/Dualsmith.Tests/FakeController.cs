// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Core.DualSense;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Behaves like a DualSense: calibration lives in RAM, unlock+lock copies it to flash.</summary>
internal sealed class FakeController : IFeatureTransport
{
    public ushort[] Ram = [.. Enumerable.Range(1, 12).Select(i => (ushort)(i * 300))];
    public ushort[] Flash = [];
    public bool Unlocked, RejectWrites, FailUnlock;
    public readonly List<string> Log = [];
    private readonly byte[] _r81 = new byte[64], _r83 = new byte[64];

    public byte[]? GetFeature(byte id) => (byte[])(id == 0x81 ? _r81 : _r83).Clone();

    public bool SetFeature(ReadOnlySpan<byte> r)
    {
        Log.Add($"{r[0]:X2}:{r[1]},{r[2]},{r[3]}");
        if (r[0] == 0x82)
        {
            new byte[] { 0x83, 1, r[3], (byte)(r[1] == 2 ? 2 : 1) }.CopyTo(_r83, 0);
            return true;
        }

        Array.Clear(_r81);
        _r81[0] = 0x81;
        _r81[1] = r[1];
        _r81[2] = r[2];
        _r81[3] = 2;

        switch (r[1], r[2])
        {
            case (12, 2):
                Buffer.BlockCopy(Ram, 0, _r81, 4, 24);
                break;
            case (12, 1) when !RejectWrites:
                Ram = MemoryMarshal.Cast<byte, ushort>(r.Slice(3, 24)).ToArray();
                break;
            case (3, 2):
                if (FailUnlock) return false;

                Assert.Equal(new byte[] { 101, 50, 64, 12 }, r.Slice(3, 4).ToArray());
                Unlocked = true;
                break;
            case (3, 1):
                if (Unlocked)
                {
                    Flash = (ushort[])Ram.Clone();
                }

                Unlocked = false;
                break;
            case (3, 3):
                _r81[4] = (byte)(Unlocked ? 0 : 1);
                break;
        }

        return true;
    }
}
