// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Windows.ApplicationModel.DataTransfer;

namespace Dualsmith.Views;

/// <summary>Stick wear on the first tab, device information on the second.</summary>
public sealed partial class InfoPage : DevicePage
{
    // Preserved while the app runs.
    private static int _tab;

    private static HashSet<string> Opened { get; } = [];
    private InfoViewModel Vm { get; }
    private ConditionViewModel Condition { get; }

    internal InfoPage(PageFrame frame, DeviceContext ctx) : base(frame, ctx)
    {
        Vm = InfoViewModel.From(ctx.Device);
        Condition = new ConditionViewModel(ctx.History, ctx.Profile, () => ctx.BatteryUse);
        Condition.Update(ctx.Device.State);
        InitializeComponent();
        Sections.Chosen = _tab;
        Ui.Bind(Condition, nameof(Condition.Full), () =>
        {
            foreach (var ((_, name), value) in ConditionViewModel.Uses.Zip(
                Condition.Full))
            {
                FullBattery.Set(name, value);
            }
        });
        Ui.Bind(Condition, nameof(Condition.Sticks), () =>
        {
            if (Condition.Sticks.Length < 2) return;

            Show(Condition.Sticks[0], LeftStickText, LeftStickChart);
            Show(Condition.Sticks[1], RightStickText, RightStickChart);
        });
        Ui.Bind(Vm, nameof(Vm.Usage), () =>
        {
            if (Vm.Usage.Length == 1)
            {
                // A single one takes the full width.
                Usage.Children.Remove(OtherUsage);
            }
        });
        _ = Vm.Load();
    }

    private static void Show(StickCurve curve, Microsoft.UI.Xaml.Controls.TextBlock text, DriftChart chart)
    {
        text.Text = curve.Text;
        chart.Show(curve);
        chart.Visibility = curve.Days.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Remember(int tab) => _tab = tab;

    // Splits the groups into two columns.
    private static InfoGroup[] GetColumn(InfoGroup[] all, int column) =>
        column == 0 ? [.. all.Take(2)] : [.. all.Skip(2)];

    private void CopyEverything(object sender, RoutedEventArgs e)
    {
        var usage = FirstUsage.Children
            .Concat(OtherUsage.Children)
            .OfType<Card>()
            .SelectMany(c => c.Children.OfType<InfoTable>());
        var p = new DataPackage();
        p.SetText(string.Join("\n\n", new[] { About, Technical, Factory, Live }.Concat(usage)));
        Clipboard.SetContent(p);
    }

    private void Disconnect(object sender, RoutedEventArgs e) => Task.Run(Context.Device.DisconnectBluetooth);

    private void RestartPad(object sender, RoutedEventArgs e) => Restart.Confirm(this, Context);

    protected internal override void OnFrame(InputState s)
    {
        Vm.Update(s, Context.Profile.BodyColor, Context.Device.Stats.RateHz);
        Condition.Update(s);
    }
}
