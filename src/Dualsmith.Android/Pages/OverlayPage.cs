// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Views;
using Dualsmith.Core.Overlay;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;

namespace Dualsmith.Droid;

/// <summary>Settings of the OBS overlay.</summary>
internal sealed class OverlayPage(RemoteClient client) : Page(client)
{
    // The overlay server running on the PC.
    private sealed class PcServer(RemoteClient client) : IOverlayServer
    {
        public string Address => client.Overlay?.Address ?? "";
        public int Viewers => client.Overlay?.Viewers ?? 0;
        public RemoteServerState State => client.Overlay?.State ?? RemoteServerState.Off;
        public string Error => client.Overlay?.Error ?? "";
        public event Action? Changed;

        // Applied by the PC when it receives the settings.
        public void Start() { }
        public void Stop() { }

        public void RaiseChanged() => Changed?.Invoke();
    }

    private readonly PcServer _server = new(client);
    private readonly InfoList _where = new();
    private OverlayViewModel _vm = null!;
    private View _content = null!;

    protected override RemoteTopic Topic => RemoteTopic.Overlay;
    protected override bool IsLive => false;

    public override View Build()
    {
        var vm = _vm = new OverlayViewModel(
            _server, Client.OverlaySettings, () => Client.Colors.OwnSkins, Client.EditOverlay, run => run());
        var problem = Ui.Note();
        problem.SetTextColor(Ui.Color(Resource.Attribute.colorError));
        var viewers = Ui.Note();
        Ui.Bind(vm, () =>
        {
            problem.Show(vm.Problem);
            problem.Visible(vm.Problem != "");
            viewers.Show(vm.Viewers);
        });

        _content = Ui.Groups(
            new Segments(
                Ui.Toggle("overlay.TurnOn", vm.IsOn, "overlay.WhatItDoes"),
                Ui.ShowWhen(vm.IsOn, () => vm.IsOn.Value, new Segment(Ui.Stack(4, problem, viewers)))),
            Ui.ShowWhen(
                vm.IsOn,
                () => vm.IsOn.Value,
                Ui.Stack(8, Ui.Group("overlay.HowToAdd", _where), Ui.GroupNote("android.OverlayIsAddedOnThePc"))),
            Ui.Group("overlay.Look",
                Ui.Combo("overlay.Theme", GetThemes(vm), vm.Theme),
                Ui.Combo("overlay.Highlight", OverlayViewModel.Highlights, vm.Highlight),
                Ui.ShowWhen(
                    vm.Highlight,
                    () => vm.Highlight.Value == OverlayHighlight.Own,
                    Ui.ColorPick("overlay.HighlightColor", vm.HighlightColor)),
                Ui.Combo("overlay.Movement", OverlayViewModel.Turns, vm.Turn),
                Ui.Toggle("overlay.LightsOnTheModel", vm.Lights),
                Ui.Toggle("overlay.GlowAndShadow", vm.Glow)));
        StateChanged();
        return _content;
    }

    private static (string, string)[] GetThemes(OverlayViewModel vm) =>
        [(OverlayTheme.AsInTheApp, "overlay.ThemeAsInTheApp"), .. vm.Themes.Select(t => (t.Id, t.Name))];

    public override void StateChanged()
    {
        // Disabled until the settings have arrived from the PC.
        _content.Visible(Client.Overlay != null);
        if (Client.Overlay == null) return;

        _where.Set("overlay.Address", _server.Address);
        _server.RaiseChanged();
    }

    public override void Close()
    {
        _vm.Dispose();
        base.Close();
    }
}
