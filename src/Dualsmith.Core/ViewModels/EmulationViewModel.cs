// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;

namespace Dualsmith.ViewModels;

/// <summary>A controller type that can be emulated.</summary>
/// <param name="Text">Description.</param>
/// <param name="CableText">Alternative description if the controller is connected by cable.</param>
public sealed record EmulationChoice(
    EmulationTarget Target, string Name, string Text, bool IsExperimental = false, string CableText = "")
{
    public string WithCable => CableText == "" ? Text : CableText;
}

/// <summary>Emulation and input mapping settings.</summary>
public sealed class EmulationViewModel : SettingsGroup
{
    /// <summary>A button and its mapping.</summary>
    /// <param name="Key">Key to send if the target is the keyboard.</param>
    /// <param name="UsesTurbo">Global switch for turbo, independent of the individual buttons.</param>
    public sealed record ButtonRow(
        SourceButton Source,
        string Name,
        Setting<VirtualButton> Target,
        Setting<bool> Turbo,
        Setting<KeyStroke> Key,
        Setting<bool> UsesTurbo)
    {
        private static readonly Dictionary<SourceButton, VirtualButton> Standard =
            EmulationSettings.DefaultMappings().ToDictionary(
                m => m.Source, m => m.Target);

        /// <summary>Differs from the default.</summary>
        public bool IsChanged => Repeats || Standard.GetValueOrDefault(Source) != Target.Value;
        public bool Repeats => Turbo.Value && UsesTurbo.Value;
        public bool IsKey => Target.Value == VirtualButton.Keyboard;
        public string KeyName => KeyNames.GetName(Key.Value);
    }

    /// <summary>All types. Use <see cref="Available"/> to let the user choose.</summary>
    public static readonly EmulationChoice[] Choices =
    [
        new(EmulationTarget.None, "emulation.Off", "emulation.GamesSeeTheRegularDualSense"),
        new(
            EmulationTarget.DualSense,
            "DualSense (USB)",
            "emulation.LikeWithACable",
            true,
            "emulation.AlreadyOnACable"),
        new(EmulationTarget.DualShock4, "DualShock 4", "emulation.WithGyroscopeTouchpadAndLightbar"),
        new(EmulationTarget.XboxSeries, "Xbox Series", "emulation.WithTriggerMotorsAndShare", true),
        new(EmulationTarget.Xbox360, "Xbox 360", "emulation.UnderstoodByAlmostEveryGame"),
    ];

    /// <summary>The types that this computer can emulate.</summary>
    public static IEnumerable<EmulationChoice> Available =>
        Choices.Where(c => AppPlatform.Current.Supports(c.Target));

    public static readonly (TriggerOutputMode, string)[] TriggerModes =
    [
        (TriggerOutputMode.Analog, "emulation.Analog"), (TriggerOutputMode.Digital, "emulation.OnOff")
    ];

    /// <summary>The right trigger comes first, since most games shoot with it.</summary>
    public static readonly (TriggerSides, string)[] SidesOfTriggers =
    [
        (TriggerSides.None, "emulation.Off"), (TriggerSides.Right, "R2"), (TriggerSides.Left, "L2"),
        (TriggerSides.Both, "L2 + R2")
    ];

    public static readonly (TriggerAnswer, string)[] TriggerAnswers =
    [
        (TriggerAnswer.Resistance, "triggers.Resistance"), (TriggerAnswer.Vibration, "common.Vibration")
    ];

    public static readonly (GyroMode Value, string Text)[] GyroModes =
        [
            (GyroMode.None, "emulation.Nothing"), (GyroMode.RightStick, "emulation.RightStick"),
            (GyroMode.LeftStick, "emulation.LeftStick"), (GyroMode.Mouse, "emulation.Mouse")
        ];

