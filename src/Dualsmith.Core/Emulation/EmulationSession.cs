// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Emulation;

/// <summary>Connects a DualSense to a virtual controller, including vibration and light.</summary>
public sealed class EmulationSession : IOutputLayer, IDisposable
{
    private readonly DualSenseDevice _device;
    private readonly DeviceProfile _profile;
    private readonly IVirtualPad _pad;
    private readonly InputMapper _mapper = new();
    private readonly DelayMeter _delay = new();
    private readonly object _lock = new();
    private volatile PadFeedback? _feedback;
    private bool _disposed;

    public int Priority => 10;
    public EmulationTarget Target { get; }

    public ISoundCard? SoundCard => _pad.SoundCard;

    /// <summary>Time the input spends in the app, null during the first second.</summary>
    public DelayStats? Delay => _delay.Last;

    /// <summary>The game sets the lightbar colour and the settings allow it.</summary>
    public bool SetsLight => _profile.Emulation.UseGameLightbar && GetLight(_feedback) != null;

    /// <summary>The virtual controller stopped accepting data. Raised on the input thread.</summary>
    public event Action<EmulationSession, string>? Failed;

    public EmulationSession(DualSenseDevice device, DeviceProfile profile, IVirtualPadBackend backend)
    {
        _device = device;
        _profile = profile;
        Target = profile.Emulation.Target;
        _pad = backend.Create(Target, device);
        _pad.Feedback += OnFeedback;
        _pad.Taken += received => _delay.Add(received, Stopwatch.GetTimestamp());
        _device.AddLayer(this);
    }

    private void OnFeedback(PadFeedback f)
    {
        _feedback = f;
        _device.RequestOutput();
    }

    /// <summary>
    /// Processes a report of the real controller after shortcuts were removed. Called on the input thread.
    /// </summary>
    public void Feed(DualSenseDevice d, InputState s)
    {
        string? error = null;
        lock (_lock)
        {
            if (_disposed) return;

            try
            {
                _pad.Submit(_mapper.Map(s, _profile, d.Imu), s, d.Imu);
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        }

        if (error != null)
        {
            Failed?.Invoke(this, error);
        }
    }

    public void Apply(DualSenseDevice device, OutputState o, double timeSeconds)
    {
        var e = _profile.Emulation;
        o.LeftTrigger = e.LeftTriggerEffect;
        o.RightTrigger = e.RightTriggerEffect;

        if (_feedback is not { } f) return;

        if (e.RumbleEnabled)
        {
            var large = (byte)Math.Clamp(f.LargeMotor * e.RumbleStrength, 0, 255);
            var small = (byte)Math.Clamp(f.SmallMotor * e.RumbleStrength, 0, 255);
            (o.RumbleLeft, o.RumbleRight) = e.SwapRumbleMotors ? (small, large) : (large, small);
        }

        if (f.DualSense is { } game)
        {
            game.Apply(o, e);
            return;
        }

        if (e.AnsweringTriggers is TriggerSides.Left or TriggerSides.Both)
        {
            o.LeftTrigger = AddFeedback(o.LeftTrigger, e.TriggersAnswerWith, o.RumbleLeft, o.RumbleRight);
        }

        if (e.AnsweringTriggers is TriggerSides.Right or TriggerSides.Both)
        {
            o.RightTrigger = AddFeedback(o.RightTrigger, e.TriggersAnswerWith, o.RumbleLeft, o.RumbleRight);
        }

        // The motor of a trigger overrides the answer to the other motors.
        if (e.RumbleEnabled && e.TriggerMotors)
        {
            o.LeftTrigger = AddMotor(o.LeftTrigger, f.LeftTrigger);
            o.RightTrigger = AddMotor(o.RightTrigger, f.RightTrigger);
        }

        TriggerEffect AddMotor(TriggerEffect usual, byte motor) => AddFeedback(
            usual, e.TriggersAnswerWith, 0, (byte)Math.Clamp(motor * e.RumbleStrength, 0, 255));

        if (e.UseGameLightbar && GetLight(f) is { } light)
        {
            (o.LightR, o.LightG, o.LightB) = light;
        }

        ShowPlayer(o, f.PlayerIndex);
    }

    /// <summary>Trigger effect while the motors run. Between pulses the regular effect is active.</summary>
    public static TriggerEffect AddFeedback(TriggerEffect usual, TriggerAnswer answer, byte strong, byte weak)
    {
        const int min = 16, strongHz = 25, weakHz = 45;
        var motor = Math.Max(strong, weak);
        if (motor < min) return usual;

        // Covers the whole travel, so that it resists at any position. A strength below 3 is barely noticeable.
        if (answer == TriggerAnswer.Resistance)
        {
            return new TriggerEffect { Type = TriggerEffectType.Feedback, Start = 0, Strength = 3 + motor / 51 };
        }

        return new TriggerEffect
        {
            Type = TriggerEffectType.Vibration,
            Start = 1,
            Amplitude = 1 + motor / 32,
            Frequency = strong >= weak ? strongHz : weakHz
        };
    }

    // Black only counts if the game supports the DualSense. Other games send it before they set a colour.
    private static (byte R, byte G, byte B)? GetLight(PadFeedback? f) =>
        f is { DualSense: { } game } ? game.Light
        : f?.Lightbar is { } c && (c.R | c.G | c.B) != 0 ? c
        : null;

    /// <summary>The player number of the game replaces the configured number, but not a lighting effect.</summary>
    public static void ShowPlayer(OutputState o, int? index)
    {
        if (o.HasPlayerNumber && index is >= 0 and < 4)
        {
            o.PlayerLeds = OutputReportBuilder.PlayerPattern(index.Value + 1);
        }
    }

    public void Dispose()
    {
        _device.RemoveLayer(this);
        lock (_lock)
        {
            if (_disposed) return;

            _disposed = true;
            _mapper.ReleaseMouse();
            try { _pad.Dispose(); } catch { /* already unplugged */ }
        }
    }
}
