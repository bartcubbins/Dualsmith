// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>State that is preserved when the app is closed.</summary>
public class RememberTests
{
    private static DeviceProfile Reopen(DeviceProfile p)
    {
        var app = new AppSettings { Profiles = { ["A"] = p } };
        var read = JsonSerializer.Deserialize(
            JsonSerializer.Serialize(app, AppJson.Default.AppSettings), AppJson.Default.AppSettings)!.Profiles["A"];
        SettingsStore.Prepare(read);

        return read;
    }

    [Theory]
    [InlineData(EmulationTarget.None)]
    [InlineData(EmulationTarget.DualSense)]
    public void RemembersLastTarget(EmulationTarget target)
    {
        var p = new DeviceProfile { Runs = target, Emulation = { Target = EmulationTarget.Xbox360 } };
        Assert.Equal(target, Reopen(Reopen(p)).Runs);
    }

    [Fact]
    public void GameChoiceIsNotSaved()
    {
        var p = new DeviceProfile { Runs = EmulationTarget.DualShock4 };
        var game = GameProfiles.Add(p, "Game");
        game.Settings.Runs = EmulationTarget.Xbox360;
        GameProfiles.Activate(p, game.Id);
        Assert.Equal(EmulationTarget.Xbox360, p.Runs);

        var read = Reopen(p);
        Assert.Equal((EmulationTarget.DualShock4, EmulationTarget.Xbox360), (read.Runs, read.Games[0].Settings.Runs));
    }

    [Fact]
    public void RemembersGyroCalibration()
    {
        var p = new DeviceProfile { Gyro = { Automatic = false } };
        p.Gyro.Set(new(1, 2, 3), new DateTime(2026, 1, 2));
        var g = Reopen(p).Gyro;
        Assert.Equal((false, new(1, 2, 3), new DateTime(2026, 1, 2)), (g.Automatic, g.Bias, g.At));
    }

    [Fact]
    public void WindowStaysOnScreen()
    {
        var screen = (0, 0, 1920, 1032);
        var usual = new WindowPlace(100, 50, 1360, 940, false);
        Assert.Equal(usual, usual.Fit(screen));
        // Snapped to a side.
        var half = new WindowPlace(-7, 0, 974, 1039, true);
        Assert.Equal(half, half.Fit(screen));
        Assert.Equal(
            new WindowPlace(1720, 984, 1360, 940, false), new WindowPlace(3000, 1500, 1360, 940, false).Fit(screen));
        Assert.Equal(
            (-2388, -12, 1360),
            new WindowPlace(-5000, -900, 1360, 940, false).Fit((-1228, 0, 1920, 1032)) is var p
                ? (p.X, p.Y, p.Width)
                : default);
        Assert.Equal(
            (1944, 1056),
            new WindowPlace(0, 0, 3800, 2100, false).Fit(screen) is var q ? (q.Width, q.Height) : default);
    }
}
