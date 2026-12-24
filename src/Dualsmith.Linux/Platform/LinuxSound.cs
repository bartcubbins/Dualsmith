// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Dualsmith.Core;
using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;

namespace Dualsmith.Platform;

/// <summary>Audio of the PC and of controllers connected by cable.</summary>
internal sealed class LinuxSound : ISoundPlatform
{
    public MicrophoneProblem? BluetoothMicrophoneProblem => KernelPatch.Problem;

    public Task<List<(string Id, string Name)>> Outputs() => Task.Run(() =>
        (SoundServer.Current?.Outputs() ?? []).Select(o => (o.Name, o.Description)).OrderBy(o => o.Description)
            .ToList());

    public IPcSound Listen(string? output, bool controllersToo) => new PcSound(output, controllersToo);

    public IPcSound ListenTo(int process) => new ProgramSound(process);

    public Task<IMicrophone?> Record(Guid? container) => Task.Run<IMicrophone?>(() =>
    {
        var server = SoundServer.Current;
        var found = server?.Sources().Find(s => !s.ListensToOutput && BelongsTo(s, container));
        return found == null ? null : new Microphone(server!, found.Name);
    });

    public Task Play(short[] samples) => Task.Run(() =>
    {
        using var stream = SoundServer.Current?.Play(1);
        if (stream?.Write(samples) == true)
        {
            stream.WaitForEnd();
        }
    });

    public Task<IDisposable?> PlayMelody(AudioLayer audio, AudioPath path, Guid? container) =>
        Task.Run<IDisposable?>(() =>
        {
            var server = SoundServer.Current;
            var outputs = server?.Outputs().Where(o => BelongsTo(o, container)).ToList();
            if (outputs is not [var any, ..]) return null;

            // Newer systems expose two devices per controller, for the speaker and the headphones.
            var kind = path == AudioPath.Speaker ? "Speaker" : "Headphones";
            var device = outputs.Find(o => o.Name.Contains(kind)) ?? any;
            var melody = new ControllerMelody(server!.PlayOn(device, 2), audio, path);
            if (melody.Start()) return melody;

            melody.Dispose();
            return null;
        });

    /// <summary>
    /// Null on newer systems, which expose separate devices for speaker and headphones but none for the motors.
    /// </summary>
    public IMotorOutput? OpenMotors(Guid container)
    {
        const int withMotors = 4;
        var server = SoundServer.Current;
        var device = server?.Outputs().Find(o => o.Channels == withMotors && BelongsTo(o, container));
        return device == null ? null : new CableMotors(server!.PlayOnMotors(device));
    }

    public IDisposable RaiseThreadPriority() => new HighPriorityThread();
    public IPreciseTimer CreateTimer() => new PreciseTimer();

    /// <summary>Device name used by the driver for real and virtual DualSense controllers.</summary>
    public static bool IsController(string device) => device.Contains("DualSense", StringComparison.OrdinalIgnoreCase);

    // Without a container id any controller matches.
    private static bool BelongsTo(SoundDevice device, Guid? container)
    {
        if (!IsController(device.Name) && !IsController(device.Description)) return false;

        return container == null || device.Card == "" || ContainerOfCard(device.Card) == container;
    }

    /// <summary>Identifies a USB device by its sysfs path, which all of its parts share.</summary>
    /// <param name="part">Path of any function: "/sys/devices/pci0000:00/.../usb1/1-2/1-2:1.0".</param>
    public static Guid? GetContainer(string part) =>
        Path.GetFileName(part).Contains(':') && Path.GetDirectoryName(part) is { } device
            ? new Guid(MD5.HashData(Encoding.UTF8.GetBytes(device)))
            : null;

    private static Guid? ContainerOfCard(string number)
    {
        var folder = Directory.ResolveLinkTarget($"/sys/class/sound/card{number}/device", true)?.FullName;
        return folder == null ? null : GetContainer(folder);
    }

    private sealed class Microphone : IMicrophone
    {
        private readonly SoundRecording _recording = new();
        private readonly SoundStream _stream;
        private volatile bool _hasData;

        public Microphone(SoundServer server, string name) => _stream = server.Record(name, 1, samples =>
        {
            _recording.Add(samples);
            _hasData = true;
        }, maySleep: false);

        public bool HasData => _hasData;
        public bool Failed => _stream.IsBroken;
        public short[] Samples => _recording.Samples;
        public void Latest(Span<short> target) => _recording.Latest(target);
        public void Dispose() => _stream.Dispose();
    }

    private sealed class CableMotors(SoundStream stream) : IMotorOutput
    {
        public bool Write(ReadOnlySpan<short> samples) => stream.WriteIfRoom(samples);
        public void Dispose() => stream.Dispose();
    }

    // Plays the Melody until it ends or is disposed.
    private sealed class ControllerMelody(SoundStream stream, AudioLayer audio, AudioPath path) : IDisposable
    {
        private bool _isDisposed;

        public bool Start()
        {
            audio.TestPath = path;
            return stream.Write(Melody.Samples());
        }

        public void Dispose()
        {
            if (_isDisposed) return;

            _isDisposed = true;
            stream.Dispose();
            audio.TestPath = null;
        }
    }

    private sealed class PreciseTimer : IPreciseTimer
    {
        public void Wait(double seconds)
        {
            if (seconds > 0)
            {
                Libc.Sleep(seconds);
            }
        }

        public void Dispose() { }
    }
}

/// <summary>
/// Captures a system audio output. The signal is taken before the volume control, so the PC can be muted.
/// </summary>
/// <param name="output">Device name, null for the default output.</param>
/// <param name="controllersToo">Also listens to the output of a controller. Only for sound that is not played
/// again.</param>
internal sealed class PcSound(string? output, bool controllersToo) : IPcSound
{
    private const double CheckSeconds = 1;

    // Filled by the thread of the sound server.
    private readonly SoundQueue _queue = new();
    private readonly Stopwatch _sinceCheck = new();
    private SoundStream? _stream;
    private string _device = "";

    public int Behind { get => _queue.Behind; set => _queue.Behind = value; }

    public bool Read(Span<short> block)
    {
        if (!_sinceCheck.IsRunning || _sinceCheck.Elapsed.TotalSeconds > CheckSeconds)
        {
            _sinceCheck.Restart();
            Follow();
        }

        lock (_queue)
        {
            return _queue.Take(block);
        }
    }

    // Opens the output, and again when it reappears or the default device changes.
    private void Follow()
    {
        var server = SoundServer.Current;
        var device = output ?? server?.DefaultOutput ?? "";
        if (server != null && device == _device && _stream is { IsBroken: false }) return;

        Close();

        // Exclude the virtual controller, which is played directly. Otherwise it would be heard twice, with the haptics
        // as noise.
        if (server == null || device == "" || (!controllersToo && LinuxSound.IsController(device)))
        {
            return;
        }

        _device = device;
        _stream = server.Record($"{device}.monitor", 2, samples =>
        {
            lock (_queue)
            {
                Add(samples, _queue);
            }
        }, maySleep: true);
    }

    public static void Add(ReadOnlySpan<short> samples, SoundQueue queue)
    {
        samples.CopyTo(queue.Append(samples.Length));

        // The reader has stopped or is too slow.
        const int max = 48000;
        if (queue.Count > max)
        {
            queue.TrimTo(max / 2);
        }
    }

    private void Close()
    {
        _stream?.Dispose();
        _stream = null;

        lock (_queue)
        {
            _queue.Clear();
        }
    }

    public void Dispose() => Close();
}
