// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Text.Json;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Remote;

/// <summary>Connection to one phone. Separate tasks handle requests and send updates.</summary>
/// <param name="edited">Called on a background thread when the phone has changed the settings of a controller.</param>
internal sealed class RemoteSession(IRemoteHost host, RemoteChannel channel, Action<IRemotePad> edited)
{
    private const int FrameMs = 16, SilentMs = 50, CheckMs = 200, IdleLiveMs = 1000, RestCheckMs = 2000;

    private readonly object _lock = new();
    private readonly StickTrack _track = new();
    private readonly SemaphoreSlim _fresh = new(0);

    // The controller requested by the phone.
    private volatile string? _wanted;
    private volatile bool _watch, _rests;
    private volatile RemoteTopic _topic;
    // Number of its last edit.
    private long _done;
    // Waiting for a message; needs the complete settings.
    private volatile bool _hurry, _again;
    // Has an operation in progress that must stop with the connection.
    private IRemotePad? _busy;

    // The last sent state, only used by the sending task.
    private IRemotePad? _pad;
    private IDisposable? _listening;
    private MotionTracker _motion = new();
    private RemotePad[] _pads = [];
    private RemoteState? _state;
    private RemoteGame[]? _games;
    private RemoteGyro? _gyro;
    private (object?, object?, object?)? _health;
    private RemoteUsage? _usage;
    private long _linkParts;
    private string? _overlay;
    private RemotePaint? _paint;
    private RemoteTopic _toldTopic;
    private Dictionary<string, string> _texts = [];
    private long _lastTalk, _nextFrame;

    // True if live state is streamed. The phone also uses it to measure the sticks.
    private bool IsLive => !_rests && (_watch || _topic == RemoteTopic.Sticks);

    public async Task Run(CancellationToken stop)
    {
        using var either = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var reading = Listen(either.Token);
        var writing = SendLoop(either.Token);

        try
        {
            await Task.WhenAny(reading, writing);
            await either.CancelAsync();
            await Task.WhenAll(reading, writing);
        }
        finally
        {
            StopTest();
        }
    }

    private void StopTest() => Interlocked.Exchange(ref _busy, null)?.StopTest();

    private IRemotePad? Find() =>
        (_wanted is { } id ? host.Pads.FirstOrDefault(p => p.About.Id == id) : null) ?? host.Selected;

    private async Task Listen(CancellationToken stop)
    {
        while (true)
        {
            var (kind, payload) = await channel.Read(stop);
            if (kind != RemoteChannel.Json
                || JsonSerializer.Deserialize(payload, RemoteJson.Default.FromPhone) is not { } m)
            {
                continue;
            }

            Remember(m);
            if (Find() is not { } pad) continue;

            ChangeSettings(pad, m);
            Execute(pad, m);
        }
    }

    // Stores what the message says about the phone and its pages, independent of the controller.
    private void Remember(FromPhone m)
    {
        _watch = m.Watch ?? _watch;
        _wanted = m.Pad ?? _wanted;

        if (m.Rest is { } rests)
        {
            _rests = rests;
            _hurry = true;
            SignalChange();
        }

        if (m.Topic is { } topic)
        {
            // Discard older data.
            _track.Drain();
            _topic = topic;
        }

        if (m.Overlay is { } overlay)
        {
            lock (_lock)
            {
                host.EditOverlay(overlay);
                _done = m.Number;
            }
        }

        if (m.Paint is { } paint)
        {
            lock (_lock)
            {
                host.Pads.FirstOrDefault(p => p.About.Id == m.EditOf)?.EditPaint(paint);
                _done = m.Number;
            }
        }
    }

    private void ChangeSettings(IRemotePad pad, FromPhone m)
    {
        if (m.Edit is { } edit)
        {
            Edit(pad, edit, m);
        }

        if (m.Game is { } game)
        {
            pad.SwitchGame(game);
        }

        if (m.Emulation is { } target)
        {
            pad.SwitchEmulation(target);
        }

        if (m.Profiles is { } profiles)
        {
            pad.EditProfiles(profiles);
            edited(pad);
        }
    }

