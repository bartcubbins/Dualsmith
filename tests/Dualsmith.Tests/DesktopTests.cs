// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.History;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Input reports at a constant rate with matching timestamps.</summary>
internal sealed class Reports
{
    // Seconds.
    public const double Step = 0.004;
    private double _time = 1;

    public double Time => _time;

    public InputState Next(Action<InputState>? change = null)
    {
        _time += Step;
        var s = new InputState
        {
            LeftX = 128,
            LeftY = 128,
            RightX = 128,
            RightY = 128,
            IsFullReport = true,
            AccelY = 8192,
            ReceivedTicks = (long)(_time * Stopwatch.Frequency),
            SensorTimestamp = (uint)(_time * 3_000_000),
        };
        change?.Invoke(s);

        return s;
    }

    public void Run(double seconds, Action<InputState> feed, Action<InputState>? change = null)
    {
        for (var i = 0; i < seconds / Step; i++)
        {
            feed(Next(change));
        }
    }
}

public class DesktopInputTests
{
    private sealed class Desk : IKeyOutput, IMouseOutput
    {
        public readonly List<string> Log = [];
        public int X, Y, Rolled;
        public void Key(int code, bool down) => Log.Add((down ? "+" : "-") + KeyNames.GetName(code));
        public void Move(int dx, int dy) => (X, Y) = (X + dx, Y + dy);
        public void Left(bool down) { }
        public void Right(bool down) { }
        public void Wheel(int delta) => Rolled += delta;
        public void WheelSideways(int delta) { }
    }

    private readonly Desk _desk = new();
    private readonly DesktopInput _input;
    private readonly DeviceProfile _p = new();
    private readonly Reports _reports = new();

    public DesktopInputTests() => _input = new DesktopInput(_desk, _desk);

    private void Feed(Action<InputState>? change = null, double seconds = 0.004) =>
        _reports.Run(seconds, s => _input.Feed(s, _p, null, false), change);

    private void Map(SourceButton source, KeyStroke key)
    {
        var m = _p.Emulation.Mappings.First(m => m.Source == source);
        m.Target = VirtualButton.Keyboard;
        m.Key = key;
    }

    [Fact]
    public void PressesAndReleasesKeyWithModifiers()
    {
        Map(SourceButton.Cross, new('S', KeyModifiers.Ctrl | KeyModifiers.Shift));
        Feed(s => s.Buttons = Buttons.Cross);
        Feed(s => s.Buttons = Buttons.Cross);
        Assert.Equal(["+Ctrl", "+Shift", "+S"], _desk.Log);
        Feed();
        Assert.Equal(["-S", "-Shift", "-Ctrl"], _desk.Log.Skip(3));
    }

    [Fact]
    public void OnlyKeysRepeat()
    {
        Map(SourceButton.Cross, new('W'));
        Feed(s => s.Buttons = Buttons.Cross, 0.9);
        Assert.InRange(_desk.Log.Count(k => k == "+W"), 10, 18);
        _input.Release();
        Assert.Equal("-W", _desk.Log[^1]);

        _desk.Log.Clear();
        Map(SourceButton.Cross, new(1));
        Feed(s => s.Buttons = Buttons.Cross, 0.9);
        Assert.Single(_desk.Log);
    }

    [Fact]
    public void SharedModifier()
    {
        Map(SourceButton.Cross, new('A', KeyModifiers.Shift));
        Map(SourceButton.Circle, new('B', KeyModifiers.Shift));
        Feed(s => s.Buttons = Buttons.Cross);
        Feed(s => s.Buttons = Buttons.Cross | Buttons.Circle);
        Feed(s => s.Buttons = Buttons.Circle);
        Assert.Equal(["+Shift", "+A", "+B", "-A"], _desk.Log);
    }

    [Fact]
    public void StickHasEightDirections()
    {
        _p.Emulation.LeftStickAs = StickTarget.Wasd;
        Feed(s => s.LeftY = 0);
        Assert.Equal(["+W"], _desk.Log);
        Feed(s =>
        {
            s.LeftX = 230;
            s.LeftY = 25;
        });
        Assert.Equal(["+W", "+D"], _desk.Log);
        Feed();
        Assert.Equal(["-D", "-W"], _desk.Log.Skip(2));

        // The game does not receive this stick.
        var v = new InputMapper().Map(
            new InputState { LeftX = 255, LeftY = 128, RightX = 255, RightY = 128 }, _p, null);
        Assert.Equal((0.0, true), (v.LX, v.RX > 0.9));
    }

