// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Net;
using System.Net.Sockets;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public sealed class RemoteViewModelTests : IDisposable
{
    private sealed class NoPads : IRemoteHost
    {
        public string Name => "PC";
        public IReadOnlyList<IRemotePad> Pads => Array.Empty<IRemotePad>();
        public IRemotePad? Selected => null;
        public RemoteOverlay Overlay => new(new(), "", 0, RemoteServerState.Off, "");
        public void EditOverlay(OverlaySettings settings) { }
    }

    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;
    private readonly RemoteSettings _settings = new();
    private readonly RemoteServer _server;
    private int _saved;

    public RemoteViewModelTests() =>
        _server = new RemoteServer(
            new NoPads(), _settings, () => _saved++, Path.Combine(_folder, "remote.pfx"), port: 0);

    public void Dispose()
    {
        _server.Dispose();
        Directory.Delete(_folder, true);
    }

    private RemoteViewModel Create() => new(_server, _settings, () => _saved++, a => a());

    private Task Until(RemoteServerState state) => Until(_server, state);

    private static async Task Until(RemoteServer server, RemoteServerState state)
    {
        for (var i = 0; i < 500 && server.State != state; i++)
        {
            await Task.Delay(10);
        }

        Assert.Equal(state, server.State);
    }

    [Fact]
    public async Task SwitchStartsAndStopsServer()
    {
        using var vm = Create();
        Assert.False(vm.IsOn.Value);
        vm.IsOn.Value = true;
        await Until(RemoteServerState.Listening);
        Assert.Equal((true, 1, ""), (_settings.Enabled, _saved, vm.Problem));
        vm.IsOn.Value = false;
        await Until(RemoteServerState.Off);
        Assert.False(_settings.Enabled);
    }

    [Fact]
    public async Task ShowsAndHidesPairingCode()
    {
        var vm = Create();
        vm.IsOn.Value = true;
        await Until(RemoteServerState.Listening);
        Assert.Equal("", vm.Code);
        vm.ConnectPhone.Execute(null);
        Assert.Equal(_server.ShownCode, PairingCode.Read(vm.Code));

        // Without a network there is no address for the QR code.
        if (vm.Qr != "")
        {
            Assert.Equal(
                (_server.ShownCode, _server.ActualPort),
                (PairingQr.Read(vm.Qr)!.Value.Code, PairingQr.Read(vm.Qr)!.Value.Port));
        }

        vm.Cancel.Execute(null);
        Assert.Equal(("", "", null), (vm.Code, vm.Qr, _server.ShownCode));

        // Leaving the settings revokes the code.
        vm.ConnectPhone.Execute(null);
        vm.Dispose();
        Assert.Null(_server.ShownCode);
    }

    [Fact]
    public async Task UsesCustomPort()
    {
        var port = TestPort.Free();
        using var taken = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        taken.Bind(new IPEndPoint(IPAddress.Any, port));
        taken.Listen();

        _settings.Port = port;
        using var server = new RemoteServer(
            new NoPads(), _settings, () => { }, Path.Combine(_folder, "chosen.pfx"));
        using var vm = new RemoteViewModel(server, _settings, () => _saved++, a => a());
        vm.IsOn.Value = true;
        await Until(server, RemoteServerState.PortIsTaken);
        Assert.Contains($"{port}", vm.Problem);

        port = TestPort.Free();
        vm.Port.Value = port;
        await Until(server, RemoteServerState.Listening);
        Assert.Equal((port, port, ""), (server.ActualPort, _settings.Port, vm.Problem));

        // The phone assumes the default port, so another one must be displayed.
        vm.ConnectPhone.Execute(null);
        Assert.True(vm.Qr == "" || vm.Address.Contains($":{port}"));
    }

    [Fact]
    public void RemovesPhoneFromList()
    {
        _settings.Phones = [new() { Id = "a", Name = "Pixel" }, new() { Id = "b", Name = "Galaxy" }];
        using var vm = Create();
        Assert.Equal(["Pixel", "Galaxy"], vm.Phones.Select(p => p.Name));
        vm.Forget(vm.Phones[0]);
        Assert.Equal(["Galaxy"], vm.Phones.Select(p => p.Name));
        Assert.Equal("b", _settings.Phones.Single().Id);
    }
}
