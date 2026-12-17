// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Core;
using Dualsmith.Core.Audio;
using Windows.Devices.Enumeration;
using Windows.Media.Devices;

namespace Dualsmith.Platform;

/// <summary>
/// Records the controller's microphone and plays the recording on the PC. Uses winmm, which needs no COM and works with
/// Native AOT. For Bluetooth see <see cref="BluetoothMicrophone"/>.
/// </summary>
public sealed class MicrophoneRecorder : IMicrophone
{
    private const int SampleRate = SoundRecording.SampleRate, BlockSamples = SampleRate / 50, Blocks = 6;

    private readonly AutoResetEvent _ready = new(false);
    private readonly SoundRecording _recording = new();
    private readonly Thread _thread;
    private readonly nint _wave, _memory;
    private volatile bool _stop;

    /// <summary>The device stopped responding, usually because it was unplugged.</summary>
    public bool Failed { get; private set; }

    /// <summary>True once data has arrived, even if it is silence.</summary>
    public bool HasData { get; private set; }

    /// <summary>The last <see cref="SoundRecording.MaxSeconds"/> seconds of the recording.</summary>
    public short[] Samples => _recording.Samples;

    public void Latest(Span<short> target) => _recording.Latest(target);

    private MicrophoneRecorder(uint device)
    {
        var format = Format(1);
        var error = waveInOpen(
            out _wave, device, in format, _ready.SafeWaitHandle.DangerousGetHandle(), 0, CallbackEvent);
        if (error != 0)
        {
            throw new InvalidOperationException(Loc.F("sound.CouldNotOpenTheMicrophone", error));
        }

        var size = Marshal.SizeOf<Header>();
        _memory = Marshal.AllocHGlobal(Blocks * (size + BlockSamples * 2));

        for (var i = 0; i < Blocks; i++)
        {
            var header = _memory + i * size;
            Marshal.StructureToPtr(
                new Header { Data = _memory + Blocks * size + i * BlockSamples * 2, Length = BlockSamples * 2 },
                header,
                false);
            waveInPrepareHeader(_wave, header, size);
            waveInAddBuffer(_wave, header, size);
        }

        _thread = new Thread(Run) { IsBackground = true, Name = "Microphone" };
        waveInStart(_wave);
        _thread.Start();
    }

    /// <summary>Null if Windows has no microphone for this controller.</summary>
    /// <param name="container"><see cref="Core.DualSense.DualSenseDevice.ContainerId"/></param>
    public static async Task<IMicrophone?> Start(Guid? container)
    {
        var device = await Find(
            MediaDevice.GetAudioCaptureSelector(), container, waveInGetNumDevs(), waveInMessage, waveInMessage);
        return device is { } d ? new MicrophoneRecorder(d) : null;
    }

    internal delegate uint AskSize(nint device, uint message, out nint result, nint unused);
    internal delegate uint AskText(nint device, uint message, char[] result, nint size);

    /// <summary>
    /// Several controllers have sound devices with the same name. Accepts any of them if the container is unknown.
    /// </summary>
    public static List<string> OfContainer(IEnumerable<(string Id, Guid? Container)> found, Guid? container) =>
        found.Where(d => container == null || d.Container == container).Select(d => d.Id).ToList();

    /// <summary>
    /// The winmm device number of the controller. Compares ids, because winmm truncates names to 31 characters.
    /// </summary>
    internal static async Task<uint?> Find(
        string selector, Guid? container, uint count, AskSize askSize, AskText askText)
    {
        var found = await DeviceInformation.FindAllAsync(selector, new[] { PadSearch.ContainerIdProperty });
        var ids = OfContainer(found.Where(d => d.IsEnabled && d.Name.Contains("DualSense"))
            .Select(d => (d.Id, d.Properties.GetValueOrDefault(PadSearch.ContainerIdProperty) as Guid?)),
            container);
        if (ids.Count == 0) return null;

        for (uint i = 0; i < count; i++)
        {
            var endpoint = EndpointId(i, askSize, askText);
            if (endpoint != "" && ids.Any(id => id.Contains(endpoint, StringComparison.OrdinalIgnoreCase)))
            {
                return i;
            }
        }

        return null;
    }

