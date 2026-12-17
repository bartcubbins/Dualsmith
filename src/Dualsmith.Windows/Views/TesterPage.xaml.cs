// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;

namespace Dualsmith.Views;

/// <summary>Tester with a guided and a free mode.</summary>
public sealed partial class TesterPage : DevicePage
{
    // Preserved while the app runs.
    private static int _view;

    private readonly TesterViewModel _vm;
    private readonly GuidedCheckViewModel _check;
    private readonly TesterSteps _steps;
    private TesterFree? _free;

    public override bool NeedsSticks => true;
    public override bool NeedsButtons => true;

    private bool IsFree => Views.Chosen == 1;

    internal TesterPage(PageFrame frame, DeviceContext ctx) : base(frame, ctx)
    {
        var settings = AppServices.Settings;
        var turn = ModelTurn.Tilt;
        _vm = new TesterViewModel(
            ctx.Tester,
            ctx.Profile,
            IsDemo
                ? new(() => turn, v => turn = v)
                : new(() => settings.Settings.ModelTurn, v => settings.Settings.ModelTurn = v, settings.Save),
            IsDemo ? new(new()) : new(settings.Settings.LinkChart, settings.Save),
            ctx.Control.TesterChanged);
        // A user preference that is independent of the profile.
        _vm.Calibrated.Value = frame.Kept is true;
        _vm.Calibrated.PropertyChanged += (_, _) => frame.Kept = _vm.Calibrated.Value;
        _check = new GuidedCheckViewModel(_vm, ctx.CreateSoundTest(), ctx.Profile, ctx.Device.IsEdge);
        InitializeComponent();
        Leaving.Visibility = VisibleIf.Not(IsDemo || !settings.Settings.PadControlsApp);
        StepByStep.Children.Add(_steps = new TesterSteps(ctx, _vm, _check));
        // Guides use the free mode.
        Views.Chosen = IsDemo ? 1 : _view;
        Choose(Views.Chosen);
    }

    public override void ShowLeaving(double part) => Held.Value = part * 100;

    private void Choose(int view)
    {
        if (!IsDemo)
        {
            _view = view;
        }

        _check.StopTests();
        if (view != 1) return;

        // Created on demand.
        if (_free == null)
        {
            FreeView.Children.Add(_free = new TesterFree(Context, _vm));
        }

        _free.ResetView();
    }

    protected internal override void OnLeave()
    {
        _check.StopTests();
        _check.Sound.Dispose();
        _vm.Stop();
    }

    protected internal override void OnReport(DualSenseDevice device, InputState s)
    {
        _vm.Feed(s, device.Imu);
        _check.Feed(s, device.Imu);
    }

    protected internal override void OnSmoothFrame(InputState s)
    {
        if (IsFree)
        {
            _free?.Draw(s);
        }
        else
        {
            _steps.Draw(s);
        }
    }

    protected internal override void OnFrame(InputState s)
    {
        var d = Context.Device;
        _check.Update(d.Stats, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);

        if (IsFree ? _free is { ShowsReports: true } : _check.Step == TesterStep.Connection)
        {
            _vm.UpdateDetails(s, d, Context.Delay);
        }

        if (IsFree)
        {
            _free?.Update(s);
        }
    }
}
