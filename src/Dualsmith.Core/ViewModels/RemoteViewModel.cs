// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Net.NetworkInformation;
using System.Net.Sockets;
using Dualsmith.Core;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

public sealed record KnownPhone(string Id, string Name, bool IsConnected);

/// <summary>Settings of the remote control and paired phones.</summary>
public sealed class RemoteViewModel : ObservableObject, IDisposable
{
    private readonly IRemoteServer _server;
    private readonly RemoteSettings _settings;
    private readonly Action<Action> _post;
    private bool _closed;

    public Setting<bool> IsOn { get; }
    public Setting<int> Port { get; }
    public RelayCommand ConnectPhone { get; }
    public RelayCommand Cancel { get; }

    public KnownPhone[] Phones { get; private set => SetProperty(ref field, value); } = [];

    /// <summary>Pairing code, empty if pairing is not active.</summary>
    public string Code { get; private set => SetProperty(ref field, value); } = "";

    /// <summary>QR code with the pairing code and the address of the PC.</summary>
    public string Qr { get; private set => SetProperty(ref field, value); } = "";

    private string[] _addresses = [];

    /// <summary>Error message, empty if there is none.</summary>
    public string Problem { get; private set => SetProperty(ref field, value); } = "";

    /// <summary>For phones that cannot find the PC automatically.</summary>
    public string Address { get; private set => SetProperty(ref field, value); } = "";

    /// <param name="post">Runs an action on the UI thread. The server raises events on background threads.</param>
    public RemoteViewModel(IRemoteServer server, RemoteSettings settings, Action save, Action<Action> post)
    {
        _server = server;
        _settings = settings;
        _post = post;
        IsOn = new(() => settings.Enabled, v =>
        {
            settings.Enabled = v;
            // The first start creates a certificate, which takes a moment.
            Task.Run(v ? server.Start : server.Stop);
        }, () =>
        {
            save();
            Show();
        });
        Port = new(() => settings.Port, v =>
        {
            settings.Port = v;
            if (!settings.Enabled) return;

            Task.Run(() =>
            {
                server.Stop();

                // It may have been turned off in the meantime.
                if (settings.Enabled)
                {
                    server.Start();
                }
            });
        }, save);
        ConnectPhone = new RelayCommand(() =>
        {
            _addresses = Addresses().ToArray();
            Address = Loc.F("remote.OrTypeTheAddress", string.Join(", ", _addresses.Select(FormatAddress)));
            server.StartPairing();
            Show();
        });
        Cancel = new RelayCommand(() =>
        {
            server.StopPairing();
            Show();
        });
        server.Changed += OnChanged;
        Show();
    }

    private void OnChanged() => _post(() =>
    {
        if (!_closed)
        {
            Show();
        }
    });

    /// <summary>Also called once a second, because codes expire.</summary>
    public void Show()
    {
        var code = _settings.Enabled ? _server.ShownCode : null;
        Code = code != null ? PairingCode.Show(code) : "";
        Qr = code != null && _addresses.Length > 0 ? PairingQr.Text(_addresses, _server.ActualPort, code) : "";

        var phones = _settings.Phones.Select(p => new KnownPhone(p.Id, p.Name, _server.IsConnected(p.Id))).ToArray();
        if (!phones.SequenceEqual(Phones))
        {
            Phones = phones;
        }

        Problem = !_settings.Enabled ? "" : _server.State switch
        {
            RemoteServerState.PortIsTaken => Loc.F("remote.PortIsTaken", _settings.Port),
            RemoteServerState.Failed => Loc.F("remote.CouldNotStart", _server.Error),
            _ => "",
        };
    }

    public void Forget(KnownPhone phone) => _server.RemovePhone(phone.Id);

    // The address to enter on the phone. The default port is omitted.
    private string FormatAddress(string address) =>
        _server.ActualPort == RemoteProtocol.Port ? address : $"{address}:{_server.ActualPort}";

    private static IEnumerable<string> Addresses() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Count > 0)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
        .Where(a => a.AddressFamily == AddressFamily.InterNetwork && RemoteProtocol.IsLocal(a))
            .Select(a => a.ToString())
            .Distinct();

    public void Dispose()
    {
        _closed = true;
        _server.Changed -= OnChanged;
        _server.StopPairing();
    }
}
