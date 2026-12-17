// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Windows.Input;
using Dualsmith.Core.Audio;

namespace Dualsmith.ViewModels;

/// <summary>Speaker and microphone test.</summary>
/// <param name="send">Sends a factory test command to the controller.</param>
/// <param name="melody">
/// Plays the melody, null if Windows cannot play on the controller, which then uses its built-in test tone.
/// </param>
/// <param name="listen">Opens the microphone, null if not available in Windows.</param>
/// <param name="play">Plays a recording on the PC.</param>
public sealed class SoundTestViewModel(
    Func<byte[], bool> send,
    Func<TestTone, Task<IDisposable?>> melody,
    Func<Task<IMicrophone?>> listen,
    Func<short[], Task> play)
    : ObservableObject, IDisposable
{
    /// <summary>A tone stops after this time, see <see cref="Tick"/>.</summary>
    public const double ToneSeconds = 10;
    private const double SilenceSeconds = 3;

    private readonly Stopwatch _tone = new(), _listening = new();
    private readonly Spectrum _spectrum = new();
    private IMicrophone? _microphone;
    private IDisposable? _melody;
    private short[] _recording = [];
    private bool _disposed;

    public TestTone Tone { get; private set; }
    public string SpeakerText => Tone == TestTone.Speaker ? "sound.Stop" : "sound.ToneOnTheSpeaker";
    public string HeadphonesText => Tone == TestTone.Headphones ? "sound.Stop" : "sound.ToneInTheHeadphones";

    public ICommand ToggleSpeaker =>
        field ??= new RelayCommand(() => SetTone(Tone == TestTone.Speaker ? TestTone.Off : TestTone.Speaker));

    public ICommand ToggleHeadphones =>
        field ??= new RelayCommand(() => SetTone(Tone == TestTone.Headphones ? TestTone.Off : TestTone.Headphones));

    /// <summary>Completes when everything was sent to the controller.</summary>
    public Task Sent { get; private set; } = Task.CompletedTask;

    public bool IsListening => _microphone != null;
    public string MicrophoneText => IsListening ? "sound.Stop" : "sound.CheckTheMicrophone";

    /// <summary>Status or error message.</summary>
    public string Status { get; private set => SetProperty(ref field, value); } = "sound.SpeakAndListenToTheRecording";

    /// <summary>Current spectrum, 0..1 per band.</summary>
    public ReadOnlySpan<double> Bands()
    {
        if (_microphone is not { } m)
        {
            Array.Clear(_spectrum.Bands);
            return _spectrum.Bands;
        }

        m.Latest(_spectrum.Samples);
        _spectrum.Update(SoundRecording.SampleRate);
        return _spectrum.Bands;
    }

    public AsyncRelayCommand ToggleMicrophone => field ??= new AsyncRelayCommand(async () =>
    {
        if (IsListening)
        {
            StopListening("sound.SpeakAndListenToTheRecording");
        }
        else
        {
            await StartListening();
        }
    });

    public AsyncRelayCommand PlayRecording =>
        field ??= new AsyncRelayCommand(() => play(_recording), () => _recording.Length > 0 && !IsListening);

    /// <summary>Called every frame while the page is open.</summary>
    public void Tick()
    {
        if (Tone != TestTone.Off && _tone.Elapsed.TotalSeconds > ToneSeconds)
        {
            SetTone(TestTone.Off);
        }

        if (_microphone is not { } m) return;

        if (m.Failed)
        {
            StopListening("sound.TheMicrophoneIsGone");
        }
        else if (m.HasData)
        {
            Status = "sound.SpeakNow";
        }
        else if (_listening.Elapsed.TotalSeconds > SilenceSeconds)
        {
            Status = "sound.TheControllerSendsNoSound";
        }
    }

    /// <summary>Used by the phone, which starts a specific tone and does not toggle.</summary>
    public void Play(TestTone tone)
    {
        if (tone != Tone)
        {
            SetTone(tone);
        }
    }

    private void SetTone(TestTone tone)
    {
        Tone = tone;
        _tone.Restart();
        // Sequentially and not on the UI thread, because commands are slow over Bluetooth.
        Sent = Sent.ContinueWith(async _ =>
        {
            if (_melody == null)
            {
                send([6, 2, 0, 1, 0]);
            }

            _melody?.Dispose();
            _melody = null;
            if (tone == TestTone.Off || (_melody = await melody(tone)) != null) return;

            send(tone == TestTone.Speaker ? [6, 4, 0, 0, 8] : [6, 4, 0, 0, 0, 0, 4, 0, 6]);
            send([6, 2, 1, 1, 0]);
        }, TaskScheduler.Default).Unwrap();
        OnPropertyChanged("");
    }

    private async Task StartListening()
    {
        IMicrophone? microphone;
        try
        {
            microphone = await listen();
        }
        catch (InvalidOperationException ex)
        {
            Status = ex.Message;
            return;
        }

        if (microphone == null)
        {
            Status = "sound.WindowsDoesNotSeeTheMicrophone";
            return;
        }

        if (_disposed)
        {
            microphone.Dispose();
            return;
        }

        _microphone = microphone;
        _recording = [];
        _listening.Restart();
        Status = "sound.WaitingForTheMicrophone";
        Announce();
    }

    private void StopListening(string status)
    {
        if (_microphone is not { } m) return;

        _recording = m.Samples;
        _microphone = null;
        Task.Run(m.Dispose);
        Status = status;
        Announce();
    }

    private void Announce()
    {
        PlayRecording.NotifyCanExecuteChanged();
        OnPropertyChanged("");
    }

    /// <summary>Stops playback and recording.</summary>
    public void StopTest()
    {
        if (Tone != TestTone.Off)
        {
            SetTone(TestTone.Off);
        }

        StopListening("sound.SpeakAndListenToTheRecording");
    }

    /// <summary>Stops playback and recording when the page is closed.</summary>
    public void Dispose()
    {
        _disposed = true;
        StopTest();
    }
}
