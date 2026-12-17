// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Pad3D;

/// <summary>Easter eggs of the home page, also available on the website.</summary>
public enum Secret
{
    None,

    /// <summary>The Konami code: the controller is forged.</summary>
    Forge,

    /// <summary>Down, up, cross, left (DUAL), or typing that word: two controllers become one.</summary>
    Dual,

    /// <summary>Mashing one button: the controller falls apart.</summary>
    Apart,

    /// <summary>Spinning a stick or shaking the model makes it dizzy.</summary>
    Dizzy
}

/// <summary>Detects and plays the easter eggs. All times are in seconds on the same clock.</summary>
/// <param name="mayBegin">Whether an animation would be visible at the moment.</param>
public sealed class PadSecrets(Func<bool>? mayBegin = null)
{
    private static readonly Buttons[] Code =
    [
        Buttons.DPadUp, Buttons.DPadUp, Buttons.DPadDown, Buttons.DPadDown, Buttons.DPadLeft, Buttons.DPadRight,
        Buttons.DPadLeft, Buttons.DPadRight, Buttons.Circle, Buttons.Cross
    ];

    private const string DualWord = "dual";

    private static readonly Buttons[] DualCode =
        [Buttons.DPadDown, Buttons.DPadUp, Buttons.Cross, Buttons.DPadLeft];

    private static readonly Buttons[] All = [.. Enum.GetValues<Buttons>().Where(b => b != Buttons.None)];

    // Presses of the same button.
    private const int Hits = 10;
    // Total time in seconds.
    private const double HitsTime = 2.5;
    // Maximum pause between the buttons of the code.
    private const double Patience = 3;

    private const float
        StickIsOut = 0.6f,
        Rounds = 6,    // rotations of a stick in one direction
        Shaken = 1600, // total mouse movement in pixels, independent of the window size
        Calm = 300;    // decay in pixels per second

    private readonly List<(Buttons Button, double At)> _last = [];
    private readonly Stick _left = new(), _right = new();
    // Ignores buttons that are already held.
    private Buttons _before = (Buttons)uint.MaxValue;
    // The last letters.
    private string _typed = "";
    private float _shaken;
    private double _began;

    public Secret Now { get; private set; }

    /// <summary>Caption or its text key. Empty if no easter egg is playing.</summary>
    public string Text { get; private set; } = "";

    public event Action? TextChanged;

    /// <summary>Duration in seconds.</summary>
    public static double GetLength(Secret secret) => secret switch
    {
        Secret.Forge => 10.4,
        Secret.Dual => 9.4,
        _ => 7
    };

    private static string GetText(Secret secret, float t) => secret switch
    {
        Secret.Forge => "home.Forged",
        Secret.Dual => t < SecretPlays.Collision ? "Dual..."
            : t < 5 ? "...smith"
            : "home.InThereAllAlong",
        Secret.Apart => "home.Easy",
        Secret.Dizzy => "home.Spinning",
        _ => ""
    };

    /// <summary>
    /// Blocks the normal button functions while an easter egg is playing or the code is almost complete.
    /// </summary>
    public bool NeedsButtons(double now) =>
        Now != Secret.None || (_last.Count > 0 && now - _last[^1].At < Patience && (EndsWith(Code[..8]) || EndsWith(Code[..9])));

    private bool EndsWith(Buttons[] code) => _last.TakeLast(code.Length).Select(l => l.Button).SequenceEqual(code);

    /// <summary>A button was pressed on the controller or in the app.</summary>
    public void OnButtons(Buttons button, double now)
    {
        _last.Add((button, now));
        if (_last.Count > Math.Max(Code.Length, Hits))
        {
            _last.RemoveAt(0);
        }

        if (EndsWith(Code))
        {
            StartTrick(Secret.Forge, now);
        }
        else if (EndsWith(DualCode))
        {
            StartTrick(Secret.Dual, now);
        }
        else if (_last.Count >= Hits
            && _last.TakeLast(Hits).All(l => l.Button == button)
            && now - _last[^Hits].At < HitsTime)
        {
            StartTrick(Secret.Apart, now);
        }
    }

    /// <summary>A letter was typed on the keyboard.</summary>
    public void OnLetter(char letter, double now)
    {
        letter = char.ToLowerInvariant(letter);
        _typed = DualWord.StartsWith(_typed + letter, StringComparison.Ordinal) ? _typed + letter
            : letter == DualWord[0] ? DualWord[..1]
            : "";
        if (_typed != DualWord) return;

        _typed = "";
        StartTrick(Secret.Dual, now);
    }

    /// <summary>Processes the controller state every frame.</summary>
    /// <param name="passed">Seconds since the last frame.</param>
    public void Follow(InputState s, float passed, double now)
    {
        var fresh = s.Buttons & ~_before;
        _before = s.Buttons;

        foreach (var button in All)
        {
            if ((fresh & button) != 0)
            {
                OnButtons(button, now);
            }
        }

        _shaken = Math.Max(0, _shaken - Calm * passed);
        // Both must be updated, so do not short-circuit.
        var isLeft = _left.HasGoneRound(s.LeftX, s.LeftY);
        var isRight = _right.HasGoneRound(s.RightX, s.RightY);
        if (isLeft || isRight)
        {
            StartTrick(Secret.Dizzy, now);
        }
    }

    /// <summary>The model is being dragged by hand.</summary>
    /// <param name="by">Mouse movement in pixels.</param>
    public void Shake(float by, double now)
    {
        _shaken += MathF.Abs(by);
        if (_shaken < Shaken) return;

        _shaken = 0;
        StartTrick(Secret.Dizzy, now);
    }

    private sealed class Stick
    {
        // In radians, negative = counterclockwise.
        private float _way;
        private float? _angle;

        public bool HasGoneRound(byte rawX, byte rawY)
        {
            var at = new Vector2(rawX - 127.5f, rawY - 127.5f) / 127.5f;
            if (at.Length() < StickIsOut)
            {
                (_way, _angle) = (0, null);
                return false;
            }

            var angle = MathF.Atan2(at.Y, at.X);
            // Wraps around.
            var step = MathF.IEEERemainder(angle - (_angle ?? angle), MathF.Tau);
            _angle = angle;
            _way = step * _way < 0 ? step : _way + step;
            if (MathF.Abs(_way) < Rounds * MathF.Tau) return false;

            _way = 0;
            return true;
        }
    }

    private void StartTrick(Secret secret, double now)
    {
        _last.Clear();
        if (Now != Secret.None || mayBegin?.Invoke() == false) return;

        (Now, _began) = (secret, now);
    }

    /// <summary>Applies the running easter egg to the pose, called every frame.</summary>
    /// <returns>Additional rotation, which is not part of the pose.</returns>
    public PadTrick? Play(PadPose pose, double now)
    {
        var t = (float)(now - _began);
        if (Now != Secret.None && t >= GetLength(Now))
        {
            Now = Secret.None;
        }

        var text = GetText(Now, t);
        if (Text != text)
        {
            Text = text;
            TextChanged?.Invoke();
        }

        var trick = Now switch
        {
            Secret.Forge => SecretPlays.Forge(t, pose.Skin, pose.Lightbar),
            Secret.Dual => SecretPlays.Dual(t, pose),
            Secret.Apart => SecretPlays.Apart(t, pose.Hat > 0),
            Secret.Dizzy => SecretPlays.Dizzy(t),
            _ => null
        };

        pose.Apply(trick);
        return trick;
    }
}
