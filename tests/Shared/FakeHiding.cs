// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;

namespace Dualsmith.Tests;

/// <summary>Driver that only keeps the list of hidden controllers.</summary>
internal sealed class FakeHiding : IPadHiding
{
    public SortedSet<string> Hidden { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string Refused { get; set; } = "";

    public bool IsAvailable(out string error)
    {
        error = "";
        return true;
    }

    public bool Hide(string instanceId, out string error)
    {
        error = instanceId == Refused ? "refused" : "";
        return error == "" && (Hidden.Add(instanceId) || Hidden.Contains(instanceId));
    }

    public bool Unhide(string instanceId)
    {
        Hidden.Remove(instanceId);
        // Also if it was not hidden, like HidHide.
        return true;
    }
}
