// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Dualsmith.Core.Remote;

namespace Dualsmith.Core.Background;

/// <summary>
/// Client side of the connection to the background process. Its controllers look like local ones to the rest of the
/// app. Also carries commands and settings.
/// </summary>
internal sealed class PadLink : IPadSearch
{
    private static readonly TimeSpan LongestAnswer = TimeSpan.FromSeconds(5), LongestOrder = TimeSpan.FromSeconds(30);

    private readonly RemoteChannel _channel;
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<FromWindow> _out = Channel.CreateUnbounded<FromWindow>(new() { SingleReader = true });
    private readonly ConcurrentDictionary<long, TaskCompletionSource<PadAnswer>> _questions = [];
    // Only used by the listening task.
    private readonly Dictionary<int, LinkPad> _pads = [];
    private readonly Lock _starting = new();
    private Task _written = Task.CompletedTask;
    private bool _started;
    private long _asked;

    public event Action<FoundPad>? Found;
    public event Action<string>? Lost;

    // Raised on a background thread.
    public event Action<JsonObject, long>? SettingsCame;
    public event Action<BackgroundState>? StateCame;
    public event Action<HistoryNews>? HistoryCame;
    public event Action<WindowEvent>? EventCame;

    /// <summary>Initial state for the window. Null in tests that only need controllers.</summary>
    public Welcome? Welcome { get; private init; }

    /// <summary>Latest state.</summary>
    public BackgroundState? State { get; private set; }

    /// <summary>Completes when the background process exits.</summary>
    public Task Closed { get; private set; } = Task.CompletedTask;

    /// <summary>Called before each command, to send pending settings first.</summary>
    public Action? BeforeOrder { get; set; }

    private PadLink(RemoteChannel channel) => _channel = channel;

