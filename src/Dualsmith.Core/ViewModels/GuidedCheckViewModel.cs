// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.History;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

public enum TesterStep { Buttons, Sticks, Triggers, Touchpad, Gyroscope, Vibration, Sound, Connection }

/// <summary>
/// Step-by-step check of the controller. Most steps are evaluated automatically, the user only confirms what has to be
/// felt or heard.
/// </summary>
public sealed class GuidedCheckViewModel : ObservableObject
{
    /// <summary>Name in the list, instructions and explanation of each step.</summary>
    public static readonly (TesterStep Step, string Name, string Title, string Note)[] Steps =
    [
        (TesterStep.Buttons, "emulation.Buttons", "tester.PressEveryButton", "tester.PressedButtonsStayFilled"),
        (TesterStep.Sticks, "common.Sticks", "tester.TurnBothSticks", "tester.ThenLetThemGo"),
        (TesterStep.Triggers, "common.Triggers", "tester.PullBothTriggers", "tester.ResistanceIsFeltHalfway"),
        (TesterStep.Touchpad, "common.Touchpad", "tester.SwipeOverTheTouchpad", "tester.EmptyFieldsFeltNothing"),
        (TesterStep.Gyroscope, "emulation.Gyroscope", "tester.TurnTheController", "tester.QuicklyAroundAllAxes"),
        (TesterStep.Vibration, "common.Vibration", "tester.StartBothMotors", "tester.TheLeftIsStronger"),
        (
            TesterStep.Sound,
            "tester.SpeakerAndMicrophone",
            "tester.ListenAndSpeak",
            "sound.SpeakAndListenToTheRecording"
        ),
        (
            TesterStep.Connection,
            "common.Connection",
            "tester.TheConnectionIsMeasured",
            "tester.LostReportsAreFeltAsJerks"
        ),
    ];

    // The rotation in degrees per second that counts as a working axis.
    private const double EnoughTurn = 120;
    private const double ShakeSeconds = 1.5, RestSeconds = 1.5;
    private const int EnoughReports = 500;

    private readonly TesterViewModel _tester;
    private readonly DeviceProfile _profile;
    private readonly bool _edge;
    private readonly HashSet<TesterStep> _skipped = [];
    private readonly double[] _turned = new double[3];
    private StickRest _leftRest = new(RestSeconds), _rightRest = new(RestSeconds);
    private (long Reports, long Lost)? _from;
    private (double Rate, double Lost)? _link;
    private bool? _shakes, _sounds;
    private Setting<double>? _motor;
    private double _motorUntil;
    private bool _resists;

    public SoundTestViewModel Sound { get; }

    /// <summary>What was pressed, pulled and turned so far.</summary>
    public PadCheck Pad { get; private set; }
    public TouchMap Touched { get; private set; } = new();

    /// <summary>Rotation per axis, 0..1: pitch, yaw, roll.</summary>
    public IReadOnlyList<double> Turned => _turned;

    public CheckRow[] Rows { get; private set; }
    public int Done => Rows.Count(r => r.Result != CheckResult.Waiting);

    public TesterStep Step
    {
        get;
        set
        {
            if (field == value) return;

            StopTests();
            field = value;
            OnPropertyChanged("");
        }
    }

    public bool IsDone => Rows[(int)Step].Result != CheckResult.Waiting;

    // The next step that was neither checked nor skipped.
    private TesterStep? Following =>
        Enumerable.Range(1, Steps.Length - 1)
                .Select(i => (TesterStep)(((int)Step + i) % Steps.Length))
            .Where(s => Rows[(int)s].Result == CheckResult.Waiting && !_skipped.Contains(s))
                .Cast<TesterStep?>()
                .FirstOrDefault();

    public bool HasNext => Following != null;

    public string NextText =>
        Following is { } next && IsDone ? Loc.F("tester.NextIs", Loc.T(Steps[(int)next].Name)) : Loc.T("tester.Skip");

    public RelayCommand Next { get; }
    public RelayCommand Again { get; }
    public RelayCommand ShakeLeft { get; }
    public RelayCommand ShakeRight { get; }

    /// <summary>Confirms what only the user can feel or hear.</summary>
    public RelayCommand ItWorks { get; }
    public RelayCommand ItDoesNotWork { get; }

    /// <summary>Makes both triggers stiff halfway.</summary>
    public Setting<bool> Resistance { get; }

