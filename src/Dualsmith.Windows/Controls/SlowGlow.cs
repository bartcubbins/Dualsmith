// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Dualsmith.Controls;

/// <summary>
/// Pulsates an element in a few discrete steps. A regular animation makes WinUI and Uno compose the whole window for
/// every frame, even for a 16 pixel icon. The charging icon alone used 10-20% of a CPU core. Ten steps per second look
/// nearly the same, since one cycle takes more than two seconds.
/// </summary>
/// <param name="pale">Minimum opacity.</param>
/// <param name="round">Duration of a cycle.</param>
internal sealed class SlowGlow(UIElement element, float pale, TimeSpan round)
{
    private const int StepsPerSecond = 10;

    private readonly Stopwatch _clock = new();
    private DispatcherQueueTimer? _timer;

    public void Start()
    {
        if (_timer == null)
        {
            _timer = element.DispatcherQueue.CreateTimer();
            _timer.Interval = TimeSpan.FromSeconds(1.0 / StepsPerSecond);
            _timer.Tick += (_, _) => Step();
        }

        _clock.Restart();
        _timer.Start();
    }

    public void Stop()
    {
        _timer?.Stop();
        element.Opacity = 1;
    }

    // Cosine easing, like the pulse animations of Windows.
    private void Step()
    {
        var part = _clock.Elapsed / round;
        element.Opacity = pale + (1 - pale) * (1 + Math.Cos(2 * Math.PI * part)) / 2;
    }
}
