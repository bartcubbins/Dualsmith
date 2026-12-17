// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Net;
using System.Security.Authentication;
using Android.OS;
using Dualsmith.Core.Remote;

namespace Dualsmith.Droid;

internal enum LinkState
{
    /// <summary>Local network permission is missing.</summary>
    NeedsPermission,
    /// <summary>No paired PC, lists all PCs that respond.</summary>
    Searching,
    Connecting,
    /// <summary>The paired PC is unreachable. Retries automatically.</summary>
    Lost,
    /// <summary>The paired PC rejected this phone. Requires user action.</summary>
    Refused,
    Connected,
}

/// <summary>
/// Finds the PC and keeps the connection while the app is in the foreground, or longer for <see cref="WatchService"/>.
/// Singleton, UI thread only.
/// </summary>
internal sealed class PcLink
{
    private const string Permission = "android.permission.ACCESS_LOCAL_NETWORK";
    public const int PermissionRequest = 1;

    private readonly Handler _handler = new(Looper.MainLooper!);

    private static readonly TimeSpan
        ConnectTime = TimeSpan.FromSeconds(6),
        SearchTime = TimeSpan.FromSeconds(3),
        UpdateTime = TimeSpan.FromSeconds(5); // retry interval while the versions differ

    private CancellationTokenSource? _stop;
    private bool _asked;

    public LinkState State { get; private set; }
    public RemoteClient? Client { get; private set; }

    /// <summary>The app is in the background and only stays connected for notifications.</summary>
    public bool IsResting { get; private set; }

    /// <summary>Why the PC rejected this phone: version mismatch, unpaired, or null for an invalid key.</summary>
    public RemoteRefused? Refusal { get; private set; }

    /// <summary>PCs found so far, in order of their response.</summary>
    public List<(FoundPc Pc, string Address)> Found { get; } = [];

    /// <summary>The state or the list has changed.</summary>
    public event Action? Changed;

    private static string PhoneName => Android.Provider.Settings.Global.GetString(
        Application.Context.ContentResolver, "device_name") is { Length: > 0 } name
        ? name
        : Build.Model ?? "Android";

    private void Show(LinkState state)
    {
        State = state;
        Changed?.Invoke();
    }

    private static bool IsAllowed =>
        !OperatingSystem.IsAndroidVersionAtLeast(37)
            || Application.Context.CheckSelfPermission(Permission) == Android.Content.PM.Permission.Granted;

    public void RequestPermission() => Ui.Context.RequestPermissions([Permission], PermissionRequest);

    /// <summary>Enters background mode and keeps the connection.</summary>
    public void EnterBackground()
    {
        IsResting = true;
        Client?.SetWatching(false);
        Client?.SetResting(true);
    }

    /// <summary>Returns to the foreground, using the existing connection if it is still alive.</summary>
    public void EnterForeground()
    {
        if (IsResting && Client != null)
        {
            IsResting = false;
            Client.SetResting(false);
            Changed?.Invoke();
        }
        else
        {
            Start();
        }
    }

    /// <summary>Starts connecting or searching.</summary>
    public void Start()
    {
        Stop();
        if (!IsAllowed)
        {
            Show(LinkState.NeedsPermission);
            if (!_asked)
            {
                // Only the first time, afterwards there is a button.
                RequestPermission();
            }

            _asked = true;
            return;
        }

        _stop = new CancellationTokenSource();
        if (Store.Settings.Pc == null)
        {
            _ = Search(_stop.Token);
        }
        else
        {
            _ = MaintainConnection(null, _stop.Token);
        }
    }

    public void Stop()
    {
        IsResting = false;
        _stop?.Cancel();
        _stop = null;
        Client?.Dispose();
        Client = null;
    }

    private async Task Search(CancellationToken stop)
    {
        Found.Clear();
        Show(LinkState.Searching);
        await Find((pc, address) =>
        {
            var known = Found.FindIndex(f => f.Pc.Id == pc.Id);
            if (known >= 0 && Found[known] == (pc, address)) return;

            if (known >= 0)
            {
                Found[known] = (pc, address);
            }
            else
            {
                Found.Add((pc, address));
            }

            Changed?.Invoke();
        }, stop);
    }