    [Fact]
    public void StickMovesPointerAndWheel()
    {
        _p.Emulation.LeftStickAs = StickTarget.Pointer;
        _p.Emulation.RightStickAs = StickTarget.Scroll;
        Feed(s =>
        {
            s.LeftX = 255;
            s.RightY = 0;
        }, 0.5);
        Assert.InRange(_desk.X, 500, 800);
        Assert.InRange(_desk.Rolled, 900, 1300);
        Assert.Equal(0, _desk.Rolled % 30);
        Assert.Empty(_desk.Log);
    }

    [Fact]
    public void MappedTriggerIsHiddenFromGame()
    {
        Map(SourceButton.R2Digital, new(1));
        var v = new InputMapper().Map(
            new InputState { L2 = 255, R2 = 255, Buttons = Buttons.L2 | Buttons.R2 }, _p, null);
        Assert.Equal((1.0, 0.0), (v.LT, v.RT));
        Assert.False(v.Buttons.Contains(VirtualButton.Keyboard));
    }

    [Fact]
    public void GyroMovesPointer()
    {
        _p.Emulation.Gyro = GyroMode.Mouse;
        _p.Emulation.GyroActivation = GyroActivation.WhileL2;
        Feed(s => s.GyroY = GyroAimTests.Raw(-90), 1);
        Assert.Equal(0, _desk.X);
        Feed(s =>
        {
            s.GyroY = GyroAimTests.Raw(-90);
            s.L2 = 255;
        }, 1);
        // 90 degrees, 12 steps each.
        Assert.InRange(_desk.X, 1040, 1120);
    }
}

public class GyroAimTests
{
    /// <summary>Raw value for an angular rate without calibration.</summary>
    public static short Raw(double dps) => (short)Math.Round(dps / ImuCalibration.DefaultGyro(1000, 0, 0).Item1 * 1000);

    private readonly GyroAim _aim = new();

    private readonly EmulationSettings _e = new()
    {
        GyroActivation = GyroActivation.Always,
        GyroSmoothing = 0,
        GyroDeadzoneDps = 0
    };

    private readonly Reports _reports = new();
    private System.Numerics.Vector3 _bias;

    private (double X, double Y) Turn(double seconds, Action<InputState> change)
    {
        double x = 0, y = 0;
        _reports.Run(seconds, s =>
        {
            var (dx, dy, dt) = _aim.Feed(s, _e, _bias, null);
            x += dx * dt;
            y += dy * dt;
        }, change);
        return (x, y);
    }

    [Fact]
    public void GyroBiasIsIgnored()
    {
        _bias = new(0.8f, -1.2f, 0);
        var (x, y) = Turn(5, s => (s.GyroX, s.GyroY) = (Raw(0.8), Raw(-1.2)));
        Assert.InRange(x, -0.2, 0.2);
        Assert.InRange(y, -0.2, 0.2);
        Assert.InRange(Turn(3, s => (s.GyroX, s.GyroY) = (Raw(0.8), Raw(-31.2))).X, 88, 92);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(20)]
    [InlineData(200)]
    public void SmoothingKeepsDistance(double dps)
    {
        _e.GyroSmoothing = 1;
        var time = 0.0;
        // Includes noise, so it is not mistaken for sensor bias.
        var (x, _) = Turn(1, s =>
        {
            s.GyroY = Raw(-dps);
            s.AccelX = (short)(((int)(time += 1) & 1) * 1000);
        });
        var (rest, _) = Turn(1, s => s.AccelX = (short)(((int)(time += 1) & 1) * 1000));
        Assert.InRange(x + rest, dps * 0.98, dps * 1.02);
    }

