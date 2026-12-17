// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.History;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

/// <summary>Display values for the three axes.</summary>
public readonly record struct AxisTexts(string X, string Y, string Z);

public enum GyroStage { PutDown, Hold, Result }

/// <summary>Automatic or manual gyroscope calibration, showing the drift with and without it.</summary>
public sealed class GyroCalibrationViewModel : SettingsGroup
{
    // The progress from which the controller counts as lying still. In the hands it is also still for a moment.
    private const double RestingProgress = 0.15;

    private readonly GyroCalibrator _calibrator;
    private readonly GyroCalibration _g;
    private readonly Lock _aiming = new();
    private ReportClock _clock;
    private Vector2 _raw, _corrected;

    public Setting<bool> Automatic { get; }
    public RelayCommand Reset { get; }

    public MotionTracker Motion { get; } = new();

    public bool IsMeasuring => _calibrator.State == GyroMeasuring.Running;
    public bool Failed => _calibrator.State == GyroMeasuring.TooBig;
    public double Progress => _calibrator.Progress;

    public GyroStage Stage => GetStage(_calibrator.State, Progress);

    public static GyroStage GetStage(GyroMeasuring state, double progress) => state switch
    {
        GyroMeasuring.Done or GyroMeasuring.TooBig => GyroStage.Result,
        GyroMeasuring.Running when progress >= RestingProgress => GyroStage.Hold,
        _ => GyroStage.PutDown,
    };

    public bool IsCalibrated => _g.At != null;
    public string Last { get; private set => SetProperty(ref field, value); } = "";
    public string Correction { get; private set => SetProperty(ref field, value); } = "";

    /// <summary>
    /// Remaining rotation speed after correction, degrees per second. Close to zero while the controller lies still.
    /// </summary>
    public Vector3 Turning => _calibrator.Speed - _g.Bias;
    public AxisTexts Speed { get; private set => SetProperty(ref field, value); }

    /// <summary>Pending until the controller has been still once.</summary>
    public CheckResult Drift
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(Verdict));
            }
        }
    }

    public string Verdict => GetVerdict(Drift);

    public static string GetVerdict(CheckResult drift) => drift switch
    {
        CheckResult.Good => "gyro.DoesNotDrift",
        CheckResult.Fair => "gyro.DriftsALittle",
        CheckResult.Bad => "gyro.Drifts",
        _ => "gyro.LayItDownToSee",
    };

    public string DriftBefore { get; private set => SetProperty(ref field, value); } = "";
    public string DriftAfter { get; private set => SetProperty(ref field, value); } = "";

    public GyroCalibrationViewModel(GyroCalibrator calibrator, GyroCalibration g, Action save) : base(save)
    {
        _calibrator = calibrator;
        _g = g;
        Automatic = Edit(() => g.Automatic, v => g.Automatic = v);
        Reset = new RelayCommand(() =>
        {
            calibrator.Cancel();
            g.Set(Vector3.Zero, null);
            Changed();
            Update();
        });
        Update();
    }

    /// <summary>Starts as soon as the controller lies still.</summary>
    public void Start() => _calibrator.Start();
    public void Cancel() => _calibrator.Cancel();

    /// <summary>
    /// Called on the input thread for every report. Only used for display, the calibrator receives the reports itself.
    /// </summary>
    public void Feed(InputState s, ImuCalibration? imu)
    {
        Motion.Feed(s, imu);
        lock (_aiming)
        {
            var dt = (float)_clock.Next(s);
            if (!s.IsFullReport) return;

            // Right-hand rule: right and down are negative.
            var (gyro, _) = GyroCalibrator.Read(s, imu);
            _raw -= new Vector2(gyro.Y, gyro.X) * dt;
            _corrected -= new Vector2(gyro.Y - _g.Bias.Y, gyro.X - _g.Bias.X) * dt;
        }
    }

    /// <summary>Simulated aim with and without correction, in degrees right and down.</summary>
    public (Vector2 Raw, Vector2 Corrected) Aim
    {
        get { lock (_aiming) return (_raw, _corrected); }
    }

    /// <summary>Uses the current orientation as the centre.</summary>
    public void Recenter()
    {
        Motion.Recenter();
        lock (_aiming)
        {
            _raw = _corrected = Vector2.Zero;
        }
    }

    /// <summary>Call regularly while visible.</summary>
    public void Update()
    {
        Speed = Texts(Turning);
        var (x, y, z) = Texts(-_g.Bias);
        Correction = $"{x}   {y}   {z}";

        var last = _g.At is { } at ? Loc.F("calibration.Calibrated", at) : Loc.T("gyro.NotCalibratedYet");
        if (last != Last)
        {
            Last = last;
            OnPropertyChanged(nameof(IsCalibrated));
        }

        var rest = _calibrator.Rest;
        (DriftBefore, DriftAfter) = rest is { } r
            ? (PerMinute(r.Length()), PerMinute((r - _g.Bias).Length()))
            : ("-", "-");
        Drift = PadCheck.Drift(rest is { } still ? (still - _g.Bias).Length() : null);
    }

    /// <param name="speed">Degrees per second.</param>
    public static string PerMinute(double speed) => Loc.F("gyro.DegreesPerMinute", Math.Round(speed * 60));

    private static AxisTexts Texts(Vector3 v)
    {
        // Avoids "-0.0".
        static double Round(float x) => Math.Round(x, 1) + 0.0;

        return new($"X {Round(v.X),5:0.0}", $"Y {Round(v.Y),5:0.0}", $"Z {Round(v.Z),5:0.0}");
    }
}
