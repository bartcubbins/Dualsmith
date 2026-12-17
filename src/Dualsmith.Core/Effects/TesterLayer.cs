// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Effects;

/// <summary>Overrides from the tester page. Null keeps the value of the lower layers.</summary>
public sealed class TesterLayer : IOutputLayer
{
    public int Priority => 20;

    public byte? RumbleLeft { get; set; }
    public byte? RumbleRight { get; set; }
    public TriggerEffect? LeftTrigger { get; set; }
    public TriggerEffect? RightTrigger { get; set; }
    public MuteLed? MuteLed { get; set; }

    public void Reset()
    {
        RumbleLeft = RumbleRight = null;
        LeftTrigger = RightTrigger = null;
        MuteLed = null;
    }

    public void Apply(DualSenseDevice device, OutputState o, double timeSeconds)
    {
        o.RumbleLeft = RumbleLeft ?? o.RumbleLeft;
        o.RumbleRight = RumbleRight ?? o.RumbleRight;
        o.LeftTrigger = LeftTrigger ?? o.LeftTrigger;
        o.RightTrigger = RightTrigger ?? o.RightTrigger;
        o.MuteLed = MuteLed ?? o.MuteLed;
    }
}