    [Fact]
    public void GyroAcceleration()
    {
        _e.GyroAcceleration = 1;
        Assert.InRange(Turn(0.1, s => s.GyroY = Raw(-10)).X, 0.9, 1.1);
        Assert.InRange(Turn(0.1, s => s.GyroY = Raw(-200)).X, 38, 42);
    }

    [Fact]
    public void PlayerSpaceIgnoresOrientation()
    {
        _e.GyroAxis = GyroAxis.Player;
        // Lying flat: rotation around the axis perpendicular to the face.
        Assert.InRange(Turn(1, s => s.GyroY = Raw(-50)).X, 48, 52);
        // Upright: the same rotation is around the axis towards the player.
        Turn(1, s =>
        {
            s.AccelY = 0;
            s.AccelZ = -8192;
        });
        Assert.InRange(Turn(1, s => (s.AccelY, s.AccelZ, s.GyroZ) = (0, -8192, Raw(50))).X, 48, 52);
    }

    [Fact]
    public void SlowTurnPassesDeadZone()
    {
        var p = new DeviceProfile
        {
            Emulation =
            {
                Gyro = GyroMode.RightStick,
                GyroActivation = GyroActivation.Always,
                GyroSmoothing = 0,
                GyroDeadzoneDps = 0,
                GyroStickMinimum = 0.2
            }
        };
        var mapper = new InputMapper();

        VirtualState Map(double dps) =>
            mapper.Map(_reports.Next(s => (s.RightX, s.RightY, s.GyroY) = (128, 128, Raw(-dps))), p, null);

        Assert.InRange(Map(15).RX, 0.29, 0.31);
        Assert.InRange(Map(0).RX, -0.01, 0.01);
    }
}

public class GyroCalibratorTests
{
    private readonly GyroCalibration _g = new();
    private readonly GyroCalibrator _c;
    private readonly GyroCalibrationViewModel _vm;
    private readonly Reports _reports = new();
    private int _saved;

    public GyroCalibratorTests()
    {
        _c = new GyroCalibrator(_g, () => _saved++);
        _vm = new GyroCalibrationViewModel(_c, _g, () => { });
    }

    private void Lie(double seconds, double x, double y = 0)
    {
        _reports.Run(seconds, s => _c.Feed(s, null), s =>
            (s.GyroX, s.GyroY) = (GyroAimTests.Raw(x), GyroAimTests.Raw(y)));
        _vm.Update();
    }

    private void Shake(double seconds)
    {
        var n = 0;
        _reports.Run(seconds, s => _c.Feed(s, null), s => s.GyroX = GyroAimTests.Raw(n++ % 2 * 5));
        _vm.Update();
    }

    [Fact]
    public void CalibratesAutomatically()
    {
        Lie(1, 0.8, -1.2);
        Assert.InRange(_g.X, 0.75, 0.85);
        Assert.InRange(_g.Y, -1.25, -1.15);
        Lie(5, 1.4);
        // Follows the temperature drift.
        Assert.InRange(_g.X, 1.35, 1.45);
        Assert.Equal(0, _saved);
    }

    [Fact]
    public void SteadyTurnIsNotBias()
    {
        Lie(3, 0, 30);
        Shake(3);
        Assert.Null(_g.At);
    }

    [Fact]
    public void ManualCalibrationTakesThreeSeconds()
    {
        _vm.Automatic.Value = false;
        Lie(5, 2);
        Assert.Null(_g.At);

        _vm.Start();
        Assert.Equal(GyroStage.PutDown, _vm.Stage);
        // Larger than the automatic correction allows.
        Lie(2, 10);
        Assert.Equal((true, GyroStage.Hold, 0), (_vm.IsMeasuring, _vm.Stage, _saved));
        Assert.InRange(_vm.Progress, 0.6, 0.7);
        Shake(0.1);
        Assert.InRange(_vm.Progress, 0, 0.05);
        Assert.Equal(GyroStage.PutDown, _vm.Stage);
        Lie(3.1, 10);
        Assert.Equal((false, false, GyroStage.Result, 1), (_vm.IsMeasuring, _vm.Failed, _vm.Stage, _saved));
        Assert.InRange(_g.X, 9.9, 10.1);
        Assert.InRange(_vm.Turning.Length(), 0, 0.05);

        Lie(5, 2);
        // Keeps the measured value.
        Assert.InRange(_g.X, 9.9, 10.1);
        _vm.Reset.Execute(null);
        Assert.Equal((0, null), (_g.X, _g.At));
    }

