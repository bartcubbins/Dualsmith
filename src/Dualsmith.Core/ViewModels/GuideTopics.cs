// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Hid;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

/// <summary>Behaviour of the demo controller in a guide. The first ones follow the calibration steps.</summary>
public enum GuidePad { Circles, Triggers, Sides, Still, Worn, Playing, Aiming, Square, Shortcut, Swiping }

/// <summary>An action of the simulated mouse in a guide.</summary>
/// <param name="Target">Text of the element.</param>
public abstract record GuideAct(string Target)
{
    /// <summary>Including the camera movement and some time to look at it.</summary>
    public abstract double Seconds { get; }
}

/// <param name="Stays">Keep the opened element open.</param>
public sealed record GuideClick(string Target, bool Stays = false) : GuideAct(Target)
{
    public override double Seconds => 2.3;
}

/// <summary>Hovers over an element.</summary>
public sealed record GuideLook(string Target) : GuideAct(Target)
{
    public override double Seconds => 2.8;
}

/// <summary>Opens a page from the menu.</summary>
/// <param name="Target">Tag of the page.</param>
public sealed record GuideGo(string Target) : GuideAct(Target)
{
    public override double Seconds => 2.3;
}

public sealed record GuideSlide(string Target, double To) : GuideAct(Target)
{
    public override double Seconds => 3;
}

/// <summary>Selects a list item.</summary>
public sealed record GuidePick(string Target, string Value) : GuideAct(Target)
{
    public override double Seconds => 2.6;
}

/// <summary>Connects the demo controller.</summary>
/// <param name="Target">Tag of the page.</param>
public sealed record GuideConnect(string Target) : GuideAct(Target)
{
    public override double Seconds => 2;
}

/// <summary>Completes the current calibration step. Only used in the setup, where it takes no time.</summary>
public sealed record GuideFinish() : GuideAct("")
{
    public override double Seconds => 0;
}

/// <summary>Scene played during a guide step: the real app with a demo controller.</summary>
/// <param name="Page">Start page, empty if no controller is connected.</param>
public sealed record GuideScene(string Page, GuidePad Pad, params GuideAct[] Acts)
{
    /// <summary>Actions that were completed before this step.</summary>
    public GuideAct[] Before { get; init; } = [];
    /// <summary>Initial settings.</summary>
    public Action<DeviceProfile>? Setup { get; init; }
    /// <summary>The page edits the profile of a game while the default settings are active.</summary>
    public bool IsDraft { get; init; }
    public bool IsBluetooth { get; init; }
    /// <summary>Minimum duration, for animations that continue after the last click.</summary>
    public double Min { get; init; }

    public double Seconds => Math.Max(Min, 1.5 + Acts.Sum(a => a.Seconds));
}

/// <param name="Text">One paragraph per line. Lines starting with a number and a dot are steps.</param>
/// <param name="Page">Related page.</param>
/// <param name="Scenes">One for each step.</param>
public sealed record GuideTopic(string Glyph, string Title, string Text, string Page, params GuideScene[] Scenes)
{
    private int _skipped;

    /// <summary>Same guide without the first steps, renumbered.</summary>
    public GuideTopic Without(int steps) => this with { _skipped = steps, Scenes = Scenes[steps..] };

    /// <summary>Sample game used in the guides.</summary>
    public const string Game = "Racing";

    private static void Xbox(DeviceProfile p) =>
        (p.Emulation.Target, p.Runs) = (EmulationTarget.Xbox360, EmulationTarget.Xbox360);

    private static void Race(DeviceProfile p)
    {
        Xbox(p);
        var set = TriggerSet.All.Single(s => s.Name == "triggers.SetRacing");
        p.Emulation.LeftTriggerEffect.CopyFrom(set.Left);
        p.Emulation.RightTriggerEffect.CopyFrom(set.Right);
    }

    private static void WithoutGame(DeviceProfile p) =>
        GameProfiles.Add(p, Game).Settings.Lighting.Mode = LightMode.Breathing;

    private static void WithGame(DeviceProfile p)
    {
        WithoutGame(p);
        p.Games[0].Programs = [Game + ".exe"];
    }