    private void Execute(IRemotePad pad, FromPhone m)
    {
        if (m.Preview is { } light)
        {
            pad.Show(light);
        }

        if (m.Identify)
        {
            pad.Identify();
        }

        if (m.ResetLight)
        {
            pad.ResetLight();
        }

        if (m.Quiet)
        {
            StopTest();
        }

        if (m.Test != null || m.Tone != null || m.Gyro == GyroAction.Start)
        {
            Interlocked.Exchange(ref _busy, pad);
        }

        if (m.Test is { } test)
        {
            pad.Test(test);
        }

        if (m.Tone is { } tone)
        {
            pad.Play(tone);
        }

        if (m.Gyro is { } action)
        {
            pad.Calibrate(action);
        }

        if (m.Power is { } power)
        {
            pad.Switch(power);
        }

        if (m.ReadUsage)
        {
            pad.ReadUsage();
        }
    }

    private void Edit(IRemotePad pad, RemoteProfile edit, FromPhone m)
    {
        if (m.EditOf != pad.About.Id || m.EditGame != pad.Profile.ActiveGame)
        {
            // The edit was based on outdated data. The phone waits for a reply to it, so send the complete current
            // state.
            lock (_lock)
            {
                _done = m.Number;
                _again = true;
            }

            return;
        }

        if (edit.Calibration is { IsComplete: true } c
            && SoftwareCalibration.IsMeasured(pad.Profile)
            && !c.HasSameMeasurements(pad.Profile))
        {
            pad.BackUpCalibration();
        }

        var hidden = pad.Profile.Emulation.HideRealController;
        lock (_lock)
        {
            edit.CopyTo(pad.Profile);
            _done = m.Number;
        }

        pad.SettingsChanged(pad.Profile.Emulation.HideRealController != hidden);
        edited(pad);
    }

    private async Task SendLoop(CancellationToken stop)
    {
        long nextCheck = 0, nextLive = 0;
        try
        {
            while (true)
            {
                var now = Environment.TickCount64;
                if (now >= nextCheck || _hurry)
                {
                    nextCheck = now + (_rests ? RestCheckMs : CheckMs);
                    await SendChanges(now, stop);
                }

                if (_pad != null && _track.Drain() is { Length: > 0 } track)
                {
                    await Send(RemoteChannel.Track, track, stop);
                }

                if (_pad != null && !_rests && (IsLive || now >= nextLive))
                {
                    nextLive = now + IdleLiveMs;
                    // Waits for the network, so that a slow phone gets fewer frames instead of outdated ones.
                    await Send(RemoteChannel.Live, _pad.LiveState(_motion.Relative), stop);
                }

                await _fresh.WaitAsync(
                    _rests ? RestCheckMs
                        : IsLive && _pad != null ? SilentMs
                        : CheckMs,
                    stop);
            }
        }
        catch (TimeoutException)
        {
            throw new IOException("The phone does not listen any more");
        }
        finally
        {
            _listening?.Dispose();
        }
    }

    private Task Send(byte kind, byte[] payload, CancellationToken stop) =>
        channel.Send(kind, payload, stop).WaitAsync(RemoteProtocol.Lost, stop);

    // Live states are sent in step with the input reports. The Windows timer is too coarse and would only allow
    // intervals of 16 or 31 ms.
    private void OnInput(MotionTracker motion, InputState s, ImuCalibration? imu)
    {
        motion.Feed(s, imu);
        if (_topic == RemoteTopic.Sticks)
        {
            _track.Add(s);
        }

        var now = Stopwatch.GetTimestamp();
        if (!IsLive || now < _nextFrame) return;

        var frame = Stopwatch.Frequency * FrameMs / 1000;
        _nextFrame = Math.Max(_nextFrame + frame, now);
        SignalChange();
    }

    private void SignalChange()
    {
        if (_fresh.CurrentCount == 0)
        {
            _fresh.Release();
        }
    }

    // Sends all changes since the last message, if any.
    private async Task SendChanges(long now, CancellationToken stop)
    {
        var m = new FromPc();
        // The phone expects a keep-alive.
        var isNew = _hurry;
        _hurry = false;

        isNew |= AddPads(m);
        ClearPreviousTopic();

        if (!_rests)
        {
            // Otherwise an edit in between would be confirmed although the message contains only a part of it.
            lock (_lock)
            {
                m.Done = _done;
                isNew |= AddOverlay(m);

                if (_pad is { } pad)
                {
                    isNew |= AddPaint(m, pad) | AddTopic(m, pad) | AddState(m, pad) | AddSettings(m, pad);
                }
            }
        }

        var alive = _rests ? RemoteProtocol.RestingKeepAlive : RemoteProtocol.KeepAlive;
        if (!isNew && now - _lastTalk < alive.TotalMilliseconds) return;

        await channel.Send(m, RemoteJson.Default.FromPc, stop).WaitAsync(RemoteProtocol.Lost, stop);
        _lastTalk = Math.Max(now, 1);
    }

