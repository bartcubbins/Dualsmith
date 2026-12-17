// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using System.Text.RegularExpressions;
using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Hid;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class GuideTests
{
    public static TheoryData<string> Languages => new(Loc.Codes);

    [Theory]
    [MemberData(nameof(Languages))]
    public void StepsHaveScenes(string language)
    {
        using var file = Loc.Open(language);
        using var texts = JsonDocument.Parse(file);

        foreach (var topic in GuideTopic.For(false).Concat(GuideTopic.For(true)))
        {
            var steps = topic.GetLines(texts.RootElement.GetProperty(topic.Text).GetString()!)
                .Where(l => l.Number > 0)
                .ToArray();
            Assert.True(
                steps.Length == topic.Scenes.Length,
                $"{topic.Title} ({language}): {steps.Length} steps, {topic.Scenes.Length} scenes");
            Assert.Equal(Enumerable.Range(1, steps.Length), steps.Select(s => s.Number));
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void StoreGuidesDoNotMentionDrivers(string language)
    {
        using var file = Loc.Open(language);
        using var texts = JsonDocument.Parse(file);

        foreach (var topic in GuideTopic.For(true))
        {
            var lines = topic.GetLines(texts.RootElement.GetProperty(topic.Text).GetString()!);
            Assert.DoesNotContain(
                lines, l => l.Text.Contains("USBip") || l.Text.Contains("HidHide"));
        }
    }

    /// <summary>Quoted names in a guide must match the texts of the app.</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void GuidesUseAppNames(string language)
    {
        using var file = Loc.Open(language);
        using var texts = JsonDocument.Parse(file);
        var all = texts.RootElement
            .EnumerateObject()
            .ToLookup(p => p.Name.StartsWith("guide."), p => p.Value.GetString()!);
        var known = all[false].ToHashSet();

        foreach (var text in GuideTopic.All.Select(t => texts.RootElement.GetProperty(t.Text).GetString()!))
        {
            var names = Regex.Matches(text, """
                "([^"]+)"
                """).Select(m => m.Groups[1].Value);
            foreach (var name in names)
            {
                var isOfObs = text.Contains("OBS")
                    && name is "Browser" or "Navegador" or "Navigateur"
                        or "Przegl\u0105darka" or "\u0411\u0440\u0430\u0443\u0437\u0435\u0440";
                Assert.True(isOfObs || known.Contains(name), $"{language}: {name}");
            }
        }
    }

    [Fact]
    public void ScenesPointToExistingPages()
    {
        foreach (var topic in GuideTopic.All)
        {
            Assert.Contains(topic.Page, NavSigns.Pages);
        }

        foreach (var scene in GuideTopic.All.SelectMany(t => t.Scenes))
        {
            Assert.True(scene.Page == "" || NavSigns.Pages.Contains(scene.Page), scene.Page);
            foreach (var act in scene.Acts.Concat(scene.Before).Where(a => a is GuideGo or GuideConnect))
            {
                Assert.Contains(act.Target, NavSigns.Pages);
            }

            // Takes no time, so it would not be visible.
            Assert.DoesNotContain(scene.Acts, a => a is GuideFinish);
            Assert.True(scene.Seconds > scene.Acts.Sum(a => a.Seconds));
        }
    }

    [Fact]
    public void SceneSettingsAreValid()
    {
        foreach (var scene in GuideTopic.All.SelectMany(t => t.Scenes))
        {
            var p = new DeviceProfile();
            scene.Setup?.Invoke(p);
            Assert.True(!scene.IsDraft || p.Games.Count > 0);
        }
    }

    [Fact]
    public void OnlyNumberedLinesAreSteps()
    {
        Assert.Equal(new GuideLine(2, "Press PS. Hold it."), GuideLine.Read("2. Press PS. Hold it."));
        Assert.Equal(new GuideLine(0, "The end. Really."), GuideLine.Read("The end. Really."));
    }

    [Fact]
    public void PlayerStopsAtEnd()
    {
        var player = new GuidePlayer([6, 8]);
        player.Advance(3);
        Assert.Equal((0, 0.5, 0d), (player.Index, player.Played(0), player.Played(1)));
        player.Toggle();
        // Paused.
        player.Advance(10);
        Assert.Equal((0, 3d, false), (player.Index, player.Time, player.IsPlaying));
        player.Toggle();
        player.Advance(3);
        Assert.Equal((1, 0d, 1d), (player.Index, player.Time, player.Played(0)));
        player.Advance(9);
        Assert.Equal((true, false, 1d), (player.IsOver, player.IsPlaying, player.Played(1)));
        // Restarts from the beginning.
        player.Toggle();
        Assert.Equal((0, true, false), (player.Index, player.IsPlaying, player.IsOver));
        player.GoToStep(7);
        Assert.Equal(1, player.Index);
    }

    [Fact]
    public void LongTextTakesLonger()
    {
        Assert.Equal(GuidePlayer.GetLength(""), GuidePlayer.GetLength("Short."));
        Assert.True(GuidePlayer.GetLength(new string('a', 200)) > GuidePlayer.GetLength(new string('a', 100)));
    }

    [Fact]
    public void DemoInputIsInRange()
    {
        foreach (var pad in Enum.GetValues<GuidePad>())
        {
            for (var step = -1; step < 3; step++)
            {
                for (var t = 0.0; t < 20; t += 0.05)
                {
                    var m = GuideMotion.At(pad, t, step, t);
                    foreach (var (x, y) in new[]
                    {
                        (m.LeftX, m.LeftY),
                        (m.RightX, m.RightY)
                    })
                    {
                        Assert.True(x * x + y * y < 1.01, $"{pad} {step} {t}");
                    }

                    foreach (var press in new[] { m.L2, m.R2 })
                    {
                        Assert.InRange(press, 0, 1);
                    }

                    Assert.InRange(m.Lean, -30, 30);
                    if (m.Finger is { } f)
                    {
                        Assert.True(f.X is >= 0 and <= 1 && f.Y is >= 0 and <= 1);
                    }
                }
            }
        }

        Assert.Equal(Buttons.PS | Buttons.DPadUp, GuideMotion.At(GuidePad.Shortcut, 1.5).Buttons);
    }

    /// <summary>
    /// Guides skip the calibration steps, so the simulated controller has to complete them immediately.
    /// </summary>
    [Fact]
    public async Task DemoControllerCalibratesInstantly()
    {
        var profile = new DeviceProfile();
        var pad = new DemoPad(8, false);
        using var second = new DualSenseDevice(pad);
        var vm = new SoftwareCalibrationViewModel(
            profile, () => second.State, () => { }, () => { }, new CalibrationBackups(null), second.Key);
        second.InputReceived += (_, s) => vm.Feed(s);
        pad.Script = () => default;
        vm.StepCommand.Execute(null);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        await pad.Rush(t => GuideMotion.At(GuidePad.Circles, t, 0, t), 8);
        Assert.True(vm.CanGoOn);
        vm.StepCommand.Execute(null);
        await pad.Rush(t => GuideMotion.At(GuidePad.Circles, t, 1, t), 8);
        Assert.True(vm.CanGoOn);
        vm.StepCommand.Execute(null);
        Assert.Equal(CalibrationStep.Done, vm.Stage);
        // For sixteen seconds of animation.
        Assert.InRange(clock.Elapsed.TotalSeconds, 0, 5);
    }
}
