// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Remote;

/// <summary>The remote server, or a proxy for it in the window process.</summary>
public interface IRemoteServer : IDisposable
{
    RemoteServerState State { get; }
    string Error { get; }
    int ActualPort { get; }

    /// <summary>Pairing code, null if pairing is not active.</summary>
    string? ShownCode { get; }

    (string Id, string Name)[] Connected { get; }

    /// <summary>Raised on a background thread when the settings page has to refresh.</summary>
    event Action? Changed;

    /// <summary>A phone changed the settings of this controller. Raised on a background thread.</summary>
    event Action<IRemotePad>? Edited;

    bool IsConnected(string phoneId);
    void Start();
    void Stop();
    void StartPairing();
    void StopPairing();
    void RemovePhone(string phoneId);
}
