// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Core.Audio;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Windows.Media.Devices;

namespace Dualsmith.Platform;

/// <summary>
/// Plays the <see cref="Melody"/> through the audio device of a wired controller until it ends or is disposed. Over
/// Bluetooth, <see cref="BluetoothSound"/> is used instead.
/// </summary>
public sealed class ControllerMelody : IDisposable
{
    private readonly nint _wave, _header;
    private readonly AudioLayer _audio;
    private bool _disposed;

    private ControllerMelody(uint device, short[] samples, AudioLayer audio, AudioPath path)
    {
        var format = MicrophoneRecorder.Format(2);
        if (waveOutOpen(out _wave, device, in format, 0, 0, 0) != 0)
        {
            throw new InvalidOperationException();
        }

        var size = Marshal.SizeOf<MicrophoneRecorder.Header>();
        _header = Marshal.AllocHGlobal(size + samples.Length * 2);
        Marshal.Copy(samples, 0, _header + size, samples.Length);
        Marshal.StructureToPtr(
            new MicrophoneRecorder.Header { Data = _header + size, Length = (uint)samples.Length * 2 }, _header, false);
        _audio = audio;
        audio.TestPath = path;
        waveOutPrepareHeader(_wave, _header, size);
        if (waveOutWrite(_wave, _header, size) == 0) return;

        Dispose();
        throw new InvalidOperationException();
    }

    /// <summary>Null if Windows cannot play on the controller.</summary>
    public static async Task<IDisposable?> Start(
        AudioLayer audio, AudioPath path, Guid? container)
    {
        try
        {
            var device = await MicrophoneRecorder.Find(
                MediaDevice.GetAudioRenderSelector(), container, waveOutGetNumDevs(), waveOutMessage, waveOutMessage);
            return device is { } d ? new ControllerMelody(d, Melody.Samples(), audio, path) : null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;

        _disposed = true;
        waveOutReset(_wave);
        waveOutUnprepareHeader(_wave, _header, Marshal.SizeOf<MicrophoneRecorder.Header>());
        waveOutClose(_wave);
        Marshal.FreeHGlobal(_header);
        _audio.TestPath = null;
    }

    [DllImport("winmm.dll")] private static extern uint waveOutGetNumDevs();

    [DllImport("winmm.dll")] private static extern uint waveOutOpen(
        out nint wave, uint device, in MicrophoneRecorder.WaveFormat format, nint callback, nint instance, uint flags);

    [DllImport("winmm.dll")] private static extern uint waveOutPrepareHeader(nint wave, nint header, int size);
    [DllImport("winmm.dll")] private static extern uint waveOutUnprepareHeader(nint wave, nint header, int size);
    [DllImport("winmm.dll")] private static extern uint waveOutWrite(nint wave, nint header, int size);
    [DllImport("winmm.dll")] private static extern uint waveOutReset(nint wave);
    [DllImport("winmm.dll")] private static extern uint waveOutClose(nint wave);

    [DllImport("winmm.dll")] private static extern uint waveOutMessage(
        nint device, uint message, out nint result, nint unused);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern uint waveOutMessage(
        nint device, uint message, [Out] char[] result, nint size);
}