    public static readonly (GyroActivation, string)[] GyroActivations =
    [
        (GyroActivation.WhileL2, "emulation.WhileL2IsHeld"), (GyroActivation.WhileL1, "emulation.WhileL1IsHeld"),
        (GyroActivation.WhileR1, "emulation.WhileR1IsHeld"),
        (GyroActivation.WhileTouching, "emulation.WhileTouchingTheTouchpad"),
        (GyroActivation.UnlessTouching, "emulation.UnlessTouching"),
        (GyroActivation.ToggleL3R3, "emulation.ToggleWithL3R3"), (GyroActivation.Always, "emulation.Always"),
    ];

    public static readonly (GyroAxis, string)[] GyroAxes =
        [
            (GyroAxis.Player, "emulation.GyroPlayer"), (GyroAxis.Yaw, "emulation.GyroYaw"),
            (GyroAxis.Roll, "emulation.GyroRoll")
        ];

    public static readonly (StickTarget Value, string Text)[] StickTargets =
    [
        (StickTarget.Game, "emulation.StickForTheGame"), (StickTarget.Wasd, "WASD"),
        (StickTarget.Arrows, "emulation.ArrowKeys"),
        (StickTarget.Pointer, "emulation.StickPointer"), (StickTarget.Scroll, "emulation.Wheel"),
    ];

    /// <summary>The last entry stands for custom effects and cannot be selected.</summary>
    public static readonly (int, string)[] TriggerSets =
    [
        .. TriggerSet.All.Select((s, i) => (i, s.Name)), (-1, "triggers.SetOwn")
    ];

    public static readonly (TouchpadMode Value, string Text)[] TouchpadModes =
        [
            (TouchpadMode.None, "emulation.Nothing"),
            (TouchpadMode.Mouse, "emulation.Mouse"),
            (TouchpadMode.RightStick, "emulation.RightStick")
        ];

    private static readonly Dictionary<SourceButton, string> SourceNames = new()
    {
        [SourceButton.Cross] = "✕",
        [SourceButton.Circle] = "○",
        [SourceButton.Square] = ButtonSigns.Square,
        [SourceButton.Triangle] = "△",
        [SourceButton.L2Digital] = "emulation.L2AsAButton",
        [SourceButton.R2Digital] = "emulation.R2AsAButton",
        [SourceButton.TouchpadClick] = "common.TouchpadPress",
        [SourceButton.TouchpadLeftHalf] = "emulation.TouchpadLeftHalf",
        [SourceButton.TouchpadRightHalf] = "emulation.TouchpadRightHalf",
        [SourceButton.DPadUp] = "D-pad ↑",
        [SourceButton.DPadDown] = "D-pad ↓",
        [SourceButton.DPadLeft] = "D-pad ←",
        [SourceButton.DPadRight] = "D-pad →",
    };

    public static string GetName(SourceButton b) => SourceNames.GetValueOrDefault(b, b.ToString());

    private readonly EmulationSettings _e;
    private readonly Func<EmulationTarget, Task> _switchTo;
    private EmulationTarget _wanted;

    public Setting<bool> HideRealController { get; }

    public Setting<bool> StickProcessing { get; }
    public Setting<bool> TriggerProcessing { get; }
    public Setting<bool> SwapSticks { get; }
    public Setting<TriggerOutputMode> TriggerMode { get; }
    public Setting<double> TriggerThreshold { get; }

    public Setting<bool> Rumble { get; }
    public Setting<double> RumbleStrength { get; }
    public Setting<bool> SwapMotors { get; }
    public Setting<bool> TriggerMotors { get; }
    public Setting<TriggerSides> AnsweringTriggers { get; }
    public Setting<TriggerAnswer> TriggersAnswerWith { get; }
    public Setting<bool> HapticsFromSound { get; }
    public Setting<double> HapticsStrength { get; }
    public Setting<double> HapticsSensitivity { get; }
    public Setting<bool> GameLight { get; }

