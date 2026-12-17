// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Emulation;

/// <summary>
/// Hides the real controller from games during emulation. Covers all of its connections, including ones added later,
/// because a controller can be connected by cable and Bluetooth at once.
/// </summary>
/// <param name="connections">Returns the <see cref="IPadHiding"/> ids of all current connections.</param>
public sealed class PadCloak(DeviceProfile profile, Func<IReadOnlyList<string>> connections, IPadHiding hiding)
{
    private readonly Lock _lock = new();
    private readonly HashSet<string> _hidden = new(StringComparer.OrdinalIgnoreCase);
    private bool _emulates;

    /// <summary>Hides the controller when emulation starts.</summary>
    /// <returns>False if a connection could not be hidden.</returns>
    public bool HideAll(out string error)
    {
        lock (_lock)
        {
            _emulates = true;
            return Refresh(out error);
        }
    }

    /// <summary>Call when emulation stops.</summary>
    public void End()
    {
        lock (_lock)
        {
            _emulates = false;
            Refresh(out _);
        }
    }

    /// <summary>Call when the setting has changed.</summary>
    public bool Refresh(out string error)
    {
        lock (_lock)
        {
            error = "";
            var wanted = _emulates && profile.Emulation.HideRealController ? connections() : [];

            // Include disconnected devices, because the next connection may get the same id.
            foreach (var id in _hidden.Except(wanted, _hidden.Comparer).ToArray())
            {
                hiding.Unhide(id);
                _hidden.Remove(id);
            }

            foreach (var id in wanted)
            {
                // Even on failure, since parts of it may be hidden.
                _hidden.Add(id);
                if (!hiding.Hide(id, out var problem) && error == "")
                {
                    error = problem;
                }
            }

            return error == "";
        }
    }

    public void FollowConnections()
    {
        lock (_lock)
        {
            if (_emulates)
            {
                Refresh(out _);
            }
            else if (profile.Emulation.HideRealController)
            {
                // The controller stays hidden if the app was killed during emulation, and games would not see it.
                Reveal();
            }
        }
    }

    /// <summary>Unhides everything, including devices left hidden by a previous run.</summary>
    public void Reveal()
    {
        lock (_lock)
        {
            foreach (var id in _hidden.Union(connections(), _hidden.Comparer))
            {
                hiding.Unhide(id);
            }

            _hidden.Clear();
        }
    }
}
