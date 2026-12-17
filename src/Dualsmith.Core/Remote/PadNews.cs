// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Remote;

/// <summary>
/// Notifications of the phone app while it is in the background. Uses the same rules as <see cref="Notices"/>.
/// </summary>
public sealed class PadNews
{
    // Longer than any delay in Notices.
    private const double LongAgo = 10;

    private readonly Notices _notices = new();
    private bool _begun;

    /// <param name="time">Current time in seconds.</param>
    public List<Notice> GetNotices(double time, IEnumerable<RemotePad> pads)
    {
        PadNow[] now = [.. pads.Select(GetPadState)];
        if (_begun) return _notices.Step(time, now);

        // The user has just seen the state when leaving the app, so mark it as already reported: first the controllers,
        // then their batteries.
        _begun = true;
        _notices.Step(time - 2 * LongAgo, now);
        _notices.Step(time - LongAgo, now);
        _notices.Step(time, now);

        return [];
    }

    private static PadNow GetPadState(RemotePad pad) => new(
        pad.Id,
        pad.Name,
        pad.IsBluetooth,
        IsKnown: pad.Battery != null,
        pad.Battery?.Percent ?? 0,
        pad.Battery?.Charging ?? ChargingState.Discharging,
        pad.Battery?.LowAt ?? 0,
        Sees: "",
        Emulates: false,
        Error: "");
}