    public Setting<GyroMode> Gyro { get; }
    public Setting<GyroActivation> GyroWhen { get; }
    public Setting<double> GyroSensitivityX { get; }
    public Setting<double> GyroSensitivityY { get; }
    public Setting<double> GyroDeadzone { get; }
    public Setting<bool> GyroInvertX { get; }
    public Setting<bool> GyroInvertY { get; }
    public Setting<GyroAxis> GyroTurn { get; }
    public Setting<double> GyroSmoothing { get; }
    public Setting<double> GyroAcceleration { get; }
    public Setting<double> GyroStickMinimum { get; }

    public Setting<StickTarget> LeftStickAs { get; }
    public Setting<StickTarget> RightStickAs { get; }
    public Setting<double> PointerSpeed { get; }
    public Setting<bool> KeysWithoutEmulation { get; }

    public Setting<bool> TouchpadToGame { get; }
    public Setting<TouchpadMode> Touchpad { get; }
    public Setting<double> TouchpadSensitivity { get; }

    public ButtonRow[] Buttons { get; }
    public Setting<bool> UsesTurbo { get; }
    public Setting<double> TurboRate { get; }
    public RelayCommand RestoreButtons { get; }

    public Setting<int> TriggerSetIndex { get; }
    public TriggerEffectViewModel LeftTrigger { get; }
    public TriggerEffectViewModel RightTrigger { get; }

    // Derived from the settings above.
    public bool LooksLikeSony => _e.LooksLikeSony;
    public bool GameDrivesTriggers => _e.Target == EmulationTarget.DualSense;
    public bool HasTriggerMotors => _e.Target == EmulationTarget.XboxSeries;
    public bool TriggersAnswer => !GameDrivesTriggers
        && (_e.AnsweringTriggers != TriggerSides.None || (HasTriggerMotors && _e.TriggerMotors));
    public bool UsesThreshold => _e.TriggerMode == TriggerOutputMode.Digital;
    public bool UsesGyro => _e.Gyro != GyroMode.None;
    public bool GyroIsStick => _e.Gyro is GyroMode.RightStick or GyroMode.LeftStick;

    public bool StickIsMouse =>
        _e.LeftStickAs is StickTarget.Pointer or StickTarget.Scroll
            || _e.RightStickAs is StickTarget.Pointer or StickTarget.Scroll;

    public bool TouchpadIsStick => _e.Touchpad == TouchpadMode.RightStick;
    public bool TouchpadIsMouse => _e.Touchpad == TouchpadMode.Mouse;

    private EmulationSummary Summary => new(_e);
    public string ButtonsState => Summary.Buttons;
    public string SticksState => Summary.Sticks;
    public string RumbleState => Summary.Rumble;
    public string GyroState => Summary.Gyro;
    public string TouchpadState => Summary.Touchpad;
    public string TriggersState => Summary.Triggers;

    /// <summary>Selected tile. Shows the user's choice while the switch is still in progress.</summary>
    public EmulationTarget Shown => IsSwitching ? _wanted : Running;
    public EmulationTarget Running { get; private set => SetProperty(ref field, value); }
    public bool IsSwitching { get; private set => SetProperty(ref field, value); }

    /// <summary>Error message, empty if there is none.</summary>
    public string Error { get; private set => SetProperty(ref field, value); } = "";

    /// <summary>Error or warning.</summary>
    public string Problem { get; private set => SetProperty(ref field, value); } = "";

    /// <summary>Input latency of the app, empty if unknown.</summary>
    public string Delay { get; private set => SetProperty(ref field, value); } = "";

