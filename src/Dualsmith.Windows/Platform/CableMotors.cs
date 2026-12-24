// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Windows.Devices.Enumeration;
using Windows.Media.Devices;

namespace Dualsmith.Platform;

/// <summary>Drives the motors through channels 3 and 4 of the audio device of a wired controller.</summary>
internal sealed class CableMotors : IMotorOutput
{
    private const uint Channels = 4, Silent = 2;
    private const uint Reserve = SoundReports.BlockSamples, TooMuch = 4 * SoundReports.BlockSamples;

    private readonly Wasapi.IAudioClient _client;
    private readonly Wasapi.IAudioRenderClient _output;

    private CableMotors(Wasapi.IAudioClient client)
    {
        _client = client;
        _output = Wasapi.Service<Wasapi.IAudioRenderClient>(client);
        client.Start();
    }

    /// <summary>Null if there is no such output or it is used exclusively.</summary>
    public static CableMotors? Open(Guid container)
    {
        try
        {
            return Find(container).GetAwaiter().GetResult() is { } id
                && Wasapi.OpenFourChannels(Wasapi.Output(Wasapi.Devices(), id)) is { } client
                    ? new CableMotors(client)
                    : null;
        }
        catch (COMException)
        {
            return null;
        }
    }

    private static async Task<string?> Find(Guid container)
    {
        var found = await DeviceInformation.FindAllAsync(
            MediaDevice.GetAudioRenderSelector(), new[] { PadSearch.ContainerIdProperty });
        return found
            .Where(d => d.IsEnabled
                && d.Name.Contains("DualSense")
                && d.Properties.GetValueOrDefault(PadSearch.ContainerIdProperty) as Guid? == container)
            .Select(d => AudioOutputs.EndpointId(d.Id))
            .FirstOrDefault(id => id != "");
    }

    public bool Write(ReadOnlySpan<short> samples)
    {
        try
        {
            _client.GetCurrentPadding(out var waiting);
            if (waiting > TooMuch) return true;

            // Start with silence, because the next block may be slightly late.
            if (waiting == 0)
            {
                _output.GetBuffer(Reserve, out _);
                _output.ReleaseBuffer(Reserve, Silent);
            }

            var frames = (uint)samples.Length / Channels;
            _output.GetBuffer(frames, out var data);
            unsafe { samples.CopyTo(new Span<short>((void*)data, samples.Length)); }
            _output.ReleaseBuffer(frames, 0);
            return true;
        }
        catch (COMException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        try
        {
            _client.Stop();
        }
        catch (COMException)
        {
            // Already gone.
        }
    }
}
