// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Settings;

/// <summary>Settings for using the touchpad as a mouse.</summary>
public sealed class TrackpadSettings
{
    public bool Enabled { get; set; }
    public double Speed { get; set; } = 1.0;
    public bool Acceleration { get; set; } = true;
    public bool TapToClick { get; set; } = true;
    public bool Scroll { get; set; } = true;
    public double ScrollSpeed { get; set; } = 1.0;
    /// <summary>The page follows the fingers.</summary>
    public bool NaturalScroll { get; set; } = true;
}

public enum EmulationTarget { None, Xbox360, DualShock4, DualSense, XboxSeries }

/// <summary>Buttons of the virtual controller with XInput names. The UI shows the DS4 names where needed.</summary>
public enum VirtualButton
{
    None,
    A, B, X, Y,
    LeftShoulder, RightShoulder,
    LeftTriggerFull, RightTriggerFull,
    LeftThumb, RightThumb,
    Back, Start, Guide,
    DPadUp, DPadDown, DPadLeft, DPadRight,
    TouchpadClick, // Back on Xbox 360, Share on Xbox Series
    Keyboard,      // a key or mouse button instead, see ButtonMapping.Key
}

public enum SourceButton
{
    Cross, Circle, Square, Triangle,
    L1, R1, L2Digital, R2Digital, L3, R3,
    Create, Options, PS, TouchpadClick, Mute,
    DPadUp, DPadDown, DPadLeft, DPadRight,
    LeftFn, RightFn, LeftPaddle, RightPaddle,
    TouchpadLeftHalf, TouchpadRightHalf,
}

public enum TriggerOutputMode { Analog, Digital }

public enum TriggerSides { None, Right, Left, Both }

/// <summary>Trigger effect while the motors run.</summary>
public enum TriggerAnswer { Resistance, Vibration }

public enum TouchpadMode { None, Mouse, RightStick }

public enum GyroMode { None, RightStick, LeftStick, Mouse }

public enum GyroActivation { Always, WhileL2, WhileR1, WhileL1, WhileTouching, ToggleL3R3, UnlessTouching }

/// <summary>
/// Which rotation is used for horizontal aiming: yaw, roll (like a steering wheel) or left and right from the player's
/// point of view.
/// </summary>
public enum GyroAxis { Yaw, Roll, Player }

/// <summary>Function of a stick. Everything except the first value controls the PC.</summary>
public enum StickTarget { Game, Wasd, Arrows, Pointer, Scroll }

public sealed class ButtonMapping
{
    public SourceButton Source { get; set; }
    public VirtualButton Target { get; set; }
    public bool Turbo { get; set; }
    /// <summary>Used if the target is the keyboard.</summary>
    public KeyStroke Key { get; set; }
}

public sealed class EmulationSettings
{
    public EmulationTarget Target { get; set; } = EmulationTarget.None;
    public bool HideRealController { get; set; }

    public List<ButtonMapping> Mappings { get; set; } = DefaultMappings();

    public bool SwapSticks { get; set; }
    public bool ApplyStickProcessing { get; set; } = true;
    public TriggerOutputMode TriggerMode { get; set; } = TriggerOutputMode.Analog;
    public double DigitalTriggerThreshold { get; set; } = 0.3;
    public bool ApplyTriggerProcessing { get; set; } = true;

    public bool RumbleEnabled { get; set; } = true;
    public double RumbleStrength { get; set; } = 1.0;
    public bool SwapRumbleMotors { get; set; }
    /// <summary>
    /// Xbox Series: L2 and R2 respond when the game runs the motors in the triggers of the Xbox controller.
    /// </summary>
    public bool TriggerMotors { get; set; } = true;
    /// <summary>
    /// Triggers that respond to the vibration. Xbox and DualShock 4 only, since DualSense games control them directly.
    /// </summary>
    public TriggerSides AnsweringTriggers { get; set; }
    public TriggerAnswer TriggersAnswerWith { get; set; }

    /// <summary>Haptics from the audio of the foreground program. Works without emulation too.</summary>
    public bool HapticsFromSound { get; set; }
    public double HapticsStrength { get; set; } = 1.0;
    /// <summary>0..1, see <see cref="Audio.HapticsFeel"/>.</summary>
    public double HapticsSensitivity { get; set; } = 0.4;

    public bool UseGameLightbar { get; set; } = true;

    public TouchpadMode Touchpad { get; set; } = TouchpadMode.None;
    /// <summary>DualShock 4 and DualSense: passes touches and clicks on to the game.</summary>
    public bool TouchpadToGame { get; set; } = true;
    public double TouchpadSensitivity { get; set; } = 1.0;

