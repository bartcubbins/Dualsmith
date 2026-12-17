// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Remote;

namespace Dualsmith.Core.Overlay;

/// <summary>State of the overlay server. On the phone this refers to the server of the PC.</summary>
public interface IOverlayServer
{
    string Address { get; }

    /// <summary>Number of connected pages.</summary>
    int Viewers { get; }

    RemoteServerState State { get; }
    string Error { get; }

    /// <summary>The state, the settings or the number of viewers has changed. Raised on a background thread.</summary>
    event Action? Changed;

    void Start();
    void Stop();

    /// <summary>Call when a phone has changed the settings.</summary>
    void SettingsChanged()
    {
    }
}
