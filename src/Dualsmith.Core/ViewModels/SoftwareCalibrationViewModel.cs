// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

/// <summary>Settings of one stick.</summary>
public sealed class StickViewModel : SettingsGroup
{
    public static readonly (CalibrationAlgorithm, string)[] Algorithms =
    [
        (CalibrationAlgorithm.None, "calibration.NoCalibration"),
        (CalibrationAlgorithm.CenterOffset, "calibration.CenterOnly"),
        (CalibrationAlgorithm.LinearAxis, "calibration.LinearByAxisCenterMinMax"),
        (CalibrationAlgorithm.Radial, "calibration.RadialByAngle"),
        (CalibrationAlgorithm.Hybrid, "calibration.HybridAxesAngles"),
    ];

    public static readonly (DeadzoneType, string)[] Deadzones =
    [
        (DeadzoneType.None, "calibration.None"), (DeadzoneType.Axial, "calibration.ByAxis"),
        (DeadzoneType.Radial, "calibration.Round"),
        (DeadzoneType.ScaledRadial, "calibration.RoundScaled"),
        (DeadzoneType.Hybrid, "calibration.HybridRoundAxisSnapping"),
    ];

    public static readonly (ResponseCurve, string)[] Curves =
    [
        (ResponseCurve.Linear, "calibration.Linear"), (ResponseCurve.Exponential, "calibration.SoftInTheCenter"),
        (ResponseCurve.Aggressive, "calibration.SharpInTheCenter"),
        (ResponseCurve.SCurve, "calibration.SShaped"), (ResponseCurve.Steps, "calibration.Stepped"),
    ];

    public StickSettings Model { get; }
    public Setting<CalibrationAlgorithm> Algorithm { get; }
    public Setting<DeadzoneType> Deadzone { get; }
    public Setting<double> InnerDeadzone { get; }
    public Setting<double> OuterDeadzone { get; }
    public Setting<double> AntiDeadzone { get; }
    public Setting<ResponseCurve> Curve { get; }
    public Setting<double> CurveStrength { get; }
    public Setting<double> Sensitivity { get; }
    public Setting<bool> CircleToSquare { get; }
    public Setting<bool> InvertX { get; }
    public Setting<bool> InvertY { get; }

    public StickViewModel(StickSettings s, Action save) : base(save)
    {
        Model = s;
        Algorithm = Edit(() => s.Algorithm, v => s.Algorithm = v);
        Deadzone = Edit(() => s.DeadzoneType, v => s.DeadzoneType = v);
        InnerDeadzone = Edit(() => s.InnerDeadzone, v => s.InnerDeadzone = v);
        OuterDeadzone = Edit(() => s.OuterDeadzone, v => s.OuterDeadzone = v);
        AntiDeadzone = Edit(() => s.AntiDeadzone, v => s.AntiDeadzone = v);
        Curve = Edit(() => s.Curve, v => s.Curve = v);
        CurveStrength = Edit(() => s.CurveStrength, v => s.CurveStrength = v);
        Sensitivity = Edit(() => s.Sensitivity, v => s.Sensitivity = v);
        CircleToSquare = Edit(() => s.CircleToSquare, v => s.CircleToSquare = v);
        InvertX = Edit(() => s.InvertX, v => s.InvertX = v);
        InvertY = Edit(() => s.InvertY, v => s.InvertY = v);
    }

    /// <summary>Output for a tilt, both 0..1.</summary>
    public double Response(double tilt) => StickProcessor.StickResponse(tilt, Model);

    /// <summary>Tilt after calibration, before dead zone and curve.</summary>
    public double Tilt(byte x, byte y)
    {
        var p = StickProcessor.Calibrate(x, y, Model);
        return Math.Min(1, Math.Sqrt(p.x * p.x + p.y * p.y));
    }
}

/// <summary>Settings of one trigger.</summary>
public sealed class TriggerViewModel : SettingsGroup
{
    private readonly TriggerSettings _t;
    private readonly Func<byte> _raw;

    public string Name { get; }
    /// <summary>Current position, 0..1 of its travel.</summary>
    public double Pressed => Math.Clamp((_raw() - _t.RawMin) / Math.Max(1, _t.RawMax - _t.RawMin), 0, 1);
    public string Travel => Loc.F("calibration.Travel", _t.RawMin, _t.RawMax);
    public Setting<double> Deadzone { get; }
    public Setting<double> OuterDeadzone { get; }
    public Setting<ResponseCurve> Curve { get; }
    public Setting<double> CurveStrength { get; }

