// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Pad3D;
using Xunit;

namespace Dualsmith.Tests;

public class NoticesTests
{
    private readonly Notices _notices = new();
    private double _time;

    private static PadNow Pad(
        int battery = 55,
        ChargingState charging = ChargingState.Discharging,
        bool bluetooth = true,
        string sees = "DualSense",
        string error = "") =>
        new("A", "DualSense", bluetooth, true, battery, charging, 15, sees, sees != "DualSense", error);

    // Keeps the same state for some seconds, checked twice per second like in the app.
    private List<Notice> For(double seconds, params PadNow[] pads)
    {
        var all = new List<Notice>();
        for (var end = _time + seconds; _time < end; _time += 0.5)
        {
            all.AddRange(_notices.Step(_time, pads));
        }

        return all;
    }

    [Fact]
    public void MuteNotifiesImmediately()
    {
        Assert.DoesNotContain(For(5, Pad()), n => n.Kind == NoticeKind.Microphone);
        var off = Assert.Single(For(0.5, Pad() with { IsMuted = true }));
        Assert.Equal((NoticeKind.Microphone, NoticeLight.Red), (off.Kind, off.Light));
        Assert.Empty(For(5, Pad() with { IsMuted = true }));
        Assert.Equal(NoticeLight.Green, Assert.Single(For(0.5, Pad())).Light);
    }

    [Fact]
    public void ConnectionNotifiesOnce()
    {
        Assert.Empty(For(1, Pad() with { IsKnown = false }));
        var n = Assert.Single(For(10, Pad(sees: "Xbox 360")));
        Assert.Equal(
            (NoticeKind.Connection, "DualSense, Bluetooth\nGames see: Xbox 360", NoticeLight.Blue, 55),
            (n.Kind, n.More, n.Light, n.Battery?.Percent));

        // Brief connection loss.
        Assert.Empty(For(2));
        Assert.Empty(For(5, Pad(sees: "Xbox 360")));
        For(1);
        // Switched to the cable.
        Assert.Contains("USB", Assert.Single(For(5, Pad(bluetooth: false, sees: "Xbox 360"))).More);
        // Games receive the physical controller.
        Assert.Equal(
            "DualSense, USB + Bluetooth",
            Assert.Single(new NoticesTests().For(5, Pad(bluetooth: false) with { AlsoBluetooth = true })).More);

        var gone = Assert.Single(For(10));
        Assert.Equal(("DualSense", NoticeLight.Off, 55), (gone.More, gone.Light, gone.Battery?.Percent));
    }

    [Fact]
    public void ConnectionNotifiesWithoutWaiting()
    {
        Assert.Empty(For(0.5, Pad() with { IsKnown = false, IsReady = true }));
        Assert.Equal(NoticeKind.Connection, Assert.Single(For(0.5, Pad() with { IsReady = true })).Kind);
    }

    [Fact]
    public void PhoneConnectionNotifiesOnce()
    {
        List<Notice> At(double time, params (string, string)[] phones) => _notices.Phones(time, phones);

        var n = Assert.Single(At(0, ("a", "Pixel")));
        Assert.Equal((NoticeKind.Phone, "a"), (n.Kind, n.Key));
        Assert.Contains("Pixel", n.More);
        Assert.Empty(At(1, ("a", "Pixel")));
        Assert.Empty(At(2));
        // The screen was off for a while.
        Assert.Empty(At(50, ("a", "Pixel")));
        Assert.Equal("b", Assert.Single(At(51, ("a", "Pixel"), ("b", "Galaxy"))).Key);
        Assert.Single(At(200, ("a", "Pixel")));
    }

    [Fact]
    public void ConnectionWithoutBattery() =>
        Assert.Null(Assert.Single(For(10, Pad() with { IsKnown = false })).Battery);

    [Fact]
    public void NoticesHaveText()
    {
        var all = For(5, Pad(25));
        all.AddRange(For(5, Pad(15)));
        all.AddRange(For(5, Pad(15) with { IsMuted = true }));
        all.AddRange(For(5, Pad(15, sees: "Xbox 360") with { IsMuted = true }));
        all.AddRange(For(5, Pad(90, ChargingState.Charging)));
        all.AddRange(For(5, Pad(100, ChargingState.Full)));
        all.AddRange(For(10));
        Assert.True(all.Count >= 7);
        Assert.All(all, n => Assert.NotEqual("", n.More.Trim()));
    }

    [Fact]
    public void LowBatteryNotifiesTwice()
    {
        For(5, Pad(25));
        Assert.Equal(NoticeKind.Battery, Assert.Single(For(20, Pad(15))).Kind);
        Assert.Empty(For(20, Pad(15)));
        Assert.Single(For(20, Pad(5)));
        Assert.Empty(For(20, Pad(0)));
        Assert.Empty(For(20, Pad(15, ChargingState.Charging)));
        Assert.Equal("Controller charged", Assert.Single(For(20, Pad(100, ChargingState.Full))).Title);
        Assert.Empty(For(5, Pad(95, ChargingState.Charging)));
        // Trickle charging.
        Assert.Empty(For(5, Pad(100, ChargingState.Full)));
        Assert.Empty(For(5, Pad(95)));
        Assert.Single(For(5, Pad(15)));
    }

    [Fact]
    public void FullAtStartIsIgnored() => Assert.Single(For(10, Pad(100, ChargingState.Full)));

    [Fact]
    public void ProfileNotifiesAfterEmulationRestart()
    {
        For(5, Pad(sees: "Xbox 360"));
        // Restarts.
        Assert.Empty(For(0.5, Pad()));
        Assert.Equal("Games see: DualShock 4", Assert.Single(For(5, Pad(sees: "DualShock 4"))).Title);
        Assert.Contains("Emulation is off.", Assert.Single(For(5, Pad())).More);
        For(5, Pad(sees: "Xbox 360"));
        Assert.Equal("Emulation has stopped", Assert.Single(For(5, Pad(error: "x"))).Title);
    }
}

public class PadPictureTests
{
    [Theory]
    [InlineData(0.37, 0.57, PadZone.Sticks)]
    [InlineData(0.63, 0.57, PadZone.Sticks)]
    [InlineData(0.5, 0.3, PadZone.Touchpad)]
    [InlineData(0.75, 0.48, PadZone.Buttons)]
    [InlineData(0.5, 0.475, PadZone.Sound)]
    [InlineData(0.5, 0.54, PadZone.Games)]
    [InlineData(0.2, 0.7, PadZone.None)]
    [InlineData(-0.1, 0.5, PadZone.None)]
    [InlineData(1, 1, PadZone.None)]
    public void FindsPictureParts(double x, double y, PadZone zone) =>
        Assert.Equal(zone, PadPicture.ZoneAt(x, y));
}