    public GuidedCheckViewModel(TesterViewModel tester, SoundTestViewModel sound, DeviceProfile profile, bool edge)
    {
        _tester = tester;
        Sound = sound;
        _profile = profile;
        _edge = edge;
        Pad = new PadCheck(edge);
        Rows = CreateSummary();
        Next = new RelayCommand(() =>
        {
            if (Following is not { } next) return;

            if (!IsDone)
            {
                _skipped.Add(Step);
            }

            Step = next;
        });
        Again = new RelayCommand(Restart);
        ShakeLeft = new RelayCommand(() => PulseMotor(tester.LeftMotor));
        ShakeRight = new RelayCommand(() => PulseMotor(tester.RightMotor));
        ItWorks = new RelayCommand(() => Answer(true));
        ItDoesNotWork = new RelayCommand(() => Answer(false));
        Resistance = new(() => _resists, v =>
        {
            _resists = v;
            foreach (var t in new[] { tester.LeftTrigger, tester.RightTrigger })
            {
                t.Type.Value = v ? TriggerEffectType.Weapon : TriggerEffectType.Off;
            }
        });
    }

    private void Restart()
    {
        StopTests();
        Pad = new PadCheck(_edge);
        Touched = new TouchMap();
        _leftRest = new(RestSeconds);
        _rightRest = new(RestSeconds);
        Array.Clear(_turned);
        _skipped.Clear();
        _from = null;
        _link = null;
        _shakes = null;
        _sounds = null;
        // Also resets the bounce counters.
        _tester.ClearLog.Execute(null);
        Step = TesterStep.Buttons;
        Show();
    }

    private void Answer(bool works)
    {
        if (Step == TesterStep.Vibration)
        {
            _shakes = works;
        }
        else if (Step == TesterStep.Sound)
        {
            _sounds = works;
        }

        StopTests();
        Show();
    }

    private void PulseMotor(Setting<double> motor)
    {
        StopMotor();
        _motor = motor;
        _motorUntil = double.NaN;
        motor.Value = 200;
    }

    private void StopMotor()
    {
        if (_motor is { } m)
        {
            m.Value = 0;
        }

        _motor = null;
    }

    /// <summary>Stops all tests when a step is left.</summary>
    public void StopTests()
    {
        StopMotor();
        Resistance.Value = false;
        Sound.StopTest();
    }

    /// <summary>Called on the input thread for every report.</summary>
    public void Feed(InputState s, ImuCalibration? imu)
    {
        Pad.Feed(s);
        Touched.Feed(s);
        var time = s.ReceivedTicks / (double)System.Diagnostics.Stopwatch.Frequency;
        var l = StickProcessor.Normalize(s.LeftX, s.LeftY);
        var r = StickProcessor.Normalize(s.RightX, s.RightY);

        _leftRest.Step(l.x, l.y, time);
        _rightRest.Step(r.x, r.y, time);
        if (!s.IsFullReport) return;

        var (g, _) = TesterViewModel.Sensors(s, imu);
        double[] speed = [g.X, g.Y, g.Z];

        for (var i = 0; i < 3; i++)
        {
            _turned[i] = Math.Max(_turned[i], Math.Min(1, Math.Abs(speed[i]) / EnoughTurn));
        }
    }

    /// <param name="time">Current time in seconds.</param>
    public void Update(ReportStats link, double time)
    {
        Sound.Tick();
        if (_motor != null)
        {
            if (double.IsNaN(_motorUntil))
            {
                _motorUntil = time + ShakeSeconds;
            }
            else if (time >= _motorUntil)
            {
                StopMotor();
            }
        }

        var lost = link.DroppedSeq + link.CrcErrors;
        var from = _from ??= (link.TotalReports, lost);

        var reports = link.TotalReports - from.Reports;
        if (reports >= EnoughReports)
        {
            _link = (link.RateHz, 100.0 * (lost - from.Lost) / (reports + lost - from.Lost));
        }

        Show();
    }

    private void Show()
    {
        var rows = CreateSummary();
        if (rows.SequenceEqual(Rows)) return;

        Rows = rows;
        OnPropertyChanged("");
    }

    private CheckRow[] CreateSummary() => [.. Steps.Select(s =>
    {
        var (value, result) = GetResult(s.Step);
        return new CheckRow(s.Name, value, result);
    })];