    private bool AddPads(FromPc m)
    {
        var isFirst = _lastTalk == 0;
        var isNew = false;
        var found = Find();

        if (isFirst || found != _pad)
        {
            SwitchPad(found);
            m.Pad = found?.About.Id ?? "";
            isNew = true;
        }

        RemotePad[] all = [.. host.Pads.Select(p => p.About)];
        if (!isFirst && all.SequenceEqual(_pads)) return isNew;

        m.Pads = _pads = all;
        return true;
    }

    // Resets the known state after switching to another controller.
    private void SwitchPad(IRemotePad? found)
    {
        _listening?.Dispose();
        if (_pad != null)
        {
            StopTest();
        }

        _track.Drain();
        // The orientation differs between controllers.
        var motion = _motion = new();
        _listening = found?.Listen((s, imu) => OnInput(motion, s, imu));
        _pad = found;
        _state = null;
        _games = null;
        _paint = null;
        _texts = [];
        ClearTopic();
    }

    // The content of a page may be outdated when it is opened again.
    private void ClearPreviousTopic()
    {
        if (_topic == _toldTopic) return;

        _toldTopic = _topic;
        ClearTopic();
    }

    private void ClearTopic()
    {
        _gyro = null;
        _health = null;
        _usage = null;
        _linkParts = 0;
        _overlay = null;
    }

    private bool AddOverlay(FromPc m)
    {
        if (_toldTopic != RemoteTopic.Overlay) return false;

        var overlay = host.Overlay;
        var text = JsonSerializer.Serialize(overlay, RemoteJson.Default.RemoteOverlay);
        if (text == _overlay) return false;

        m.Overlay = overlay;
        _overlay = text;
        return true;
    }

    private bool AddPaint(FromPc m, IRemotePad pad)
    {
        var paint = pad.Paint;
        if (paint.IsSame(_paint)) return false;

        m.Paint = _paint = paint;
        return true;
    }

    // Data that is only needed by the open page.
    private bool AddTopic(FromPc m, IRemotePad pad) => _toldTopic switch
    {
        RemoteTopic.Gyro => AddGyro(m, pad),
        RemoteTopic.Health => AddHealth(m, pad) | AddUsage(m, pad),
        RemoteTopic.Sticks => AddLink(m, pad),
        _ => false
    };

    private bool AddGyro(FromPc m, IRemotePad pad)
    {
        var gyro = pad.Gyro;
        if (gyro == _gyro) return false;

        m.Gyro = _gyro = gyro;
        return true;
    }

    private bool AddHealth(FromPc m, IRemotePad pad)
    {
        var health = pad.Health;
        if (Equals(health.Mark, _health)) return false;

        m.Health = health;
        _health = health.Mark;
        return true;
    }

    private bool AddUsage(FromPc m, IRemotePad pad)
    {
        var usage = pad.Usage;
        if (usage == _usage) return false;

        m.Usage = _usage = usage;
        return true;
    }

    private bool AddLink(FromPc m, IRemotePad pad)
    {
        var isWhole = _linkParts == 0;
        var parts = pad.Link.After(_linkParts, out _linkParts);
        if (parts.Length == 0) return false;

        m.Link = new(isWhole, [.. parts.Select(p => p with { LongestMs = Math.Round(p.LongestMs, 1) })]);
        return true;
    }

    private bool AddState(FromPc m, IRemotePad pad)
    {
        var isNew = false;
        var state = pad.State;
        if (state != _state)
        {
            m.State = _state = state;
            isNew = true;
        }

        RemoteGame[] games =
            [.. pad.Profile.Games.Select(g => new RemoteGame(g.Id, g.Name, string.Join(", ", g.Programs)))];
        if (_games != null && games.SequenceEqual(_games)) return isNew;

        m.Games = _games = games;
        return true;
    }

    // Only the setting groups that have changed.
    private bool AddSettings(FromPc m, IRemotePad pad)
    {
        if (_again)
        {
            _again = false;
            _texts = [];
        }

        var texts = SettingsCopy.Texts(pad.Profile);
        var changed = texts
            .Where(t => _texts.GetValueOrDefault(t.Key) != t.Value)
            .Select(t => t.Key)
            .ToHashSet();
        _texts = texts;
        if (changed.Count == 0) return false;

        m.Profile = SettingsCopy.CreateCopy(pad.Profile).Only(changed.Contains);
        return true;
    }
}
