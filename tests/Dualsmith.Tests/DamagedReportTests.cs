// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only


using Dualsmith.Core.DualSense;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Reports can be corrupted over Bluetooth.</summary>
public class DamagedReportTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private static byte[] Report(byte number, byte leftX, bool isDamaged = false)
    {
        var report = new byte[InputParser.BtFullReportLength];
        report[0] = 0x31;
        report[1] = (byte)(number << 4 | 1);
        report[2] = leftX;
        // D-pad released.
        report[9] = 8;
        Crc32.Append(Crc32.SeedInput, report);
        if (isDamaged)
        {
            // Cross.
            report[9] |= 0x20;
        }

        return report;
    }

    [Fact]
    public async Task PressesNoButtons()
    {
        var hid = new SilentHid();
        using var device = new DualSenseDevice(hid);
        List<Buttons> pressed = [];
        var damaged = 0;
        var end = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        device.DamagedReceived += (_, _) => damaged++;
        device.InputReceived += (_, state) =>
        {
            pressed.Add(state.Buttons);
            if (state.LeftX == 3)
            {
                end.SetResult();
            }
        };

        hid.Say(Report(1, 1));
        hid.Say(Report(2, 2, isDamaged: true));
        hid.Say(Report(3, 3));
        await end.Task.WaitAsync(Patience);

        Assert.Equal([Buttons.None, Buttons.None], pressed);
        Assert.Equal(1, damaged);
    }

    /// <summary>The sequence number may be corrupted too, so it must not count as further losses.</summary>
    [Fact]
    public void CountedOnce()
    {
        var history = new LinkHistory();
        var counter = new ReportCounter(isBluetooth: true, history);
        ReportStats? stats = null;
        for (var i = 0; stats == null; i++)
        {
            stats = counter.Add(new InputState
            {
                IsFullReport = true,
                CrcOk = i != 5,
                SeqNo = (byte)(i == 5 ? 12 : i & 0x0F),
                ReceivedTicks = System.Diagnostics.Stopwatch.GetTimestamp()
                    + i * System.Diagnostics.Stopwatch.Frequency / 250
            });
        }

        Assert.Equal((1L, 0L), (stats.CrcErrors, stats.DroppedSeq));
    }
}
