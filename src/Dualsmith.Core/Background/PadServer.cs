// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Remote;

namespace Dualsmith.Core.Background;

/// <summary>What the background process provides to a window besides the controllers.</summary>
internal interface IWindowHost
{
    bool IsNew { get; }

    /// <summary>Changes whenever the settings may have changed.</summary>
    long SettingsMark { get; }

    JsonObject Settings { get; }
    void Merge(JsonObject patch);
    BackgroundState State { get; }
    IReadOnlyList<HistoryNews> Histories { get; }

    /// <summary>Runs commands in the order they were sent. Long operations continue in the returned task.</summary>
    Task<PadAnswer> Execute(WindowOrder order);

    /// <summary>Stops everything that was started by the closed window.</summary>
    void OnWindowClosed();
}

/// <summary>
/// Server side of the connection to the window process. Forwards input reports, settings and events, and executes
/// commands from the window.
/// </summary>
/// <param name="all">All connections, including the unused one of a controller connected twice.</param>
/// <param name="launch">
/// Starts a window process, which receives the pending events. True if the window is visible immediately. The number is
/// passed to <see cref="OnLaunchEnded"/>.
/// </param>
internal sealed class PadServer(
    Func<IReadOnlyList<DualSenseDevice>> all, string path, IWindowHost? host = null, Action<bool, int>? launch = null,
    int version = RemoteProtocol.Version) : IDisposable
{
    private const int NewsMs = 100, LookMs = 1000, StartMs = 15_000;

    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _lock = new();
    private readonly List<WindowEvent> _waiting = [];
    private Session? _window;
    private long _launched = -StartMs;
    private int _launches;
    private LinkPlace? _place;

    public void Start()
    {
        var place = _place = LinkPlace.Create(path);
        Task.Run(() => Accept(place));
    }

    /// <summary>Call when controllers or settings have changed.</summary>
    public void Refresh()
    {
        lock (_lock)
        {
            _window?.Refresh();
        }
    }

    public bool HasWindow
    {
        get { lock (_lock) return _window != null; }
    }

    /// <summary>Sends an event to the window and starts one if necessary.</summary>
    public void Notify(WindowEvent e)
    {
        lock (_lock)
        {
            if (_window is { IsLeaving: false } window)
            {
                window.Notify(e);
                return;
            }

            // A second click on the icon while the window is starting must not close it again.
            if (e.What is EventKind.Show or EventKind.Popup or EventKind.Prepare)
            {
                _waiting.RemoveAll(w => w.What == e.What);
            }

            _waiting.Add(e);
            if (_window == null)
            {
                Launch();
            }
        }
    }

    /// <summary>Sends an event only if a window is open. A new window gets the current state anyway.</summary>
    public void NotifyIfOpen(WindowEvent e)
    {
        lock (_lock)
        {
            _window?.Notify(e);
        }
    }

    private void Launch()
    {
        // Already starting.
        if (launch == null || Environment.TickCount64 - _launched < StartMs) return;

        _launched = Environment.TickCount64;
        launch(
            _waiting.Any(e => e.What is EventKind.Show or EventKind.ShowMinimized or EventKind.Toggle), ++_launches);
    }

    /// <summary>A launched process has exited.</summary>
    /// <returns>True if it was the most recent one.</returns>
    public bool OnLaunchEnded(int number)
    {
        lock (_lock)
        {
            // The next one is already starting and will receive the events.
            if (number != _launches) return false;

            _launched = -StartMs;
            if (_window == null)
            {
                // Failed to start, and the events would be outdated later.
                _waiting.Clear();
            }

            return true;
        }
    }

    private async Task Accept(LinkPlace place)
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var stream = await place.Accept(_stop.Token);
                _ = Task.Run(() => Serve(stream));
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (Exception ex) when (ex is SocketException or IOException)
            {
                // The window is already gone.
            }
        }
    }

    private async Task Serve(Stream stream)
    {
        using var channel = new RemoteChannel(stream);
        var session = new Session(this, channel);
        try
        {
            await channel.Send(new Hello(version, Link.App, [], false), RemoteJson.Default.Hello, _stop.Token);
            await session.SendInitialState(_stop.Token);
            lock (_lock)
            {
                _window = session;
                _launched = -StartMs;
                SendPending(session);
            }

            await session.Run(_stop.Token);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException
            or ObjectDisposedException)
        {
            // The window was closed.
        }
        catch (Exception ex)
        {
            // The controllers do not depend on it.
            ErrorLog.Once("The window", ex);
        }
        finally
        {
            var wasLast = false;
            lock (_lock)
            {
                if (_window == session)
                {
                    _window = null;
                    wasLast = true;
                    if (_waiting.Count > 0 && !_stop.IsCancellationRequested)
                    {
                        Launch();
                    }
                }
            }

            if (wasLast)
            {
                host?.OnWindowClosed();
            }
        }
    }

    private void SendPending(Session session)
    {
        _waiting.ForEach(session.Notify);
        _waiting.Clear();
    }

    // The window wants to exit because it is hidden. Further events are kept for the next window. heard: number of
    // events received by the window. Returns false if there are unread events, so the window must stay.
    private bool TryLeave(Session session, int heard)
    {
        lock (_lock)
        {
            return session.IsLeaving = heard == session.Told;
        }
    }

    /// <summary>Asks the window to close and waits briefly.</summary>
    public async Task End()
    {
        NotifyIfOpen(new(EventKind.Quit));
        for (var i = 0; i < 100 && HasWindow; i++)
        {
            await Task.Delay(20);
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _place?.Dispose();
    }

    // Connection to one window.
    private sealed class Session(PadServer server, RemoteChannel channel)
    {
        private static int _numbers;

        private readonly SemaphoreSlim _changed = new(1);
        private readonly Dictionary<int, Watched> _pads = [];
        private readonly Channel<WindowEvent> _events = Channel.CreateUnbounded<WindowEvent>();

        // The settings as last sent to the window.
        private readonly Lock _settingsLock = new();
        private JsonObject _settings = [];
        private long _done;
        private long _mark = -1, _looked;
        private string _state = "";
        private readonly SemaphoreSlim _telling = new(1);
        private readonly Dictionary<string, object> _histories = [];

        // Drops old reports if the window is blocked, so that the controller never waits.
        private readonly Channel<Report> _reports = Channel.CreateBounded<Report>(new BoundedChannelOptions(500)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });

        public bool IsLeaving { get; set; }

        /// <summary>Number of events queued for this window, including those not delivered yet.</summary>
        public int Told { get; private set; }

        public void Refresh() => _changed.Release();

        public void Notify(WindowEvent e)
        {
            Told++;
            _events.Writer.TryWrite(e);
            Refresh();
        }

        private Task Send(FromBackground message, CancellationToken stop) =>
            channel.Send(message, LinkJson.Default.FromBackground, stop);

        public async Task SendInitialState(CancellationToken stop)
        {
            if (server.Host is not { } host) return;

            _settings = host.Settings;
            await Send(new(Welcome: new((JsonObject)_settings.DeepClone(), host.State, host.IsNew)), stop);
        }

        public async Task Run(CancellationToken stop)
        {
            using var either = CancellationTokenSource.CreateLinkedTokenSource(stop);
            Task[] all = [Follow(either.Token), SendReports(either.Token), Listen(either.Token)];
            try
            {
                await await Task.WhenAny(all);
            }
            finally
            {
                await either.CancelAsync();
                // The first exception was already reported.
                await Task.WhenAll(all).ContinueWith(t => t.Exception, TaskScheduler.Default);
                lock (_pads)
                {
                    foreach (var pad in _pads.Values)
                    {
                        pad.Dispose();
                    }
                }
            }
        }

        private async Task Follow(CancellationToken stop)
        {
            while (true)
            {
                await _changed.WaitAsync(server.Host == null ? Timeout.Infinite : NewsMs, stop);
                while (_changed.Wait(0, stop))
                {
                    // Combine multiple changes.
                }

                // Events may refer to the settings, so take them before the settings and send them afterwards.
                List<WindowEvent> events = [];
                while (_events.Reader.TryRead(out var e))
                {
                    events.Add(e);
                }

                if (server.Host is { } host)
                {
                    await SendSettings(host, stop);
                    await SendState(host, stop);
                    await SendHistories(host, stop);
                }

                await SendPads(stop);
                foreach (var e in events)
                {
                    await Send(new(Event: e), stop);
                }
            }
        }

        private Task SendSettings(IWindowHost host, CancellationToken stop)
        {
            lock (_settingsLock)
            {
                // Comparing everything is expensive, and some values change without being saved, so do it periodically.
                var mark = host.SettingsMark;
                if (mark == _mark && Environment.TickCount64 - _looked < LookMs) return Task.CompletedTask;

                (_mark, _looked) = (mark, Environment.TickCount64);
                var now = host.Settings;
                var patch = SettingsPatch.GetChanges(_settings, now);
                if (patch.Count == 0) return Task.CompletedTask;

                _settings = now;
                return Send(new(Settings: patch, Done: _done), stop);
            }
        }

        private async Task SendState(IWindowHost host, CancellationToken stop)
        {
            await _telling.WaitAsync(stop);
            try
            {
                var state = host.State;
                var text = JsonSerializer.Serialize(state, LinkJson.Default.BackgroundState);
                if (text != _state)
                {
                    _state = text;
                    await Send(new(State: state), stop);
                }
            }
            finally
            {
                _telling.Release();
            }
        }

        private async Task SendHistories(IWindowHost host, CancellationToken stop)
        {
            foreach (var news in host.Histories)
            {
                var h = news.History;
                // Updated lists are new instances.
                object mark = (h.Battery, h.Sticks, h.Now?.Percent, (int)(h.Now?.Minutes ?? 0));
                if (mark.Equals(_histories.GetValueOrDefault(news.Key))) continue;

                _histories[news.Key] = mark;
                await Send(new(History: news), stop);
            }
        }

        private async Task SendPads(CancellationToken stop)
        {
            var now = server.GetDevices();
            Watched[] known;
            lock (_pads)
            {
                known = [.. _pads.Values];
            }

            foreach (var gone in known.Where(p => !now.Contains(p.Device)))
            {
                lock (_pads)
                {
                    _pads.Remove(gone.Number);
                }

                gone.Dispose();
                await Send(new(Gone: gone.Number), stop);
            }

            foreach (var device in now.Except(known.Select(p => p.Device)))
            {
                var pad = new Watched(Interlocked.Increment(ref _numbers), device, _reports.Writer);
                lock (_pads)
                {
                    _pads[pad.Number] = pad;
                }

                await Send(new(Came: pad.About), stop);
                // Register the controller before its first report.
                pad.Start();
            }
        }

        private async Task SendReports(CancellationToken stop)
        {
            List<Report> together = [];
            while (true)
            {
                await Task.Delay(Link.TogetherMs, stop);
                while (_reports.Reader.TryRead(out var report))
                {
                    together.Add(report);
                }

                if (together.Count == 0)
                {
                    // No controller connected, or it is silent.
                    await _reports.Reader.WaitToReadAsync(stop);
                    continue;
                }

                await channel.Send(Link.Reports, Pack(together), stop);
                together.Clear();
            }
        }

        private static byte[] Pack(List<Report> reports)
        {
            var message = new byte[reports.Sum(r => Link.HeadLength + r.Data.Length)];
            var to = message.AsSpan();
            foreach (var (pad, kind, at, data) in reports)
            {
                BinaryPrimitives.WriteInt32LittleEndian(to, pad);
                to[4] = kind;
                BinaryPrimitives.WriteInt64LittleEndian(to[5..], at);
                BinaryPrimitives.WriteInt32LittleEndian(to[13..], data.Length);
                data.CopyTo(to[Link.HeadLength..]);
                to = to[(Link.HeadLength + data.Length)..];
            }

            return message;
        }

        private async Task Listen(CancellationToken stop)
        {
            while (true)
            {
                var (kind, payload) = await channel.Read(stop, Link.LongestMessage);
                if (kind != RemoteChannel.Json) continue;

                var m = JsonSerializer.Deserialize(payload, LinkJson.Default.FromWindow);
                if (m?.Settings is { } news && server.Host is { } host)
                {
                    lock (_settingsLock)
                    {
                        host.Merge(news.Patch);
                        SettingsPatch.ApplyTo(news.Patch, _settings);
                        _done = news.Number;
                    }
                }

                if (m?.Order is { } order)
                {
                    var doing = Execute(order);
                    _ = Answer(order.Id, () => doing, stop);
                }

                if (m?.Question is { } question)
                {
                    // Answers can take a while over Bluetooth, so do not block other requests.
                    _ = Task.Run(() => Answer(question.Id, () => Task.FromResult(Execute(question)), stop), stop);
                }
            }
        }

        private async Task<PadAnswer> Execute(WindowOrder order)
        {
            if (order.What == OrderKind.Leave) return new(order.Id, server.TryLeave(this, order.Value));
            if (server.Host is not { } host) return new(order.Id, false);

            var answer = await host.Execute(order);
            if (order.Id != 0)
            {
                // The requester checks the state when its request completes.
                await SendState(host, CancellationToken.None);
            }

            return answer;
        }

        private PadAnswer Execute(PadQuestion q)
        {
            Watched? pad;
            lock (_pads)
            {
                pad = _pads.GetValueOrDefault(q.Pad);
            }

            return pad?.Execute(q) ?? new(q.Id, false);
        }

        private async Task Answer(long id, Func<Task<PadAnswer>> work, CancellationToken stop)
        {
            PadAnswer answer;
            try
            {
                answer = await work();
            }
            catch (Exception ex)
            {
                // Disconnected in the meantime.
                ErrorLog.Once("What the window wanted", ex);
                answer = new(id, false);
            }

            if (id == 0) return;

            try
            {
                await Send(new(Answer: answer), stop);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException)
            {
                // The window was closed.
            }
        }
    }

    private IWindowHost? Host => host;
    private IReadOnlyList<DualSenseDevice> GetDevices() => all();

    // Data: must not be modified afterwards.
    private readonly record struct Report(int Pad, byte Kind, long At, byte[] Data);

    // A controller being forwarded to a window.
    private sealed class Watched(
        int number, DualSenseDevice device, ChannelWriter<Report> reports) : IDisposable
    {
        private byte[]? _output;
        private bool _isPaused, _listens;

        public int Number => number;
        public DualSenseDevice Device => device;

        public LinkedPad About => new(
            number,
            device.Path,
            device.InstanceId,
            device.ContainerId,
            device.IsDemo,
            device.VendorId,
            device.ProductId,
            device.VersionNumber,
            device.UsagePage,
            device.Usage,
            device.InputReportLength,
            device.OutputReportLength,
            device.FeatureReportLength,
            device.Manufacturer,
            device.Product,
            device.HidSerial,
            device.LinkHistory.After(0, out _));

        public void Start()
        {
            device.InputReceived += SendReports;
            device.DamagedReceived += SendDamaged;
        }

        // The window counts damaged reports too.
        private void SendDamaged(long at, byte[] report) => reports.TryWrite(new(number, Link.Input, at, report));

        private void SendReports(DualSenseDevice d, InputState s)
        {
            var output = d.LastOutputReport;
            if (output.Length > 0 && !ReferenceEquals(output, _output))
            {
                _output = output;
                reports.TryWrite(new(number, Link.Output, s.ReceivedTicks, output));
            }

            reports.TryWrite(new(number, Link.Input, s.ReceivedTicks, d.LastRawReport));
        }

        private void SendMicrophone(ReadOnlySpan<byte> frame) =>
            reports.TryWrite(new(number, Link.Microphone, 0, frame.ToArray()));

        public PadAnswer Execute(PadQuestion q)
        {
            var hid = device.Hid;
            switch (q.What)
            {
                case PadAsk.GetFeature:
                    var data = hid.GetFeature(q.Report);
                    return new(q.Id, data != null, data);
                case PadAsk.SetFeature:
                    return new(q.Id, q.Data is { Length: > 0 } report && hid.SetFeature(report));
                case PadAsk.Pause or PadAsk.PauseOutput:
                    _isPaused = true;
                    hid.Pause(features: q.What == PadAsk.Pause);
                    return new(q.Id, true);
                case PadAsk.Resume:
                    _isPaused = false;
                    hid.Resume();
                    return new(q.Id, true);
                case PadAsk.ListenOn or PadAsk.ListenOff:
                    Listen(q.What == PadAsk.ListenOn);
                    return new(q.Id, !_listens || device.IsMicrophoneOn);
                default:
                    return new(q.Id, false);
            }
        }

        private void Listen(bool on)
        {
            if (on == _listens) return;

            _listens = on;
            if (on)
            {
                device.MicrophoneReceived += SendMicrophone;
            }
            else
            {
                device.MicrophoneReceived -= SendMicrophone;
            }
        }

        public void Dispose()
        {
            device.InputReceived -= SendReports;
            device.DamagedReceived -= SendDamaged;
            Listen(false);
            if (_isPaused)
            {
                // The window that paused it is gone.
                device.Hid.Resume();
            }
        }
    }
}
