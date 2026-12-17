// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;

namespace Dualsmith.ViewModels;

public enum TriggerStage { Idle, Released, Pressed, Result }

/// <summary>Measures the start and end of the travel of both triggers.</summary>
/// <param name="apply">Receives the raw range of L2 and R2, 0-255. Nothing is changed before that.</param>
public sealed class TriggerCalibrationViewModel(Action<(double From, double To), (double From, double To)> apply)
{
    /// <summary>Minimum number of reports for a reliable resting position.</summary>
    public const int EnoughSamples = 250;

    // The noise of a released trigger, and the value from which it counts as pressed.
    private const int NoiseLimit = 6, Held = 120;
    // The minimum travel of a valid press.
    private const int MinTravel = 60;

    private struct One
    {
        public byte First, Rest, Deepest, Now;
        public readonly double Travel => Deepest - Rest;
        /// <summary>The trigger was pressed and released.</summary>
        public readonly bool IsDone => Travel >= MinTravel && Now < Rest + 0.3 * Travel;
    }

    private readonly Lock _feeding = new();
    private One _left, _right;
    private int _samples;

    public TriggerStage Stage { get; private set; }

    public bool CanGoOn => Stage switch
    {
        TriggerStage.Released => _samples >= EnoughSamples,
        TriggerStage.Pressed => _left.IsDone && _right.IsDone,
        _ => true,
    };

    /// <summary>Measured and released, so the next step can start automatically.</summary>
    public bool AdvancesAutomatically => Stage is TriggerStage.Released or TriggerStage.Pressed && CanGoOn;

    public bool IsDone(bool right) => GetTrigger(right).IsDone;

    /// <summary>Current and maximum raw travel, 0..1.</summary>
    public (double Now, double Deepest) Depth(bool right) =>
        (GetTrigger(right).Now / 255.0, GetTrigger(right).Deepest / 255.0);

    private One GetTrigger(bool right)
    {
        using var hold = _feeding.EnterScope();
        return right ? _right : _left;
    }

    public void Start()
    {
        using var hold = _feeding.EnterScope();
        _samples = 0;
        _left = default;
        _right = default;
        Stage = TriggerStage.Released;
    }

    public void Cancel() => Stage = TriggerStage.Idle;

    public void Continue()
    {
        One left, right;
        using (_feeding.EnterScope())
        {
            if (!CanGoOn) return;

            if (Stage == TriggerStage.Released)
            {
                Stage = TriggerStage.Pressed;
            }
            else if (Stage == TriggerStage.Pressed)
            {
                Stage = TriggerStage.Result;
            }
            else
            {
                return;
            }

            left = _left;
            right = _right;
        }

        if (Stage == TriggerStage.Result)
        {
            apply((left.Rest, left.Deepest), (right.Rest, right.Deepest));
        }
    }

    /// <summary>Called on the input thread for every report.</summary>
    public void Feed(InputState s)
    {
        using var hold = _feeding.EnterScope();
        _left.Now = s.L2;
        _right.Now = s.R2;

        if (Stage == TriggerStage.Released)
        {
            if (_samples == 0 || Moves(_left) || Moves(_right))
            {
                _left.First = s.L2;
                _left.Rest = s.L2;
                _right.First = s.R2;
                _right.Rest = s.R2;
                _samples = 0;
            }

            _samples++;
            _left.Rest = Math.Max(_left.Rest, s.L2);
            _right.Rest = Math.Max(_right.Rest, s.R2);
            _left.Deepest = _left.Rest;
            _right.Deepest = _right.Rest;
        }
        else if (Stage == TriggerStage.Pressed)
        {
            _left.Deepest = Math.Max(_left.Deepest, s.L2);
            _right.Deepest = Math.Max(_right.Deepest, s.R2);
        }
    }

    private static bool Moves(One t) => t.Now > Held || Math.Abs(t.Now - t.First) > NoiseLimit;
}