    private static readonly GuideAct[]
        Sticks = [new GuideClick("calibration.CalibrateTheSticks")],
        Zone = [new GuideClick("calibration.FindTheDeadZone")],
        Inside = [new GuideClick("calibration.InTheController")],
        Gyro = [new GuideClick("emulation.Gyroscope")],
        Buttons = [new GuideClick("emulation.Buttons")],
        Triggers = [new GuideClick("common.AdaptiveTriggers")],
        Effects = [new GuideClick("emulation.EffectsFromTheGame")],
        Keys = [new GuideClick("shortcuts.Title")],
        Steps = [new GuideClick("tester.StepByStep")];

    private static readonly GuideTopic[] Every =
    [
        new("\uE7FC", "guide.Start", "guide.StartText", "home",
            new("", GuidePad.Still, new GuideLook("app.BluetoothSettings"), new GuideConnect("tester")) { Min = 9 },
            new("tester", GuidePad.Playing) { Min = 10 },
            new(
                "tester",
                GuidePad.Circles,
                new GuideGo("calibration"),
                new GuideClick("calibration.CalibrateTheSticks")) { Min = 12 },
            new("tester", GuidePad.Still, new GuideGo("emulation"), new GuideClick("Xbox 360"))),
        new("\uE9D9", "guide.Check", "guide.CheckText", "tester",
            new("tester", GuidePad.Playing, Steps) { Min = 9 },
            new("tester", GuidePad.Circles, new GuideClick("common.Sticks")) { Before = Steps, Min = 9 },
            new("tester", GuidePad.Still, new GuideLook("health.SavePicture")) { Before = Steps },
            new("tester", GuidePad.Playing, new GuideClick("tester.FreeView")) { Before = Steps, Min = 7 },
            new(
                "tester",
                GuidePad.Still,
                new GuideGo("info"),
                new GuideClick("info.Condition"),
                new GuideLook("health.StickHistory"))),
        new("\uE7C2", "guide.Sticks", "guide.SticksText", "calibration",
            new(
                "tester",
                GuidePad.Still,
                new GuideGo("calibration"),
                new GuideLook("calibration.OnTheComputer"),
                new GuideClick("calibration.CalibrateTheSticks")),
            new("calibration", GuidePad.Still, Sticks) { Min = 6 },
            new("calibration", GuidePad.Circles) { Before = [.. Sticks, new GuideFinish()], Min = 10 },
            new("calibration", GuidePad.Circles)
            {
                Before = [.. Sticks, new GuideFinish(), new GuideFinish()],
                Min = 10
            },
            new("calibration", GuidePad.Triggers, new GuideClick("calibration.CalibrateTheTriggers")) { Min = 14 }),
        new("\uE950", "guide.WhichCalibration", "guide.WhichCalibrationText", "calibration",
            new(
                "calibration",
                GuidePad.Still,
                new GuideClick("calibration.OnTheComputer"),
                new GuideLook("calibration.CalibrateTheSticks")) { Before = Inside },
            new(
                "calibration",
                GuidePad.Still,
                new GuideClick("calibration.InTheController"),
                new GuideLook("calibration.CalibrateTheSticks")),
            new("calibration", GuidePad.Playing, new GuideLook("calibration.SavePermanently")) { Before = Inside },
            new("calibration", GuidePad.Still, new GuideLook("calibration.Backups")) { Before = Inside }),
        new("\uE759", "guide.Drift", "guide.DriftText", "calibration",
            new(
                "calibration",
                GuidePad.Worn,
                new GuideLook("calibration.CalibrateTheSticks"),
                new GuideClick("calibration.CenterByHand"),
                new GuideClick("calibration.AsTheyStandNow")),
            new("calibration", GuidePad.Worn, Zone),
            new("calibration", GuidePad.Sides) { Before = Zone, Min = 14 },
            new(
                "calibration",
                GuidePad.Worn,
                new GuideSlide("calibration.DeadZone", 0.18))
                {
                    Before = [.. Zone, new GuideClick("calibration.ByHand")]
                },
            new("emulation", GuidePad.Worn, new GuideClick("Xbox 360"))),
        new("\uE7AD", "guide.Gyroscope", "guide.GyroscopeText", "calibration",
            new(
                "calibration",
                GuidePad.Still,
                new GuideClick("emulation.Gyroscope"),
                new GuideClick("gyro.CalibrateIt")),
            new("calibration", GuidePad.Still) { Before = [.. Gyro, new GuideClick("gyro.CalibrateIt")], Min = 11 },
            new("calibration", GuidePad.Still, new GuideLook("gyro.Automatic")) { Before = Gyro },
            new("emulation", GuidePad.Still, new GuideClick("Xbox 360")),
            new(
                "emulation",
                GuidePad.Aiming,
                new GuideClick("emulation.Gyroscope"),
                new GuidePick("emulation.Controls", "emulation.RightStick")) { Setup = Xbox },
            new(
                "emulation",
                GuidePad.Aiming,
                new GuideLook("emulation.ActiveWhen"),
                new GuideSlide("emulation.SensitivityX", 2.4))
            {
                Before = Gyro,
                Setup = p =>
                {
                    Xbox(p);
                    p.Emulation.Gyro = GyroMode.RightStick;
                },
            }),
        new("\uE8F1", "guide.Games", "guide.GamesText", "emulation",
            new("emulation", GuidePad.Still, new GuideLook("emulation.Drivers")),
            new("emulation", GuidePad.Still, new GuideClick("Xbox 360")),
            new("emulation", GuidePad.Still, new GuideLook("emulation.HideTheRealDualSenseFromGames")) { Setup = Xbox },
            new("emulation", GuidePad.Playing, new GuideLook("Xbox 360")) { Setup = Xbox }),
        new("\uE765", "guide.Buttons", "guide.ButtonsText", "emulation",
            new("emulation", GuidePad.Still, new GuideClick("emulation.Buttons")) { Setup = Xbox },
            new("emulation", GuidePad.Square, new GuideLook(ButtonSigns.Square)) { Before = Buttons, Setup = Xbox },
            new(
                "emulation",
                GuidePad.Still,
                new GuideClick(ButtonSigns.Square),
                new GuideClick("RB")) { Before = Buttons, Setup = Xbox },
            new(
                "emulation",
                GuidePad.Still,
                new GuideClick("emulation.Turbo"),
                new GuideClick(ButtonSigns.Square),
                new GuideClick("emulation.Turbo", true)) { Before = Buttons, Setup = Xbox },
            new(
                "emulation",
                GuidePad.Still,
                new GuideClick("emulation.SticksAndTriggers"),
                new GuidePick("common.LeftStick", "emulation.ArrowKeys")) { Setup = Xbox }),
        new("\uE9E9", "common.AdaptiveTriggers", "guide.TriggersText", "emulation",
            new("emulation", GuidePad.Still, new GuideClick("common.AdaptiveTriggers")) { Setup = Xbox },
            new("emulation", GuidePad.Still, new GuidePick("triggers.Set", "triggers.SetRacing"))
            {
                Before = Triggers,
                Setup = Xbox
            },
            new("emulation", GuidePad.Still, new GuideSlide("triggers.Strength", 6))
            {
                Before = Triggers,
                Setup = Race
            }),
        new("\uE877", "guide.Vibration", "guide.VibrationText", "emulation",
            new(
                "emulation",
                GuidePad.Still,
                new GuideClick("emulation.EffectsFromTheGame"),
                new GuideSlide("emulation.VibrationStrength", 0.6)) { Setup = Xbox },
            new("emulation", GuidePad.Still, new GuidePick("emulation.TriggersAnswer", "R2"))
            {
                Before = Effects,
                Setup = Xbox
            },
            new(
                "emulation",
                GuidePad.Still,
                new GuideClick("emulation.HapticsFromTheSound"),
                new GuideSlide("emulation.HapticsSensitivity", 0.3)) { Before = Effects, Setup = Xbox }),
        new("\uE9D5", "guide.Profiles", "guide.ProfilesText", "games",
            new("games", GuidePad.Still, new GuideClick("games.Add"), new GuideClick("games.WithoutAProgram")),
            new(
                "games",
                GuidePad.Still,
                new GuideClick(Game),
                new GuideClick("games.AddProgram"),
                new GuideClick(Game + " (" + Game + ".exe)")) { Setup = WithoutGame },
            new(
                "games",
                GuidePad.Still,
                new GuideClick(Game),
                new GuideClick("tray.Light"),
                new GuideLook("games.TurnOn")) { Setup = WithGame },
            new("lighting", GuidePad.Still, new GuideClick("games.TurnOn")) { Setup = WithGame, IsDraft = true },
            new(
                "lighting",
                GuidePad.Still,
                new GuidePick("games.Profile", Game),
                new GuideClick("games.ToProfiles")) { Setup = WithGame }),
        new("\uE706", "guide.Light", "guide.LightText", "lighting",
            new("lighting", GuidePad.Still, new GuideClick("lighting.Breathing"), new GuideClick("lighting.Rainbow")),
            new(
                "lighting",
                GuidePad.Still,
                new GuideSlide("lighting.Speed", 3),
                new GuideSlide("common.Brightness", 0.35)) { Setup = p => p.Lighting.Mode = LightMode.Rainbow },
            new(
                "lighting",
                GuidePad.Still,
                new GuideClick("lighting.ChargeAndBattery"),
                new GuideClick("lighting.Drops")) { Min = 8 },
            new(
                "lighting",
                GuidePad.Still,
                new GuideClick("lighting.PlayerLights"),
                new GuideClick("lighting.Player3"),
                new GuideClick("lighting.RunningLight")),
            new("lighting", GuidePad.Still, new GuideLook("lighting.TakeOverTheLight")) { IsBluetooth = true }),
        new("\uE771", "guide.Paint", "guide.PaintText", "paint",
            new("tester", GuidePad.Still, new GuideGo("paint"), new GuideClick("Cobalt Blue")),
            new("paint", GuidePad.Still, new GuideClick("paint.Metallic"), new GuideClick("paint.Chameleon")),
            new("paint", GuidePad.Still, new GuideLook("paint.Shell"), new GuideLook("common.Sticks")),
            new("paint", GuidePad.Still, new GuideClick("paint.Random"), new GuideClick("paint.Random"))),
        new("\uE767", "guide.Sound", "guide.SoundText", "sound",
            new("sound", GuidePad.Still, new GuideClick("sound.PlayTheSoundOfThePc")) { IsBluetooth = true },
            new("sound", GuidePad.Still, new GuideLook("sound.TakeTheSoundFrom"))
            {
                IsBluetooth = true,
                Setup = p => p.Audio.PcSoundOverBluetooth = true
            },
            new(
                "sound",
                GuidePad.Still,
                new GuideSlide("sound.ControllerSpeaker", 0.9),
                new GuideLook("sound.SoundOutput"))
                {
                    IsBluetooth = true,
                    Setup = p => p.Audio.PcSoundOverBluetooth = true
                },
            new("emulation", GuidePad.Still, new GuideClick("DualSense (USB)")) { IsBluetooth = true }),
        new("\uEFA5", "guide.Touchpad", "guide.TouchpadText", "trackpad",
            new("trackpad", GuidePad.Swiping, new GuideClick("touchpad.ControlThePointer")),
            new(
                "trackpad",
                GuidePad.Swiping,
                new GuideLook("common.Check"),
                new GuideLook("touchpad.Gestures")) { Setup = p => p.Trackpad.Enabled = true },
            new(
                "trackpad",
                GuidePad.Still,
                new GuideClick("shortcuts.Title"),
                new GuideClick("shortcuts.TurnOn"),
                new GuidePick("PS + ✕", "shortcuts.PlayPause")),
            new(
                "trackpad",
                GuidePad.Shortcut,
                new GuideLook("PS + D-pad ↑")) { Before = Keys, Setup = p => p.Shortcuts.Enabled = true },
            new(
                "settings",
                GuidePad.Still,
                new GuideClick("settings.Controller"),
                new GuideLook("settings.PsOpensApp"))),
        new("\uE7F4", "guide.Overlay", "guide.OverlayText", "overlay",
            new("overlay", GuidePad.Still, new GuideLook("overlay.TurnOn"), new GuideLook("overlay.CopyTheAddress")),
            new("overlay", GuidePad.Still, new GuideLook("overlay.HowToAdd")),
            new(
                "overlay",
                GuidePad.Still,
                new GuideClick("overlay.AllBlack"),
                new GuidePick("overlay.Movement", "overlay.MovementFull"),
                new GuideLook("overlay.Preview"))),
        new("\uE8EA", "guide.Phone", "guide.PhoneText", "phone",
            new("phone", GuidePad.Still, new GuideLook("remote.DownloadToThePhone")),
            new("phone", GuidePad.Still, new GuideLook("remote.AllowControlFromAPhone")),
            new("phone", GuidePad.Still, new GuideLook("remote.ConnectAPhone"))),
        new("\uE90F", "guide.Settings", "guide.SettingsText", "settings",
            new(
                "tester",
                GuidePad.Still,
                new GuideGo("settings"),
                new GuideClick("settings.General"),
                new GuideLook("settings.SimpleMode")),
            new(
                "settings",
                GuidePad.Still,
                new GuideClick("settings.Notifications"),
                new GuideLook("settings.ShowAnExample")),
            new(
                "settings",
                GuidePad.Still,
                new GuideClick("settings.Controller"),
                new GuideLook("settings.SwitchOffWhenIdle")),
            new(
                "settings",
                GuidePad.Still,
                new GuideClick("settings.DataAndHelp"),
                new GuideLook("settings.Export"))),
        new("\uE783", "guide.Problems", "guide.ProblemsText", "tester"),
    ];