    [Fact]
    public void ManualCalibrationWaitsForRest()
    {
        _vm.Start();
        Shake(40);
        Assert.Equal((true, GyroStage.PutDown, 0), (_vm.IsMeasuring, _vm.Stage, _saved));
        _vm.Cancel();
        Lie(5, 2);
        Assert.Equal((false, GyroStage.PutDown, 0), (_vm.IsMeasuring, _vm.Stage, _saved));
    }

    [Fact]
    public void ManualCalibrationRejectsSteadyTurn()
    {
        _vm.Start();
        Lie(4, 40);
        Assert.Equal((true, GyroStage.Result, 0), (_vm.Failed, _vm.Stage, _saved));
        Assert.Null(_g.At);
    }

    [Fact]
    public void ReportsDrift()
    {
        _vm.Automatic.Value = false;
        Shake(2);
        Assert.Equal((CheckResult.Waiting, "-", "-"), (_vm.Drift, _vm.DriftBefore, _vm.DriftAfter));
        Lie(1, 2);
        Assert.Equal((CheckResult.Bad, false), (_vm.Drift, _vm.IsCalibrated));
        Assert.Equal(_vm.DriftBefore, _vm.DriftAfter);

        _vm.Start();
        Lie(4, 2);
        Assert.Equal((CheckResult.Good, true), (_vm.Drift, _vm.IsCalibrated));
        Assert.NotEqual(_vm.DriftBefore, _vm.DriftAfter);
        // The sensor has warmed up.
        Lie(20, 2.3);
        Assert.Equal(CheckResult.Fair, _vm.Drift);
    }

    [Fact]
    public void UncorrectedAimDrifts()
    {
        _g.Set(new(0, 2, 0), DateTime.Now);

        void Aim(double seconds, double y) =>
            _reports.Run(seconds, s => _vm.Feed(s, null), s => s.GyroY = GyroAimTests.Raw(y));

        Aim(3, 2);
        Assert.InRange(_vm.Aim.Raw.X, -6.2, -5.8);
        Assert.InRange(_vm.Aim.Corrected.X, -0.2, 0.2);
        Aim(1, -8);
        // To the right.
        Assert.InRange(_vm.Aim.Corrected.X, 9.6, 10.4);
        _vm.Recenter();
        Assert.Equal((System.Numerics.Vector2.Zero, System.Numerics.Vector2.Zero), _vm.Aim);
    }
}

public class PadNavigatorTests
{
    private readonly List<(int Key, bool Down)> _keys = [];
    private readonly PadNavigator _pad;
    private double _time;

    public PadNavigatorTests()
    {
        _pad = new PadNavigator((k, d) => _keys.Add((k, d)));
        Feed();
    }

    private PadStep Feed(
        Buttons buttons = Buttons.None, byte x = 128, byte y = 128, bool testing = false, bool sticks = true) =>
        _pad.Feed(
            new InputState { Buttons = buttons, LeftX = x, LeftY = y, RightX = 128, RightY = 128 },
            _time += 0.015,
            testing,
            sticks);

    [Fact]
    public void HeldButtonPressesOnce()
    {
        for (var i = 0; i < 100; i++)
        {
            Feed(Buttons.Cross);
        }

        Feed();
        Assert.Equal([(PadNavigator.A, true), (PadNavigator.A, false)], _keys);
    }

    [Fact]
    public void HeldDirectionRepeats()
    {
        for (var i = 0; i < 20; i++)
        {
            // 0.3 s.
            Feed(Buttons.DPadDown);
        }

        Assert.Equal([(PadNavigator.Down, true)], _keys);
        for (var i = 0; i < 40; i++)
        {
            // Same with the stick.
            Feed(y: 255);
        }

        Feed();
        Assert.InRange(_keys.Count(k => k.Down), 3, 6);
        Assert.All(_keys, k => Assert.Equal(PadNavigator.Down, k.Key));
        Assert.False(_keys[^1].Down);
    }

