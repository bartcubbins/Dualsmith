// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Net;
using System.Net.Sockets;
using System.Numerics;
using Dualsmith.Core.Audio;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.History;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public sealed class RemoteTests : IDisposable
{
    private sealed class FakePad(string id) : IRemotePad
    {
        public readonly List<string> Log = [];
        public RemoteBattery? Battery { get; set; }
        public RemotePad About => new(id, "DualSense " + id, false, true, true, "", Paint.Skin, Battery);
        public DeviceProfile Profile { get; } = new();
        public RemoteState State { get; set; } = new();

        public byte[] LiveState(Quaternion rotation)
        {
            var report = new byte[64];
            report[0] = 1;
            report[1] = 200;
            report[53] = 8;

            return Core.Remote.LiveState.Pack(report, false, [2, 7, 7], rotation);
        }

        private sealed class Nothing : IDisposable
        {
            public void Dispose() { }
        }

        /// <summary>Raised for the reports created by a test.</summary>
        public Action<InputState, ImuCalibration?>? Heard { get; private set; }

        public IDisposable Listen(Action<InputState, ImuCalibration?> report)
        {
            Heard = report;
            return new Nothing();
        }

        private void Add(string text) { lock (Log) Log.Add(text); }
        public void SettingsChanged(bool hidingChanged) => Add(hidingChanged ? "settings and hiding" : "settings");
        public void SwitchEmulation(EmulationTarget target) => Add($"emulation {target}");
        public void SwitchGame(string id) => Add($"game {id}");
        public void Show(LightPreview light) => Add($"light {light}");
        public void Identify() => Add("identify");
        public void ResetLight() => Add("light");
        public void BackUpCalibration() => Add("keep");
        public void Test(RemoteTest test) => Add($"test {test.Left} {test.Right} {test.Resistance}");
        public void Play(TestTone tone) => Add($"tone {tone}");
        public void StopTest() => Add("quiet");
        public RemoteGyro Gyro { get; set; } = new(GyroMeasuring.None, 0, true, null, null, null);
        public void Calibrate(GyroAction action) => Add($"gyro {action}");
        public RemoteHealth Health { get; set; } = new(new(), BatteryUse.Light, "0x0630");
        public RemoteUsage? Usage { get; private set; }
        public void ReadUsage() => Usage = new([1, 2, 3], 0x0630);
        public LinkHistory Link { get; } = new();
        public void EditProfiles(ProfileEdit edit) => Add($"{edit.Change} {edit.Id} {edit.Name}");
        public void Switch(RemotePower power) => Add($"power {power}");
        public RemotePaint Paint { get; set; } = new(PadSkin.Auto, []);
        public void EditPaint(RemotePaint paint) => Paint = paint;
    }

    private sealed class FakeHost : IRemoteHost
    {
        public readonly List<FakePad> All = [new("A"), new("B")];
        public string Name => "PC";
        public IReadOnlyList<IRemotePad> Pads => All.ToArray();
        public IRemotePad? Selected => All.FirstOrDefault();
        public OverlaySettings Settings { get; } = new();
        public int Viewers { get; set; }

        public RemoteOverlay Overlay =>
            new(Settings, "http://127.0.0.1:1/", Viewers, RemoteServerState.Listening, "");

        public void EditOverlay(OverlaySettings settings) => SettingsCopy.CopyTo(settings, Settings);
    }

    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;
    private readonly FakeHost _host = new();
    private readonly RemoteSettings _settings = new();
    private readonly RemoteServer _server;
    private readonly CancellationTokenSource _stop = new(TimeSpan.FromSeconds(30));

    public RemoteTests()
    {
        _server = new RemoteServer(_host, _settings, () => { }, Path.Combine(_folder, "remote.pfx"), port: 0);
        _server.Start();
        Assert.Equal((RemoteServerState.Listening, ""), (_server.State, _server.Error));
    }

    public void Dispose()
    {
        _server.Dispose();
        Directory.Delete(_folder, true);
    }

    private Task<RemoteClient> Pair(string code, string phone = "phone") =>
        RemoteClient.Pair("127.0.0.1", _server.ActualPort, code, phone, "Pixel", _stop.Token);

    private Task<RemoteClient> Connect(KnownPc pc, string phone = "phone") =>
        RemoteClient.Connect(pc, phone, "Pixel", _stop.Token);

    private async Task Until(RemoteClient client, Func<bool> done)
    {
        while (!done())
        {
            client.Update();
            await Task.Delay(5, _stop.Token);
        }
    }

    [Fact]
    public async Task PairingThenLoginWithKey()
    {
        var code = _server.StartPairing();
        KnownPc pc;

        using (var client = await Pair(code))
        {
            pc = client.Pc;
            Assert.Equal(("PC", 32), (pc.Name, pc.Token.Length));
            Assert.True(_server.IsConnected("phone") || !client.Closed.IsCompleted);
        }

        Assert.Null(_server.ShownCode);
        Assert.Equal("Pixel", _settings.Phones.Single().Name);
        Assert.NotEqual(pc.Token, _settings.Phones[0].KeyHash);
        Assert.Equal(
            RemoteError.WrongCode, (await Assert.ThrowsAsync<RemoteRefused>(() => Pair(code, "second"))).Error);

        using (var again = await Connect(pc))
        {
            await Until(again, () => again.IsReady);
        }

        Assert.Equal(
            RemoteError.UnknownPhone, (await Assert.ThrowsAsync<RemoteRefused>(() => Connect(pc, "other"))).Error);
        Assert.Equal(
            RemoteError.UnknownPhone,
            (await Assert.ThrowsAsync<RemoteRefused>(() => Connect(pc with { Token = new byte[32] }))).Error);
        // A different certificate means a different PC, which must not receive the key.
        await Assert.ThrowsAnyAsync<Exception>(() => Connect(pc with { Fingerprint = new string('0', 64) }));
    }

    [Fact]
    public async Task PairingRequiresCode()
    {
        Assert.Equal(RemoteError.WrongCode, (await Assert.ThrowsAsync<RemoteRefused>(() => Pair("00000000"))).Error);
        var code = _server.StartPairing();
        var wrong = code == "00000000" ? "11111111" : "00000000";

        for (var i = 0; i < 5; i++)
        {
            await Assert.ThrowsAsync<RemoteRefused>(() => Pair(wrong));
        }

        // No more attempts.
        Assert.Null(_server.ShownCode);
        await Assert.ThrowsAsync<RemoteRefused>(() => Pair(code));
        Assert.Empty(_settings.Phones);
    }

    [Fact]
    public async Task LimitsUnauthenticatedConnections()
    {
        List<TcpClient> strangers = [];
        try
        {
            for (var i = 0; i < 20; i++)
            {
                var tcp = new TcpClient();
                strangers.Add(tcp);
                await tcp.ConnectAsync(IPAddress.Loopback, _server.ActualPort, _stop.Token);
            }

            // Excess connections are closed, the others wait for their timeout.
            async Task<bool> IsClosed(TcpClient tcp)
            {
                try
                {
                    return await tcp.GetStream()
                        .ReadAsync(new byte[1], _stop.Token)
                        .AsTask()
                        .WaitAsync(TimeSpan.FromSeconds(2)) == 0;
                }
                catch (IOException)
                {
                    return true;
                }
                catch (TimeoutException)
                {
                    return false;
                }
            }

            var closed = await Task.WhenAll(strangers.Select(IsClosed));
            Assert.Equal(14, closed.Count(c => c));
        }
        finally
        {
            strangers.ForEach(s => s.Dispose());
        }
    }

    [Fact]
    public async Task SettingsSyncBothWays()
    {
        using var client = await Pair(_server.StartPairing());
        var pad = _host.All[0];
        await Until(client, () => client.IsReady);
        Assert.Equal(("A", 2), (client.Pad!.Id, client.Pads.Count));
        var color = pad.Profile.Lighting.Color;
        var trigger = pad.Profile.Emulation.LeftTriggerEffect;

        client.Profile.Lighting.Color.R = 77;
        client.Profile.Lighting.Speed = 2.5;
        client.Edit(nameof(RemoteProfile.Lighting));
        client.Profile.Emulation.LeftTriggerEffect.Type = TriggerEffectType.Weapon;
        client.Profile.Emulation.Mappings[0].Target = VirtualButton.Y;
        client.Profile.Emulation.HideRealController = true;
        client.Edit(nameof(RemoteProfile.Emulation));
        await Until(client, () => { lock (pad.Log) return pad.Log.Count > 0; });
        Assert.Equal(
            (77, 2.5, TriggerEffectType.Weapon),
            ((int)pad.Profile.Lighting.Color.R, pad.Profile.Lighting.Speed, trigger.Type));
        // The object bound to an open page is reused.
        Assert.Same(color, pad.Profile.Lighting.Color);
        Assert.Equal(VirtualButton.Y, pad.Profile.Emulation.Mappings[0].Target);
        Assert.Equal(["settings and hiding"], pad.Log);

        pad.Profile.Audio.Speaker = 0.3;
        pad.Profile.Lighting.Mode = LightMode.Ocean;
        pad.State = pad.State with { EmulationError = "x" };
        await Until(client, () => client.Profile.Audio.Speaker == 0.3 && client.State.EmulationError == "x");
        Assert.Equal((LightMode.Ocean, 77), (client.Profile.Lighting.Mode, (int)client.Profile.Lighting.Color.R));
        pad.Profile.Audio.Speaker = null;
        await Until(client, () => client.Profile.Audio.Speaker == null);
    }

    [Fact]
    public async Task SliderDoesNotJumpBack()
    {
        using var client = await Pair(_server.StartPairing());
        await Until(client, () => client.IsReady);

        for (var i = 1; i <= 60; i++)
        {
            client.Profile.Lighting.Brightness = i / 100.0;
            client.Edit(nameof(RemoteProfile.Lighting));
            client.Update();
            Assert.Equal(i / 100.0, client.Profile.Lighting.Brightness);
            await Task.Delay(10, _stop.Token);
        }

        await Until(client, () => _host.All[0].Profile.Lighting.Brightness == 0.6);
        await Task.Delay(500, _stop.Token);
        client.Update();
        Assert.Equal(0.6, client.Profile.Lighting.Brightness);
    }

    [Fact]
    public async Task CommandsAndControllerSwitch()
    {
        using var client = await Pair(_server.StartPairing());
        await Until(client, () => client.IsReady);
        client.SetWatching(true);
        await Until(client, () => client.Live != null);
        Assert.Equal((200, 3), ((int)client.Live!.Input.LeftX, client.Live.Output.Length));
        client.Choose("B");
        // Too late for A, too early for B.
        client.Edit(nameof(RemoteProfile.Lighting));
        await Until(client, () => client.IsReady && client.Pad!.Id == "B");
        client.Send(new FromPhone { Identify = true });
        await client.SwitchEmulation(EmulationTarget.DualShock4);
        await Until(client, () => { lock (_host.All[1].Log) return _host.All[1].Log.Count == 2; });
        Assert.Equal(["identify", "emulation DualShock4"], _host.All[1].Log);
        Assert.Empty(_host.All[0].Log);

        _host.All.Clear();
        await Until(client, () => client.Pad == null && client.Pads.Count == 0);
        Assert.Null(client.Live);
        _host.All.Add(new("C"));
        await Until(client, () => client.IsReady && client.Pad?.Id == "C");
    }

    // Waits until the controller has received these calls in this order.
    private async Task ExpectLog(RemoteClient client, FakePad pad, params string[] log)
    {
        await Until(client, () => { lock (pad.Log) return pad.Log.Count >= log.Length; });
        Assert.Equal(log, pad.Log);
    }

    [Fact]
    public async Task CalibrationBacksUpPrevious()
    {
        using var client = await Pair(_server.StartPairing());
        await Until(client, () => client.IsReady);
        var pad = _host.All[0];
        var stick = pad.Profile.LeftStick;

        void Edit() => client.Edit(nameof(RemoteProfile.Calibration));

        client.Profile.LeftStick.Calibration = new() { IsCalibrated = true, CenterX = 120 };
        client.Profile.LeftTrigger.RawMin = 9;
        Edit();
        // No measurement yet.
        await ExpectLog(client, pad, "settings");
        Assert.Same(stick, pad.Profile.LeftStick);
        Assert.Equal((120, 9), (stick.Calibration.CenterX, pad.Profile.LeftTrigger.RawMin));

        // The same measurement.
        client.Profile.LeftStick.InnerDeadzone = 0.2;
        Edit();
        await ExpectLog(client, pad, "settings", "settings");
        client.Profile.LeftStick.Calibration = new() { IsCalibrated = true, CenterX = 130 };
        Edit();
        await ExpectLog(client, pad, "settings", "settings", "keep", "settings");
        Assert.Equal((130, 0.2), (stick.Calibration.CenterX, stick.InnerDeadzone));

        client.Profile.Shortcuts.Items[0].Action = PadAction.Key;
        client.Profile.Shortcuts.Items[0].Key = new(65, KeyModifiers.Ctrl);
        client.Edit(nameof(RemoteProfile.Shortcuts));
        await Until(client, () => pad.Profile.Shortcuts.Items[0].Key.Code == 65);
        Assert.Equal(PadAction.Key, pad.Profile.Shortcuts.Items[0].Action);
    }

    [Fact]
    public async Task StickSamplesHaveNoGaps()
    {
        using var client = await Pair(_server.StartPairing());
        await Until(client, () => client.IsReady);
        var pad = _host.All[0];
        var seen = new List<byte>();
        client.Tracked += s => { lock (seen) seen.Add(s.LeftX); };

        // Not measuring yet.
        pad.Heard!(new InputState { LeftX = 1 }, null);
        client.Follow(RemoteTopic.Sticks);
        client.Send(new FromPhone { Identify = true });
        await ExpectLog(client, pad, "identify");

        for (var i = 10; i < 110; i++)
        {
            pad.Heard!(new InputState { LeftX = (byte)i, R2 = 7 }, null);
        }

        await Until(client, () => { lock (seen) return seen.Count == 100; });
        Assert.Equal(Enumerable.Range(10, 100).Select(i => (byte)i), seen);
    }

    [Fact]
    public async Task DisconnectStopsRunningTest()
    {
        var (a, b) = (_host.All[0], _host.All[1]);
        using (var client = await Pair(_server.StartPairing()))
        {
            await Until(client, () => client.IsReady);
            client.Send(new FromPhone { Test = new(200, 0, true) });
            client.Send(new FromPhone { Gyro = GyroAction.Start });
            await ExpectLog(client, a, "test 200 0 True", "gyro Start");
            client.Choose("B");
            await Until(client, () => client.IsReady && client.Pad!.Id == "B");
            await ExpectLog(client, a, "test 200 0 True", "gyro Start", "quiet");

            client.Send(new FromPhone { Tone = TestTone.Speaker });
            client.Send(new FromPhone { Quiet = true });
            // Nothing left to stop.
            client.Send(new FromPhone { Quiet = true });
            client.Send(new FromPhone { Profiles = new(ProfileChange.Rename, "1", "Race") });
            client.Send(new FromPhone { Power = RemotePower.Restart });
            client.Send(new FromPhone { Tone = TestTone.Headphones });
            await ExpectLog(
                client, b, "tone Speaker", "quiet", "Rename 1 Race", "power Restart", "tone Headphones");
        }

        while (true)
        {
            lock (b.Log)
            {
                if (b.Log.Count == 6) break;
            }

            await Task.Delay(5, _stop.Token);
        }

        Assert.Equal("quiet", b.Log[^1]);
    }

    [Fact]
    public async Task SendsOnlyDataOfOpenPage()
    {
        using var client = await Pair(_server.StartPairing());
        await Until(client, () => client.IsReady);
        var pad = _host.All[0];
        Assert.Null(client.Gyro);

        client.Follow(RemoteTopic.Gyro);
        await Until(client, () => client.Gyro != null);
        pad.Gyro = pad.Gyro with { State = GyroMeasuring.Running, Progress = 0.5 };
        await Until(client, () => client.Gyro!.Progress == 0.5);

        pad.Health.History.Sticks = [new(new(2026, 12, 24), 1, 0.1, 0, 0, 0.2)];
        client.Follow(RemoteTopic.Health);
        Assert.Null(client.Gyro);
        await Until(client, () => client.Health != null);
        Assert.Equal((10, "0x0630"), ((int)client.Health!.History.Sticks[0].Left, client.Health.Firmware));

        client.Follow(RemoteTopic.Overlay);
        await Until(client, () => client.Overlay != null);
        client.OverlaySettings.Enabled = true;
        client.OverlaySettings.Theme = "pink";
        client.EditOverlay();
        await Until(client, () => _host.Settings.Theme == "pink");
        Assert.True(_host.Settings.Enabled);
        _host.Viewers = 2;
        await Until(client, () => client.Overlay!.Viewers == 2);
        Assert.Equal("pink", client.OverlaySettings.Theme);
        Assert.Empty(pad.Log);
    }

    [Fact]
    public async Task PaintColorsMatch()
    {
        var made = PadSkin.Find("teal") with { Id = "own-1", Name = "Mine" };
        var (pad, other) = (_host.All[0], _host.All[1]);
        pad.Paint = new(made.Id, [made]);
        other.Paint = new("pink", [made]);
        using var client = await Pair(_server.StartPairing());

        await Until(client, () => client.KnowsColors);
        var vm = new PaintViewModel(client.Colors, () => null, client.EditPaint, () => PadSkin.Find("white"));

        Assert.Equal(made, vm.Now);

        vm.Shell.Value = new Rgb(1, 2, 3);
        await Until(client, () => pad.Paint.Own[0].Shell == 0x010203);
        Assert.Equal(("own-1", "Mine", 0x215367), (pad.Paint.Skin, pad.Paint.Own[0].Name, pad.Paint.Own[0].Sticks));
        Assert.Equal("pink", other.Paint.Skin);

        pad.Paint = new("red", pad.Paint.Own);
        await Until(client, () => client.Colors.PadSkin == "red");
        vm.Poll();
        Assert.Equal("red", vm.Chosen.Value);
        Assert.Empty(pad.Log);

        client.Choose("B");
        await Until(client, () => client.Pad?.Id == "B");
        vm.Poll();
        Assert.Equal("pink", vm.Chosen.Value);
        Assert.Equal("red", client.Pads[0].Skin);
    }

    [Fact]
    public async Task BackgroundPhoneGetsOnlyBattery()
    {
        using var client = await Pair(_server.StartPairing());
        await Until(client, () => client.IsReady);
        var pad = _host.All[0];
        client.SetResting(true);
        client.Send(new FromPhone { Identify = true });
        await ExpectLog(client, pad, "identify");

        pad.Profile.Audio.Speaker = 0.25;
        pad.Battery = new(10, ChargingState.Discharging, 15);
        await Until(client, () => client.Pad!.Battery != null);
        Assert.Equal((10, 15), (client.Pad!.Battery!.Percent, client.Pad.Battery.LowAt));
        Assert.Null(client.Profile.Audio.Speaker);

        client.SetResting(false);
        await Until(client, () => client.Profile.Audio.Speaker == 0.25);
    }

    [Fact]
    public async Task RejectsEditOfInactiveProfile()
    {
        using var client = await Pair(_server.StartPairing());
        await Until(client, () => client.IsReady);
        var pad = _host.All[0];
        pad.Profile.Games = [new() { Id = "1", Name = "Race" }];
        // Not known to the phone yet.
        pad.Profile.ActiveGame = "1";
        pad.Profile.Lighting.Speed = 2;
        client.Profile.Lighting.Speed = 3;
        client.Edit(nameof(RemoteProfile.Lighting));
        await Until(client, () => client.Profile.Lighting.Speed == 2);
        Assert.Equal(2, pad.Profile.Lighting.Speed);
    }

    [Fact]
    public async Task LinkHistoryIsIncremental()
    {
        using var client = await Pair(_server.StartPairing());
        await Until(client, () => client.IsReady);
        var pad = _host.All[0];
        pad.Link.Add([new(12.34, 0), new(40, 2)]);
        client.Follow(RemoteTopic.Sticks);
        await Until(client, () => client.Link.GetCount(LinkHistory.PartMs) == 2);
        Assert.Equal([new(12.3, 0), new(40, 2)], client.Link.Read(LinkHistory.PartMs, 60));

        pad.Link.Add([new(8, 0)]);
        await Until(client, () => client.Link.GetCount(LinkHistory.PartMs) == 3);
        Assert.Equal(new(8, 0), client.Link.Read(LinkHistory.PartMs, 60)[^1]);

        // Reopening the page sends everything again, but only once.
        client.Follow(RemoteTopic.None);
        await Task.Delay(500, _stop.Token);
        var before = client.Link;
        client.Follow(RemoteTopic.Sticks);
        await Until(client, () => client.Link != before);
        Assert.Equal(3, client.Link.GetCount(LinkHistory.PartMs));
    }

    [Fact]
    public async Task ReadsUsageOnRequest()
    {
        using var client = await Pair(_server.StartPairing());
        await Until(client, () => client.IsReady);
        client.Follow(RemoteTopic.Health);
        await Until(client, () => client.Health != null);
        Assert.Null(client.Usage);
        client.Send(new FromPhone { ReadUsage = true });
        await Until(client, () => client.Usage != null);
        Assert.Equal([1, 2, 3], client.Usage!.Block);
        Assert.Equal(0x0630, client.Usage.Firmware);
    }

    [Fact]
    public async Task RemovedPhoneIsDisconnected()
    {
        using var client = await Pair(_server.StartPairing());
        await Until(client, () => client.IsReady);
        Assert.True(_server.IsConnected("phone"));
        _server.RemovePhone("phone");
        await client.Closed.WaitAsync(_stop.Token);
        await Assert.ThrowsAsync<RemoteRefused>(() => Connect(client.Pc));
        Assert.False(_server.IsConnected("phone"));
    }

    [Fact]
    public async Task CertificateAndPortSurviveRestart()
    {
        using (var client = await Pair(_server.StartPairing()))
        {
            _server.Stop();
            await client.Closed.WaitAsync(_stop.Token);
            using var next = new RemoteServer(
                _host, _settings, () => { }, Path.Combine(_folder, "remote.pfx"), port: 0);
            next.Start();
            using var again = await Connect(client.Pc with { Port = next.ActualPort });
            await Until(again, () => again.IsReady);
        }

        _server.Start();
        Assert.Equal(RemoteServerState.Listening, _server.State);
        using var taken = new RemoteServer(
            _host, _settings, () => { }, Path.Combine(_folder, "remote.pfx"), _server.ActualPort);
        taken.Start();
        Assert.Equal(RemoteServerState.PortIsTaken, taken.State);
    }

    [Theory]
    [InlineData(RemoteProtocol.Version - 1, true)]
    [InlineData(RemoteProtocol.Version + 1, false)]
    public async Task VersionMismatchNamesOldSide(int version, bool isPcOlder)
    {
        using var other = new RemoteServer(
            _host, _settings, () => { }, Path.Combine(_folder, "other.pfx"), port: 0, version);
        other.Start();
        var code = other.StartPairing();
        var first = await Assert.ThrowsAsync<RemoteRefused>(() => RemoteClient.Pair(
            "127.0.0.1", other.ActualPort, code, "phone", "Pixel", _stop.Token));
        Assert.Equal((RemoteError.OtherVersion, isPcOlder), (first.Error, first.IsPcOlder));
        // Still valid after the update.
        Assert.Equal(code, other.ShownCode);

        // A phone that was paired before one side was updated.
        KnownPc pc;
        using (var client = await Pair(_server.StartPairing()))
        {
            pc = client.Pc;
        }

        _server.Stop();
        using var updated = new RemoteServer(
            _host, _settings, () => { }, Path.Combine(_folder, "remote.pfx"), port: 0, version);
        updated.Start();
        var later = await Assert.ThrowsAsync<RemoteRefused>(() => Connect(pc with { Port = updated.ActualPort }));
        Assert.Equal((RemoteError.OtherVersion, isPcOlder), (later.Error, later.IsPcOlder));
        // Still paired.
        Assert.Single(_settings.Phones);
    }

    // The whole message contract as text: names, types and enum values.
    private static string Messages()
    {
        var text = new System.Text.StringBuilder();
        var known = new HashSet<Type>();

        void Add(Type type)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (type.IsArray)
            {
                Add(type.GetElementType()!);
                return;
            }

            foreach (var inner in type.GetGenericArguments())
            {
                Add(inner);
            }

            if (type.Assembly != typeof(FromPc).Assembly || !known.Add(type)) return;

            if (type.IsEnum)
            {
                text.AppendLine($"{type.Name}: {string.Join(", ", Enum.GetNames(type))}");
                return;
            }

            var parts = type.GetProperties()
                .Where(p => p.GetMethod is { IsStatic: false } && p.GetIndexParameters().Length == 0)
                .Where(p => !p.IsDefined(typeof(System.Text.Json.Serialization.JsonIgnoreAttribute), true))
                .OrderBy(p => p.Name, StringComparer.Ordinal)
                .ToList();
            text.AppendLine($"{type.Name}: {string.Join(", ", parts.Select(p => $"{p.Name} {p.PropertyType}"))}");

            foreach (var part in parts)
            {
                Add(part.PropertyType);
            }
        }

        foreach (var message in new[]
            { typeof(Hello), typeof(Login), typeof(LoginAnswer), typeof(FromPhone), typeof(FromPc), typeof(FoundPc) })
        {
            Add(message);
        }

        var report = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();
        report[0] = 1;
        var live = LiveState.Pack(report, false, [1, 2, 3], new Quaternion(0, 0, 0.6f, 0.8f));

        return text.Append(Convert.ToHexString(live)).ToString();
    }

    /// <summary>
    /// If this fails, the messages have changed: update the hash here. packaging/release/new-release.ps1 compares it
    /// with the last release and increments <see cref="RemoteProtocol.Version"/> if necessary.
    /// </summary>
    [Fact]
    public void MessageContractIsUnchanged()
    {
        var mark = Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(Messages().ReplaceLineEndings("\r\n"))),
            0,
            8);
        Assert.Equal("392797D9B6F8E85A", mark);
    }

    [Fact]
    public async Task Discovery()
    {
        using var enough = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        FoundPc? found = null;
        await RemoteSearch.Find((pc, from) =>
        {
            Assert.Equal(IPAddress.Loopback, from);
            found = pc;
            enough.Cancel();
        }, enough.Token, _server.SearchPort, [IPAddress.Loopback]);
        Assert.Equal(("PC", _server.ActualPort, 16), (found!.Name, found.Port, found.Id.Length));
    }

    [Theory]
    [InlineData("192.168.1.7", true)]
    [InlineData("10.0.2.2", true)]
    [InlineData("172.31.0.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("::ffff:192.168.0.2", true)]
    [InlineData("fe80::1", true)]
    [InlineData("2001:db8::1", false)]
    public void AcceptsOnlyLocalNetwork(string address, bool local) =>
        Assert.Equal(local, RemoteProtocol.IsLocal(IPAddress.Parse(address)));

    [Theory]
    [InlineData("192.168.1.129", "192.168.1.132", "255.255.255.0", true)]
    [InlineData("192.168.1.129", "192.168.2.204", "255.255.255.0", false)] // a guest network
    [InlineData("10.0.4.7", "10.0.7.1", "255.255.252.0", true)]
    [InlineData("fe80::1", "192.168.1.1", "255.255.255.0", false)]
    public void DetectsDifferentNetwork(string pc, string phone, string mask, bool same) =>
        Assert.Equal(
            same, RemoteProtocol.IsSameNetwork(IPAddress.Parse(pc), IPAddress.Parse(phone), IPAddress.Parse(mask)));

    [Fact]
    public void NormalizesTypedCode()
    {
        for (var i = 0; i < 50; i++)
        {
            var code = PairingCode.Create();
            Assert.Equal(code, PairingCode.Read(PairingCode.Show(code).ToLowerInvariant()));
        }

        Assert.Equal("01101234", PairingCode.Read(" oiLO 1234 "));
        foreach (var bad in new[] { "", "1234567", "123456789", "1234567U", "ΩΩΩΩΩΩΩΩ" })
        {
            Assert.Null(PairingCode.Read(bad));
        }
    }

    [Fact]
    public void IgnoresInvalidSettings()
    {
        var p = new DeviceProfile();
        var color = p.Lighting.Color;
        new RemoteProfile
        {
            Lighting = new() { Color = null!, Speed = 3 },
            Emulation = new()
            {
                Mappings = [null!, new() { Source = SourceButton.Cross, Target = VirtualButton.B }],
                LeftTriggerEffect = new() { RawBytes = [1] },
                RightTriggerEffect = null!
            },
            Calibration = new()
            {
                LeftStick = new() { InnerDeadzone = 0.4, Calibration = new() { RadialLinear = [1] } }
            },
            Shortcuts = new() { Items = [null!, new() { Button = SourceButton.L3, Action = PadAction.Mute }] },
        }.CopyTo(p);
        Assert.Equal(new StickSettings().InnerDeadzone, p.LeftStick.InnerDeadzone);
        Assert.Equal(
            (ShortcutSettings.Standard().Count, PadAction.Mute),
            (p.Shortcuts.Items.Count, p.Shortcuts.Items.Single(i => i.Button == SourceButton.L3).Action));
        Assert.Equal(
            (color, 3d, 11), (p.Lighting.Color, p.Lighting.Speed, p.Emulation.LeftTriggerEffect.RawBytes.Length));
        Assert.Equal(
            (Enum.GetValues<SourceButton>().Length, VirtualButton.B),
            (p.Emulation.Mappings.Count, p.Emulation.Mappings.Single(m => m.Source == SourceButton.Cross).Target));
        Assert.NotNull(p.Emulation.RightTriggerEffect);
    }

    [Fact]
    public async Task UsesFirstReachableAddress()
    {
        // Not at the other addresses.
        using var pc = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        pc.Start();
        var port = ((IPEndPoint)pc.LocalEndpoint).Port;
        Assert.Equal(
            "127.0.0.1", await RemoteClient.FindReachable(["127.0.0.2", "127.0.0.3", "127.0.0.1"], port, _stop.Token));
        await Assert.ThrowsAnyAsync<Exception>(() => RemoteClient.FindReachable(
            ["127.0.0.2", "127.0.0.3"], port, _stop.Token));
    }

    [Fact]
    public void ConvertsBluetoothReport()
    {
        var report = new byte[78];
        report[0] = 0x31;
        report[2] = 90;
        report[2 + 52] = 0x17;
        var live = LiveState.Unpack(LiveState.Pack(report, true, [1, 2], new Quaternion(0, 0, 0.6f, 0.8f)))!;

        Assert.Equal(
            (90, 75, new Quaternion(0, 0, 0.6f, 0.8f), 2),
            ((int)live.Input.LeftX, (int)live.Input.BatteryPercent, live.Rotation, live.Output.Length));
        Assert.Null(LiveState.Unpack([1, 2, 3]));
    }
}
