// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

public sealed class TrackpadViewModel : SettingsGroup
{
    public Setting<bool> Enabled { get; }
    public Setting<double> Speed { get; }
    public Setting<bool> Acceleration { get; }
    public Setting<bool> TapToClick { get; }
    public Setting<bool> Scroll { get; }
    public Setting<double> ScrollSpeed { get; }
    public Setting<bool> NaturalScroll { get; }

    /// <summary>Emulation uses the touchpad, so it does not move the pointer.</summary>
    public bool IsTaken { get; private set => SetProperty(ref field, value); }
    public string Fingers { get; private set => SetProperty(ref field, value); } = "";

    public TrackpadViewModel(TrackpadSettings t, Action save) : base(save)
    {
        Enabled = Edit(() => t.Enabled, v => t.Enabled = v);
        Speed = Edit(() => t.Speed, v => t.Speed = v);
        Acceleration = Edit(() => t.Acceleration, v => t.Acceleration = v);
        TapToClick = Edit(() => t.TapToClick, v => t.TapToClick = v);
        Scroll = Edit(() => t.Scroll, v => t.Scroll = v);
        ScrollSpeed = Edit(() => t.ScrollSpeed, v => t.ScrollSpeed = v);
        NaturalScroll = Edit(() => t.NaturalScroll, v => t.NaturalScroll = v);
    }

    public void Update(InputState s, bool taken)
    {
        IsTaken = taken;
        Fingers = $"1: {Position(s.Touch0)}   2: {Position(s.Touch1)}";
    }

    private static string Position(TouchPoint p) => p.Active ? $"{p.X,4} {p.Y,4}" : "   -     ";
}