    /// <param name="edge">The Edge has four additional buttons.</param>
    /// <param name="hidingChanged">Called when the physical controller has to be hidden or shown.</param>
    /// <param name="outputChanged">Called when the trigger effects have to be sent to the controller.</param>
    public EmulationViewModel(
        EmulationSettings e,
        bool edge,
        Func<EmulationTarget, Task> switchTo,
        Action hidingChanged,
        Action outputChanged,
        Action save) : base(save)
    {
        _e = e;
        _switchTo = switchTo;
        HideRealController = Edit(() => e.HideRealController, v => { e.HideRealController = v; hidingChanged(); });

        StickProcessing = Edit(() => e.ApplyStickProcessing, v => e.ApplyStickProcessing = v);
        TriggerProcessing = Edit(() => e.ApplyTriggerProcessing, v => e.ApplyTriggerProcessing = v);
        SwapSticks = Edit(() => e.SwapSticks, v => e.SwapSticks = v);
        TriggerMode = Edit(() => e.TriggerMode, v => e.TriggerMode = v);
        TriggerThreshold = Edit(() => e.DigitalTriggerThreshold, v => e.DigitalTriggerThreshold = v);

        Rumble = Edit(() => e.RumbleEnabled, v => e.RumbleEnabled = v);
        RumbleStrength = Edit(() => e.RumbleStrength, v => e.RumbleStrength = v);
        SwapMotors = Edit(() => e.SwapRumbleMotors, v => e.SwapRumbleMotors = v);
        TriggerMotors = Edit(() => e.TriggerMotors, v => e.TriggerMotors = v);
        AnsweringTriggers = Edit(() => e.AnsweringTriggers, v => e.AnsweringTriggers = v);
        TriggersAnswerWith = Edit(() => e.TriggersAnswerWith, v => e.TriggersAnswerWith = v);
        HapticsFromSound = Edit(() => e.HapticsFromSound, v => e.HapticsFromSound = v);
        HapticsStrength = Edit(() => e.HapticsStrength, v => e.HapticsStrength = v);
        HapticsSensitivity = Edit(() => e.HapticsSensitivity, v => e.HapticsSensitivity = v);
        GameLight = Edit(() => e.UseGameLightbar, v => e.UseGameLightbar = v);

        Gyro = Edit(() => e.Gyro, v => e.Gyro = v);
        GyroWhen = Edit(() => e.GyroActivation, v => e.GyroActivation = v);
        GyroSensitivityX = Edit(() => e.GyroSensitivityX, v => e.GyroSensitivityX = v);
        GyroSensitivityY = Edit(() => e.GyroSensitivityY, v => e.GyroSensitivityY = v);
        GyroDeadzone = Edit(() => e.GyroDeadzoneDps, v => e.GyroDeadzoneDps = v);
        GyroInvertX = Edit(() => e.GyroInvertX, v => e.GyroInvertX = v);
        GyroInvertY = Edit(() => e.GyroInvertY, v => e.GyroInvertY = v);
        GyroTurn = Edit(() => e.GyroAxis, v => e.GyroAxis = v);
        GyroSmoothing = Edit(() => e.GyroSmoothing, v => e.GyroSmoothing = v);
        GyroAcceleration = Edit(() => e.GyroAcceleration, v => e.GyroAcceleration = v);
        GyroStickMinimum = Edit(() => e.GyroStickMinimum, v => e.GyroStickMinimum = v);

        LeftStickAs = Edit(() => e.LeftStickAs, v => e.LeftStickAs = v);
        RightStickAs = Edit(() => e.RightStickAs, v => e.RightStickAs = v);
        PointerSpeed = Edit(() => e.StickPointerSpeed, v => e.StickPointerSpeed = v);
        KeysWithoutEmulation = Edit(() => e.KeysWithoutEmulation, v => e.KeysWithoutEmulation = v);

        TouchpadToGame = Edit(() => e.TouchpadToGame, v => e.TouchpadToGame = v);
        Touchpad = Edit(() => e.Touchpad, v => e.Touchpad = v);
        TouchpadSensitivity = Edit(() => e.TouchpadSensitivity, v => e.TouchpadSensitivity = v);

        UsesTurbo = Edit(() => e.TurboIsOn, v => e.UsesTurbo = v);
        Buttons = [.. e.Mappings.Select(m => m.Source).Order().Where(s => edge || !IsOnlyOnEdge(s)).Select(source =>
        {
            // Look it up every time, because the list may be replaced.
            ButtonMapping Mapping() => _e.Mappings.First(m => m.Source == source);

            return new ButtonRow(source, GetName(source),
                Edit(() => Mapping().Target, v => Mapping().Target = v), Edit(() => Mapping().Turbo, v =>
                {
                    Mapping().Turbo = v;
                    // Otherwise removing the last mark would turn on turbo for everything.
                    e.UsesTurbo ??= true;
                }), Edit(() => Mapping().Key, v => Mapping().Key = v), UsesTurbo);
        })];
        TurboRate = Edit<double>(() => e.TurboRateHz, v => e.TurboRateHz = (int)v);
        RestoreButtons = new RelayCommand(() =>
        {
            _e.Mappings = EmulationSettings.DefaultMappings();
            save();
            Refresh();
        });

        void TriggerChanged()
        {
            Changed();
            // The effects may now match a preset.
            TriggerSetIndex!.Refresh();
            outputChanged();
        }

        LeftTrigger = new TriggerEffectViewModel("L2", e.LeftTriggerEffect, TriggerChanged);
        RightTrigger = new TriggerEffectViewModel("R2", e.RightTriggerEffect, TriggerChanged);
        TriggerSetIndex = Edit(() => TriggerSet.IndexOf(e.LeftTriggerEffect, e.RightTriggerEffect), v =>
        {
            if (v < 0) return;

            e.LeftTriggerEffect.CopyFrom(TriggerSet.All[v].Left);
            e.RightTriggerEffect.CopyFrom(TriggerSet.All[v].Right);
            LeftTrigger.Refresh();
            RightTrigger.Refresh();
            outputChanged();
        });
    }

