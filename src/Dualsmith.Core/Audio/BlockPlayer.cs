// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;

namespace Dualsmith.Core.Audio;

/// <summary>Input for the next block of <see cref="BlockPlayer"/>.</summary>
/// <param name="Test">Replaces all other audio.</param>
/// <param name="Vibration">Replaces all other haptics.</param>
/// <param name="Card">Audio of the virtual controller.</param>
/// <param name="Strength">Haptics strength, 1 = as sent by the game.</param>
/// <param name="PcSound">Play the audio of the PC.</param>
/// <param name="Source">Output to capture, null for the default one.</param>
/// <param name="Feel">Settings for haptics generated from game audio, null if disabled.</param>
internal readonly record struct SoundOrder(
    ISoundSource? Test,
    IVibrationSource? Vibration,
    ISoundCard? Card,
    double Strength,
    bool PcSound,
    string? Source,
    HapticsFeel? Feel = null);

/// <summary>Mixes one block of audio every 10.7 ms and sends two of them per report. Not thread-safe.</summary>
internal sealed class BlockPlayer(DualSenseDevice device, AudioLayer audio) : IDisposable
{
    private const double
        BlockSeconds = (double)SoundReports.BlockSamples / SoundReports.SampleRate,
        SilenceSeconds = 0.5,   // of silence before sending stops
        RestSeconds = 0.2,      // the same for the motors
        LateSeconds = 0.03,     // how late a block may be, given the small buffer in the controller
        SleptSeconds = 0.1,     // after longer delays, missed blocks are skipped
        OwnHapticsSeconds = 10; // pause after a game has sent its own haptics

    // Maximum 16-bit sample value treated as silence.
    private const int Quiet = 2;

    private readonly IPreciseTimer _timer = AppPlatform.Current.Sound.CreateTimer();
    private readonly SoundEncoder _encoder = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private IPcSound? _pc;
    private string? _pcSource;
    private GameSound? _game;

    private readonly short[] _block = new short[SoundReports.BlockSamples * 2];
    private readonly short[] _pcBlock = new short[SoundReports.BlockSamples * 2];
    private readonly short[] _gameBlock = new short[SoundReports.BlockSamples * 2];
    private readonly short[] _cardBlock = new short[SoundReports.BlockSamples * 2];
    private readonly sbyte[] _motors = new sbyte[SoundReports.VibrationBytes];

    private readonly SoundHaptics _haptics = new();
    private readonly sbyte[] _fromSound = new sbyte[SoundReports.VibrationBytes];

    // First frame of a pair, waiting for the second one.
    private readonly byte[] _heldFrame = new byte[SoundReports.FrameBytes];
    private readonly sbyte[] _heldMotors = new sbyte[SoundReports.VibrationBytes];
    private bool _holds;

    // In seconds.
    private double _next, _loudUntil, _shakesUntil, _gameShakesUntil;
    private bool _wasLate;

    private double Now => _clock.Elapsed.TotalSeconds;

    public bool VibrationIsOver { get; private set; }

    /// <summary>Waits until the next block is due and plays it.</summary>
    /// <returns>True if a delay has just started. A single stall delays several blocks.</returns>
    public bool Play(in SoundOrder order)
    {
        var behind = WaitForNextBlock();
        var isPlayed = ReadSound(order, behind, out var isFromCard);
        var now = Now;

        if (isPlayed && _block.AsSpan().ContainsAnyExceptInRange((short)-Quiet, (short)Quiet))
        {
            _loudUntil = now + SilenceSeconds;
        }

        var sounds = now < _loudUntil;
        audio.Streaming = sounds;

        var vibrates = ReadMotors(order, isFromCard, now);
        VibrationIsOver = order.Vibration != null && !vibrates;

        // Encode silence too, because the encoder keeps state between frames.
        var frame = isPlayed ? _encoder.Encode(_block) : [];
        return Send(sounds ? frame : [], vibrates) && NoticeDelay();
    }

    // Returns the number of additional blocks that are already due.
    private int WaitForNextBlock()
    {
        _next += BlockSeconds;
        var now = Now;

        if (now < _next)
        {
            _timer.Wait(_next - now);
        }
        else if (now - _next > SleptSeconds)
        {
            // The PC was asleep or overloaded.
            _next = now;
        }

        return (int)Math.Max(0, (now - _next) / BlockSeconds);
    }