    /// <summary>Linux has no driver guide.</summary>
    public static GuideTopic[] All { get; } =
        For(withoutDrivers: AppPlatform.Current.HasStoreRules || OperatingSystem.IsLinux());

    /// <param name="withoutDrivers">
    /// Skip the installation of drivers, which is covered by the first step of the guide for games.
    /// </param>
    public static GuideTopic[] For(bool withoutDrivers) =>
        withoutDrivers ? [.. Every.Select(t => t.Title == "guide.Games" ? t.Without(1) : t)] : Every;

    /// <summary>Texts in the current language.</summary>
    public GuideLine[] Lines => GetLines(Loc.T(Text));

    public GuideLine[] GetLines(string text) =>
    [
        .. text.Split('\n')
            .Select(GuideLine.Read)
            .Where(l => l.Number == 0 || l.Number > _skipped)
            .Select(l => l.Number == 0 ? l : l with { Number = l.Number - _skipped })
    ];
}

/// <param name="Number">Step number, 0 for a paragraph.</param>
public readonly record struct GuideLine(int Number, string Text)
{
    public static GuideLine Read(string line)
    {
        var dot = line.IndexOf(". ", StringComparison.Ordinal);
        return dot is 1 or 2 && int.TryParse(line[..dot], out var number)
            ? new(number, line[(dot + 2)..])
            : new(0, line);
    }
}

