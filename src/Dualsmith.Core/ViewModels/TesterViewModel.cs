// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Concurrent;
using System.Diagnostics;
using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

/// <summary>Input measurements and output tests. Sticks and the 3D model are drawn by the page.</summary>
public sealed class TesterViewModel : ObservableObject
{
    /// <summary>A second press within this time is almost certainly contact bounce.</summary>
    public const double BounceMs = 25;

    private const int LogLines = 40;

    private static readonly Dictionary<Buttons, string> Names = new()
    {
        [Buttons.Cross] = "✕",
        [Buttons.Circle] = "○",
        [Buttons.Square] = ButtonSigns.Square,
        [Buttons.Triangle] = "△",
        [Buttons.Touchpad] = "common.Touchpad",
        [Buttons.DPadUp] = "↑",
        [Buttons.DPadRight] = "→",
        [Buttons.DPadDown] = "↓",
        [Buttons.DPadLeft] = "←",
    };

    private readonly TesterLayer _layer;
    private readonly DeviceProfile _profile;
    private readonly Action _changed;
    private readonly ConcurrentQueue<string> _events = new();
    private readonly List<string> _lines = [];
    private readonly Dictionary<Buttons, long> _pressedAt = [];
    private readonly Dictionary<Buttons, long> _releasedAt = [];
    private readonly Dictionary<Buttons, int> _counts = [];
    private Buttons _before;
    private int _bounces;
    private volatile bool _calibrated;

    /// <summary>Buttons with contact bounce.</summary>
    public Buttons Bounced { get; private set; }

    public MotionTracker Motion { get; } = new();
    public CircularityMeter LeftGate { get; } = new();
    public CircularityMeter RightGate { get; } = new();

    // Sent to the controller, but never saved.
    public Setting<double> LeftMotor { get; }
    public Setting<double> RightMotor { get; }
    public TriggerEffectViewModel LeftTrigger { get; private set => SetProperty(ref field, value); }
    public TriggerEffectViewModel RightTrigger { get; private set => SetProperty(ref field, value); }

    /// <summary>Shows calibrated stick positions instead of raw ones.</summary>
    public Setting<bool> Calibrated { get; }
    public Setting<ModelTurn> Turn { get; }
    public LinkChartViewModel Chart { get; }

    public RelayCommand StopEverything { get; }
    public RelayCommand ResetCircles { get; }
    public RelayCommand ClearLog { get; }

    public string Pressed { get; private set => SetProperty(ref field, value); } = "";
    public string Touch { get; private set => SetProperty(ref field, value); } = "";
    public string L2 { get; private set => SetProperty(ref field, value); } = "";
    public string R2 { get; private set => SetProperty(ref field, value); } = "";
    public string LeftCircle { get; private set => SetProperty(ref field, value); } = "";
    public string RightCircle { get; private set => SetProperty(ref field, value); } = "";
    public string LeftNumbers { get; private set => SetProperty(ref field, value); } = "";
    public string RightNumbers { get; private set => SetProperty(ref field, value); } = "";
    public AxisTexts Gyro { get; private set => SetProperty(ref field, value); }
    public AxisTexts Accel { get; private set => SetProperty(ref field, value); }
    public string Log { get; private set => SetProperty(ref field, value); } = "";

    public string Rate { get; private set => SetProperty(ref field, value); } = "-";
    public string Interval { get; private set => SetProperty(ref field, value); } = "-";
    /// <summary>Empty without emulation.</summary>
    public string Delay { get; private set => SetProperty(ref field, value); } = "";
    public string Dropped { get; private set => SetProperty(ref field, value); } = "-";
    public string CrcErrors { get; private set => SetProperty(ref field, value); } = "-";
    public string Total { get; private set => SetProperty(ref field, value); } = "-";
    public string L2Stop { get; private set => SetProperty(ref field, value); } = "-";
    public string R2Stop { get; private set => SetProperty(ref field, value); } = "-";
    public string RawInput { get; private set => SetProperty(ref field, value); } = "";
    public string RawOutput { get; private set => SetProperty(ref field, value); } = "";

