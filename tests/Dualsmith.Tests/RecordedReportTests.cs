// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>
/// Reports recorded from a real DualSense. Each line of the files starts with what was done at that moment.
/// </summary>
public class RecordedReportTests
{
    private const byte Centre = 128;
    private const int StickError = 24;
    // Raw units, controller not moving.
    private const int Gravity = 8192, GravityError = 600, GyroError = 100;

    private static Dictionary<string, InputState> Read(string file, bool bluetooth) =>
        ReadRaw(file).ToDictionary(r => r.Name, r => InputParser.Parse(r.Report, bluetooth)!);

    private static IEnumerable<(string Name, byte[] Report)> ReadRaw(string file) =>
        File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Reports", file))
            .Select(line => line.Split(' '))
            .Select(p => (p[0], Convert.FromHexString(p[1])));

    private static Buttons ButtonOf(string name) => name switch
    {
        "cross" => Buttons.Cross,
        "circle" => Buttons.Circle,
        "square" => Buttons.Square,
        "triangle" => Buttons.Triangle,
        "up" => Buttons.DPadUp,
        "right" => Buttons.DPadRight,
        "down" => Buttons.DPadDown,
        "left" => Buttons.DPadLeft,
        "l1" => Buttons.L1,
        "r1" => Buttons.R1,
        "l2" => Buttons.L2,
        "r2" => Buttons.R2,
        "l3" => Buttons.L3,
        "r3" => Buttons.R3,
        "create" => Buttons.Create,
        "options" => Buttons.Options,
        "mute" => Buttons.Mute,
        "ps" => Buttons.PS,
        "touchpad" => Buttons.Touchpad,
        _ => Buttons.None
    };

    // A stick pushed in one direction is never exactly centred in the other.
    private static void AssertAxis(byte value, bool isPushed, byte end)
    {
        if (isPushed)
        {
            Assert.Equal(end, value);
        }
        else
        {
            Assert.InRange(value, Centre - StickError, Centre + StickError);
        }
    }

    [Theory]
    [InlineData("bluetooth.txt", true, 28)]
    [InlineData("cable.txt", false, 7)]
    public void ParsesButtonsAndSticks(string file, bool bluetooth, int count)
    {
        var all = Read(file, bluetooth);
        Assert.Equal(count, all.Count);

        foreach (var (name, s) in all)
        {
            Assert.True(s is { IsFullReport: true, CrcOk: true }, name);
            Assert.Equal((name, ButtonOf(name)), (name, s.Buttons));
            Assert.Equal((name, name == "l2" ? 255 : 0, name == "r2" ? 255 : 0), (name, s.L2, s.R2));

            AssertAxis(s.LeftX, name == "left-stick-right", byte.MaxValue);
            AssertAxis(s.LeftY, name == "left-stick-up", 0);
            AssertAxis(s.RightX, name == "right-stick-left", 0);
            AssertAxis(s.RightY, name == "right-stick-down", byte.MaxValue);
        }
    }

    [Theory]
    [InlineData("bluetooth.txt", true)]
    [InlineData("cable.txt", false)]
    public void ParsesMotionAndPower(string file, bool bluetooth)
    {
        var all = Read(file, bluetooth);

        void AssertGravity(string name, Func<InputState, short> axis)
        {
            var s = all[name];
            Assert.InRange(axis(s), Gravity - GravityError, Gravity + GravityError);
            Assert.All([s.GyroX, s.GyroY, s.GyroZ], v => Assert.InRange(v, -GyroError, GyroError));
        }

        AssertGravity("rest", s => s.AccelY);
        AssertGravity("on-left-side", s => s.AccelX);
        Assert.All(all.Values, s => Assert.Equal(
            (!bluetooth, bluetooth ? ChargingState.Discharging : ChargingState.Charging), (s.UsbData, s.Charging)));
    }

    [Fact]
    public void ParsesFingers()
    {
        var all = Read("bluetooth.txt", true);
        foreach (var (name, s) in all)
        {
            var isTouched = name is "finger-top-left" or "finger-right" or "two-fingers" or "touchpad";
            Assert.Equal((name, isTouched, name == "two-fingers"), (name, s.Touch0.Active, s.Touch1.Active));
        }

        Assert.True(all["finger-top-left"].Touch0 is { X: < 100, Y: < 100 });
        Assert.True(all["finger-right"].Touch0 is { X: > 1800 and < InputState.TouchpadWidth });
        var two = all["two-fingers"];
        Assert.True(Math.Abs(two.Touch0.X - two.Touch1.X) > InputState.TouchpadWidth / 2);
    }

    /// <summary>With the usual settings a game sees the same as the controller sends.</summary>
    [Fact]
    public void VirtualDualSenseRepeatsButtons()
    {
        var profile = new DeviceProfile();
        var mapper = new InputMapper();
        foreach (var (name, raw) in ReadRaw("bluetooth.txt"))
        {
            var real = InputParser.Parse(raw, true)!;
            var report = VirtualDualSense.InputReport(raw.AsSpan(2), mapper.Map(real, profile, null), 0);
            var seen = InputParser.Parse(report, false)!;

            Assert.Equal((name, real.Buttons, real.L2, real.R2), (name, seen.Buttons, seen.L2, seen.R2));
            Assert.Equal((name, real.Touch0, real.AccelX), (name, seen.Touch0, seen.AccelX));
        }
    }
}