    // Invokes the callback on the UI thread until cancelled.
    private Task Find(Action<FoundPc, string> found, CancellationToken stop) => Task.Run(async () =>
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await RemoteSearch.Find((pc, from) => _handler.Post(() =>
                {
                    if (!stop.IsCancellationRequested)
                    {
                        found(pc, from.ToString());
                    }
                }), stop);
            }
            catch (Exception)
            {
                // No network at the moment, it may come back.
                await Task.Delay(1000, CancellationToken.None);
            }
        }
    }, CancellationToken.None);

    /// <summary>Pairs using the code. Throws on failure.</summary>
    /// <param name="addresses">Addresses of the same PC.</param>
    public async Task Pair(string[] addresses, int port, string code)
    {
        var id = Store.Settings.PhoneId;
        var name = PhoneName;
        // The key derivation is slow on purpose.
        using var hurry = new CancellationTokenSource(ConnectTime + ConnectTime);
        var client = await Task.Run(async () => await RemoteClient.Pair(
            await RemoteClient.FindReachable(addresses, port, hurry.Token), port, code, id, name, hurry.Token));
        Stop();
        _stop = new CancellationTokenSource();
        _ = MaintainConnection(client, _stop.Token);
    }

    /// <summary>Deletes the key. Connecting again requires a new code.</summary>
    public void Forget()
    {
        Store.Settings.Pc = null;
        Store.Save();
        Start();
    }

    private async Task MaintainConnection(RemoteClient? client, CancellationToken stop)
    {
        if (client == null)
        {
            Show(LinkState.Connecting);
        }

        while (true)
        {
            var strange = false;
            try
            {
                client ??= await Connect(stop);
            }
            catch (RemoteRefused ex)
            {
                if (stop.IsCancellationRequested || !await WaitForUpdate(ex, stop)) return;

                continue;
            }
            catch (Exception ex)
            {
                strange = ex is AuthenticationException;
            }

            if (stop.IsCancellationRequested)
            {
                client?.Dispose();
                return;
            }

            if (client != null)
            {
                Store.Settings.Pc = client.Pc;
                Store.Save();
                Client = client;

                if (IsResting)
                {
                    client.SetResting(true);
                }

                Show(LinkState.Connected);
                await client.Closed;
                if (stop.IsCancellationRequested) return;

                client.Dispose();
                client = null;
                Client = null;
                Show(LinkState.Connecting);
                continue;
            }

            // The PC may have a new address.
            var moved = await FindAgain(stop);
            if (stop.IsCancellationRequested) return;

            if (strange && !moved)
            {
                Refusal = null;
                Show(LinkState.Refused);
                return;
            }

            if (State != LinkState.Lost)
            {
                Show(LinkState.Lost);
            }
        }
    }

    private static Task<RemoteClient> Connect(CancellationToken stop)
    {
        var pc = Store.Settings.Pc!;
        var id = Store.Settings.PhoneId;
        var name = PhoneName;

        return Task.Run(async () =>
        {
            using var hurry = CancellationTokenSource.CreateLinkedTokenSource(stop);
            hurry.CancelAfter(ConnectTime);
            return await RemoteClient.Connect(pc, id, name, hurry.Token);
        });
    }

    // The PC may be updating while the phone waits. Returns false if there is nothing to wait for.
    private async Task<bool> WaitForUpdate(RemoteRefused why, CancellationToken stop)
    {
        var isNew = State != LinkState.Refused
            || (Refusal?.Error, Refusal?.IsPcOlder) != (why.Error, why.IsPcOlder);
        Refusal = why;

        if (isNew)
        {
            Show(LinkState.Refused);
        }

        if (why.Error != RemoteError.OtherVersion) return false;

        await Task.Delay(UpdateTime, CancellationToken.None);
        return !stop.IsCancellationRequested;
    }

    private async Task<bool> FindAgain(CancellationToken stop)
    {
        var pc = Store.Settings.Pc!;
        var moved = false;
        using var enough = CancellationTokenSource.CreateLinkedTokenSource(stop);
        enough.CancelAfter(SearchTime);
        await Find((found, address) =>
        {
            if (!pc.Fingerprint.StartsWith(found.Id, StringComparison.OrdinalIgnoreCase) || found.Id.Length < 16)
            {
                return;
            }

            moved = (found.Port, address) != (pc.Port, pc.Address);
            Store.Settings.Pc = pc with { Address = address, Port = found.Port };
            enough.Cancel();
        }, enough.Token);

        return moved;
    }

    /// <summary>Parses an address entered by the user, null if invalid.</summary>
    public static (string Address, int Port)? ReadAddress(string text)
    {
        var parts = text.Trim().Split(':');
        if (parts.Length > 2
            || !IPAddress.TryParse(parts[0], out var ip)
            || parts[0].Count(c => c == '.') != 3
            || !RemoteProtocol.IsLocal(ip))
        {
            return null;
        }

        if (parts.Length == 1) return (ip.ToString(), RemoteProtocol.Port);
        return int.TryParse(parts[1], out var port) && port is > 0 and < 65536 ? (ip.ToString(), port) : null;
    }
}
