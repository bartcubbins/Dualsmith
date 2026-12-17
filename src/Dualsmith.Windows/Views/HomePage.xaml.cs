// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>
/// Start page with the 3D controller, whose parts open the matching pages. Shows the current state and tips.
/// </summary>
public sealed partial class HomePage : DevicePage
{
    private readonly MotionTracker _motion = new();
    private readonly GentleTilt _tilt = new();
    private long _lastFrame;

    private HomeViewModel Vm { get; }
    private FloatingPads Others { get; } = new();
    private string ConnectionGlyph => Context.Device.IsBluetooth ? "\uE702" : "\uE88E";
    private string ConnectionName => Context.Device.IsBluetooth ? "Bluetooth" : "USB";

    protected internal override int MaxFps => 60;
    public override bool KeepsButtons => Pad.NeedsButtons;
    public override void OnButtons(Buttons button) => Pad.OnButtons(button);
    public override void OnLetter(char letter) => Pad.OnLetter(letter);

    internal HomePage(PageFrame frame, DeviceContext ctx) : base(frame, ctx)
    {
        var settings = AppServices.Settings;
        Vm = new HomeViewModel(
            ctx.Profile,
            new Setting<bool>(
                () => settings.Settings.KnowsPadMenu, v => settings.Settings.KnowsPadMenu = v, settings.Save));
        InitializeComponent();
        Pad.Others = Others;
        Pad.ZoneText = z => Loc.T(GetPage(z).Title);
        var secrets = Pad.Secrets = new PadSecrets(() => App.Window is { IsInFront: true } && Floating.IsAllowed);
        secrets.TextChanged += () => Vm.ShowMotto(secrets.Text);
        Floating.Start(Pad, 4, 8, 0, 7);
        // Sets the initial values.
        OnFrame(ctx.Device.State);
    }

    private string GetName(string name) => name == "" ? Context.Device.ModelName : name;

    private static (string Tag, string Title) GetPage(PadZone zone) => zone switch
    {
        PadZone.Sticks => ("calibration", "app.Calibration"),
        PadZone.Touchpad => ("trackpad", "common.Touchpad"),
        PadZone.Light => ("lighting", "app.LightingAndCharging"),
        PadZone.Sound => ("sound", "app.Sound"),
        PadZone.Games => ("emulation", "emulation.WhatGamesSee"),
        _ => ("tester", "app.Tester"),
    };

    private void OpenZone(PadZone zone)
    {
        Vm.MarkMenuUsed();
        App.Window?.Open(GetPage(zone).Tag);
    }

    private void OpenPage(object sender, RoutedEventArgs e) => App.Window?.Open((string)((Button)sender).Tag);

    private void CloseTip(InfoBar sender, object args) => ((HomeTip)sender.Tag).Close();

    private void TurnOff(object sender, RoutedEventArgs e) => Task.Run(Context.Device.DisconnectBluetooth);

    private void IdentifyPad(object sender, RoutedEventArgs e) => AppServices.Selected?.Control.Identify();

    private void ListProfiles(object sender, object e)
    {
        var items = ((MenuFlyout)sender).Items;
        items.Clear();
        AddProfile("", Loc.T("games.Usual"));

        foreach (var game in Context.Profile.Games)
        {
            AddProfile(game.Id, game.Name);
        }

        items.Add(new MenuFlyoutSeparator());
        items.Add(new MenuFlyoutItem
        {
            Text = Loc.T("games.Title"),
            Command = new RelayCommand(() => App.Window?.Open("games"))
        });

        void AddProfile(string id, string name) => items.Add(new MenuFlyoutItem
        {
            Text = name,
            Icon = id == Context.Profile.ActiveGame ? Ui.Icon("\uE73E") : null,
            Command = new RelayCommand(() => Context.Control.SwitchGame(id))
        });
    }

    private List<(DualSenseDevice Device, string Name)> _known = [];
    private readonly List<PadCard> _cards = [];

    private void ShowPads()
    {
        var known = AppServices.NamedDevices().Where(d => AppServices.GetContext(d.Device) != null).ToList();
        if (known.SequenceEqual(_known))
        {
            foreach (var card in _cards)
            {
                card.Show();
            }

            return;
        }

        _known = known;
        foreach (var card in _cards)
        {
            Pads.Children.Remove(card);
        }

        _cards.Clear();
        foreach (var (device, name) in known)
        {
            var card = new PadCard(device, name);
            Pads.Children.Insert(_cards.Count, card);
            _cards.Add(card);
        }

        Others.Show(known, AppServices.Devices.Selected);
        Pads.Visibility = known.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    protected internal override void OnReport(DualSenseDevice device, InputState s) => _motion.Feed(s, device.Imu);

    protected internal override void OnSmoothFrame(InputState s)
    {
        var passed = (float)Math.Min(Stopwatch.GetElapsedTime(_lastFrame).TotalSeconds, 0.1);
        _lastFrame = Stopwatch.GetTimestamp();
        Pad.Update(Context, s, _tilt.Step(_motion.Relative, passed));
    }

    protected internal override void OnFrame(InputState s)
    {
        // Hidden if the pane shows the same information. Assume that while the window is loading, to avoid
        // flickering.
        About.Visibility = App.Window is { PaneShowsPad: false } ? Visibility.Visible : Visibility.Collapsed;
        ShowPads();
        var target = Context.Running;
        // Without the connection type, which has its own icon.
        Vm.Update(
            s,
            new(AppServices.GetPlainName(Context.Device), target, AppServices.GetName(target),
                Context.Device.IsBluetooth,
                AppServices.Devices.SpareBluetooth(Context.Device) != null,
                Context.Audio.Streaming,
                Context.LightSource,
                AppServices.GetSkin(Context).Name,
                Context.Device.Link));
    }
}
