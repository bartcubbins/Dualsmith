// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;

namespace Dualsmith.Platform;

/// <summary>Bindings for libpulse, which works with both PulseAudio and PipeWire.</summary>
internal static unsafe partial class Pulse
{
    private const string Name = "libpulse.so.0";

    public const int ContextReady = 4, StreamReady = 2, Running = 0;
    public const uint NoAutospawn = 1, None = uint.MaxValue;

    // Stream flags.
    public const uint NoRemix = 0x20, DoNotMove = 0x200, AdjustLatency = 0x2000, MaySleep = 0x8000;

    [StructLayout(LayoutKind.Sequential)]
    public struct SampleSpec
    {
        private const int Signed16Bit = 3;
        private int _format;
        private uint _rate;
        private byte _channels;

        public static SampleSpec From(byte channels) =>
            new() { _format = Signed16Bit, _rate = 48000, _channels = channels };
    }

    /// <summary>pa_channel_map.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ChannelMap
    {
        private const int Max = 32;
        private byte _count;
        private fixed int _places[Max];

        /// <summary>Channel layout of a controller: left, right, left motor, right motor.</summary>
        public static ChannelMap OfController()
        {
            const int frontLeft = 1, frontRight = 2, rearLeft = 5, rearRight = 6;
            var map = new ChannelMap { _count = 4 };
            (map._places[0], map._places[1]) = (frontLeft, frontRight);
            (map._places[2], map._places[3]) = (rearLeft, rearRight);
            return map;
        }
    }

    /// <summary>pa_buffer_attr, in bytes. <see cref="None"/> lets the server decide.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct BufferSizes()
    {
        public uint Max = None, Target = None, BeforeStart = None, MinRequest = None, Fragment = None;
    }

    /// <summary>
    /// The first fields of pa_sink_info and pa_source_info, which have the same layout up to here. For a source, the
    /// monitored output, or <see cref="None"/> for a microphone.
    /// </summary>
    [StructLayout(LayoutKind.Explicit)]
    public struct DeviceInfo
    {
        [FieldOffset(0)] public nint Name;
        [FieldOffset(16)] public nint Description;
        [FieldOffset(32)] public byte Channels;
        [FieldOffset(308)] public uint Monitored;
        [FieldOffset(344)] public nint Properties;
    }

    /// <summary>The required part of pa_sink_input_info, a playback stream.</summary>
    [StructLayout(LayoutKind.Explicit)]
    public struct PlayingInfo
    {
        [FieldOffset(0)] public uint Number;
        [FieldOffset(344)] public nint Properties;
    }

    /// <summary>The required part of pa_server_info.</summary>
    [StructLayout(LayoutKind.Explicit)]
    public struct ServerInfo
    {
        [FieldOffset(48)] public nint DefaultOutput;
    }

    // Main loop thread. All other functions may only be called while it is locked.
    [LibraryImport(Name, EntryPoint = "pa_threaded_mainloop_new")] public static partial nint NewLoop();
    [LibraryImport(Name, EntryPoint = "pa_threaded_mainloop_start")] public static partial int StartLoop(nint loop);
    [LibraryImport(Name, EntryPoint = "pa_threaded_mainloop_lock")] public static partial void Lock(nint loop);
    [LibraryImport(Name, EntryPoint = "pa_threaded_mainloop_unlock")] public static partial void Unlock(nint loop);
    [LibraryImport(Name, EntryPoint = "pa_threaded_mainloop_wait")] public static partial void Wait(nint loop);

    [LibraryImport(Name, EntryPoint = "pa_threaded_mainloop_signal")]
    public static partial void Signal(nint loop, int waitForAccept);

    [LibraryImport(Name, EntryPoint = "pa_threaded_mainloop_get_api")] public static partial nint GetApi(nint loop);