    private static string EndpointId(uint device, AskSize askSize, AskText askText)
    {
        const uint queryId = 0x0811, querySize = 0x0812;
        if (askSize((nint)device, querySize, out var bytes, 0) != 0 || bytes is <= 0 or > 1024)
        {
            return "";
        }

        var text = new char[bytes / 2];
        return askText((nint)device, queryId, text, bytes) == 0 ? new string(text).TrimEnd('\0') : "";
    }

    private void Run()
    {
        const int done = 1;
        var size = Marshal.SizeOf<Header>();
        var block = new short[BlockSamples];
        var next = 0;

        while (!_stop)
        {
            if (!_ready.WaitOne(1000))
            {
                // Without any data yet the controller may just be slow, afterwards it is gone.
                if (!HasData || _stop) continue;

                Failed = true;
                return;
            }

            while (!_stop)
            {
                var address = _memory + next * size;
                var header = Marshal.PtrToStructure<Header>(address);
                if ((header.Flags & done) == 0) break;

                var count = (int)header.Recorded / 2;
                Marshal.Copy(header.Data, block, 0, count);
                HasData |= count > 0;
                _recording.Add(block.AsSpan(0, count));

                if (waveInAddBuffer(_wave, address, size) != 0)
                {
                    Failed = true;
                    return;
                }

                next = (next + 1) % Blocks;
            }
        }
    }

    /// <summary>Plays on the default output and returns when finished.</summary>
    public static Task Play(short[] samples) => Task.Run(() =>
    {
        const uint memory = 4, noDefault = 2;
        PlaySoundW(SoundRecording.Wav(samples), 0, memory | noDefault);
    });

    public void Dispose()
    {
        if (_stop) return;

        _stop = true;
        _ready.Set();
        _thread.Join(1500);
        waveInReset(_wave);
        var size = Marshal.SizeOf<Header>();

        for (var i = 0; i < Blocks; i++)
        {
            waveInUnprepareHeader(_wave, _memory + i * size, size);
        }

        waveInClose(_wave);
        Marshal.FreeHGlobal(_memory);
    }

    private const uint CallbackEvent = 0x50000;

    internal static WaveFormat Format(ushort channels) => new()
    {
        Tag = 1,
        Channels = channels,
        Rate = SampleRate,
        BytesPerSecond = SampleRate * 2u * channels,
        Align = (ushort)(2 * channels),
        Bits = 16,
    };

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct WaveFormat
    {
        public ushort Tag, Channels;
        public uint Rate, BytesPerSecond;
        public ushort Align, Bits, Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Header
    {
        public nint Data;
        public uint Length, Recorded;
        public nint User;
        public uint Flags, Loops;
        public nint Next, Reserved;
    }

    [DllImport("winmm.dll")] private static extern uint waveInGetNumDevs();

    [DllImport("winmm.dll")] private static extern uint waveInOpen(
        out nint wave, uint device, in WaveFormat format, nint callback, nint instance, uint flags);

    [DllImport("winmm.dll")] private static extern uint waveInPrepareHeader(nint wave, nint header, int size);
    [DllImport("winmm.dll")] private static extern uint waveInUnprepareHeader(nint wave, nint header, int size);
    [DllImport("winmm.dll")] private static extern uint waveInAddBuffer(nint wave, nint header, int size);
    [DllImport("winmm.dll")] private static extern uint waveInStart(nint wave);
    [DllImport("winmm.dll")] private static extern uint waveInReset(nint wave);
    [DllImport("winmm.dll")] private static extern uint waveInClose(nint wave);

    [DllImport("winmm.dll")] private static extern uint waveInMessage(
        nint device, uint message, out nint result, nint unused);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern uint waveInMessage(
        nint device, uint message, [Out] char[] result, nint size);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern bool PlaySoundW(
        byte[] sound, nint module, uint flags);
}