    public bool IsMeasured => _t is not { RawMin: 0, RawMax: 255 };

    /// <param name="raw">Current raw position, 0-255.</param>
    public TriggerViewModel(string name, TriggerSettings t, Func<byte> raw, Action save) : base(save)
    {
        _t = t;
        _raw = raw;
        Name = name;
        Deadzone = Edit(() => t.Deadzone, v => t.Deadzone = v);
        OuterDeadzone = Edit(() => t.OuterDeadzone, v => t.OuterDeadzone = v);
        Curve = Edit(() => t.Curve, v => t.Curve = v);
        CurveStrength = Edit(() => t.CurveStrength, v => t.CurveStrength = v);
    }

    /// <summary>Raw start and end of the travel.</summary>
    public void SetTravel(double from, double to)
    {
        _t.RawMin = from;
        _t.RawMax = to;
        Changed();
    }

    /// <summary>Output for a trigger position, both 0..1.</summary>
    public double Response(double pressed) => StickProcessor.TriggerResponse(pressed, _t);
}

/// <summary>
/// Software calibration, which is only used by the emulation. Backups are in a separate part of this class, because the
/// phone does not have them.
/// </summary>
public sealed partial class SoftwareCalibrationViewModel : SettingsGroup
{
    /// <summary>Minimum number of reports for a reliable resting position.</summary>
    public const int EnoughSamples = 250;

    // Beyond this deflection the stick is held.
    private const double Held = 0.4;
    // Above the noise of a worn stick, but below any touch.
    private const double Touched = 0.06;
    // The required share of the directions. A worn stick may miss a few.
    private const double EnoughEdge = 0.9;

    private readonly Lock _feeding = new();
    private volatile bool _released;
    private ((double x, double y) Left, (double x, double y) Right)? _rest;

    private readonly StickCalibrator _left = new(), _right = new();
    private readonly Action _resetCircles;

    public StickViewModel Left { get; }
    public StickViewModel Right { get; }

    /// <summary>Both sticks share their settings: changing one updates the other.</summary>
    public Setting<bool> SameSticks { get; }

    public bool IsCalibrated => Left.Model.Calibration.IsCalibrated;

    public CalibrationStep Stage => _left.Step;
    public bool IsMeasuring => Stage is CalibrationStep.Center or CalibrationStep.Range;

    /// <summary>Measured edge relative to the resting position.</summary>
    public CircularityMeter LeftEdge { get; } = new();
    public CircularityMeter RightEdge { get; } = new();

    /// <summary>The current step has everything it needs.</summary>
    public bool CanGoOn => Stage switch
    {
        CalibrationStep.Center => _left.CenterSamples >= EnoughSamples && _right.CenterSamples >= EnoughSamples,
        CalibrationStep.Range => Covered(LeftEdge) >= EnoughEdge && Covered(RightEdge) >= EnoughEdge,
        _ => true,
    };

    /// <summary>Same, and the sticks are released, so the next step can start automatically.</summary>
    public bool AdvancesAutomatically => IsMeasuring && CanGoOn && _released;

    /// <summary>
    /// Share of the circle, 0..1, where the stick reached its edge. Counts as complete once it is enough.
    /// </summary>
    public static double GetCoverage(CircularityMeter edge) => Math.Min(1, Covered(edge) / EnoughEdge);

    private static double Covered(CircularityMeter edge)
    {
        var far = Math.Max(0.6, edge.MaxRadius.Max() * 0.75);
        return edge.MaxRadius.Count(r => r >= far) / (double)CircularityMeter.Sectors;
    }

    public TriggerViewModel L2 { get; }
    public TriggerViewModel R2 { get; }

    public TriggerCalibrationViewModel Triggers { get; }
    public DeadzoneCalibrationViewModel Deadzones { get; }
    public CenterCalibrationViewModel Centers { get; }

    /// <summary>True if the sticks or the triggers have been calibrated.</summary>
    public bool IsMeasured => IsCalibrated || L2.IsMeasured || R2.IsMeasured;
    public string Progress { get; private set => SetProperty(ref field, value); } = "";

