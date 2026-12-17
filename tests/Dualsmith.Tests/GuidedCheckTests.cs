// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.History;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class GuidedCheckTests
{
    private readonly TesterLayer _layer = new();
    private readonly TesterViewModel _tester;
    private readonly GuidedCheckViewModel _vm;
    private readonly ReportStats _link = new() { RateHz = 250 };
    private double _time;

    public GuidedCheckTests()
    {
        var profile = new DeviceProfile();
        _tester = new TesterViewModel(
            _layer,
            profile,
            new Setting<ModelTurn>(() => ModelTurn.None, _ => { }),
            new LinkChartViewModel(new()),
            () => { });
        var sound = new SoundTestViewModel(
            _ => true,
            _ => Task.FromResult<IDisposable?>(null),
            () => Task.FromResult<IMicrophone?>(null),
            _ => Task.CompletedTask);
        _vm = new GuidedCheckViewModel(_tester, sound, profile, false);
    }

    private static InputState At(double seconds, Action<InputState>? change = null)
    {
        var s = new InputState
        {
            IsFullReport = true,
            LeftX = 128,
            LeftY = 128,
            RightX = 128,
            RightY = 128,
            ReceivedTicks = 1 + (long)(seconds * Stopwatch.Frequency)
        };
        change?.Invoke(s);
        return s;
    }

    private void Feed(double seconds, Action<InputState>? change = null)
    {
        var s = At(seconds, change);
        _tester.Feed(s, null);
        _vm.Feed(s, null);
    }

    private CheckRow Row(TesterStep step)
    {
        _vm.Update(_link, _time += 0.1);
        return _vm.Rows[(int)step];
    }

    private void PressAll(double from = 1)
    {
        foreach (var (button, _) in PadCheck.Standard)
        {
            Feed(from += 0.2, s => s.Buttons = button);
            Feed(from += 0.2);
        }
    }

    [Fact]
    public void ButtonsStepNeedsAllButtons()
    {
        Feed(0, s => s.Buttons = Buttons.Cross);
        Feed(0.2);
        Assert.Equal(CheckResult.Waiting, Row(TesterStep.Buttons).Result);
        Assert.False(_vm.IsDone);
        PressAll();
        Assert.Equal(CheckResult.Good, Row(TesterStep.Buttons).Result);
        Assert.True(_vm.IsDone);
        Assert.Equal(1, _vm.Done);
        Feed(20, s => s.Buttons = Buttons.Circle);
        Feed(20.1);
        Feed(20.11, s => s.Buttons = Buttons.Circle);
        Assert.Equal(CheckResult.Fair, Row(TesterStep.Buttons).Result);
        Assert.Contains("○", Row(TesterStep.Buttons).Value);
    }

    [Fact]
    public void SticksStepNeedsCircleAndRest()
    {
        static void Turn(InputState s, double angle)
        {
            s.LeftX = s.RightX = (byte)(127.5 + 127 * Math.Cos(angle));
            s.LeftY = s.RightY = (byte)(127.5 + 127 * Math.Sin(angle));
        }

        for (var i = 0; i < 200; i++)
        {
            Feed(i * 0.01, s => Turn(s, i * Math.Tau / 180));
        }

        Assert.Equal(CheckResult.Waiting, Row(TesterStep.Sticks).Result);
        for (var i = 0; i < 30; i++)
        {
            Feed(3 + i * 0.1);
        }

        Assert.Equal(CheckResult.Good, Row(TesterStep.Sticks).Result);
        for (var i = 0; i < 30; i++)
        {
            // The stick is stuck off-centre.
            Feed(7 + i * 0.1, s => s.LeftX = 150);
        }

        Assert.Equal(CheckResult.Bad, Row(TesterStep.Sticks).Result);
    }

    [Fact]
    public void FastSwipeFillsGaps()
    {
        for (var row = 0; row < TouchMap.Rows; row++)
        {
            var y = (ushort)((row + 0.5) * InputState.TouchpadHeight / TouchMap.Rows);
            Feed(row, s => s.Touch0 = new TouchPoint(true, (byte)row, 0, y));
            Feed(row + 0.1, s => s.Touch0 = new TouchPoint(true, (byte)row, 1919, y));
            Feed(row + 0.2);
            Assert.Equal(
                row == TouchMap.Rows - 1 ? CheckResult.Good : CheckResult.Waiting, Row(TesterStep.Touchpad).Result);
        }
    }

    [Fact]
    public void SeparateTouchesAreNotConnected()
    {
        Feed(0, s => s.Touch0 = new TouchPoint(true, 1, 10, 10));
        Feed(0.1, s => s.Touch0 = new TouchPoint(true, 2, 1900, 1000));
        Assert.True(_vm.Touched.Felt(0, 0));
        Assert.True(_vm.Touched.Felt(TouchMap.Columns - 1, TouchMap.Rows - 1));
        Assert.False(_vm.Touched.Felt(TouchMap.Columns / 2, TouchMap.Rows / 2));
    }

    [Fact]
    public void GyroscopeStepNeedsAllAxes()
    {
        Feed(0, s => s.GyroX = 20000);
        Feed(1, s => s.GyroY = -20000);
        Assert.Equal(CheckResult.Waiting, Row(TesterStep.Gyroscope).Result);
        Feed(2, s => s.GyroZ = 20000);
        Assert.Equal(CheckResult.Good, Row(TesterStep.Gyroscope).Result);
    }

    [Fact]
    public void MotorStops()
    {
        _vm.Step = TesterStep.Vibration;
        _vm.ShakeLeft.Execute(null);
        _vm.Update(_link, 10);
        _vm.Update(_link, 11);
        Assert.NotNull(_layer.RumbleLeft);
        _vm.Update(_link, 12);
        Assert.Null(_layer.RumbleLeft);
        _vm.ShakeRight.Execute(null);
        Assert.NotNull(_layer.RumbleRight);
        _vm.Step = TesterStep.Triggers;
        Assert.Null(_layer.RumbleRight);
        _vm.Resistance.Value = true;
        Assert.Equal(TriggerEffectType.Weapon, _layer.LeftTrigger!.Type);
        _vm.Step = TesterStep.Buttons;
        Assert.Equal(TriggerEffectType.Off, _layer.LeftTrigger!.Type);
        Assert.False(_vm.Resistance.Value);
    }

    [Fact]
    public void VibrationNeedsUserAnswer()
    {
        _vm.Step = TesterStep.Vibration;
        _vm.ItWorks.Execute(null);
        Assert.Equal(CheckResult.Good, Row(TesterStep.Vibration).Result);
        Assert.Equal(CheckResult.Waiting, Row(TesterStep.Sound).Result);
        _vm.Step = TesterStep.Sound;
        _vm.ItDoesNotWork.Execute(null);
        Assert.Equal(CheckResult.Bad, Row(TesterStep.Sound).Result);
    }

    [Fact]
    public void CountsLossesOnlyDuringCheck()
    {
        _link.TotalReports = 100000;
        _link.DroppedSeq = 5000;
        Assert.Equal(CheckResult.Waiting, Row(TesterStep.Connection).Result);
        _link.TotalReports += 1000;
        Assert.Equal(CheckResult.Good, Row(TesterStep.Connection).Result);
        _link.DroppedSeq += 100;
        Assert.Equal(CheckResult.Bad, Row(TesterStep.Connection).Result);
    }

    [Fact]
    public void SkipsFinishedSteps()
    {
        for (var i = 1; i < GuidedCheckViewModel.Steps.Length; i++)
        {
            _vm.Next.Execute(null);
        }

        Assert.Equal(TesterStep.Connection, _vm.Step);
        Assert.False(_vm.HasNext);
        PressAll();
        Row(TesterStep.Buttons);
        _vm.Again.Execute(null);
        Assert.Equal((TesterStep.Buttons, 0, true), (_vm.Step, _vm.Done, _vm.HasNext));
        _vm.Step = TesterStep.Triggers;
        Feed(50, s => s.L2 = s.R2 = 255);
        Row(TesterStep.Triggers);
        _vm.Step = TesterStep.Connection;
        _vm.Next.Execute(null);
        Assert.Equal(TesterStep.Buttons, _vm.Step);
        _vm.Next.Execute(null);
        _vm.Next.Execute(null);
        Assert.Equal(TesterStep.Touchpad, _vm.Step);
    }
}