    // Context.
    [LibraryImport(Name, EntryPoint = "pa_context_new", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint NewContext(nint api, string name);

    [LibraryImport(Name, EntryPoint = "pa_context_connect")]
    public static partial int Connect(nint context, nint server, uint flags, nint spawn);

    [LibraryImport(Name, EntryPoint = "pa_context_get_state")] public static partial int StateOfContext(nint context);

    [LibraryImport(Name, EntryPoint = "pa_context_set_state_callback")]
    public static partial void WhenContextChanges(nint context, delegate* unmanaged<nint, nint, void> call, nint loop);

    [LibraryImport(Name, EntryPoint = "pa_context_disconnect")] public static partial void Disconnect(nint context);

    // Introspection.
    [LibraryImport(Name, EntryPoint = "pa_context_get_server_info")]
    public static partial nint GetServerInfo(
        nint context, delegate* unmanaged<nint, ServerInfo*, nint, void> answer, nint data);

    [LibraryImport(Name, EntryPoint = "pa_context_get_sink_info_list")]
    public static partial nint GetSinkInfoList(
        nint context, delegate* unmanaged<nint, DeviceInfo*, int, nint, void> answer, nint data);

    [LibraryImport(Name, EntryPoint = "pa_context_get_source_info_list")]
    public static partial nint GetSourceInfoList(
        nint context, delegate* unmanaged<nint, DeviceInfo*, int, nint, void> answer, nint data);

    [LibraryImport(Name, EntryPoint = "pa_context_get_sink_input_info_list")]
    public static partial nint GetSinkInputInfoList(
        nint context, delegate* unmanaged<nint, PlayingInfo*, int, nint, void> answer, nint data);

    [LibraryImport(Name, EntryPoint = "pa_operation_get_state")] public static partial int StateOfOperation(nint o);
    [LibraryImport(Name, EntryPoint = "pa_operation_unref")] public static partial void FreeOperation(nint o);

    [LibraryImport(Name, EntryPoint = "pa_proplist_gets", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Property(nint properties, string key);

    public static string GetProperty(nint properties, string key) => Text(Property(properties, key));

    public static string Text(nint utf8) => Marshal.PtrToStringUTF8(utf8) ?? "";

    // Streams.
    [LibraryImport(Name, EntryPoint = "pa_stream_new", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint NewStream(nint context, string name, in SampleSpec spec, ChannelMap* map);

    [LibraryImport(Name, EntryPoint = "pa_stream_set_state_callback")]
    public static partial void WhenStreamChanges(nint stream, delegate* unmanaged<nint, nint, void> call, nint loop);

    [LibraryImport(Name, EntryPoint = "pa_stream_set_read_callback")]
    public static partial void SetReadCallback(
        nint stream, delegate* unmanaged<nint, nuint, nint, void> call, nint data);

    [LibraryImport(Name, EntryPoint = "pa_stream_connect_record", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Record(nint stream, string? device, in BufferSizes sizes, uint flags);

    /// <summary>Records a single playback stream. Call before connecting.</summary>
    [LibraryImport(Name, EntryPoint = "pa_stream_set_monitor_stream")]
    public static partial int SetMonitorStream(nint stream, uint playing);

    [LibraryImport(Name, EntryPoint = "pa_stream_connect_playback", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Play(
        nint stream, string? device, in BufferSizes sizes, uint flags, nint volume, nint together);

    [LibraryImport(Name, EntryPoint = "pa_stream_get_state")] public static partial int StateOfStream(nint stream);

    [LibraryImport(Name, EntryPoint = "pa_stream_peek")]
    public static partial int Peek(nint stream, out nint data, out nuint bytes);

    [LibraryImport(Name, EntryPoint = "pa_stream_drop")] public static partial int Drop(nint stream);

    [LibraryImport(Name, EntryPoint = "pa_stream_write")]
    public static partial int Write(nint stream, short* data, nuint bytes, nint free, long offset, int seek);

    /// <summary>Number of bytes that can be written.</summary>
    [LibraryImport(Name, EntryPoint = "pa_stream_writable_size")]
    public static partial nuint GetWritableSize(nint stream);

    [LibraryImport(Name, EntryPoint = "pa_stream_drain")]
    public static partial nint Drain(nint stream, delegate* unmanaged<nint, int, nint, void> done, nint loop);

    [LibraryImport(Name, EntryPoint = "pa_stream_disconnect")] public static partial int CloseStream(nint stream);
    [LibraryImport(Name, EntryPoint = "pa_stream_unref")] public static partial void FreeStream(nint stream);
}
