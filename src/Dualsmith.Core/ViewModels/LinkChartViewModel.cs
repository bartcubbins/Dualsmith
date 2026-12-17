// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

/// <summary>Connection quality and chart on the tester page.</summary>
public sealed class LinkChartViewModel : ObservableObject
{
    private static readonly int[] PointsMs = [250, 500, 1000, 2000, 5000];
    private static readonly int[] Lengths = [30, 60, 120, 300, LinkHistory.SecondsKept];

    private (long Count, int PointMs, int Seconds) _shown;

    /// <summary>Interval between points. Shorter intervals make the chart move faster.</summary>
    public Setting<int> PointMs { get; }

    /// <summary>Visible time span.</summary>
    public Setting<int> Seconds { get; }

    public LinkCurve Curve { get; private set => SetProperty(ref field, value); }

    public LinkQuality Quality { get; private set => SetProperty(ref field, value); }

    /// <summary>Quality as text, empty when connected by cable.</summary>
    public string QualityText { get; private set => SetProperty(ref field, value); } = "";

    /// <param name="changed">Called when a setting has to be saved.</param>
    public LinkChartViewModel(LinkChartSettings settings, Action? changed = null)
    {
        // The settings file may contain any number.
        PointMs = new(
            () => PointsMs.Contains(settings.PointMs) ? settings.PointMs : LinkChartSettings.UsualPointMs,
            v => settings.PointMs = v,
            changed);
        Seconds = new(
            () => Lengths.Contains(settings.Seconds) ? settings.Seconds : LinkChartSettings.UsualSeconds,
            v => settings.Seconds = v,
            changed);
        Curve = new([], PointMs.Value, Seconds.Value);
    }

    public static (int, string)[] PointChoices =>
        [.. PointsMs.Select(ms => (ms, Loc.F("tester.PointEvery", ms / 1000.0)))];

    public static (int, string)[] LengthChoices =>
        [.. Lengths.Select(s => (s, s < 60 ? Loc.F("tester.Seconds", s) : Loc.F("health.Minutes", s / 60)))];

    /// <summary>Called every frame. Only redraws when there is a new point.</summary>
    public void Update(LinkHistory history, LinkQuality quality)
    {
        Quality = quality;
        var word = quality switch
        {
            LinkQuality.Strong => "tester.LinkIsStrong",
            LinkQuality.Good => "tester.LinkIsGood",
            LinkQuality.Fair => "tester.LinkIsFair",
            LinkQuality.Weak => "tester.LinkIsWeak",
            _ => ""
        };
        QualityText = word == "" ? "" : Loc.F("tester.QualityOfTheLink", Loc.T(word));

        var (pointMs, seconds) = (PointMs.Value, Seconds.Value);
        var now = (history.GetCount(pointMs), pointMs, seconds);
        if (now == _shown) return;

        _shown = now;
        Curve = new(history.Read(pointMs, seconds), pointMs, seconds);
    }
}