    private (string, CheckResult) GetResult(TesterStep step) => step switch
    {
        TesterStep.Buttons => CheckButtons(),
        TesterStep.Sticks => CheckSticks(),
        TesterStep.Triggers => CheckTriggers(),
        TesterStep.Touchpad => CheckTouchpad(),
        TesterStep.Gyroscope => CheckGyroscope(),
        TesterStep.Vibration => GetAnswer(_shakes),
        TesterStep.Sound => GetAnswer(_sounds),
        _ => CheckConnection()
    };

    private (string, CheckResult) CheckButtons()
    {
        var (seen, all, missing) = Pad.Pressed;
        if (_tester.Bounced != Buttons.None)
        {
            var bounced = Pad.All.Where(b => (b.Button & _tester.Bounced) != 0).Select(b => b.Name);
            return (
                Loc.F("tester.TheseBounce", string.Join(" ", bounced)),
                missing.Length == 0 ? CheckResult.Fair : CheckResult.Waiting);
        }

        return seen == 0 ? NotChecked()
            : missing.Length == 0 ? (Loc.F("health.AllWork", all), CheckResult.Good)
            : (Loc.F("tester.LeftOf", missing.Length, all), CheckResult.Waiting);
    }

    private (string, CheckResult) CheckSticks()
    {
        if (Pad.Circles is not ({ } left, { } right))
        {
            return Pad.LeftGate.Visited + Pad.RightGate.Visited == 0
                ? NotChecked()
                : (Loc.T("health.TurnTheSticks"), CheckResult.Waiting);
        }

        if (_leftRest.Distance is not { } leftRest || _rightRest.Distance is not { } rightRest)
        {
            return (Loc.T("tester.NowLetThemGo"), CheckResult.Waiting);
        }

        var center = Math.Max(leftRest, rightRest) * 100;
        return (
            Loc.F("tester.CenterAndCircle", center, Math.Max(left, right)),
            GetWorse(PadCheck.Center(center), Pad.CirclesResult));
    }

    private (string, CheckResult) CheckTriggers()
    {
        var (l2, r2) = Pad.Triggers;
        return l2 + r2 < 0.05
            ? NotChecked()
            : (Loc.F("health.TriggerValues", $"{l2 * 100:0}%", $"{r2 * 100:0}%"), Pad.TriggersResult);
    }

    private (string, CheckResult) CheckTouchpad()
    {
        var share = Touched.Share;
        return share == 0 ? NotChecked()
            : share < 1 ? (Loc.F("health.TouchpadValue", $"{share * 100:0}%"), CheckResult.Waiting)
            : (Loc.T("health.TouchpadWorks"), CheckResult.Good);
    }

    private (string, CheckResult) CheckGyroscope()
    {
        var axes = _turned.Count(t => t >= 1);
        if (axes < 3)
        {
            return axes == 0 ? NotChecked() : (Loc.F("tester.AxesOfThree", axes), CheckResult.Waiting);
        }

        return _profile.Gyro.At == null
            ? (Loc.T("tester.AllAxesWork"), CheckResult.Good)
            : (Loc.F("health.GyroValue", _profile.Gyro.Bias.Length()), PadCheck.Gyroscope(_profile.Gyro.Bias));
    }

    private (string, CheckResult) CheckConnection()
    {
        if (_link is not { } link) return (Loc.T("tester.Measuring"), CheckResult.Waiting);

        var result = link.Lost <= 0.5 ? CheckResult.Good
            : link.Lost <= 3 ? CheckResult.Fair
            : CheckResult.Bad;
        return (Loc.F("tester.RateAndLost", link.Rate, link.Lost), result);
    }

    private static (string, CheckResult) NotChecked() => (Loc.T("health.NotChecked"), CheckResult.Waiting);

    private static (string, CheckResult) GetAnswer(bool? works) => works switch
    {
        null => NotChecked(),
        true => (Loc.T("tester.Works"), CheckResult.Good),
        _ => (Loc.T("tester.DoesNotWork"), CheckResult.Bad)
    };

    private static CheckResult GetWorse(
        CheckResult a,
        CheckResult b) =>
            a == CheckResult.Waiting || b == CheckResult.Waiting
                ? CheckResult.Waiting
                : (CheckResult)Math.Max((int)a, (int)b);
}
