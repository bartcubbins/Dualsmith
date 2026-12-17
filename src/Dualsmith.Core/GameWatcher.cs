// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core;

/// <summary>Switches profiles based on the foreground window. Only active if there are any profiles.</summary>
public sealed class GameWatcher(Func<IReadOnlyList<DeviceContext>> contexts) : IDisposable
{
    private const int EveryMs = 1500;

    private readonly object _lock = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    // By controller id, to keep them across reconnects.
    private readonly Dictionary<string, GameSwitch> _switches = [];
    private Timer? _timer;

    public void Start() => _timer = new Timer(_ => Step(), null, EveryMs, EveryMs);

    private GameSwitch GetSwitch(DeviceContext ctx)
    {
        if (!_switches.TryGetValue(ctx.Device.Key, out var s))
        {
            _switches[ctx.Device.Key] = s = new();
        }

        return s;
    }

    private void Step()
    {
        // If a step is delayed by a slow driver, do not queue further ones.
        if (!Monitor.TryEnter(_lock)) return;

        try
        {
            var programs = AppPlatform.Current.Programs;
            foreach (var ctx in contexts())
            {
                var p = ctx.Profile;
                if (p.Games.Count == 0 && p.ActiveGame == "") continue;

                ctx.SetGame(GetSwitch(ctx).Step(
                    _clock.Elapsed.TotalSeconds, programs.GetForeground(p.Games), programs.IsRunning, p.Games));
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Profiles", ex);
        }
        finally
        {
            Monitor.Exit(_lock);
        }
    }

    /// <summary>Activates a profile chosen by the user. Can take a moment if the emulation changes too.</summary>
    public void Choose(DeviceContext ctx, string id)
    {
        lock (_lock)
        {
            GetSwitch(ctx).Choose(id);
            ctx.SetGame(id);
        }
    }

    /// <summary>Switches to the next profile, including the default settings.</summary>
    public void ChooseNext(DeviceContext ctx)
    {
        var p = ctx.Profile;
        if (p.Games.Count == 0) return;

        var at = p.Games.FindIndex(g => g.Id == p.ActiveGame);
        Choose(ctx, at + 1 < p.Games.Count ? p.Games[at + 1].Id : "");
    }

    public void Dispose() => _timer?.Dispose();
}