    /// <param name="changed">Called when the state has to be sent to the controller.</param>
    public TesterViewModel(
        TesterLayer layer, DeviceProfile profile, Setting<ModelTurn> turn, LinkChartViewModel chart, Action changed)
    {
        _layer = layer;
        _profile = profile;
        _changed = changed;
        Turn = turn;
        Chart = chart;

        static byte? Motor(double v) => v > 0 ? (byte)v : null;

        LeftMotor = new(() => layer.RumbleLeft ?? 0, v => layer.RumbleLeft = Motor(v), changed);
        RightMotor = new(() => layer.RumbleRight ?? 0, v => layer.RumbleRight = Motor(v), changed);
        Calibrated = new(() => _calibrated, v => _calibrated = v, Circles);
        LeftTrigger = CreateLeftEffect();
        RightTrigger = CreateRightEffect();
        // Use the current orientation as reference.
        turn.PropertyChanged += (_, _) => Motion.Recenter();
        ResetCircles = new RelayCommand(Circles);
        StopEverything = new RelayCommand(() =>
        {
            Stop();
            LeftMotor.Refresh();
            RightMotor.Refresh();
            LeftTrigger = CreateLeftEffect();
            RightTrigger = CreateRightEffect();
        });
        ClearLog = new RelayCommand(() =>
        {
            _lines.Clear();
            _events.Clear();

            lock (_counts)
            {
                _counts.Clear();
            }

            _bounces = 0;
            Bounced = Buttons.None;
            Log = "";
        });
    }

    // The effects are cloned because the output thread reads them while they are edited.
    private TriggerEffectViewModel CreateLeftEffect() => CreateEffect("L2", e => _layer.LeftTrigger = e);
    private TriggerEffectViewModel CreateRightEffect() => CreateEffect("R2", e => _layer.RightTrigger = e);

    private TriggerEffectViewModel CreateEffect(string name, Action<TriggerEffect> apply)
    {
        var effect = new TriggerEffect();
        return new TriggerEffectViewModel(name, effect, () =>
        {
            apply(effect.Clone());
            _changed();
        });
    }

    private void Circles()
    {
        LeftGate.Reset();
        RightGate.Reset();
    }

    /// <summary>Also called when the page is closed, so that no motor keeps running.</summary>
    public void Stop()
    {
        _layer.Reset();
        _changed();
    }

    /// <summary>Also triggered by the Square button.</summary>
    public void SwitchTurn() => Turn.Value = Turn.Value == ModelTurn.Tilt ? ModelTurn.Stick : ModelTurn.Tilt;

    public (double x, double y) Left(InputState s) => Position(s.LeftX, s.LeftY, _profile.LeftStick);
    public (double x, double y) Right(InputState s) => Position(s.RightX, s.RightY, _profile.RightStick);

    private (double x, double y) Position(byte x, byte y, StickSettings s) =>
        _calibrated ? StickProcessor.Calibrate(x, y, s) : StickProcessor.Normalize(x, y);

    /// <summary>Called on the input thread for every report.</summary>
    public void Feed(InputState s, ImuCalibration? imu)
    {
        Motion.Feed(s, imu);
        var l = Left(s);
        var r = Right(s);
        LeftGate.Feed(l.x, l.y);
        RightGate.Feed(r.x, r.y);

        var changed = s.Buttons ^ _before;
        if (changed == Buttons.None) return;

        _before = s.Buttons;
        foreach (var b in Enum.GetValues<Buttons>())
        {
            if (b == Buttons.None || (changed & b) == 0) continue;

            double Since(Dictionary<Buttons, long> d) =>
                d.TryGetValue(b, out var t)
                    ? Stopwatch.GetElapsedTime(t, s.ReceivedTicks).TotalMilliseconds
                    : double.MaxValue;

            if (s.IsPressed(b))
            {
                var bounce = Since(_releasedAt) < BounceMs;
                if (bounce)
                {
                    Interlocked.Increment(ref _bounces);
                    Bounced |= b;
                }

                _pressedAt[b] = s.ReceivedTicks;
                lock (_counts)
                {
                    _counts[b] = _counts.GetValueOrDefault(b) + 1;
                }

                if (bounce)
                {
                    var again = Loc.F("tester.BounceAgainAfterMs", Since(_releasedAt));
                    _events.Enqueue($"{DateTime.Now:HH:mm:ss.fff}  {b,-13} ⚠ {again}");
                }
            }
            else
            {
                _releasedAt[b] = s.ReceivedTicks;
                if (_pressedAt.ContainsKey(b))
                {
                    _events.Enqueue(
                        $"{DateTime.Now:HH:mm:ss.fff}  {b,-13} {Loc.F("tester.HeldMs", Since(_pressedAt))}");
                }
            }
        }
    }

