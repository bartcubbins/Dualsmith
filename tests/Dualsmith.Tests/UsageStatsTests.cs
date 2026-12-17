// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class UsageStatsTests
{
    private static byte[] Block(params (int Offset, uint Value, int Size)[] values)
    {
        var b = new byte[336];
        foreach (var (offset, value, size) in values)
        {
            var bytes = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
            bytes.AsSpan(0, size).CopyTo(b.AsSpan(1 + offset));
        }

        return b;
    }

    private static uint Value(List<UsageRow> rows, string name) => rows.Single(r => r.Name == name).Value;

    [Fact]
    public void ReadsStandardLayout()
    {
        var s = UsageStats.Parse(
            Block(
                (21, 9_000_000, 4),
                (60, 22, 2),
                (66, 874, 2),
                (59, 1, 1),
                (86, 459_694, 4),
                (108, 2617, 2),
                (110, 5, 4),
                (114, 127_336, 4),
                (186, 104, 4)),
            false,
            0x0630)!;
        Assert.True(s.IsFull);
        Assert.Equal(9_000_000u, s.Time[0].Value);
        Assert.Equal(22u, Value(s.Connections, "info.FullCharges"));
        Assert.Equal(874u, Value(s.Connections, "info.USBConnections"));
        Assert.Equal(1u, Value(s.Connections, "info.ChargingErrorsPowerController"));
        Assert.Equal(20, s.Buttons.Count);
        Assert.Equal(5u, Value(s.Buttons, "D-pad ↑"));
        // Not truncated to 16 bits.
        Assert.Equal(127_336u, Value(s.Buttons, "D-pad ↓"));
        Assert.Equal(104u, Value(s.Buttons, "Mute"));
        Assert.Equal((459_694u, 2617u), (s.Sticks[0].Value, s.Sticks[^1].Value));
    }

    [Fact]
    public void FullReportHasNoSerialNumbers()
    {
        var stats = UsageStats.Parse(
            Block((21, 9_000_000, 4), (110, 5, 4), (114, 1000, 4), (166, 70, 4), (186, 104, 4)), false, 0x0630)!;
        var report = UsageReport.From(stats);

        Assert.Equal(20, report.Buttons.Length);
        Assert.Equal((1, 0.005), (report.Buttons.Max(b => b.Part), report.Buttons[0].Part));
        // Touches are not presses.
        Assert.Equal(Loc.F("health.InTotal", "1\u00A0109"), report.Total);
        Assert.Equal(
            ["common.Sticks", "info.UsageTime", "info.ConnectionsAndBattery"], report.Groups.Select(g => g.Title));

        var edge = UsageReport.From(UsageStats.Parse(Block((21, 1, 4)), true, 0x0630)!);
        Assert.All(edge.Groups.SelectMany(g => g.Rows), r => Assert.False(r.IsSecret));

        // Older firmware only reports the time.
        var old = UsageReport.From(UsageStats.Parse(Block((21, 3600, 4)), false, 0x0452)!);
        Assert.Empty(old.Buttons);
        Assert.Equal("info.UsageTime", Assert.Single(old.Groups).Title);
    }

    [Fact]
    public void UnwrittenMemoryIsZero()
    {
        foreach (var edge in new[] { false, true })
        {
            var b = new byte[336];
            Array.Fill(b, (byte)0xFF);

            var s = UsageStats.Parse(b, edge, 0x0630)!;
            foreach (var r in s.Time
                .Concat(s.Connections)
                .Concat(s.Buttons)
                .Concat(s.Sticks)
                .Where(r => r.Name != "info.StatisticsRecords"))
            {
                Assert.Equal((r.Name, 0u), (r.Name, r.Value));
            }
        }
    }

    [Fact]
    public void ReadsPartlyWrittenCounter()
    {
        var s = UsageStats.Parse(
            Block((21, 0xFF9616DE, 4), (110, 0xFFFF1234, 4), (114, 0x000BD06D, 4)), false, 0x0630)!;
        Assert.Equal(0x9616DEu, s.Time[0].Value);
        Assert.Equal((0x1234u, 774_253u), (Value(s.Buttons, "D-pad ↑"), Value(s.Buttons, "D-pad ↓")));
    }

    [Fact]
    public void ReadsEdgeLayout()
    {
        var s = UsageStats.Parse(
            Block(
                (17, 0xEDF00007, 4),
                (118, 11, 4),
                (130, 12, 4),
                (134, 13, 4),
                (166, 14, 4),
                (172, 15, 2),
                (182, 0x31415141, 4),
                (199, 70_000, 4),
                (211, 16, 4),
                (252, 17, 4)),
            true,
            0x0177)!;
        Assert.Equal(7u, Value(s.Time, "info.StatisticsRecords"));
        Assert.Equal(
            (11u, 12u, 13u), (Value(s.Buttons, "L1"), Value(s.Buttons, "info.L2FullTravel"), Value(s.Buttons, "R1")));
        Assert.Equal((14u, 15u), (Value(s.Buttons, "PS"), Value(s.Buttons, "Mute")));
        Assert.Equal(("AQA1", 70_000u), (s.Sticks[0].Text, s.Sticks[1].Value));
        Assert.Equal((16u, 17u), (Value(s.Buttons, "L3"), Value(s.Buttons, "info.RightFnButton")));
    }

    [Fact]
    public void OldFirmwareGivesOnlyTotalTime()
    {
        var s = UsageStats.Parse(Block((21, 3600, 4)), false, 0x0452)!;
        Assert.False(s.IsFull);
        Assert.Equal(3600u, Assert.Single(s.Time).Value);
        Assert.Empty(s.Buttons);
        Assert.Null(UsageStats.Parse(null, false, 0x0630));
    }
}
