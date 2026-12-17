// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Guided test: list of steps on the left, the current one on the right.</summary>
public sealed partial class TesterSteps : UserControl
{
    // In the same order as the steps.
    private static readonly string[] Signs =
    [
        "\uE7FC", "\uE7C2", "\uE9E9", "\uEFA5", "\uE7AD", "\uE877", "\uE767", "\uE701"
    ];

    private readonly DeviceContext _ctx;
    private readonly TesterViewModel _tester;
    private readonly SideItem[] _items;
    private readonly LevelBar[] _axes;

    private GuidedCheckViewModel Vm { get; }

    public TesterSteps(DeviceContext ctx, TesterViewModel tester, GuidedCheckViewModel vm)
    {
        _ctx = ctx;
        _tester = tester;
        Vm = vm;
        InitializeComponent();
        _axes = [Pitch, Yaw, Roll];

        _items = [.. GuidedCheckViewModel.Steps.Select((s, i) => new SideItem
        {
            Title = s.Name,
            Glyph = Signs[i],
            Padding = new Thickness(12, 7, 12, 8),
        })];
        foreach (var item in _items)
        {
            Steps.Items.Add(item);
        }

        Report.Show(ctx, () => vm.Rows);
        Connection.Show(ctx, tester);
        Chips.Show(vm.Pad.All);
        Ui.Bind(vm, nameof(vm.Rows), ShowRows);
        Ui.Bind(vm, nameof(vm.Step), ShowStep);
    }

    private static string GetTitle(TesterStep step) => Loc.T(GuidedCheckViewModel.Steps[(int)step].Title);

    private static string GetNote(TesterStep step) => Loc.T(GuidedCheckViewModel.Steps[(int)step].Note);

    // Hides the status if it only repeats the text of the step.
    private static string GetStatus(string status) =>
        status == "sound.SpeakAndListenToTheRecording" ? "" : Loc.T(status);

    private void ShowRows()
    {
        Count.Text = Loc.F("tester.CheckedOf", Vm.Done, Vm.Rows.Length);
        Progress.Value = Vm.Done / (double)Vm.Rows.Length;

        for (var i = 0; i < _items.Length; i++)
        {
            _items[i].Result = Vm.Rows[i];
        }
    }

    private void ShowStep()
    {
        Steps.SelectedIndex = (int)Vm.Step;
        var step = Vm.Step.ToString();

        foreach (var part in Stage.Children.OfType<FrameworkElement>())
        {
            part.Visibility = ((string)part.Tag).Split(", ").Contains(step) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void GoToStep(object sender, SelectionChangedEventArgs e)
    {
        if (Steps.SelectedIndex < 0) return;

        Vm.Step = (TesterStep)Steps.SelectedIndex;
        if (Vm.Step != TesterStep.Gyroscope) return;

        // Reset the orientation, so that the controller faces the user.
        _tester.Motion.Recenter();
        Pad.ResetView();
    }

    /// <summary>Draws the animated pictures of the current step.</summary>
    public void Draw(InputState s)
    {
        switch (Vm.Step)
        {
            case TesterStep.Sticks:
                LeftStick.Update(StickProcessor.Normalize(s.LeftX, s.LeftY), gate: Vm.Pad.LeftGate);
                RightStick.Update(StickProcessor.Normalize(s.RightX, s.RightY), gate: Vm.Pad.RightGate);
                return;
            case TesterStep.Touchpad:
                Touchpad.Update(Vm.Touched, s);
                return;
            case TesterStep.Sound:
                Bars.Follow(Vm.Sound.Bands());
                return;
            case TesterStep.Connection: return;
        }

        Pad.Update(_ctx, s, Vm.Step == TesterStep.Gyroscope ? _tester.Motion.Relative : null);
        Chips.Update(s.Buttons, Vm.Pad.Seen, _tester.Bounced);
        L2.Value = s.L2 / 255.0;
        R2.Value = s.R2 / 255.0;

        for (var i = 0; i < _axes.Length; i++)
        {
            _axes[i].Value = Vm.Turned[i];
        }
    }
}
