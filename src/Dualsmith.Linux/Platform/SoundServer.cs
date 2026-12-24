// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;

namespace Dualsmith.Platform;

/// <param name="Card">Number of the sound card, empty for virtual devices.</param>
/// <param name="ListensToOutput">Monitor of an output instead of a microphone.</param>
internal sealed record SoundDevice(string Name, string Description, string Card, byte Channels, bool ListensToOutput);

internal delegate void SamplesArrived(ReadOnlySpan<short> samples);

/// <summary>Connection to the sound server, shared by the whole app.</summary>
internal sealed unsafe class SoundServer
{
    private static readonly Lock Making = new();
    private static SoundServer? _current;

    private readonly nint _loop, _context;
    private volatile string _defaultOutput = "";

    /// <summary>Null while no sound server is available. May become available later.</summary>
    public static SoundServer? Current
    {
        get
        {
            lock (Making)
            {
                if (_current is { IsAlive: true }) return _current;

                _current?.Close();
                _current = null;

                try
                {
                    var made = new SoundServer();
                    if (made.IsAlive)
                    {
                        return _current = made;
                    }

                    made.Close();
                }
                catch (DllNotFoundException)
                {
                    // No sound server.
                }

                return null;
            }
        }
    }

    private SoundServer()
    {
        _loop = Pulse.NewLoop();
        _context = Pulse.NewContext(Pulse.GetApi(_loop), "Dualsmith");
        Pulse.WhenContextChanges(_context, &Signal, _loop);
        Pulse.StartLoop(_loop);
        using var _ = Locked();

        if (Pulse.Connect(_context, 0, Pulse.NoAutospawn, 0) < 0) return;

        const int failed = 5;
        while (Pulse.StateOfContext(_context) is not Pulse.ContextReady and < failed)
        {
            Pulse.Wait(_loop);
        }

        if (Pulse.StateOfContext(_context) == Pulse.ContextReady)
        {
            var self = GCHandle.Alloc(this);
            WaitFor(Pulse.GetServerInfo(_context, &OnServerInfoAndSignal, GCHandle.ToIntPtr(self)));
            self.Free();
        }
    }

    private bool IsAlive
    {
        get
        {
            using var _ = Locked();
            return Pulse.StateOfContext(_context) == Pulse.ContextReady;
        }
    }

    // Only closed when it is no longer used, because streams still refer to a lost connection.
    private void Close()
    {
        using (Locked())
        {
            Pulse.Disconnect(_context);
        }
    }

    /// <summary>Name of the default output, empty if there is none.</summary>
    public string DefaultOutput
    {
        get
        {
            // Asynchronous, because callers must not block. The next call returns the result.
            using var _ = Locked();
            // Freed in the callback.
            var self = GCHandle.Alloc(this);

            var operation = Pulse.GetServerInfo(_context, &OnServerInfo, GCHandle.ToIntPtr(self));
            if (operation == 0)
            {
                self.Free();
            }
            else
            {
                Pulse.FreeOperation(operation);
            }

            return _defaultOutput;
        }
    }

    public List<SoundDevice> Outputs() =>
        QueryList<SoundDevice>(data => Pulse.GetSinkInfoList(_context, &OnDeviceInfo, data));

    public List<SoundDevice> Sources() =>
        QueryList<SoundDevice>(data => Pulse.GetSourceInfoList(_context, &OnDeviceInfo, data));

    /// <summary>Active playback streams with their processes.</summary>
    public List<(uint Number, int Process)> Playing() =>
        QueryList<(uint, int)>(data => Pulse.GetSinkInputInfoList(_context, &OnStreamInfo, data));

    private List<T> QueryList<T>(Func<nint, nint> ask)
    {
        var answer = new Answer<T>(_loop);
        var data = GCHandle.Alloc(answer);

        try
        {
            using var _ = Locked();
            WaitFor(ask(GCHandle.ToIntPtr(data)));
        }
        finally
        {
            data.Free();
        }

        return answer.Found;
    }

    private sealed record Answer<T>(nint Loop)
    {
        public List<T> Found { get; } = [];
    }

    /// <param name="device">Device name.</param>
    /// <param name="maySleep">
    /// Allow the device to be suspended while nothing else uses it. No data arrives then.
    /// </param>
    public SoundStream Record(string device, byte channels, SamplesArrived arrived, bool maySleep)
    {
        var sizes = GetParts(channels);
        var flags = Pulse.DoNotMove | Pulse.AdjustLatency | (maySleep ? Pulse.MaySleep : 0);

        return new SoundStream(_loop, _context, channels, arrived, s => Pulse.Record(s, device, sizes, flags));
    }

