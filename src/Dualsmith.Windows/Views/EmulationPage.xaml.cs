// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Selection of the emulated controller at the top, below it a list of sections with their settings.</summary>
public sealed partial class EmulationPage : DevicePage
{
    // Preserved when the page is closed.
    private static string _lastPart = "emulation.Buttons";

    // State preserved when the page is recreated.
    private sealed record Memory(string Part, bool SetupIsOpen);

    private EmulationViewModel Vm { get; }
    private GyroCalibrationViewModel Gyro { get; }

    public override bool NeedsButtons => Map.IsPointedAt;

    internal EmulationPage(PageFrame frame, DeviceContext ctx) : base(frame, ctx)
    {
        Vm = ctx.CreateReadOnlyEmulation();
        Gyro = ctx.CreateGyro();
        InitializeComponent();
        Map.Show(Vm, AppServices.GetSkin(ctx));

        foreach (var choice in EmulationViewModel.Available)
        {
            // In a guide everything is available, because the controller is simulated.
            var obstacle = IsDemo ? "" : EmulationSetup.GetBlockReason(choice.Target);
            Targets.Children.Add(new EmulationTile(Vm, choice, ctx.Device.IsBluetooth, obstacle));
        }

        var kept = frame.Kept as Memory;
        Setup.Show(ctx, Vm, kept?.SetupIsOpen == true);
        // Guides must not change any state.
        var part = kept?.Part ?? (IsDemo ? "" : _lastPart);
        Parts.SelectedIndex = Math.Max(0, Parts.Items.Cast<SideItem>().ToList().FindIndex(i => i.Title == part));

        // Button names depend on the emulated controller.
        (bool, bool) GetFamily() => (Vm.LooksLikeSony, Vm.HasTriggerMotors);
        var family = GetFamily();
        Vm.PropertyChanged += (_, _) =>
        {
            if (frame.Page == this && GetFamily() != family && !Vm.IsSwitching)
            {
                Remake();
            }
        };
    }

    private void Remake()
    {
        Frame.Kept = new Memory(((SideItem)Parts.SelectedItem).Title, Setup.IsOpen);
        Frame.Remake();
    }

    /// <summary>
    /// Selects the section to show when the page is opened next. Not every part of a profile has its own section.
    /// </summary>
    internal static void OpenNext(string title)
    {
        if (title == "common.Sticks")
        {
            title = "emulation.SticksAndTriggers";
        }

        if (title is "emulation.Buttons" or "emulation.SticksAndTriggers" or "emulation.Gyroscope"
            or "common.AdaptiveTriggers")
        {
            _lastPart = title;
        }
    }

    private void ShowPart(object sender, SelectionChangedEventArgs e)
    {
        if (Parts.SelectedItem is not SideItem chosen) return;

        if (!IsDemo)
        {
            _lastPart = chosen.Title;
        }

        PartTitle.Text = Loc.T(chosen.Title);
        for (var i = 0; i < PartSettings.Children.Count; i++)
        {
            PartSettings.Children[i].Visibility = i == Parts.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
        }

        ButtonExtras.Visibility = VisibleIf.Not(chosen.Title != "emulation.Buttons");
    }

    private void CalibrateGyro() => new GyroDialog(Context, Gyro).Open(this);

    public override void RefreshSettings() => Vm.Refresh();

    protected internal override void OnFrame(InputState s)
    {
        if (Context.Draft is { } draft)
        {
            Vm.Update(draft.Profile.Runs, "");
        }
        else
        {
            Vm.Update(Context.Seen, Context.EmulationError, Context.Delay);
        }

        Gyro.Update();
        Map.Update(s, AppServices.GetSkin(Context));
    }

    protected internal override void OnSmoothFrame(InputState s)
    {
        LeftEffect.Update(s.L2 / 255.0);
        RightEffect.Update(s.R2 / 255.0);
    }
}
