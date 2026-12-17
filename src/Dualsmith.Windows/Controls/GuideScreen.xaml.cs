// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Dualsmith.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Dualsmith.Controls;

/// <summary>
/// Plays a guide like a video inside the real UI. Clicking pauses it, the segments of the progress bar jump to a step.
/// </summary>
public sealed partial class GuideScreen : UserControl
{
    private const double Lowest = 220, Highest = 600;
    // In seconds: opening a page takes longer and must not cause a jump.
    private const double LongestFrame = 0.04;

    private readonly GuideTopic _topic;
    private readonly GuidePlayer _player;
    private readonly LevelBar[] _parts;
    private readonly FrameLimit _limit = new();
    private int _shown = -1;
    private bool _playing;
    private long _last;

    public event Action<int>? StepChanged;

    public GuideScreen(GuideTopic topic, double[] lengths)
    {
        _topic = topic;
        _player = new GuidePlayer(lengths);
        InitializeComponent();

        _parts = [.. lengths.Select(_ => new LevelBar { VerticalAlignment = VerticalAlignment.Center })];
        for (var i = 0; i < _parts.Length; i++)
        {
            Line.ColumnDefinitions.Add(new());
            var step = i;
            var part = new Border
            {
                Child = _parts[i],
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                Height = 32
            };
            part.Tapped += (_, _) => GoToStep(step);
            Grid.SetColumn(part, i);
            Line.Children.Add(part);
        }

        Loaded += (_, _) =>
        {
            if (_playing) return;

            _playing = true;
            _last = Stopwatch.GetTimestamp();
        };
        Unloaded += (_, _) => _playing = false;
        Sight.OnEachFrame(this, OnRendering);
        ShowState();
    }

    private void KeepAspectRatio(object sender, SizeChangedEventArgs e) =>
        Place.Height = Math.Clamp(e.NewSize.Width * GuideStage.FullHeight / GuideStage.FullWidth, Lowest, Highest);

    public void GoToStep(int step)
    {
        _player.GoToStep(step);
        // Restart, even if it is the same scene.
        _shown = -1;
        ShowState();
    }

    private void ToggleByTap(object sender, TappedRoutedEventArgs e) => Toggle();

    private void ToggleByClick(object sender, RoutedEventArgs e) => Toggle();

    private void Toggle()
    {
        if (_player.IsOver)
        {
            _shown = -1;
        }

        _player.Toggle();
        ShowState();
    }

    private void ShowState()
    {
        Sign.Glyph = _player.IsPlaying ? "\uE769" : "\uE768";
        AutomationProperties.SetName(Play, Loc.T(_player.IsPlaying ? "guide.Pause" : "guide.Play"));
        Count.Text = Loc.F("guide.StepOf", _player.Index + 1, _player.Count);
    }

    private void OnRendering(object? sender, object e)
    {
        if (App.Window is { IsMinimized: true } || !_limit.IsDue(60)) return;

        var passed = Math.Min(Stopwatch.GetElapsedTime(_last).TotalSeconds, LongestFrame);
        _last = Stopwatch.GetTimestamp();
        var wasPlaying = _player.IsPlaying;

        if (_player.Index != _shown)
        {
            _shown = _player.Index;
            Stage.Show(_topic.Scenes[_shown]);
            StepChanged?.Invoke(_shown);
            ShowState();
        }

        // The clock starts when the page is visible.
        if (!Stage.IsReady) return;

        _player.Advance(passed);
        if (wasPlaying)
        {
            Stage.Play(passed);
        }

        if (wasPlaying != _player.IsPlaying)
        {
            ShowState();
        }

        for (var i = 0; i < _parts.Length; i++)
        {
            _parts[i].Value = _player.Played(i);
        }
    }
}
