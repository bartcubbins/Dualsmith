// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Core.Audio;

namespace Dualsmith.Platform;

/// <summary>Reads captured data from an initialised audio client.</summary>
internal sealed class SoundCapture : IDisposable
{
    private readonly Wasapi.IAudioClient _client;
    private readonly Wasapi.IAudioCaptureClient _capture;

    public SoundCapture(Wasapi.IAudioClient client)
    {
        _client = client;
        _capture = Wasapi.Service<Wasapi.IAudioCaptureClient>(client);
        client.Start();
    }

    /// <summary>Moves all captured data into the queue.</summary>
    /// <returns>False if the device is gone.</returns>
    public bool Drain(SoundQueue queue)
    {
        const uint silent = 2;
        try
        {
            while (true)
            {
                _capture.GetNextPacketSize(out var size);
                if (size == 0) return true;

                _capture.GetBuffer(out var data, out var frames, out var flags, 0, 0);
                var count = (int)frames * 2;
                var target = queue.Append(count);

                if ((flags & silent) != 0)
                {
                    target.Clear();
                }
                else
                {
                    unsafe { new ReadOnlySpan<short>((void*)data, count).CopyTo(target); }
                }

                _capture.ReleaseBuffer(frames);
            }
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
