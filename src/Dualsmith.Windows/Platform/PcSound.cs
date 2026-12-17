// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core;
using Dualsmith.Core.Audio;

namespace Dualsmith.Platform;

/// <summary>
/// Captures a system audio output (WASAPI loopback). The signal is taken before the volume control, so the PC can be
/// muted. Must only be used on the thread that calls <see cref="Read"/>.
/// </summary>
/// <param name="output">Device id, null for the default output.</param>
/// <param name="controllersToo">Also listens to the output of a controller. Only for sound that is not played
/// again.</param>
public sealed class PcSound(string? output = null, bool controllersToo = false) : IPcSound
{
    private const double CheckSeconds = 1;

    private readonly SoundQueue _queue = new();
    private readonly Stopwatch _sinceCheck = new();
    private Wasapi.IMMDeviceEnumerator? _devices;
    private SoundCapture? _capture;
    private string _device = "";

    public int Behind { get => _queue.Behind; set => _queue.Behind = value; }

    public bool Read(Span<short> block)
    {
        if (!_sinceCheck.IsRunning || _sinceCheck.Elapsed.TotalSeconds > CheckSeconds)
        {
            _sinceCheck.Restart();
            Follow();
        }

        if (_capture?.Drain(_queue) == false)
        {
            Close();
        }

        return _queue.Take(block);
    }

    // Opens the output, and again when it reappears or the default device changes.
    private void Follow()
    {
        try
        {
            _devices ??= Wasapi.Devices();
            var device = Wasapi.Output(_devices, output);
            device.GetId(out var id);
            if (id == _device && _capture != null) return;

            Close();
            // Exclude the virtual controller, which is played directly. Otherwise it would be heard twice, with the
            // haptics as noise.
            if (!controllersToo && Wasapi.IsController(device)) return;

            _capture = new SoundCapture(Wasapi.Open(device, Wasapi.Loopback));
            _device = id;
        }
        catch (Exception)
        {
            // No output, or it is being changed: retry in a second.
            Close();
        }
    }

    private void Close()
    {
        _capture?.Dispose();
        _capture = null;
        _queue.Clear();
    }

    public void Dispose()
    {
        Close();
        _devices = null;
    }
}