    /// <summary>Throws <see cref="RemoteRefused"/> if the background process has a different version.</summary>
    public static async Task<PadLink> Connect(string path, CancellationToken stop, bool hasWelcome = true)
    {
        var stream = await LinkPlace.Open(path, stop);
        try
        {
            var channel = new RemoteChannel(stream);
            var hello = await channel.Read(RemoteJson.Default.Hello, stop);
            if (hello.Version != RemoteProtocol.Version || hello.Name != Link.App)
            {
                if (hasWelcome)
                {
                    await RequestRestart(channel, stop);
                }

                throw new RemoteRefused(RemoteError.OtherVersion, hello.Version);
            }

            if (!hasWelcome) return new PadLink(channel);

            var (_, payload) = await channel.Read(stop, Link.LongestMessage);
            var welcome = JsonSerializer.Deserialize(payload, LinkJson.Default.FromBackground)?.Welcome
                ?? throw new InvalidDataException();
            return new PadLink(channel) { Welcome = welcome, State = welcome.State };
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
    }

    // The app was updated while the old background process was running. Asks it to start the new version.
    private static async Task RequestRestart(RemoteChannel channel, CancellationToken stop)
    {
        await channel.Send(
            new FromWindow(Order: new(OrderKind.Restart)), LinkJson.Default.FromWindow, stop);
        try
        {
            while (true)
            {
                // Returns when the connection ends.
                await channel.Read(stop, Link.LongestMessage);
            }
        }
        catch (IOException)
        {
        }
    }

    public void Start()
    {
        lock (_starting)
        {
            if (_started) return;

            _started = true;
            _written = Task.Run(Write);
            Closed = Task.Run(Run);
        }
    }

    public bool IsGone(Win32Exception error) => true;

    private async Task Write()
    {
        try
        {
            await foreach (var message in _out.Reader.ReadAllAsync(_stop.Token))
            {
                await _channel.Send(message, LinkJson.Default.FromWindow, _stop.Token);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException
            or ObjectDisposedException)
        {
            // The background process or this window has exited.
        }
    }

    private async Task Run()
    {
        try
        {
            while (true)
            {
                var (kind, payload) = await _channel.Read(_stop.Token, Link.LongestMessage);
                if (kind == RemoteChannel.Json)
                {
                    Handle(JsonSerializer.Deserialize(payload, LinkJson.Default.FromBackground)!);
                }
                else if (kind == Link.Reports)
                {
                    Unpack(payload);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException
            or ObjectDisposedException)
        {
            // The background process or this window has exited.
        }
        catch (Exception ex)
        {
            ErrorLog.Once("The background process", ex);
        }
        finally
        {
            await _stop.CancelAsync();
            _channel.Dispose();
            foreach (var number in _pads.Keys.ToArray())
            {
                RemovePad(number);
            }
        }
    }

    private void Unpack(ReadOnlySpan<byte> from)
    {
        while (from.Length > 0)
        {
            var end = Link.HeadLength + BinaryPrimitives.ReadInt32LittleEndian(from[13..]);
            if (_pads.TryGetValue(BinaryPrimitives.ReadInt32LittleEndian(from), out var pad))
            {
                var at = BinaryPrimitives.ReadInt64LittleEndian(from[5..]);
                pad.Receive(from[4], at, from[Link.HeadLength..end].ToArray());
            }

            from = from[end..];
        }
    }

    private void Handle(FromBackground m)
    {
        if (m.Settings is { } settings)
        {
            SettingsCame?.Invoke(settings, m.Done);
        }

        if (m.State is { } state)
        {
            State = state;
            StateCame?.Invoke(state);
        }

        if (m.History is { } history)
        {
            HistoryCame?.Invoke(history);
        }

        if (m.Came is { } about)
        {
            var pad = _pads[about.Number] = new LinkPad(about, Request);
            Found?.Invoke(new FoundPad(about.Path, about.InstanceId, about.Container, () => pad));
        }

        if (m.Gone is { } number)
        {
            RemovePad(number);
        }

        if (m.Answer is { } answer && _questions.TryRemove(answer.Id, out var waiting))
        {
            waiting.TrySetResult(answer);
        }

        if (m.Event is { } e)
        {
            EventCame?.Invoke(e);
        }
    }

    private void RemovePad(int number)
    {
        if (!_pads.Remove(number, out var pad)) return;

        pad.Dispose();
        Lost?.Invoke(pad.Path);
    }

    private async Task<PadAnswer?> Send(Func<long, FromWindow> make, TimeSpan patience)
    {
        var id = Interlocked.Increment(ref _asked);
        var answer = new TaskCompletionSource<PadAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        _questions[id] = answer;
        try
        {
            _out.Writer.TryWrite(make(id));
            return await answer.Task.WaitAsync(patience, _stop.Token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException or ObjectDisposedException)
        {
            // The background process has exited.
            return null;
        }
        finally
        {
            _questions.TryRemove(id, out _);
        }
    }

    // Returns null if there is no response.
    private PadAnswer? Request(int pad, PadAsk what, byte report, byte[]? data) =>
        Task.Run(() => Send(id => new(new PadQuestion(id, pad, what, report, data)), LongestAnswer)).Result;

    public void Send(SettingsNews news) => _out.Writer.TryWrite(new(Settings: news));

    public void SendOrder(WindowOrder order)
    {
        BeforeOrder?.Invoke();
        _out.Writer.TryWrite(new(Order: order));
    }

    /// <summary>Completes when the command is done. Null if the background process has exited.</summary>
    public Task<PadAnswer?> SendOrderAndWait(WindowOrder order)
    {
        BeforeOrder?.Invoke();
        return Send(id => new(Order: order with { Id = id }), LongestOrder);
    }

    /// <summary>Flushes pending messages before the process exits.</summary>
    public void Flush()
    {
        _out.Writer.TryComplete();
        _written.Wait(TimeSpan.FromSeconds(1));
    }

    public void Dispose() => _stop.Cancel();
}