    [Fact]
    public void IgnoresStickOnTestPages()
    {
        Feed(x: 180);
        Feed(x: 255, sticks: false);
        Assert.Empty(_keys);
        Feed(x: 255);
        Assert.Equal([(PadNavigator.Right, true)], _keys);
    }

    [Fact]
    public void SwitchesPages()
    {
        Assert.Equal(PadStep.NextPage, Feed(Buttons.R1));
        Assert.Equal(PadStep.None, Feed(Buttons.R1));
        Assert.Equal(PadStep.PreviousPage, Feed(Buttons.L1));
        Assert.Empty(_keys);
    }

    [Fact]
    public void LongPressLeavesTestPage()
    {
        Assert.Equal(PadStep.None, Feed(Buttons.Cross | Buttons.R1, testing: true));
        var steps = Enumerable.Range(0, 200).Select(_ => Feed(Buttons.Circle, testing: true)).ToList();
        Assert.Equal(PadStep.Leave, Assert.Single(steps, s => s != PadStep.None));
        Assert.InRange(steps.IndexOf(PadStep.Leave), 60, 75);
        Assert.Equal(0, _pad.Leaving);
        // Still held on the next page.
        Feed(Buttons.Circle);
        Assert.Empty(_keys);
    }

    [Fact]
    public void ReportsHoldProgress()
    {
        for (var i = 0; i < 34; i++)
        {
            // Half a second.
            Feed(Buttons.Circle, testing: true);
        }

        Assert.InRange(_pad.Leaving, 0.45, 0.55);
        Feed(testing: true);
        Assert.Equal(0, _pad.Leaving);
    }

    [Fact]
    public void IgnoresButtonsHeldBeforeFocus()
    {
        Feed(Buttons.Cross);
        _pad.Stop();
        Assert.Equal((PadNavigator.A, false), _keys[^1]);
        Feed(Buttons.Cross);
        Assert.Equal(2, _keys.Count);
        Feed();
        Feed(Buttons.Cross);
        Assert.Equal(3, _keys.Count);
    }
}

public class PadShortcutTests
{
    private readonly List<PadAction> _done = [];
    private readonly PadShortcuts _shortcuts;
    private readonly ShortcutSettings _s = new() { Enabled = true };
    private readonly Reports _reports = new();

    public PadShortcutTests() => _shortcuts = new PadShortcuts(s => _done.Add(s.Action));

    private Buttons Feed(Buttons buttons) => _shortcuts.Feed(_reports.Next(s => s.Buttons = buttons), _s).Buttons;

    private bool SeesPs(Buttons buttons, double seconds)
    {
        var seen = false;
        _reports.Run(seconds, s => seen |= _shortcuts.Feed(s, _s).IsPressed(Buttons.PS), s => s.Buttons = buttons);
        return seen;
    }

    [Fact]
    public void PsOpensApp()
    {
        var opened = 0;
        var pad = new PadShortcuts(s => _done.Add(s.Action), () => opened++);
        var seen = Buttons.None;

        void Hold(Buttons buttons, double seconds) =>
            _reports.Run(seconds, s => seen |= pad.Feed(s, _s, opens: true).Buttons, s => s.Buttons = buttons);

        // The press that turned the controller on.
        Hold(Buttons.PS, 0.2);
        Hold(Buttons.None, 0.2);
        Assert.Equal((0, Buttons.None), (opened, seen));

        foreach (var enabled in new[] { true, false })
        {
            _s.Enabled = enabled;
            opened = 0;
            seen = Buttons.None;
            Hold(Buttons.PS, 0.2);
            Hold(Buttons.None, 0.3);
            Assert.Equal((1, Buttons.None), (opened, seen));
            // Long press, meant for the game.
            Hold(Buttons.PS, 1.5);
            Hold(Buttons.None, 0.3);
            Assert.Equal((1, Buttons.PS), (opened, seen));
            Hold(Buttons.PS, 0.1);
            Hold(Buttons.PS | Buttons.Square, 0.1);
            Hold(Buttons.None, 0.3);
            Assert.Equal(1, opened);
        }

        Assert.Equal([PadAction.ShowBattery], _done);
    }

