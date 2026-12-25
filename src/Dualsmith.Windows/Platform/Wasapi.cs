// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Dualsmith.Platform;

/// <summary>WASAPI interop. Always uses 48 kHz, 16-bit stereo and lets Windows convert.</summary>
internal static partial class Wasapi
{
    public const uint Loopback = 0x20000;

    public static IMMDeviceEnumerator Devices()
    {
        Marshal.ThrowExceptionForHR(CoCreateInstance(
            new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"), 0, 1, typeof(IMMDeviceEnumerator).GUID, out var found));
        return Wrap<IMMDeviceEnumerator>(found);
    }

    /// <param name="id">Null for the default output.</param>
    public static IMMDevice Output(IMMDeviceEnumerator devices, string? id)
    {
        IMMDevice device;
        if (id == null)
        {
            devices.GetDefaultAudioEndpoint(0, 1, out device);
        }
        else
        {
            devices.GetDevice(id, out device);
        }

        return device;
    }

    public static List<IMMDevice> ActiveOutputs(IMMDeviceEnumerator devices)
    {
        const uint active = 1;
        devices.EnumAudioEndpoints(0, active, out var found);
        found.GetCount(out var count);

        List<IMMDevice> outputs = [];
        for (var i = 0u; i < count; i++)
        {
            found.Item(i, out var device);
            outputs.Add(device);
        }

        return outputs;
    }

    /// <summary>The programs that the volume mixer lists for an output.</summary>
    public static List<IAudioSessionControl2> Sessions(IMMDevice device)
    {
        device.Activate(typeof(IAudioSessionManager2).GUID, 23, 0, out var pointer);
        Wrap<IAudioSessionManager2>(pointer).GetSessionEnumerator(out var found);
        found.GetCount(out var count);

        List<IAudioSessionControl2> sessions = [];
        for (var i = 0; i < count; i++)
        {
            found.GetSession(i, out var session);
            sessions.Add(session);
        }

        return sessions;
    }

    public static IAudioClient Open(IMMDevice device, uint flags)
    {
        device.Activate(typeof(IAudioClient).GUID, 23, 0, out var pointer);
        return Prepare(pointer, flags);
    }

    /// <summary>
    /// Opens all four channels of a controller. Null if unavailable, for example if its output is configured as stereo.
    /// </summary>
    public static unsafe IAudioClient? OpenFourChannels(IMMDevice device)
    {
        const ushort channels = 4, extensible = 0xFFFE;
        const uint convert = 0x80000000;
        device.Activate(typeof(IAudioClient).GUID, 23, 0, out var pointer);
        var client = Wrap<IAudioClient>(pointer);

        // The channel mask must match, otherwise Windows mixes the channels.
        client.GetMixFormat(out var usual);
        var format = *(ExtendedFormat*)usual;
        Marshal.FreeCoTaskMem(usual);
        if (format.Start.Channels != channels || format.Start.Tag != extensible) return null;

        format.Start = MicrophoneRecorder.Format(channels) with
        {
            Tag = extensible, Extra = (ushort)(sizeof(ExtendedFormat) - sizeof(MicrophoneRecorder.WaveFormat))
        };
        format.UsedBits = format.Start.Bits;
        // KSDATAFORMAT_SUBTYPE_PCM
        format.Kind = new Guid("00000001-0000-0010-8000-00AA00389B71");

        // Points to the extended format.
        client.Initialize(0, convert, 2_000_000, 0, in format.Start, 0);
        return client;
    }

    /// <summary>Captures the audio of a process and its child processes.</summary>
    public static async Task<IAudioClient> OpenProgram(int process)
    {
        var opened = new Opened();
        ActivateLoopback(process, opened);
        return Prepare(await opened.Client, Loopback);
    }

    private static unsafe void ActivateLoopback(int process, Opened opened)
    {
        const ushort blob = 65;
        var wanted = new ProcessLoopback { IsLoopback = 1, Process = process };
        var value = new PropertyValue { Kind = blob, Data = sizeof(ProcessLoopback), More = (nint)(&wanted) };

        Marshal.ThrowExceptionForHR(ActivateAudioInterfaceAsync(
            @"VAD\Process_Loopback", typeof(IAudioClient).GUID, in value, opened, out var operation));
        Marshal.Release(operation);
    }

    private static IAudioClient Prepare(nint pointer, uint flags)
    {
        const uint convert = 0x80000000, quality = 0x08000000;
        var client = Wrap<IAudioClient>(pointer);
        client.Initialize(0, flags | convert | quality, 2_000_000, 0, MicrophoneRecorder.Format(2), 0);

        return client;
    }

    /// <summary>Completion handler, called on a system thread.</summary>
    [GeneratedComClass]
    internal sealed partial class Opened : IOpened, IAgileObject
    {
        private readonly TaskCompletionSource<nint> _client = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<nint> Client => _client.Task;

        public void ActivateCompleted(IOpening operation)
        {
            operation.GetActivateResult(out var error, out var client);
            if (Marshal.GetExceptionForHR(error) is { } ex)
            {
                _client.SetException(ex);
            }
            else
            {
                _client.SetResult(client);
            }
        }
    }

    /// <summary>The output belongs to a real or virtual DualSense, which receives its audio directly.</summary>
    public static bool IsController(IMMDevice device) => CardName(device).Contains("DualSense");

    public static unsafe string CardName(IMMDevice device)
    {
        const ushort text = 31;
        device.OpenPropertyStore(0, out var pointer);
        // Name of the audio device.
        var key = new PropertyKey { Group = new Guid("026E516E-B814-414B-83CD-856D6FEF4822"), Id = 2 };
        Wrap<IPropertyStore>(pointer).GetValue(in key, out var value);

        try
        {
            return value.Kind == text && value.Data != 0 ? new string((char*)value.Data) : "";
        }
        finally
        {
            PropVariantClear(ref value);
        }
    }

    public static T Service<T>(IAudioClient client) where T : class
    {
        client.GetService(typeof(T).GUID, out var pointer);
        return Wrap<T>(pointer);
    }

    private static unsafe T Wrap<T>(nint pointer) where T : class
    {
        try
        {
            return ComInterfaceMarshaller<T>.ConvertToManaged((void*)pointer)!;
        }
        finally
        {
            Marshal.Release(pointer);
        }
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(
        in Guid type, nint outer, uint context, in Guid wanted, out nint result);

    [LibraryImport("Mmdevapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int ActivateAudioInterfaceAsync(
        string device, in Guid type, in PropertyValue parameters, IOpened opened, out nint operation);

    [LibraryImport("ole32.dll")]
    private static partial int PropVariantClear(ref PropertyValue value);

    [StructLayout(LayoutKind.Sequential)]
    internal struct PropertyKey
    {
        public Guid Group;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PropertyValue
    {
        public ushort Kind, Reserved1, Reserved2, Reserved3;
        public nint Data, More;
    }

    // WAVEFORMATEXTENSIBLE.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct ExtendedFormat
    {
        public MicrophoneRecorder.WaveFormat Start;
        public ushort UsedBits;
        public uint Places;
        public Guid Kind;
    }

    // AUDIOCLIENT_ACTIVATION_PARAMS.
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessLoopback
    {
        // 0 = include only this process tree.
        public int IsLoopback, Process, IsWithout;
    }

    [GeneratedComInterface, Guid("41D949AB-9862-444A-80F6-C261334DA5EB")]
    internal partial interface IOpened
    {
        void ActivateCompleted(IOpening operation);
    }

    [GeneratedComInterface, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D")]
    internal partial interface IOpening
    {
        void GetActivateResult(out int error, out nint client);
    }

    /// <summary>Marks an object as free-threaded, which ActivateAudioInterfaceAsync requires.</summary>
    [GeneratedComInterface, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90")]
    internal partial interface IAgileObject;

    [GeneratedComInterface, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    internal partial interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(in PropertyKey key, out PropertyValue value);
    }

    [GeneratedComInterface, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    internal partial interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, uint states, out IMMDeviceCollection devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }

    [GeneratedComInterface, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    internal partial interface IMMDeviceCollection
    {
        void GetCount(out uint count);
        void Item(uint index, out IMMDevice device);
    }

    [GeneratedComInterface, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
    internal partial interface IAudioSessionManager2
    {
        void GetAudioSessionControl(nint session, uint flags, out nint control);
        void GetSimpleAudioVolume(nint session, uint flags, out nint volume);
        void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [GeneratedComInterface, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
    internal partial interface IAudioSessionEnumerator
    {
        void GetCount(out int count);
        void GetSession(int index, out IAudioSessionControl2 session);
    }

    /// <summary>Also provides <see cref="ISimpleAudioVolume"/>.</summary>
    [GeneratedComInterface, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
    internal partial interface IAudioSessionControl2
    {
        void GetState(out int state);
        void GetDisplayName(out nint name);
        void SetDisplayName(nint name, nint source);
        void GetIconPath(out nint path);
        void SetIconPath(nint path, nint source);
        void GetGroupingParam(out Guid group);
        void SetGroupingParam(in Guid group, nint source);
        void RegisterAudioSessionNotification(nint events);
        void UnregisterAudioSessionNotification(nint events);
        void GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetProcessId(out int process);
    }

    [GeneratedComInterface, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
    internal partial interface ISimpleAudioVolume
    {
        void SetMasterVolume(float level, nint source);
        void GetMasterVolume(out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool isMuted, nint source);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool isMuted);
    }

    [GeneratedComInterface, Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    internal partial interface IMMDevice
    {
        void Activate(in Guid type, uint context, nint parameters, out nint result);
        void OpenPropertyStore(uint access, out nint store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [GeneratedComInterface, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2")]
    internal partial interface IAudioClient
    {
        void Initialize(
            int share, uint flags, long buffer, long period, in MicrophoneRecorder.WaveFormat format, nint session);

        void GetBufferSize(out uint frames);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out uint frames);
        [PreserveSig] int IsFormatSupported(int share, nint format, nint closest);
        void GetMixFormat(out nint format);
        void GetDevicePeriod(out long usual, out long shortest);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(nint handle);
        void GetService(in Guid type, out nint result);
    }

    [GeneratedComInterface, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2")]
    internal partial interface IAudioRenderClient
    {
        void GetBuffer(uint frames, out nint data);
        void ReleaseBuffer(uint frames, uint flags);
    }

    [GeneratedComInterface, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317")]
    internal partial interface IAudioCaptureClient
    {
        void GetBuffer(out nint data, out uint frames, out uint flags, nint position, nint time);
        void ReleaseBuffer(uint frames);
        void GetNextPacketSize(out uint frames);
    }
}