    // Mixes the audio of the PC and the virtual controller, or plays the test sound alone. Returns false if there is no
    // audio.
    private bool ReadSound(in SoundOrder order, int behind, out bool isFromCard)
    {
        // Keep reading the PC audio during a test, otherwise outdated audio would play afterwards.
        var isFromPc = ReadPc(order, behind);
        isFromCard = order.Card is { IsPlaying: true } card && card.Read(_cardBlock, _motors, behind);
        UpdateHaptics(order.Feel, behind);

        _block.AsSpan().Clear();
        if (isFromPc)
        {
            Mix(_pcBlock, _block);
        }

        if (isFromCard)
        {
            Mix(_cardBlock, _block);
        }

        return order.Test?.Read(_block) ?? (isFromPc || isFromCard);
    }

    private bool ReadPc(in SoundOrder order, int behind)
    {
        if (_pc != null && (!order.PcSound || _pcSource != order.Source))
        {
            _pc.Dispose();
            _pc = null;
        }

        if (!order.PcSound) return false;

        if (_pc == null)
        {
            _pc = AppPlatform.Current.Sound.Listen(order.Source);
            _pcSource = order.Source;
        }

        _pc.Behind = behind;
        return _pc.Read(_pcBlock);
    }

    // Haptics only: the game audio is already playing on the PC.
    private void UpdateHaptics(HapticsFeel? wanted, int behind)
    {
        if (wanted is not { } feel)
        {
            _game?.Dispose();
            _game = null;
            return;
        }

        _game ??= new GameSound();
        if (!_game.Read(_gameBlock, behind))
        {
            _gameBlock.AsSpan().Clear();
        }

        _haptics.Convert(_gameBlock, feel, _fromSound);
    }

    // Selects the source of the haptics: a motor test, the game via the virtual controller, or the converted game
    // audio. Returns false if the motors are off.
    private bool ReadMotors(in SoundOrder order, bool isFromCard, double now)
    {
        if (order.Vibration != null) return order.Vibration.Read(_motors);

        if (!isFromCard)
        {
            _motors.AsSpan().Clear();
        }

        if (_motors.AsSpan().ContainsAnyExcept((sbyte)0))
        {
            _gameShakesUntil = now + OwnHapticsSeconds;
        }

        if (order.Feel != null && now >= _gameShakesUntil)
        {
            _fromSound.CopyTo(_motors, 0);
        }
        else
        {
            Scale(_motors, order.Strength);
        }

        // Finish with silence to stop the motors.
        if (_motors.AsSpan().ContainsAnyExcept((sbyte)0))
        {
            _shakesUntil = now + RestSeconds;
        }

        return now < _shakesUntil;
    }

    // Two blocks are sent per report, which halves the number of reports. frame: empty during silence. Returns false if
    // nothing had to be sent.
    private bool Send(byte[] frame, bool vibrates)
    {
        if (!device.OutputEnabled)
        {
            _holds = false;
            return false;
        }

        if (!vibrates)
        {
            _motors.AsSpan().Clear();
        }

        if (frame.Length > 0 && !_holds)
        {
            frame.CopyTo(_heldFrame, 0);
            _motors.CopyTo(_heldMotors, 0);
            _holds = true;

            return false;
        }

        var headphones = audio.UsesHeadphones(device.State.HeadphonesPlugged);
        var wasHeld = _holds;
        _holds = false;

        if (frame.Length > 0)
        {
            device.SendSounds(_heldFrame, frame, _heldMotors, _motors, headphones);
            return true;
        }

        if (wasHeld)
        {
            // The last frame has no partner.
            device.SendSound(_heldFrame, _heldMotors, headphones);
        }

        if (!vibrates) return false;

        device.SendSound([], _motors, headphones);
        return true;
    }

    // Returns true for the first late block.
    private bool NoticeDelay()
    {
        var isLate = Now - _next > LateSeconds;
        if (isLate)
        {
            device.OnSoundLate();
        }

        var isNew = isLate && !_wasLate;
        _wasLate = isLate;
        return isNew;
    }

    public static void Mix(ReadOnlySpan<short> sound, Span<short> to)
    {
        for (var i = 0; i < to.Length; i++)
        {
            to[i] = (short)Math.Clamp(to[i] + sound[i], short.MinValue, short.MaxValue);
        }
    }

    public static void Scale(Span<sbyte> motors, double strength)
    {
        if (strength == 1) return;

        foreach (ref var m in motors)
        {
            m = (sbyte)Math.Clamp(m * strength, sbyte.MinValue, sbyte.MaxValue);
        }
    }

    public void Dispose()
    {
        _pc?.Dispose();
        _game?.Dispose();
        _timer.Dispose();
    }
}
