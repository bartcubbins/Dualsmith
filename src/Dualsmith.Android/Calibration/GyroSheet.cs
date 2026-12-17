// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.History;
using Dualsmith.Core.Remote;
using Dualsmith.ViewModels;

namespace Dualsmith.Droid;

/// <summary>
/// Gyroscope calibration, measured by the PC. Continues automatically, because pressing a button would move the
/// controller.
/// </summary>
internal sealed class GyroSheet : StepSheet
{
    private readonly RemoteClient _client;
    private readonly LevelBar _bar = new();
    private readonly TextView _verdict = Ui.Text(), _before = Ui.Heading(), _after = Ui.Heading();
    private readonly View _result;
    private readonly View _picture;
    private GyroStage? _shown;
    private bool _failed;

    // Until the calibration has started, the PC still reports the previous result.
    private bool _begun;

    public GyroSheet(RemoteClient client) : base(3)
    {
        _client = client;
        _verdict.Gravity = GravityFlags.CenterHorizontal;
        _result = Ui.Stack(
            16, _verdict, Ui.Columns(Value("gyro.WithoutCorrection", _before), Value("gyro.WithCorrection", _after)));
        var place = new FrameLayout(Ui.Context);
        place.AddView(_bar, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent, GravityFlags.CenterVertical));
        place.AddView(_result);
        // The same in every step.
        place.SetMinimumHeight(Ui.Dp(120));
        _picture = place;
    }

    private static View Value(string name, TextView value)
    {
        var caption = Ui.Note(name);
        caption.Gravity = value.Gravity = GravityFlags.CenterHorizontal;
        return Ui.Stack(2, value, caption);
    }

    private RemoteGyro? Now => _client.Gyro;

    protected override View Picture => _picture;

    protected override void StartStep()
    {
        _begun = false;
        _client.Send(new FromPhone { Gyro = GyroAction.Start });
    }

    protected override void Confirm() => Close();

    protected override void RunSecondary() => StartStep();

    protected override void Cancel() => _client.Send(new FromPhone { Gyro = GyroAction.Cancel });

    protected override void Draw(InputState s) => _bar.Value = _begun ? Now?.Progress ?? 0 : 0;

    protected override void Refresh()
    {
        _begun |= Now?.State == GyroMeasuring.Running;
        var stage = _begun && Now is { } now
            ? GyroCalibrationViewModel.GetStage(now.State, now.Progress)
            : GyroStage.PutDown;

        if (_shown != stage)
        {
            _shown = stage;
            ShowStage(stage);
        }

        if (stage != GyroStage.Result || _failed) return;

        var drift = PadCheck.Drift(Now?.After);
        ShowHint(_verdict, Loc.T(GyroCalibrationViewModel.GetVerdict(drift)), drift == CheckResult.Good);
        _before.Show(Drift(Now?.Before));
        _after.Show(Drift(Now?.After));

        if (drift != CheckResult.Waiting)
        {
            ShowNote("gyro.MeasuredWhileItLies");
        }
    }

    public static string Drift(double? speed) => speed is { } s ? GyroCalibrationViewModel.PerMinute(s) : "-";

    private void ShowStage(GyroStage stage)
    {
        _failed = Now?.State == GyroMeasuring.TooBig;
        var isDone = stage == GyroStage.Result;
        _bar.Visible(!isDone);
        _result.Visible(isDone && !_failed);
        var (title, note) = stage switch
        {
            GyroStage.Hold => ("gyro.DontTouchIt", "gyro.ThreeSeconds"),
            GyroStage.Result when _failed => ("gyro.DidNotWork", "gyro.TheErrorIsTooBig"),
            GyroStage.Result => ("gyro.Done", "gyro.LeaveItToSeeTheResult"),
            _ => ("gyro.PutItDown", "gyro.StartsByItself"),
        };
        ShowStep((int)stage, title, note, isDone ? "calibration.Done" : "", isDone ? "calibration.OnceMore" : "");
    }
}