    public override void Refresh()
    {
        base.Refresh();
        LeftTrigger.Refresh();
        RightTrigger.Refresh();
    }

    private static bool IsOnlyOnEdge(SourceButton b) =>
        b is SourceButton.LeftFn or SourceButton.RightFn or SourceButton.LeftPaddle or SourceButton.RightPaddle;

    /// <summary>Buttons of the emulated controller with their names.</summary>
    public (VirtualButton, string)[] Targets =>
        [.. Enum.GetValues<VirtualButton>().Select(b => (b, TargetName(b, _e.LooksLikeSony, HasTriggerMotors)))];

    /// <summary>Same in rows of four. Long names take two cells.</summary>
    public static readonly (VirtualButton Button, int Places)[] TargetGrid =
    [
        (VirtualButton.A, 1), (VirtualButton.B, 1), (VirtualButton.X, 1), (VirtualButton.Y, 1),
        (VirtualButton.LeftShoulder, 1), (VirtualButton.RightShoulder, 1), (VirtualButton.LeftThumb, 1),
        (VirtualButton.RightThumb, 1),
        (VirtualButton.LeftTriggerFull, 2), (VirtualButton.RightTriggerFull, 2),
        (VirtualButton.DPadUp, 1), (VirtualButton.DPadDown, 1), (VirtualButton.DPadLeft, 1),
        (VirtualButton.DPadRight, 1),
        (VirtualButton.Back, 1), (VirtualButton.Start, 1), (VirtualButton.Guide, 1), (VirtualButton.None, 1),
        (VirtualButton.TouchpadClick, 2), (VirtualButton.Keyboard, 2),
    ];

