// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Dualsmith.Core;
using Dualsmith.Core.Effects;
using Microsoft.Win32.SafeHandles;

namespace Dualsmith.ScreenLight;

/// <summary>Receives frames from a PipeWire stream and scales them down immediately.</summary>
internal sealed unsafe partial class PipeWireVideo : IDisposable
{
    private const string Library = "libpipewire-0.3.so.0";
    // Parameter types.
    private const uint ListOfFormats = 3, ChosenFormat = 4, Buffers = 5;
    private const uint FormatKey = 0x20001, SizeKey = 0x20003, RateKey = 0x20004, MaxRateKey = 0x20005;
    private const uint Rgbx = 7, Bgrx = 8, Rgba = 11, Bgra = 12;

    private readonly Action<TinyPicture> _see;
    private readonly nint _loop, _context, _core, _stream;
    private readonly Events* _events;
    private readonly void* _hook;
    private GCHandle _self;
    private int _width, _height;
    private bool _isRedFirst;

    /// <param name="remote">File descriptor, closed by PipeWire.</param>
    /// <param name="see">Called on the PipeWire thread.</param>
    public PipeWireVideo(SafeFileHandle remote, uint stream, Action<TinyPicture> see)
    {
        _see = see;
        pw_init(0, 0);
        _self = GCHandle.Alloc(this);
        _events = (Events*)NativeMemory.AllocZeroed((nuint)sizeof(Events));
        // The library uses 48.
        const int hookSize = 64;

        _hook = NativeMemory.AllocZeroed(hookSize);
        *_events = new Events
        {
            Version = 2,
            StateChanged = &StateChanged,
            ParamChanged = &ParamChanged,
            Process = &Process
        };

        try
        {
            _loop = ThrowIfNull(pw_thread_loop_new("dualsmith-screen", 0));
            _context = ThrowIfNull(pw_context_new(pw_thread_loop_get_loop(_loop), 0, 0));

            if (pw_thread_loop_start(_loop) < 0)
            {
                throw new InvalidOperationException("PipeWire does not start.");
            }

            pw_thread_loop_lock(_loop);
            try
            {
                _core = ThrowIfNull(pw_context_connect_fd(_context, (int)remote.DangerousGetHandle(), 0, 0));
                remote.SetHandleAsInvalid();
                var about = pw_properties_new_string("media.type=Video media.category=Capture media.role=Screen");
                _stream = ThrowIfNull(pw_stream_new(_core, "Dualsmith", about));
                pw_stream_add_listener(_stream, _hook, _events, GCHandle.ToIntPtr(_self));
                Connect(stream);
            }
            finally
            {
                pw_thread_loop_unlock(_loop);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private static nint ThrowIfNull(nint result) =>
        result != 0 ? result : throw new InvalidOperationException(
            $"PipeWire: {Marshal.GetPInvokeErrorMessage(Marshal.GetLastSystemError())}");

    // Requests frames in ordinary memory, which every desktop supports. A few frames per second are enough.
    private void Connect(uint stream)
    {
        const uint
            formatObject = 0x40003,
            mediaType = 1,
            video = 2,
            mediaSubtype = 2,
            raw = 1,
            max = 16384,
            perSecond = 15;
        var format = new Pod(formatObject, ListOfFormats)
            .With(mediaType, Pod.Id, video)
            .With(mediaSubtype, Pod.Id, raw)
            .With(FormatKey, Pod.Id, Pod.ChoiceKind.Any, Bgrx, Bgrx, Bgra, Rgbx, Rgba)
            .With(SizeKey, Pod.Rectangle, Pod.ChoiceKind.Range, 1920, 1080, 1, 1, max, max)
            .With(RateKey, Pod.Fraction, Pod.ChoiceKind.Range, perSecond, 1, 0, 1, 1000, 1)
            .With(MaxRateKey, Pod.Fraction, Pod.ChoiceKind.Range, perSecond, 1, 1, 1, perSecond, 1)
            .ToBytes();

        const int input = 0, connectItself = 1, openMemory = 4;
        fixed (byte* first = format)
        {
            var all = first;
            if (pw_stream_connect(_stream, input, stream, connectItself | openMemory, &all, 1) < 0)
            {
                throw new InvalidOperationException("PipeWire does not give the screen.");
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void StateChanged(nint self, int before, int now, byte* error)
    {
        const int failed = -1;
        if (now == failed)
        {
            ErrorLog.Once(
                "Screen for the light", new IOException($"PipeWire: {Marshal.PtrToStringUTF8((nint)error)}"));
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void ParamChanged(nint self, uint id, byte* pod)
    {
        if (id != ChosenFormat || pod == null) return;

        RunSafely(self,
            video => video.OnFormat(new ReadOnlySpan<byte>(pod, Pod.GetSize(new ReadOnlySpan<byte>(pod, 8)))));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Process(nint self) => RunSafely(self, video => video.DequeueNewest());

    // Exceptions must not reach native code, because that would crash the app.
    private static void RunSafely(nint self, Action<PipeWireVideo> action)
    {
        try
        {
            action((PipeWireVideo)GCHandle.FromIntPtr(self).Target!);
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Screen for the light", ex);
        }
    }

    private void OnFormat(ReadOnlySpan<byte> format)
    {
        if (Pod.Find(format, SizeKey) is not [var width, var height]) return;

        (_width, _height) = ((int)width, (int)height);
        _isRedFirst = Pod.Find(format, FormatKey) is [Rgbx or Rgba, ..];

        // Exclude DMA buffers, which the CPU cannot read directly.
        const uint buffersObject = 0x40004, memoryKind = 6, plainMemory = 1 << 1, sharedMemory = 1 << 2;
        var buffers = new Pod(buffersObject, Buffers)
            .With(memoryKind, Pod.Int, Pod.ChoiceKind.Flags, plainMemory | sharedMemory)
            .ToBytes();
        fixed (byte* first = buffers)
        {
            var all = first;
            pw_stream_update_params(_stream, &all, 1);
        }
    }

    private void DequeueNewest()
    {
        StreamBuffer* newest = null;
        while (pw_stream_dequeue_buffer(_stream) is var next && next != null)
        {
            if (newest != null)
            {
                pw_stream_queue_buffer(_stream, newest);
            }

            newest = next;
        }

        if (newest == null) return;

        try
        {
            ReadFrame(newest->Buffer);
        }
        finally
        {
            pw_stream_queue_buffer(_stream, newest);
        }
    }

    private void ReadFrame(PlainBuffer* buffer)
    {
        if (buffer->Count == 0 || buffer->Data->Memory == null || _width == 0) return;

        const int broken = 1;
        var data = buffer->Data;
        var chunk = data->Chunk;
        var size = (long)chunk->Stride * _height;
        if ((chunk->Flags & broken) != 0 || chunk->Size == 0 || chunk->Stride < _width * 4) return;
        if (chunk->Offset + size > data->MaxSize) return;

        var pixels = new ReadOnlySpan<byte>((byte*)data->Memory + chunk->Offset, (int)size);
        _see(new TinyPicture(pixels, _width, _height, chunk->Stride, _isRedFirst));
    }

    /// <summary>No callbacks are invoked after this returns.</summary>
    public void Dispose()
    {
        if (_loop != 0)
        {
            pw_thread_loop_stop(_loop);
        }

        if (_stream != 0)
        {
            pw_stream_destroy(_stream);
        }

        if (_core != 0)
        {
            pw_core_disconnect(_core);
        }

        if (_context != 0)
        {
            pw_context_destroy(_context);
        }

        if (_loop != 0)
        {
            pw_thread_loop_destroy(_loop);
        }

        NativeMemory.Free(_events);
        NativeMemory.Free(_hook);
        _self.Free();
    }

    // pw_stream_events. Unused callbacks are null.
    [StructLayout(LayoutKind.Sequential)]
    private struct Events
    {
        public uint Version;
        public nint Destroy;
        public delegate* unmanaged[Cdecl]<nint, int, int, byte*, void> StateChanged;
        public nint ControlInfo, IoChanged;
        public delegate* unmanaged[Cdecl]<nint, uint, byte*, void> ParamChanged;
        public nint AddBuffer, RemoveBuffer;
        public delegate* unmanaged[Cdecl]<nint, void> Process;
        public nint Drained, Command, TriggerDone;
    }

    // Only the first fields, like the structs below.
    [StructLayout(LayoutKind.Sequential)]
    private struct StreamBuffer
    {
        public PlainBuffer* Buffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PlainBuffer
    {
        public uint MetaCount, Count;
        public nint Meta;
        public BufferData* Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BufferData
    {
        public uint Kind, Flags;
        public long File;
        public uint MapOffset, MaxSize;
        public void* Memory;
        public Chunk* Chunk;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Chunk
    {
        public uint Offset, Size;
        public int Stride, Flags;
    }

    [LibraryImport(Library)]
    private static partial void pw_init(nint count, nint arguments);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint pw_thread_loop_new(string name, nint properties);

    [LibraryImport(Library)]
    private static partial nint pw_thread_loop_get_loop(nint loop);

    [LibraryImport(Library)]
    private static partial int pw_thread_loop_start(nint loop);

    [LibraryImport(Library)]
    private static partial void pw_thread_loop_stop(nint loop);

    [LibraryImport(Library)]
    private static partial void pw_thread_loop_lock(nint loop);

    [LibraryImport(Library)]
    private static partial void pw_thread_loop_unlock(nint loop);

    [LibraryImport(Library)]
    private static partial void pw_thread_loop_destroy(nint loop);

    [LibraryImport(Library)]
    private static partial nint pw_context_new(nint loop, nint properties, nuint extra);

    [LibraryImport(Library)]
    private static partial void pw_context_destroy(nint context);

    [LibraryImport(Library)]
    private static partial nint pw_context_connect_fd(nint context, int file, nint properties, nuint extra);

    [LibraryImport(Library)]
    private static partial int pw_core_disconnect(nint core);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint pw_properties_new_string(string text);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint pw_stream_new(nint core, string name, nint properties);

    [LibraryImport(Library)]
    private static partial void pw_stream_add_listener(nint stream, void* hook, Events* events, nint data);

    [LibraryImport(Library)]
    private static partial int pw_stream_connect(
        nint stream, int direction, uint target, int flags, byte** parameters, uint count);

    [LibraryImport(Library)]
    private static partial int pw_stream_update_params(nint stream, byte** parameters, uint count);

    [LibraryImport(Library)]
    private static partial StreamBuffer* pw_stream_dequeue_buffer(nint stream);

    [LibraryImport(Library)]
    private static partial int pw_stream_queue_buffer(nint stream, StreamBuffer* buffer);

    [LibraryImport(Library)]
    private static partial void pw_stream_destroy(nint stream);
}