/// <summary>Plays the steps of a guide in sequence, like a video with chapters.</summary>
/// <param name="lengths">Duration of each step in seconds.</param>
public sealed class GuidePlayer(double[] lengths)
{
    private const double Min = 6, LettersPerSecond = 15;

    public int Index { get; private set; }
    /// <summary>Seconds since the start of the step.</summary>
    public double Time { get; private set; }
    public bool IsPlaying { get; private set; } = true;
    public int Count => lengths.Length;
    public bool IsOver => Index == Count - 1 && Time >= lengths[Index];

    /// <summary>Long enough to read the text and watch the animation.</summary>
    public static double GetLength(string text, double scene = 0) =>
        Math.Max(Math.Max(Min, scene), 2 + text.Length / LettersPerSecond);

    public void Advance(double passed)
    {
        if (!IsPlaying) return;

        Time += passed;
        if (Time < lengths[Index]) return;

        if (Index < Count - 1)
        {
            Index++;
            Time = 0;
        }
        else
        {
            Time = lengths[Index];
            IsPlaying = false;
        }
    }

    public void GoToStep(int step)
    {
        Index = Math.Clamp(step, 0, Count - 1);
        Time = 0;
        IsPlaying = true;
    }

    /// <summary>Pauses or continues. Restarts at the end.</summary>
    public void Toggle()
    {
        if (IsOver)
        {
            GoToStep(0);
        }
        else
        {
            IsPlaying = !IsPlaying;
        }
    }

