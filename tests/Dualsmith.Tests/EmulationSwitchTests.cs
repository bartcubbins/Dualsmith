// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Hid;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

public sealed class EmulationSwitchTests : IDisposable
{
    private readonly FakePads _pads = new();
    private readonly DeviceProfile _profile = new();
    private readonly DualSenseDevice _device = new(new DemoPad(8, false));
    private readonly EmulationSwitch _switch;

    public EmulationSwitchTests()
    {
        _profile.Emulation.Target = EmulationTarget.Xbox360;
        var platform = new TestPlatform { Backend = _pads };
        _switch = new(_device, _profile, null, new PadCloak(_profile, () => [], platform), platform);
    }

    public void Dispose()
    {
        _switch.Dispose();
        _device.Dispose();
    }

    [Fact]
    public void ConcurrentStartsCreateOnePad()
    {
        Parallel.For(0, 40, new ParallelOptions { MaxDegreeOfParallelism = 8 }, _ => _switch.Start());

        Assert.Equal(1, _pads.Connected);
        _switch.Stop();
        Assert.Equal(0, _pads.Connected);
    }

    [Fact]
    public async Task IgnoresFailureOfOldSession()
    {
        _switch.Start();
        var old = _switch.Session!;
        var pad = _pads.Last;
        pad.Fails = true;
        pad.Answers.Reset();

        // A report is blocked in the driver, so the restart has to wait and the error is only reported afterwards.
        var input = Task.Run(() => old.Feed(_device, new InputState()));
        pad.Asked.Wait();
        var restart = Task.Run(_switch.Start);
        Thread.Sleep(50);
        pad.Answers.Set();
        await Task.WhenAll(input, restart);
        Thread.Sleep(50);

        Assert.NotNull(_switch.Session);
        Assert.NotSame(old, _switch.Session);
        Assert.Equal("", _switch.Error);
        Assert.Equal(1, _pads.Connected);
    }

    [Fact]
    public void FailureEndsSession()
    {
        _switch.Start();
        _pads.Last.Fails = true;

        _switch.Session!.Feed(_device, new InputState());

        Assert.True(SpinWait.SpinUntil(() => _switch.Error != "", 5000));
        Assert.Null(_switch.Session);
        Assert.Equal(0, _pads.Connected);
    }

    [Theory]
    [InlineData(EmulationTarget.Xbox360, 1)]
    [InlineData(EmulationTarget.None, 0)]
    public async Task LastChangeWins(EmulationTarget last, int pads)
    {
        var changes = new List<Task>();
        for (var i = 0; i < 20; i++)
        {
            _profile.Runs = i % 2 == 0 ? EmulationTarget.None : EmulationTarget.Xbox360;
            changes.Add(Task.Run(_switch.Follow));
        }

        _profile.Runs = last;
        changes.Add(Task.Run(_switch.Follow));
        await Task.WhenAll(changes);

        Assert.Equal(pads, _pads.Connected);
    }

    /// <summary>The motors in the triggers of an Xbox Series controller.</summary>
    [Fact]
    public void TriggerMotorsBecomeResistance()
    {
        _switch.Start();
        _pads.Last.Raise(new PadFeedback(0, 0, null, null, null, 0, 255));

        OutputState Apply()
        {
            var o = new OutputState();
            _switch.Session!.Apply(_device, o, 0);
            return o;
        }

        var on = Apply();
        Assert.Equal(
            (TriggerEffectType.Off, TriggerEffectType.Feedback, 8),
            (on.LeftTrigger.Type, on.RightTrigger.Type, on.RightTrigger.Strength));

        _profile.Emulation.TriggerMotors = false;
        Assert.Equal(TriggerEffectType.Off, Apply().RightTrigger.Type);
    }

    [Fact]
    public void DoesNotStartWithoutController()
    {
        _switch.Dispose();

        Assert.False(_switch.Start());
        Assert.Equal(0, _pads.Connected);
    }

    private sealed class FakePads : IVirtualPadBackend
    {
        private int _connected;

        public int Connected => _connected;
        public FakePad Last { get; private set; } = null!;
        public string Name => "fake";

        public bool IsAvailable(out string error)
        {
            error = "";
            return true;
        }

        public IVirtualPad Create(EmulationTarget target, DualSenseDevice? device)
        {
            Interlocked.Increment(ref _connected);
            // Simulates a slow driver.
            Thread.Sleep(2);
            return Last = new FakePad(() => Interlocked.Decrement(ref _connected));
        }

        public void Dispose() { }
    }

    private sealed class FakePad(Action gone) : IVirtualPad
    {
        public volatile bool Fails;

        /// <summary>Set when a report has arrived.</summary>
        public ManualResetEventSlim Asked { get; } = new();

        /// <summary>Reports block while this is reset.</summary>
        public ManualResetEventSlim Answers { get; } = new(true);

        public event Action<PadFeedback>? Feedback;
        public event Action<long>? Taken { add { } remove { } }

        public void Submit(VirtualState mapped, InputState source, ImuCalibration? imu)
        {
            Asked.Set();
            Answers.Wait();
            if (Fails) throw new IOException("unplugged");
        }

        public void Raise(PadFeedback feedback) => Feedback?.Invoke(feedback);

        public void Dispose() => gone();
    }
}