    /// <summary>Records a single playback stream.</summary>
    /// <param name="playing">Stream index from <see cref="Playing"/>.</param>
    public SoundStream RecordPlaying(uint playing, SamplesArrived arrived) => new(
        _loop, _context, 2, arrived, s => Pulse.SetMonitorStream(s, playing) < 0 ? -1 : Pulse.Record(
            s, null, GetParts(2), Pulse.DoNotMove | Pulse.AdjustLatency));

    // Transfers audio in chunks of 10 ms.
    private static Pulse.BufferSizes GetParts(byte channels) => new()
    {
        Fragment = 48000u / 100 * channels * sizeof(short)
    };

    /// <summary>Plays on the default output.</summary>
    public SoundStream Play(byte channels) => Play(null, channels, 0);

    /// <summary>Plays on a specific output.</summary>
    public SoundStream PlayOn(SoundDevice device, byte channels)
    {
        // The other channels of a controller are its motors and must stay silent. A speaker-only device has a single
        // channel that needs both.
        const int leftAndRight = 2;
        return Play(device.Name, channels, Pulse.DoNotMove | (device.Channels > leftAndRight ? Pulse.NoRemix : 0));
    }

    /// <summary>
    /// Opens all four channels of a controller, two of which are the motors. Use with
    /// <see cref="SoundStream.WriteIfRoom"/>.
    /// </summary>
    public SoundStream PlayOnMotors(SoundDevice device)
    {
        const uint block = 512 * 4 * sizeof(short);
        var sizes = new Pulse.BufferSizes { Target = 4 * block, BeforeStart = 2 * block };
        var map = Pulse.ChannelMap.OfController();

        return new SoundStream(
            _loop, _context, 4, null,
            s => Pulse.Play(s, device.Name, sizes, Pulse.DoNotMove | Pulse.NoRemix | Pulse.AdjustLatency, 0, 0),
            &map);
    }

    private SoundStream Play(string? device, byte channels, uint flags)
    {
        var sizes = new Pulse.BufferSizes();
        return new SoundStream(_loop, _context, channels, null, s => Pulse.Play(s, device, sizes, flags, 0, 0));
    }

    private void WaitFor(nint operation)
    {
        if (operation == 0) return;

        while (Pulse.StateOfOperation(operation) == Pulse.Running)
        {
            Pulse.Wait(_loop);
        }

        Pulse.FreeOperation(operation);
    }

    private LoopLock Locked() => new(_loop);

    [UnmanagedCallersOnly]
    private static void Signal(nint context, nint loop) => Pulse.Signal(loop, 0);

    [UnmanagedCallersOnly]
    private static void OnServerInfo(nint context, Pulse.ServerInfo* info, nint data)
    {
        var handle = GCHandle.FromIntPtr(data);
        OnData(info, (SoundServer)handle.Target!);
        handle.Free();
    }

    [UnmanagedCallersOnly]
    private static void OnServerInfoAndSignal(nint context, Pulse.ServerInfo* info, nint data)
    {
        var server = (SoundServer)GCHandle.FromIntPtr(data).Target!;
        OnData(info, server);
        Pulse.Signal(server._loop, 0);
    }

    private static void OnData(Pulse.ServerInfo* info, SoundServer server) =>
        server._defaultOutput = info == null ? "" : Pulse.Text(info->DefaultOutput);

    [UnmanagedCallersOnly]
    private static void OnDeviceInfo(nint context, Pulse.DeviceInfo* info, int isLast, nint data)
    {
        var answer = (Answer<SoundDevice>)GCHandle.FromIntPtr(data).Target!;
        if (isLast != 0)
        {
            Pulse.Signal(answer.Loop, 0);
            return;
        }

        answer.Found.Add(new SoundDevice(
            Pulse.Text(info->Name),
            Pulse.Text(info->Description),
            Pulse.GetProperty(info->Properties, "alsa.card"),
            info->Channels,
            info->Monitored != Pulse.None));
    }

    [UnmanagedCallersOnly]
    private static void OnStreamInfo(nint context, Pulse.PlayingInfo* info, int isLast, nint data)
    {
        var answer = (Answer<(uint, int)>)GCHandle.FromIntPtr(data).Target!;
        if (isLast != 0)
        {
            Pulse.Signal(answer.Loop, 0);
            return;
        }

        int.TryParse(Pulse.GetProperty(info->Properties, "application.process.id"), out var process);
        answer.Found.Add((info->Number, process));
    }
}

/// <summary>Holds the lock of the library's main loop.</summary>
internal readonly ref struct LoopLock
{
    private readonly nint _loop;

    public LoopLock(nint loop)
    {
        _loop = loop;
        Pulse.Lock(loop);
    }

    public void Dispose() => Pulse.Unlock(_loop);
}