    public GyroMode Gyro { get; set; } = GyroMode.None;
    public GyroActivation GyroActivation { get; set; } = GyroActivation.WhileL2;
    public double GyroSensitivityX { get; set; } = 1.0;
    public double GyroSensitivityY { get; set; } = 1.0;
    public bool GyroInvertX { get; set; }
    public bool GyroInvertY { get; set; }
    public double GyroDeadzoneDps { get; set; } = 1.0;
    public GyroAxis GyroAxis { get; set; } = GyroAxis.Yaw;
    /// <summary>0..1, affects slow movements only.</summary>
    public double GyroSmoothing { get; set; } = 0.25;
    /// <summary>Extra rotation for fast movements, 0 = none.</summary>
    public double GyroAcceleration { get; set; }
    /// <summary>Compensates for the dead zone of the game, 0..0.5 of the stick range.</summary>
    public double GyroStickMinimum { get; set; }

    public StickTarget LeftStickAs { get; set; }
    public StickTarget RightStickAs { get; set; }
    public double StickPointerSpeed { get; set; } = 1.0;
    /// <summary>Keeps keyboard and mouse mappings active without emulation.</summary>
    public bool KeysWithoutEmulation { get; set; } = true;

    /// <summary>Turbo for the marked buttons. Null if not chosen: on if any button is marked.</summary>
    public bool? UsesTurbo { get; set; }
    public int TurboRateHz { get; set; } = 12;

    /// <summary>Adaptive trigger effects to keep while emulating (games for Xbox/DS4 can't drive them).</summary>
    public TriggerEffect LeftTriggerEffect { get; set; } = new();
    public TriggerEffect RightTriggerEffect { get; set; } = new();

    public static List<ButtonMapping> DefaultMappings() =>
    [
        new() { Source = SourceButton.Cross, Target = VirtualButton.A },
        new() { Source = SourceButton.Circle, Target = VirtualButton.B },
        new() { Source = SourceButton.Square, Target = VirtualButton.X },
        new() { Source = SourceButton.Triangle, Target = VirtualButton.Y },
        new() { Source = SourceButton.L1, Target = VirtualButton.LeftShoulder },
        new() { Source = SourceButton.R1, Target = VirtualButton.RightShoulder },
        new() { Source = SourceButton.L2Digital, Target = VirtualButton.None },
        new() { Source = SourceButton.R2Digital, Target = VirtualButton.None },
        new() { Source = SourceButton.L3, Target = VirtualButton.LeftThumb },
        new() { Source = SourceButton.R3, Target = VirtualButton.RightThumb },
        new() { Source = SourceButton.Create, Target = VirtualButton.Back },
        new() { Source = SourceButton.Options, Target = VirtualButton.Start },
        new() { Source = SourceButton.PS, Target = VirtualButton.Guide },
        new() { Source = SourceButton.TouchpadClick, Target = VirtualButton.TouchpadClick },
        new() { Source = SourceButton.Mute, Target = VirtualButton.None },
        new() { Source = SourceButton.DPadUp, Target = VirtualButton.DPadUp },
        new() { Source = SourceButton.DPadDown, Target = VirtualButton.DPadDown },
        new() { Source = SourceButton.DPadLeft, Target = VirtualButton.DPadLeft },
        new() { Source = SourceButton.DPadRight, Target = VirtualButton.DPadRight },
        new() { Source = SourceButton.LeftFn, Target = VirtualButton.None },
        new() { Source = SourceButton.RightFn, Target = VirtualButton.None },
        new() { Source = SourceButton.LeftPaddle, Target = VirtualButton.None },
        new() { Source = SourceButton.RightPaddle, Target = VirtualButton.None },
        new() { Source = SourceButton.TouchpadLeftHalf, Target = VirtualButton.None },
        new() { Source = SourceButton.TouchpadRightHalf, Target = VirtualButton.None },
    ];

    [System.Text.Json.Serialization.JsonIgnore]
    public bool TurboIsOn => UsesTurbo ?? Mappings.Any(m => m.Turbo);

    [System.Text.Json.Serialization.JsonIgnore]
    public bool LooksLikeSony => Target is EmulationTarget.DualShock4 or EmulationTarget.DualSense;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool GameHasTouchpad => LooksLikeSony && TouchpadToGame;

    /// <summary>
    /// Emulation uses the touchpad, so it does not move the pointer unless "mouse" is selected there.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool TouchpadIsTaken =>
        Touchpad == TouchpadMode.RightStick || (Touchpad == TouchpadMode.None && GameHasTouchpad);

    /// <summary>Adds missing buttons, as the file may come from another version.</summary>
    public void Normalize()
    {
        foreach (var src in Enum.GetValues<SourceButton>())
        {
            if (!Mappings.Any(m => m.Source == src))
            {
                Mappings.Add(new ButtonMapping
                {
                    Source = src,
                    Target = DefaultMappings().First(m => m.Source == src).Target
                });
            }
        }
    }
}
