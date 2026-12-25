// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Audio;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class RecordingTests
{
    private sealed class FakeRecorders : IRecorders
    {
        public List<bool> Calls { get; } = [];
        public string Problem { get; set; } = "";
        public void Mute(bool on) => Calls.Add(on);
    }

    private readonly FakeRecorders _recorders = new();

    [Fact]
    public void MutesWhileOnAndRestoresOnce()
    {
        var isOn = false;
        using var watcher = new RecordingWatcher(_recorders, () => isOn);
        watcher.Step();
        // Nothing is touched while the setting is off.
        Assert.Empty(_recorders.Calls);

        isOn = true;
        watcher.Step();
        // OBS may have started in between.
        watcher.Step();
        isOn = false;
        watcher.Step();
        watcher.Step();
        Assert.Equal([true, true, false], _recorders.Calls);
    }

    [Fact]
    public void RestoresOnExit()
    {
        var watcher = new RecordingWatcher(_recorders, () => true);
        watcher.Step();
        watcher.Dispose();
        // A late step of the timer.
        watcher.Step();
        Assert.Equal([true, false], _recorders.Calls);
    }

    [Fact]
    public void ExplainsWhatIsNotMuted()
    {
        _recorders.Problem = "overlay.ControllerIsTheOutput";
        var settings = new AppSettings();
        var saved = 0;
        var vm = new RecordingViewModel(_recorders, settings, () => saved++);
        Assert.Equal("", vm.Problem);

        vm.MuteHaptics.Value = true;
        Assert.True(settings.MuteHapticsInRecordings);
        Assert.Equal(1, saved);
        Assert.Equal(Loc.T(_recorders.Problem), vm.Problem);

        Assert.False(new RecordingViewModel(null, settings, () => { }).IsSupported);
    }
}