/// <summary>A recording or playback stream.</summary>
internal sealed unsafe class SoundStream : IDisposable
{
    private readonly nint _loop, _stream;
    private readonly SamplesArrived? _arrived;
    private readonly GCHandle _self;
    private bool _isClosed;

    /// <param name="map">Null for the default layout.</param>
    public SoundStream(
        nint loop, nint context, byte channels, SamplesArrived? arrived, Func<nint, int> connect,
        Pulse.ChannelMap* map = null)
    {
        (_loop, _arrived) = (loop, arrived);
        _self = GCHandle.Alloc(this);
        using var _ = new LoopLock(loop);
        _stream = Pulse.NewStream(context, "Dualsmith", Pulse.SampleSpec.From(channels), map);
        // The server is gone.
        if (_stream == 0) return;

        Pulse.WhenStreamChanges(_stream, &Signal, loop);
        if (arrived != null)
        {
            Pulse.SetReadCallback(_stream, &OnData, GCHandle.ToIntPtr(_self));
        }

        connect(_stream);
    }

    /// <summary>The device or the server is gone.</summary>
    public bool IsBroken
    {
        get
        {
            using var _ = new LoopLock(_loop);
            return !IsUsable;
        }
    }

    private bool IsUsable => !_isClosed && _stream != 0 && Pulse.StateOfStream(_stream) is > 0 and <= Pulse.StreamReady;

    /// <summary>Blocks until all samples are written.</summary>
    /// <returns>False if playback has failed.</returns>
    public bool Write(ReadOnlySpan<short> samples)
    {
        using var _ = new LoopLock(_loop);
        while (IsUsable && Pulse.StateOfStream(_stream) != Pulse.StreamReady)
        {
            Pulse.Wait(_loop);
        }

        if (!IsUsable) return false;

        fixed (short* data = samples)
        {
            return Pulse.Write(_stream, data, (nuint)samples.Length * sizeof(short), 0, 0, 0) == 0;
        }
    }

    /// <summary>
    /// Drops samples that do not fit in the server's buffer. Exceeding it would stall the stream permanently.
    /// </summary>
    /// <returns>False if playback has failed.</returns>
    public bool WriteIfRoom(ReadOnlySpan<short> samples)
    {
        var bytes = (nuint)samples.Length * sizeof(short);
        using var _ = new LoopLock(_loop);
        if (!IsUsable) return false;
        if (Pulse.StateOfStream(_stream) != Pulse.StreamReady || Pulse.GetWritableSize(_stream) < bytes) return true;

        fixed (short* data = samples)
        {
            return Pulse.Write(_stream, data, bytes, 0, 0, 0) == 0;
        }
    }

    /// <summary>Blocks until everything has been played.</summary>
    public void WaitForEnd()
    {
        using var _ = new LoopLock(_loop);
        if (!IsUsable) return;

        var operation = Pulse.Drain(_stream, &OnDrained, _loop);
        while (operation != 0 && IsUsable && Pulse.StateOfOperation(operation) == Pulse.Running)
        {
            Pulse.Wait(_loop);
        }

        if (operation != 0)
        {
            Pulse.FreeOperation(operation);
        }
    }

    public void Dispose()
    {
        using (new LoopLock(_loop))
        {
            if (_isClosed) return;

            _isClosed = true;
            if (_stream != 0)
            {
                Pulse.SetReadCallback(_stream, null, 0);
                Pulse.WhenStreamChanges(_stream, null, 0);
                Pulse.CloseStream(_stream);
                Pulse.FreeStream(_stream);
            }

            // Wake up a thread that waits for the end.
            Pulse.Signal(_loop, 0);
        }

        _self.Free();
    }

    [UnmanagedCallersOnly]
    private static void Signal(nint stream, nint loop) => Pulse.Signal(loop, 0);

    [UnmanagedCallersOnly]
    private static void OnDrained(nint stream, int worked, nint loop) => Pulse.Signal(loop, 0);

    [UnmanagedCallersOnly]
    private static void OnData(nint stream, nuint length, nint data)
    {
        var self = (SoundStream)GCHandle.FromIntPtr(data).Target!;
        while (Pulse.Peek(stream, out var samples, out var bytes) == 0 && bytes > 0)
        {
            // A null pointer indicates a gap without data.
            if (samples != 0)
            {
                self._arrived!(new ReadOnlySpan<short>((void*)samples, (int)bytes / sizeof(short)));
            }

            Pulse.Drop(stream);
        }
    }
}