    private static string TargetName(VirtualButton b, bool sony, bool series) => b switch
    {
        VirtualButton.None => "-",
        VirtualButton.A => sony ? "✕" : "A",
        VirtualButton.B => sony ? "○" : "B",
        VirtualButton.X => sony ? ButtonSigns.Square : "X",
        VirtualButton.Y => sony ? "△" : "Y",
        VirtualButton.LeftShoulder => sony ? "L1" : "LB",
        VirtualButton.RightShoulder => sony ? "R1" : "RB",
        VirtualButton.LeftTriggerFull => sony ? "emulation.L2Fully" : "emulation.LTFully",
        VirtualButton.RightTriggerFull => sony ? "emulation.R2Fully" : "emulation.RTFully",
        VirtualButton.LeftThumb => sony ? "L3" : "LS",
        VirtualButton.RightThumb => sony ? "R3" : "RS",
        VirtualButton.Back => sony ? "Share" : series ? "View" : "Back",
        VirtualButton.Start => sony ? "Options" : series ? "Menu" : "Start",
        VirtualButton.Guide => sony ? "PS" : "Guide",
        VirtualButton.Keyboard => "emulation.KeyOrMouse",
        VirtualButton.TouchpadClick =>
            sony ? "common.TouchpadPress" : series ? "Share" : "emulation.BackInsteadOfTouchpad",
        VirtualButton.DPadUp => "D-pad ↑",
        VirtualButton.DPadDown => "D-pad ↓",
        VirtualButton.DPadLeft => "D-pad ←",
        _ => "D-pad →",
    };

    public async Task Choose(EmulationTarget target)
    {
        if (IsSwitching) return;

        _wanted = target;
        IsSwitching = true;

        try
        {
            await _switchTo(target);
        }
        finally
        {
            IsSwitching = false;
        }

        // The button names and some rows depend on the target.
        Refresh();
    }

    /// <param name="delay">Delay of the running emulation, or null.</param>
    public void Update(EmulationTarget running, string error, DelayStats? delay = null)
    {
        Running = running;
        Error = error;
        Delay = delay == null ? "" : Loc.F("emulation.DelayOf", delay.AverageMs, delay.LongestMs);
        Problem = error == "" && running == EmulationTarget.DualSense && !_e.HideRealController
            ? "emulation.TheRealDualSenseIsVisible"
            : error;
    }
}

/// <summary>Short summaries of the emulation settings.</summary>
public readonly record struct EmulationSummary(EmulationSettings Of)
{
    public string Buttons
    {
        get
        {
            var standard = EmulationSettings.DefaultMappings().ToDictionary(m => m.Source, m => m.Target);
            var turbo = Of.TurboIsOn;
            var changed = Of.Mappings.Count(m => (m.Turbo && turbo)
                || standard.GetValueOrDefault(m.Source) != m.Target);

            return changed == 0 ? "emulation.Standard" : Loc.F("emulation.Changed", changed);
        }
    }

    public string Sticks => Of.LeftStickAs != StickTarget.Game || Of.RightStickAs != StickTarget.Game
        ? $"{GetStickName(Of.LeftStickAs)} / {GetStickName(Of.RightStickAs)}"
        : Of.ApplyStickProcessing ? "emulation.WithCalibrationAndCurves"
            : "emulation.NoProcessing";

    public string Rumble =>
        Of.RumbleEnabled ? Loc.F("emulation.Vibration", $"{Of.RumbleStrength * 100:0}%") : "emulation.VibrationOff";

    public string Gyro => Of.Gyro == GyroMode.None ? "common.Off" : GetName(EmulationViewModel.GyroModes, Of.Gyro);

    public string Touchpad => Of.Touchpad == TouchpadMode.None
        ? Of.GameHasTouchpad ? "emulation.PassedToTheGame" : "common.Off"
        : GetName(EmulationViewModel.TouchpadModes, Of.Touchpad);

    public string Triggers => TriggerSet.IndexOf(Of.LeftTriggerEffect, Of.RightTriggerEffect) switch
    {
        0 => "emulation.TriggersOff",
        > 0 and var i => TriggerSet.All[i].Name,
        _ => "emulation.TriggersOn"
    };

    private static string GetStickName(StickTarget target) => Loc.T(GetName(EmulationViewModel.StickTargets, target));

    private static string GetName<T>((T Value, string Text)[] items, T value) where T : struct, Enum =>
        items.First(i => EqualityComparer<T>.Default.Equals(i.Value, value)).Text;
}
