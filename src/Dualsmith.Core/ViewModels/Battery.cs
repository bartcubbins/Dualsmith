// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;

namespace Dualsmith.ViewModels;

/// <summary>Battery icon and charging state, see ChargeSign.</summary>
/// <param name="Charges">The icon leaves space for the animated bolt.</param>
public readonly record struct BatteryLook(string Sign, bool Charges);

/// <summary>Texts and icons for the battery and the connection quality.</summary>
public static class Battery
{
    public static string Text(InputState s) => s.Charging switch
    {
        ChargingState.Charging => Loc.F("app.Charging", s.BatteryPercent),
        ChargingState.Full => Loc.T("app.Charged"),
        ChargingState.Discharging => $"{s.BatteryPercent}%",
        _ => Loc.F("app.ChargingError", s.BatteryPercent),
    };

    /// <summary>For small spaces with a charging icon next to it.</summary>
    public static string ShortText(InputState s) =>
        s.Charging == ChargingState.Charging ? $"{s.BatteryPercent}%" : Text(s);

    /// <summary>The font has one icon per 10%.</summary>
    public static BatteryLook GetLook(InputState s) => s.Charging switch
    {
        ChargingState.Full => new("\uEA93", false),
        ChargingState.Charging => new("\uE870", true),
        _ => new(((char)(0xE850 + Math.Clamp(s.BatteryPercent / 10, 0, 9))).ToString(), false),
    };

    /// <summary>Drawn over the battery icon while charging.</summary>
    public const string Lightning = "\uE871";

    /// <summary>Four signal bars, empty when connected by cable.</summary>
    public static string Bars(LinkQuality link) => link switch
    {
        LinkQuality.Strong => "\uE86F",
        LinkQuality.Good => "\uE86E",
        LinkQuality.Fair => "\uE86D",
        LinkQuality.Weak => "\uE86C",
        _ => "",
    };

    /// <summary>Description of <see cref="LinkQuality"/>.</summary>
    public static string Text(LinkQuality link) => link switch
    {
        LinkQuality.Strong => Loc.T("app.LinkIsStrong"),
        LinkQuality.Good => Loc.T("app.LinkIsGood"),
        LinkQuality.Fair => Loc.T("app.LinkIsFair"),
        LinkQuality.Weak => Loc.T("app.LinkIsWeak"),
        _ => "",
    };
}