    public RelayCommand StepCommand { get; }
    public RelayCommand ResetCommand { get; }
    /// <summary>Cancels the measurement and keeps the previous calibration.</summary>
    public RelayCommand CancelCommand { get; }

    /// <param name="state">Returns the latest input.</param>
    public SoftwareCalibrationViewModel(
        DeviceProfile p, Func<InputState> state, Action resetCircles, Action save) : base(save)
    {
        _resetCircles = resetCircles;
        p.SameSticks ??= p.LeftStick.HasSameProcessing(p.RightStick);
        Left = new StickViewModel(p.LeftStick, () => Edited(Left!, Right!));
        Right = new StickViewModel(p.RightStick, () => Edited(Right!, Left));
        SameSticks = Edit(() => p.SameSticks == true, v =>
        {
            p.SameSticks = v;
            if (v)
            {
                FollowLeft();
            }
        });
        L2 = new TriggerViewModel("L2", p.LeftTrigger, () => state().L2, save);
        R2 = new TriggerViewModel("R2", p.RightTrigger, () => state().R2, save);
        Triggers = new TriggerCalibrationViewModel((l, r) =>
        {
            BackUpCurrent();
            L2.SetTravel(l.From, l.To);
            R2.SetTravel(r.From, r.To);
            OnPropertyChanged(nameof(IsMeasured));
        });
        Deadzones = new DeadzoneCalibrationViewModel(p.LeftStick, p.RightStick, SetDeadzones);
        Centers = new CenterCalibrationViewModel(p.LeftStick, p.RightStick, SetCenters);
        StepCommand = new RelayCommand(Step);
        ResetCommand = new RelayCommand(Reset);
        CancelCommand = new RelayCommand(() =>
        {
            Cancel();
            _resetCircles();
            OnPropertyChanged("");
            Update();
        });
        Update();
    }

    /// <summary>
    /// Backs up the current calibration before it is replaced. Changes made on the phone are backed up by the PC.
    /// </summary>
    partial void BackUpCurrent();

    /// <summary>Including sticks and triggers.</summary>
    public override void Refresh()
    {
        foreach (var group in new SettingsGroup[] { Left, Right, L2, R2 })
        {
            group.Refresh();
        }

        base.Refresh();
        Update();
    }

    private void Edited(StickViewModel stick, StickViewModel other)
    {
        if (SameSticks.Value)
        {
            LinkSticks(stick, other);
        }

        Changed();
    }

    private static void LinkSticks(StickViewModel stick, StickViewModel other)
    {
        other.Model.CopyProcessing(stick.Model);
        other.Refresh();
    }

    private void FollowLeft() => LinkSticks(Left, Right);

    /// <summary>Called on the input thread for every report.</summary>
    public void Feed(InputState s)
    {
        Triggers.Feed(s);
        Deadzones.Feed(s);
        Centers.Feed(s);
        _released = AreReleased(s);
        using var hold = _feeding.EnterScope();

        if (Stage == CalibrationStep.Center && Moves(s))
        {
            _left.StartCenter();
            _right.StartCenter();
        }
        else if (Stage == CalibrationStep.Range)
        {
            var l = _left.Result;
            var r = _right.Result;
            LeftEdge.Feed((s.LeftX - l.CenterX) / 127.5, (s.LeftY - l.CenterY) / 127.5);
            RightEdge.Feed((s.RightX - r.CenterX) / 127.5, (s.RightY - r.CenterY) / 127.5);
        }

        _left.Feed(s.LeftX, s.LeftY);
        _right.Feed(s.RightX, s.RightY);
    }

    /// <summary>Both sticks are near the centre. Tolerates worn sticks that do not return exactly.</summary>
    public static bool AreReleased(InputState s)
    {
        static bool Near((double x, double y) p) => p.x * p.x + p.y * p.y < 0.35 * 0.35;

        return Near(StickProcessor.Normalize(s.LeftX, s.LeftY)) && Near(StickProcessor.Normalize(s.RightX, s.RightY));
    }

    // If a stick was moved, the measured centre is invalid.
    private bool Moves(InputState s)
    {
        var l = StickProcessor.Normalize(s.LeftX, s.LeftY);
        var r = StickProcessor.Normalize(s.RightX, s.RightY);
        var rest = _rest ??= (l, r);

        static bool Far((double x, double y) a, (double x, double y) b, double limit) =>
            Math.Abs(a.x - b.x) > limit || Math.Abs(a.y - b.y) > limit;

        if (!Far(l, rest.Left, Touched)
            && !Far(r, rest.Right, Touched)
            && !Far(l, (0, 0), Held)
            && !Far(r, (0, 0), Held))
        {
            return false;
        }

        _rest = (l, r);
        return true;
    }

