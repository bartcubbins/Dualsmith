// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Emulation;

/// <summary>
/// Turns emulation on and off. Requests come from several threads (window, phone, shortcuts, games) and are processed
/// one at a time.
/// </summary>
/// <param name="sound">Null if connected by cable.</param>
public sealed class EmulationSwitch(
    DualSenseDevice device, DeviceProfile profile, BluetoothSound? sound, PadCloak cloak, IPlatform platform)
    : IDisposable
{
    private readonly object _lock = new();
    private bool _disposed;

    /// <summary>Null while emulation is off.</summary>
    public EmulationSession? Session { get; private set; }

    /// <summary>Error message, empty if everything works.</summary>
    public string Error { get; private set; } = "";

    /// <summary>
    /// Applies the current profile. If several changes are pending, the last one wins regardless of the thread order.
    /// </summary>
    public void Follow()
    {
        lock (_lock)
        {
            if (profile.Runs == EmulationTarget.None)
            {
                Stop();
            }
            else
            {
                Start();
            }
        }
    }

    /// <summary>Restarts emulation if it is already running.</summary>
    public bool Start()
    {
        lock (_lock)
        {
            Stop();
            // Disconnected in the meantime, so nothing would stop it.
            if (_disposed) return false;

            var target = profile.Emulation.Target;
            var runs = TryStart(target);
            var problem = Error == "" ? "" : $", {Error}";
            Journal.Note($"Emulation {(runs ? "on" : "did not start")}: {target}{problem}");

            return runs;
        }
    }

    private bool TryStart(EmulationTarget target)
    {
        if (target == EmulationTarget.None)
        {
            Error = "emulation.ChooseWhichControllerToEmulate";
            return false;
        }

        if (!platform.CanEmulate(target, out var error))
        {
            Error = error;
            return false;
        }

        try
        {
            var session = new EmulationSession(device, profile, platform.GetBackend(target));
            // Does not block the input.
            session.Failed += (failed, message) => Task.Run(() => EndSession(failed, message));
            Session = session;
            var e = profile.Emulation;
            sound?.SetSource(session.SoundCard, () => e.RumbleEnabled ? e.RumbleStrength : 0);
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            return false;
        }

        // Emulation still works without hiding, so this is only a warning.
        if (!cloak.HideAll(out error))
        {
            Error = error;
        }

        // A game may request the microphone before that.
        device.FollowHiding();
        return true;
    }

    // A session keeps reporting its failure until it is stopped, so late reports may arrive when the next session is
    // already running.
    private void EndSession(EmulationSession failed, string message)
    {
        lock (_lock)
        {
            if (Session != failed) return;

            Stop();
            Error = message;
            Journal.Note($"Emulation failed: {message}");
        }
    }

    public void Stop()
    {
        lock (_lock)
        {
            Error = "";
            if (Session == null) return;

            sound?.SetSource(null, () => 0);
            Session.Dispose();
            Session = null;
            cloak.End();
            Journal.Note("Emulation off");
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            Stop();
        }
    }
}
