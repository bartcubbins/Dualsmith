// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Remote;
using Xunit;

namespace Dualsmith.Tests;

public sealed class PadNewsTests
{
    private readonly PadNews _news = new();
    private double _time = 100;

    private static RemotePad Pad(int percent, ChargingState charging = ChargingState.Discharging, string id = "a") =>
        new(id, "DualSense", false, true, true, "", "auto", new RemoteBattery(percent, charging, LowAt: 20));

    // Checks several times, because some notifications are delayed.
    private List<Notice> Update(params RemotePad[] pads)
    {
        var all = new List<Notice>();
        for (var i = 0; i < 4; i++)
        {
            all.AddRange(_news.GetNotices(_time += 2, pads));
        }

        return all;
    }

    [Fact]
    public void DoesNotRepeatShownNotice()
    {
        Assert.Empty(Update(Pad(15), Pad(100, ChargingState.Full, "b"), Pad(0, id: "c") with { Battery = null }));
        Assert.Empty(Update(Pad(14), Pad(100, ChargingState.Full, "b"), Pad(0, id: "c") with { Battery = null }));
    }

    [Fact]
    public void LowBatteryNotifiesTwice()
    {
        Assert.Empty(Update(Pad(25)));
        Assert.Equal(NoticeKind.Battery, Assert.Single(Update(Pad(20))).Kind);
        Assert.Empty(Update(Pad(15)));
        Assert.Equal(NoticeKind.Battery, Assert.Single(Update(Pad(5))).Kind);
        Assert.Empty(Update(Pad(10)));
        Assert.Empty(Update(Pad(5)));
    }

    [Fact]
    public void ChargingResetsLowBattery()
    {
        Update(Pad(15));
        Assert.Empty(Update(Pad(15, ChargingState.Charging)));
        Assert.Equal(Loc.T("notice.Charged"), Assert.Single(Update(Pad(100, ChargingState.Full))).Title);
        Assert.Equal(Loc.T("notice.BatteryIsLow"), Assert.Single(Update(Pad(15))).Title);
    }

    [Fact]
    public void ConnectAndDisconnect()
    {
        Update(Pad(80));
        var came = Assert.Single(Update(Pad(80), Pad(60, id: "b")));
        Assert.Equal((NoticeKind.Connection, "b", Loc.T("notice.Connected")), (came.Kind, came.Key, came.Title));

        var gone = Assert.Single(Update(Pad(80)));
        Assert.Equal((NoticeKind.Connection, "b", Loc.T("notice.Disconnected")), (gone.Kind, gone.Key, gone.Title));
    }

    [Fact]
    public void IgnoresShortDisconnect()
    {
        Update(Pad(80));
        Assert.Empty(_news.GetNotices(_time += 1, []));
        Assert.Empty(Update(Pad(80)));
    }
}
