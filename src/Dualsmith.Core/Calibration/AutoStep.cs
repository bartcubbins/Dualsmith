// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Calibration;

/// <summary>
/// Advances a calibration automatically after a short delay, so that the user can see the result and read the next
/// step.
/// </summary>
public sealed class AutoStep
{
    /// <summary>How long a step must stay complete before moving on, and the minimum time a step is shown.</summary>
    public const double SettleSeconds = 0.6, MinSeconds = 1.5;

    private double? _shownAt, _readyAt;

    /// <summary>Call when a new step is shown.</summary>
    public void Reset() => _shownAt = _readyAt = null;

    /// <param name="ready">The step is complete and all controls are released.</param>
    /// <returns>True once, when the next step should start.</returns>
    public bool Step(double time, bool ready)
    {
        var shown = _shownAt ??= time;
        if (!ready)
        {
            _readyAt = null;
            return false;
        }

        if (time - (_readyAt ??= time) < SettleSeconds || time - shown < MinSeconds) return false;

        Reset();
        return true;
    }
}