    public static ((double X, double Y, double Z) Gyro, (double X, double Y, double Z) Accel) Sensors(
        InputState s, ImuCalibration? imu) =>
        (imu?.GyroDps(s.GyroX, s.GyroY, s.GyroZ) ?? ImuCalibration.DefaultGyro(s.GyroX, s.GyroY, s.GyroZ),
            imu?.AccelG(s.AccelX, s.AccelY, s.AccelZ) ?? ImuCalibration.DefaultAccel(s.AccelX, s.AccelY, s.AccelZ));

    /// <summary>Updates the texts.</summary>
    public void Update(InputState s, ImuCalibration? imu)
    {
        static string Circle(CircularityMeter gate) =>
            gate.Visited < 60
                ? Loc.T("tester.RotateAlongTheEdge")
                : Loc.F("tester.CircleError", gate.AverageErrorPercent);

        static string Numbers(byte rx, byte ry, (double x, double y) p) =>
            $"X {p.x,6:0.000}  Y {p.y,6:0.000}\nraw {rx,3} {ry,3}";

        static string Finger(TouchPoint p) => p.Active ? $"#{p.Id} {p.X},{p.Y}" : "-";

        LeftCircle = Circle(LeftGate);
        LeftNumbers = Numbers(s.LeftX, s.LeftY, Left(s));
        RightCircle = Circle(RightGate);
        RightNumbers = Numbers(s.RightX, s.RightY, Right(s));
        L2 = $"L2  {s.L2}";
        R2 = $"R2  {s.R2}";
        Pressed = s.Buttons == Buttons.None ? Loc.T("tester.PressAnyButton") :
            string.Join(
                "  ",
                Enum.GetValues<Buttons>()
                    .Where(b => b != Buttons.None && (s.Buttons & b) != 0)
                    .Select(b => Loc.T(Names.GetValueOrDefault(b, b.ToString()))));
        Touch = $"{Loc.TitleWithColon("common.Touchpad")}{Finger(s.Touch0)}  |  {Finger(s.Touch1)}";
        var (g, a) = Sensors(s, imu);
        Gyro = new($"X {g.X,6:0.0}", $"Y {g.Y,6:0.0}", $"Z {g.Z,6:0.0}");
        Accel = new($"X {a.X,6:0.00}", $"Y {a.Y,6:0.00}", $"Z {a.Z,6:0.00}");

        var added = false;
        while (_events.TryDequeue(out var line))
        {
            _lines.Insert(0, line);
            added = true;
        }

        if (!added) return;

        if (_lines.Count > LogLines)
        {
            _lines.RemoveRange(LogLines, _lines.Count - LogLines);
        }

        string counts;
        lock (_counts)
        {
            counts = string.Join("  ", _counts.OrderBy(c => c.Key).Select(c => $"{c.Key}:{c.Value}"));
        }

        Log = $"{Loc.F("tester.Presses", counts)}\n{Loc.F("tester.Bounces", _bounces)}\n\n{string.Join('\n', _lines)}";
    }

    /// <summary>Only called while the details are visible.</summary>
    /// <param name="delay">Emulation delay, or null.</param>
    public void UpdateDetails(InputState s, DualSenseDevice device, DelayStats? delay)
    {
        var st = device.Stats;
        Rate = $"{st.RateHz:0}";
        Interval = $"{st.IntervalAvgMs:0.0} / {st.IntervalMaxMs:0.0}";
        Delay = delay == null ? "" : $"{delay.AverageMs:0.00} / {delay.LongestMs:0.00}";
        Dropped = $"{st.DroppedSeq}";
        CrcErrors = $"{st.CrcErrors}";
        Total = $"{st.TotalReports:N0}";
        Chart.Update(device.LinkHistory, device.Link);
        L2Stop = Loc.F("tester.StopStatus", s.L2StopLocation, s.L2Status);
        R2Stop = Loc.F("tester.StopStatus", s.R2StopLocation, s.R2Status);
        RawInput = Hex(device.LastRawReport);
        RawOutput = Hex(device.LastOutputReport);
    }

    public static string Hex(byte[] b) =>
        string.Join('\n', b.Chunk(16).Select((c, i) => $"{i * 16:X2}: {BitConverter.ToString(c).Replace('-', ' ')}"));
}
