// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Emulation;

/// <summary>Vibration and light sent by the game.</summary>
/// <param name="DualSense">Supports all DualSense features instead of only rumble.</param>
/// <param name="LeftTrigger">Motor in the left trigger, only in the controllers since the Xbox One.</param>
/// <param name="RightTrigger">The same in the right trigger.</param>
public sealed record PadFeedback(byte LargeMotor, byte SmallMotor, (byte R, byte G, byte B)? Lightbar, int? PlayerIndex,
    GameOutput? DualSense = null, byte LeftTrigger = 0, byte RightTrigger = 0);

/// <summary>A connected virtual controller. Disposing disconnects it.</summary>
public interface IVirtualPad : IDisposable
{
    event Action<PadFeedback>? Feedback;

    /// <summary>
    /// The system has read a report. The argument is the timestamp of the original report, see
    /// <see cref="InputState.ReceivedTicks"/>. Raised on any thread.
    /// </summary>
    event Action<long>? Taken;

    void Submit(VirtualState mapped, InputState source, ImuCalibration? imu);

    /// <summary>Audio played on the virtual controller, null if it has no audio device.</summary>
    ISoundCard? SoundCard => null;
}

/// <summary>Creates virtual controllers. Implemented per platform.</summary>
public interface IVirtualPadBackend : IDisposable
{
    bool IsAvailable(out string error);

    /// <param name="device">The physical controller, whose properties are copied.</param>
    IVirtualPad Create(EmulationTarget target, DualSenseDevice? device = null);
}
