// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;

namespace Dualsmith.Core.Audio;

/// <summary>
/// Audio output over Bluetooth: PC audio, the virtual controller or a test sound. Sends nothing during silence to save
/// bandwidth and battery.
/// </summary>
public sealed class BluetoothSound(DualSenseDevice device, AudioLayer audio) : IDisposable
{
    private readonly AudioLayer _audio = audio;

    private readonly object _lock = new();
    private Thread? _thread;
    private ISoundSource? _test;
    private IVibrationSource? _vibration;
    private ISoundCard? _card;
    private Func<double> _cardStrength = () => 1;
    private HapticsFeel? _feel;
    private bool _pcSound, _disposed;
    private volatile string? _source;
    private volatile int _late;

    /// <summary>
    /// Dropouts since the controller connected: no PC audio ready, report sent too late, no microphone data.
    /// </summary>
    public (int Windows, int Sending, int Microphone) Gaps
    {
        get
        {
            lock (_lock)
            {
                return (_card?.Gaps.Sound ?? 0, _late, _card?.Gaps.Microphone ?? 0);
            }
        }
    }

    /// <summary>Output device to capture, null for the default one.</summary>
    public string? Source
    {
        get => _source;
        set => _source = value;
    }

    /// <summary>Sends all PC audio to the controller.</summary>
    public bool PcSound
    {
        get => _pcSound;
        set
        {
            lock (_lock)
            {
                _pcSound = value;
                Start();
            }
        }
    }

    /// <summary>Haptics generated from the game audio, null if disabled.</summary>
    public HapticsFeel? Feel
    {
        get => _feel;
        set
        {
            lock (_lock)
            {
                _feel = value;
                Start();
            }
        }
    }

    /// <summary>Plays what Windows sends to the virtual controller. Null stops it.</summary>
    /// <param name="strength">Haptics strength, 1 = as sent by the game.</param>
    public void SetSource(ISoundCard? card, Func<double> strength)
    {
        lock (_lock)
        {
            if (_card != null)
            {
                _card.Started -= OnCardStarted;
            }

            _card = card;
            _cardStrength = strength;

            if (card != null)
            {
                card.Started += OnCardStarted;
            }

            Start();
        }
    }

    private void OnCardStarted()
    {
        lock (_lock)
        {
            Start();
        }
    }

    /// <summary>Vibration to play along with the audio. Null stops it.</summary>
    public void Vibrate(IVibrationSource? source)
    {
        lock (_lock)
        {
            _vibration = source;
            Start();
        }
    }

    /// <summary>Plays a test sound until it ends or is disposed.</summary>
    public IDisposable Play(ISoundSource source, AudioPath path)
    {
        lock (_lock)
        {
            _test = source;
            _audio.TestPath = path;
            Start();
        }

        return new Playing(this, source);
    }

    private sealed class Playing(BluetoothSound sound, ISoundSource source) : IDisposable
    {
        public void Dispose()
        {
            lock (sound._lock)
            {
                if (sound._test != source) return;

                sound._test = null;
                sound._audio.TestPath = null;
            }
        }
    }

    private bool Wanted =>
        !_disposed
            && (_pcSound || _feel != null || _test != null || _vibration != null || _card is { IsPlaying: true });

    private void Start()
    {
        if (!Wanted || _thread != null) return;

        _thread = new Thread(Run) { IsBackground = true, Name = "Bluetooth sound", Priority = ThreadPriority.Highest };
        _thread.Start();
    }

    // The playback thread. Exits when there is nothing left to play.
    private void Run()
    {
        try
        {
            using var priority = AppPlatform.Current.Sound.RaiseThreadPriority();
            using var player = new BlockPlayer(device, _audio);

            while (NextOrder() is { } order)
            {
                if (player.Play(order))
                {
                    _late++;
                }

                if (order.Vibration is { } vibration && player.VibrationIsOver)
                {
                    RemoveSource(vibration);
                }
            }
        }
        catch (Exception ex)
        {
            // Not essential, the controller works without audio.
            ErrorLog.Once("Bluetooth sound", ex);
            lock (_lock)
            {
                _thread = null;
                _pcSound = false;
                _feel = null;
                _test = null;
                _vibration = null;
                _audio.Streaming = false;
                _audio.TestPath = null;
            }
        }
    }

    // Returns what to play in the next block, or null to stop the thread.
    private SoundOrder? NextOrder()
    {
        lock (_lock)
        {
            if (Wanted) return new(_test, _vibration, _card, _cardStrength(), _pcSound, _source, _feel);

            _thread = null;
            _audio.Streaming = false;
            return null;
        }
    }

    private void RemoveSource(IVibrationSource vibration)
    {
        lock (_lock)
        {
            if (_vibration == vibration)
            {
                _vibration = null;
            }
        }
    }

    public void Dispose()
    {
        Thread? thread;
        lock (_lock)
        {
            _disposed = true;
            thread = _thread;
        }

        thread?.Join(500);
    }
}