    /// <summary>Updates the instructions, on the UI thread.</summary>
    public void Update()
    {
        var c = Left.Model.Calibration;
        Progress = c.IsCalibrated
            ? Loc.F("calibration.Calibrated", c.CalibratedAt)
            : Loc.T("calibration.NotCalibratedYet");
    }

    private void Step()
    {
        switch (_left.Step)
        {
            case CalibrationStep.Center:
                using (_feeding.EnterScope())
                {
                    // Touched at the last moment.
                    if (!CanGoOn) return;

                    LeftEdge.Reset();
                    RightEdge.Reset();
                    _left.StartRange();
                    _right.StartRange();
                }

                _resetCircles();
                break;
            case CalibrationStep.Range when !CanGoOn:
                return;
            case CalibrationStep.Range:
                BackUpCurrent();
                Apply(Left, _left.Finish());
                Apply(Right, _right.Finish());

                if (SameSticks.Value)
                {
                    // Use the stick with more jitter.
                    Left.Model.InnerDeadzone = Math.Max(Left.Model.InnerDeadzone, Right.Model.InnerDeadzone);
                    Left.Refresh();
                    FollowLeft();
                }

                Changed();
                break;
            default:
                _resetCircles();
                using (_feeding.EnterScope())
                {
                    _rest = null;
                    _left.StartCenter();
                    _right.StartCenter();
                }

                break;
        }

        OnPropertyChanged(nameof(Stage));
        Update();
    }

    private void SetDeadzones(double left, double right, bool byHand)
    {
        BackUpCurrent();
        if (byHand && left != right)
        {
            // Use separate settings from now on.
            SameSticks.Value = false;
        }
        else if (SameSticks.Value)
        {
            // Use the larger of both.
            left = right = Math.Max(left, right);
        }

        foreach (var (stick, zone) in new[] { (Left, left), (Right, right) })
        {
            stick.Model.InnerDeadzone = zone;
            if (stick.Model.DeadzoneType == DeadzoneType.None)
            {
                stick.Model.DeadzoneType = DeadzoneType.ScaledRadial;
            }

            stick.Refresh();
        }

        Changed();
    }

    private void SetCenters((double X, double Y) left, (double X, double Y) right)
    {
        BackUpCurrent();
        foreach (var (stick, center) in new[] { (Left, left), (Right, right) })
        {
            var data = stick.Model.Calibration.WithCenter(center.X, center.Y);
            data.IsCalibrated = true;
            data.CalibratedAt = DateTime.Now;
            stick.Model.Calibration = data;

            if (stick.Model.Algorithm == CalibrationAlgorithm.None)
            {
                stick.Model.Algorithm = CalibrationAlgorithm.CenterOffset;
            }

            stick.Refresh();
        }

        Changed();
        Update();
    }

    private static void Apply(StickViewModel stick, StickCalibrationData data)
    {
        var s = stick.Model;
        s.Calibration = data;

        if (s.Algorithm == CalibrationAlgorithm.None)
        {
            s.Algorithm = CalibrationAlgorithm.Hybrid;
        }

        // Cover the measured jitter with some margin.
        s.InnerDeadzone = Math.Clamp(Math.Ceiling((data.RestNoise * 1.5 + 0.01) * 100) / 100, 0.02, 0.3);
        stick.Refresh();
    }

    private void Reset()
    {
        Cancel();
        BackUpCurrent();

        foreach (var stick in new[] { Left, Right })
        {
            stick.Model.Calibration = new StickCalibrationData();
            stick.Model.Algorithm = CalibrationAlgorithm.None;
            stick.Refresh();
        }

        foreach (var trigger in new[] { L2, R2 })
        {
            trigger.SetTravel(0, 255);
        }

        Changed();
        Update();
    }

    public void Cancel()
    {
        Triggers.Cancel();
        Deadzones.Cancel();
        Centers.Cancel();
        using var hold = _feeding.EnterScope();
        _left.Cancel();
        _right.Cancel();
    }
}