    [Fact]
    public void ShortcutIsHiddenFromGame()
    {
        Assert.Equal(Buttons.None, Feed(Buttons.PS));
        Assert.Equal(Buttons.None, Feed(Buttons.PS | Buttons.Square));
        Assert.Equal([PadAction.ShowBattery], _done);
        // Still held after releasing PS.
        Assert.Equal(Buttons.None, Feed(Buttons.Square));
        Assert.Equal(Buttons.None, Feed(Buttons.None));
        Assert.False(SeesPs(Buttons.None, 0.5));
        Assert.Equal(Buttons.Square, Feed(Buttons.Square));
    }

    [Fact]
    public void PsReachesGame()
    {
        Assert.False(SeesPs(Buttons.PS, 0.3));
        Assert.True(SeesPs(Buttons.None, 0.05));
        SeesPs(Buttons.None, 0.1);
        Assert.False(SeesPs(Buttons.None, 0.2));
        // Long press.
        Assert.True(SeesPs(Buttons.PS, 1.2));
        Assert.Empty(_done);
    }

    [Fact]
    public void OnlyVolumeRepeats()
    {
        _reports.Run(1, s => _shortcuts.Feed(s, _s), s => s.Buttons = Buttons.PS | Buttons.DPadUp);
        Assert.InRange(_done.Count, 5, 8);
        _done.Clear();
        Feed(Buttons.None);
        _reports.Run(1, s => _shortcuts.Feed(s, _s), s => s.Buttons = Buttons.PS | Buttons.Create);
        Assert.Equal([PadAction.Screenshot], _done);
    }

    [Fact]
    public void DisabledShortcutsChangeNothing()
    {
        _s.Enabled = false;
        Assert.Equal(Buttons.PS | Buttons.Square, Feed(Buttons.PS | Buttons.Square));
        Assert.Empty(_done);
    }
}

public class IdleWatchTests
{
    private readonly IdleWatch _idle = new();
    private readonly Reports _reports = new();

    private void Run(double seconds, Action<InputState>? change = null) =>
        _reports.Run(seconds, s => _idle.Feed(s, null), change);

    [Fact]
    public void IdleTimeResetsOnInput()
    {
        var n = 0;
        // Stick drift and sensor noise do not count as use.
        Run(20, s => (s.LeftX, s.GyroX) = ((byte)(126 + n++ % 4), GyroAimTests.Raw(0.4 * (n % 2))));
        Assert.InRange(_idle.IdleSeconds, 19, 21);
        Run(0.1, s => s.Buttons = Buttons.Cross);
        Assert.InRange(_idle.IdleSeconds, 0, 0.01);
        Run(10);
        // Picked up.
        Run(0.1, s => s.GyroY = GyroAimTests.Raw(20));
        Assert.InRange(_idle.IdleSeconds, 0, 0.01);
        Run(10);
        Run(0.1, s => s.RightY = 60);
        Assert.InRange(_idle.IdleSeconds, 0, 0.2);
    }
}

public class TriggerSetTests
{
    [Fact]
    public void SelectAndEditSet()
    {
        var sent = 0;
        var e = new EmulationSettings();
        var vm = new EmulationViewModel(e, false, _ => Task.CompletedTask, () => { }, () => sent++, () => { });
        Assert.Equal((0, "emulation.TriggersOff"), (vm.TriggerSetIndex.Value, vm.TriggersState));
        vm.TriggerSetIndex.Value = 2;
        Assert.Equal((TriggerEffectType.Weapon, 1), (e.RightTriggerEffect.Type, sent));
        Assert.Equal("triggers.SetShooting", vm.TriggersState);
        vm.RightTrigger.Parameters[^1].Value.Value = 1;
        Assert.Equal((-1, "emulation.TriggersOn"), (vm.TriggerSetIndex.Value, vm.TriggersState));
        // A copy, the preset is unchanged.
        Assert.NotEqual(1, TriggerSet.All[2].Right.Strength);
    }

    [Fact]
    public void SetsAreUnique() =>
        Assert.All(TriggerSet.All, (s, i) => Assert.Equal(i, TriggerSet.IndexOf(s.Left, s.Right)));
}