    /// <summary>Progress of a step, 0..1.</summary>
    public double Played(int step) => step < Index ? 1
        : step > Index ? 0
        : Time / lengths[step];
}

/// <summary>Movements of the demo controller.</summary>
public static class GuideMotion
{
    /// <summary>Resting position of a worn stick.</summary>
    public static readonly (double X, double Y) Worn = (0.09, -0.06);

    // Without cross and square, which are buttons of the tester page.
    private static readonly Buttons[] Order =
    [
        Buttons.Triangle, Buttons.Circle, Buttons.DPadUp, Buttons.DPadRight, Buttons.DPadDown, Buttons.DPadLeft,
        Buttons.L1, Buttons.R1,
        Buttons.Create, Buttons.Options,
    ];

    /// <param name="t">Seconds since the start of the scene.</param>
    /// <param name="step">Calibration step to show, negative for none.</param>
    /// <param name="since">Seconds since the start of this step.</param>
    public static DemoScript.Moment At(GuidePad pad, double t, int step = -1, double since = 0)
    {
        switch (pad)
        {
            case GuidePad.Circles:
                return step switch
                {
                    1 => Circle(since - 0.8, 6),
                    2 => Circle(since - 2, 6),
                    _ => default,
                };
            case GuidePad.Triggers:
                var press = step is 1 or 2 ? Press(since) : 0;
                return default(DemoScript.Moment) with { L2 = press, R2 = press };
            case GuidePad.Sides:
                const double each = 1.7;
                if (step != 0) return Resting();

                (double X, double Y)[] sides = [(0, -1), (0, 1), (-1, 0), (1, 0)];
                var ((x, y), at) = (sides[(int)(since / each) % 4], since % each - 0.4);
                var push = Soft(Math.Min(at / 0.25, (0.8 - at) / 0.15));

                return new(
                    Worn.X * (1 - push) + x * push,
                    Worn.Y * (1 - push) + y * push,
                    x * push,
                    y * push,
                    0,
                    0,
                    Buttons.None,
                    null,
                    0,
                    0);
            case GuidePad.Worn: return Resting();
            case GuidePad.Playing:
                const double button = 0.5;
                return Circle(t, 60) with
                {
                    Buttons = t % button < button * 0.7 ? Order[(int)(t / button) % Order.Length] : Buttons.None
                };
            case GuidePad.Aiming:
                const double lean = 14, sway = 2;
                return default(DemoScript.Moment) with
                {
                    L2 = Soft(t / 0.5),
                    Lean = lean * Math.Sin(t * sway),
                    Turning = lean * sway * Math.Cos(t * sway)
                };
            case GuidePad.Square:
                return default(DemoScript.Moment) with
                {
                    Buttons = t % 1.6 is > 0.5 and < 1.2 ? Buttons.Square : Buttons.None
                };
            case GuidePad.Shortcut:
                return default(DemoScript.Moment) with
                {
                    Buttons = t % 3 < 0.6 ? Buttons.None
                        : t % 3 is > 1.4 and < 2.1 ? Buttons.PS | Buttons.DPadUp
                        : Buttons.PS
                };
            case GuidePad.Swiping:
                return default(DemoScript.Moment) with
                {
                    Finger = (0.5 + 0.32 * Math.Sin(t * 1.6), 0.5 + 0.28 * Math.Sin(t * 2.3))
                };
            default: return default;
        }

        static DemoScript.Moment Resting() => default(DemoScript.Moment) with { LeftX = Worn.X, LeftY = Worn.Y };
    }

    // Moves both sticks along the edge for a few seconds, then releases them.
    private static DemoScript.Moment Circle(double t, double seconds)
    {
        var turn = t * Math.PI;
        var far = Soft(Math.Min(t, seconds - t) / 0.4);
        var x = Math.Sin(turn) * far;
        var y = -Math.Cos(turn) * far;

        return new(x, y, -x, y, 0, 0, Buttons.None, null, 0, 0);
    }

    // Presses the trigger fully and releases it, repeatedly.
    private static double Press(double t) => t % 3.5 < 1 ? 0 : Math.Pow(Math.Sin((t % 3.5 - 1) / 2.5 * Math.PI), 2);

    public static double Soft(double k)
    {
        k = Math.Clamp(k, 0, 1);
        return k * k * (3 - 2 * k);
    }
}
