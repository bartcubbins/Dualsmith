// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Overlay;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public sealed class OverlayTests : IDisposable
{
    private sealed class Pad : IOverlayPad, IDisposable
    {
        public object Key => this;
        public InputState Input { get; set; } = new() { LeftX = 128, LeftY = 128, RightX = 128, RightY = 128 };
        public byte[] Output { get; } = new byte[63];
        public PadSkin Skin => PadSkin.Find("red");
        public IReadOnlyList<PadSkin> OwnSkins { get; set; } = [];
        public int Listeners;

        public IDisposable Listen(Action<InputState, ImuCalibration?> report)
        {
            Listeners++;
            return this;
        }

        public void Dispose() => Listeners--;
    }

    private readonly OverlaySettings _settings = new() { Turn = OverlayTurn.Still };
    private Pad? _pad = new();
    private readonly OverlayServer _server;
    private readonly HttpClient _http = new(new SocketsHttpHandler { UseProxy = false });
    private readonly CancellationTokenSource _stop = new(TimeSpan.FromSeconds(20));

    public OverlayTests()
    {
        _server = new OverlayServer(() => _pad, _settings, port: 0);
        _server.Start();
        Assert.Equal((RemoteServerState.Listening, ""), (_server.State, _server.Error));
    }

    public void Dispose()
    {
        _server.Dispose();
        _http.Dispose();
        _stop.Dispose();
    }

    private async Task<ClientWebSocket> Open(string? origin = null)
    {
        var web = new ClientWebSocket { Options = { Proxy = null } };
        if (origin != null)
        {
            web.Options.SetRequestHeader("Origin", origin);
        }

        await web.ConnectAsync(new Uri(_server.Address.Replace("http", "ws") + "live?aspect=1.5"), _stop.Token);
        return web;
    }

    private async Task<float[]> Next(ClientWebSocket web)
    {
        var buffer = new byte[64 * 1024];
        var length = 0;

        while (true)
        {
            var got = await web.ReceiveAsync(buffer.AsMemory(length), _stop.Token);
            length += got.Count;

            if (got.EndOfMessage)
            {
                return MemoryMarshal.Cast<byte, float>(buffer.AsSpan(0, length)).ToArray();
            }
        }
    }

    private static async Task Until(Func<bool> what)
    {
        for (var i = 0; i < 500 && !what(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(what());
    }

    [Fact]
    public async Task ServesPageAndAssets()
    {
        var page = await _http.GetStringAsync(_server.Address, _stop.Token);
        Assert.Contains("webgl2", page);
        Assert.DoesNotContain("{NeedsWebGl}", page);

        foreach (var name in new[] { "Pad.vert", "Pad.frag", "Glow.vert", "Glow.frag" })
        {
            Assert.StartsWith("#version 300 es", await _http.GetStringAsync(_server.Address + name, _stop.Token));
        }

        Assert.Equal(
            HttpStatusCode.NotFound, (await _http.GetAsync(_server.Address + "settings.json", _stop.Token)).StatusCode);
    }

    [Fact]
    public async Task ServesUnpackedModel()
    {
        var model = await _http.GetByteArrayAsync(_server.Address + "Pad.bin", _stop.Token);
        Assert.Equal(OverlayFrame.Pieces.Count, BitConverter.ToInt32(model));
    }

    [Theory]
    [InlineData("127.0.0.1:1", null, true)]
    [InlineData("localhost:1", "http://localhost:1", true)]
    [InlineData("127.0.0.1:1", "http://127.0.0.1:1", true)]
    [InlineData("evil.example:1", null, false)]                // DNS rebinding: the name resolves to this PC
    [InlineData("127.0.0.1:1", "https://evil.example", false)] // WebSocket from another site
    [InlineData("127.0.0.1:1", "http://127.0.0.1:2", false)]
    [InlineData("127.0.0.1:1", "null", false)]
    [InlineData(null, null, false)]
    public void RejectsOtherHosts(string? host, string? origin, bool allowed)
    {
        var head = "GET / HTTP/1.1"
            + (host != null ? $"\r\nHost: {host}" : "")
            + (origin != null ? $"\r\norigin: {origin}" : "");
        Assert.Equal(allowed, OverlayServer.IsAllowed(OverlayServer.Parse(head)!, 1));
    }

    [Fact]
    public async Task RejectsSocketFromOtherOrigin() =>
        await Assert.ThrowsAsync<WebSocketException>(() => Open("https://evil.example"));

    [Fact]
    public async Task SurvivesInvalidRequests()
    {
        foreach (var text in new[] { "\r\n\r\n", "hello\r\n\r\n", new string('x', 20_000) })
        {
            using var c = new TcpClient();
            await c.ConnectAsync(IPAddress.Loopback, _server.ActualPort, _stop.Token);
            await c.GetStream().WriteAsync(Encoding.ASCII.GetBytes(text), _stop.Token);
        }

        Assert.Contains("webgl2", await _http.GetStringAsync(_server.Address, _stop.Token));
    }

    [Fact]
    public void WebSocketHandshake() =>
        Assert.Equal("s3pPLMBiTxaQ9kYGzzhZRbK+xOo=", OverlayServer.AcceptKey("dGhlIHNhbXBsZSBub25jZQ=="));

    [Fact]
    public async Task SendsPressedButton()
    {
        using var web = await Open();
        var frame = await Next(web);
        Assert.Equal(OverlayFrame.CommonFloats + OverlayFrame.Pieces.Count * OverlayFrame.PieceFloats, frame.Length);
        var cross = OverlayFrame.Pieces.Select((p, i) => (p, i)).First(x => x.p.Part == PadPart.Cross).i;
        var pressed = OverlayFrame.CommonFloats + cross * OverlayFrame.PieceFloats + 19;

        Assert.Equal(0, frame[pressed]);
        _pad!.Input = new InputState { LeftX = 128, LeftY = 128, RightX = 128, RightY = 128, Buttons = Buttons.Cross };

        while (frame[pressed] < 0.9f)
        {
            frame = await Next(web);
        }

        Assert.Equal(1, _server.Viewers);
    }

    [Fact]
    public async Task EmptyWithoutController()
    {
        using var web = await Open();
        Assert.NotEmpty(await Next(web));
        var pad = _pad!;
        Assert.Equal(1, pad.Listeners);
        _pad = null;

        while ((await Next(web)).Length > 0)
        {
        }

        Assert.Equal(0, pad.Listeners);
        _pad = pad;
        Assert.NotEmpty(await Next(web));
        await web.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, _stop.Token);
        await Until(() => _server.Viewers == 0 && pad.Listeners == 0);
    }

    [Fact]
    public async Task StopAndRestart()
    {
        using var web = await Open();
        await Next(web);
        _server.Stop();
        await Assert.ThrowsAsync<WebSocketException>(async () =>
        {
            while (true)
            {
                await Next(web);
            }
        });
        await Until(() => _server.Viewers == 0);
        await Assert.ThrowsAsync<HttpRequestException>(() => _http.GetStringAsync(_server.Address, _stop.Token));
        _server.Start();
        Assert.Contains("webgl2", await _http.GetStringAsync(_server.Address, _stop.Token));
    }

    [Fact]
    public void ReportsPortInUse()
    {
        using var second = new OverlayServer(() => null, new OverlaySettings { Enabled = true }, _server.ActualPort);
        second.Start();
        Assert.Equal(RemoteServerState.PortIsTaken, second.State);
    }

    [Fact]
    public async Task ChangesPort()
    {
        var settings = new OverlaySettings { Port = _server.ActualPort };
        using var server = new OverlayServer(() => null, settings);
        using var vm = new OverlayViewModel(server, settings, () => [], () => { }, a => a());
        vm.IsOn.Value = true;
        Assert.Equal(RemoteServerState.PortIsTaken, server.State);
        Assert.Contains($"{settings.Port}", vm.Problem);

        var shown = "";
        vm.PropertyChanged += (_, e) => shown = e.PropertyName == nameof(vm.Address) ? vm.Address : shown;
        vm.Port.Value = TestPort.Free();
        Assert.Equal((RemoteServerState.Listening, ""), (server.State, vm.Problem));
        Assert.Equal($"http://127.0.0.1:{settings.Port}/", shown);
        Assert.Contains("webgl2", await _http.GetStringAsync(vm.Address, _stop.Token));

        // While it is off, the address is available and no server is started.
        vm.IsOn.Value = false;
        vm.Port.Value = 50000;
        Assert.Equal((RemoteServerState.Off, "http://127.0.0.1:50000/"), (server.State, vm.Address));
    }

    [Theory]
    [InlineData("47630", 47630)]
    [InlineData(" 1024 ", 1024)]
    [InlineData("65535", 65535)]
    [InlineData("80", null)]
    [InlineData("65536", null)]
    [InlineData("-5000", null)]
    [InlineData("47 630", null)]
    [InlineData("", null)]
    public void ValidatesPort(string text, int? port) => Assert.Equal(port, Ports.Read(text));

    [Fact]
    public void GlowCanBeDisabled()
    {
        var pose = new PadPose();
        // Followed by the wall and three more values.
        const int glow = OverlayFrame.CommonFloats - 4 * 4 + 2;
        foreach (var isOn in new[] { true, false })
        {
            OverlayTheme.Apply(pose, new OverlaySettings { Glow = isOn });
            var frame = OverlayFrame.Pack(pose, OverlayFrame.Pieces, 1.5f);
            Assert.Equal(isOn ? 1 : 0, MemoryMarshal.Cast<byte, float>(frame)[glow]);
            Assert.True(pose.IsNew());
        }
    }

    [Fact]
    public async Task ModelLightsCanBeDisabled()
    {
        var light = _pad!.Output.AsSpan(1);
        light[OutputLayout.LightAt] = 255;
        light[OutputLayout.PlayerLedsAt] = 0b11111;
        _settings.Highlight = OverlayHighlight.Lightbar;
        using var web = await Open();
        const int lightbar = 20, playerLeds = 32, lastLed = 36;

        var frame = await Next(web);
        Assert.Equal(1, frame[lightbar]);
        Assert.True(frame[playerLeds] > 0 && frame[lastLed] > 0);

        _settings.Lights = false;
        while (frame[lightbar] > 0)
        {
            frame = await Next(web);
        }

        Assert.Equal((0, 0), (frame[playerLeds], frame[lastLed]));
        // Pressed buttons keep the colour of the lightbar.
        Assert.Equal([1, 0, 0], frame[(OverlayFrame.CommonFloats + 16)..][..3]);
    }

    [Fact]
    public async Task ThemeUpdatesOpenPage()
    {
        using var web = await Open();
        const int shell = 40;

        Vector3 Shell(float[] f) => new(f[shell], f[shell + 1], f[shell + 2]);

        // Same as in the app.
        Assert.Equal(PadPose.Linear(PadSkin.Rgb(_pad!.Skin.Shell)), Shell(await Next(web)));
        _settings.Theme = "purple";

        var wanted = PadPose.Linear(PadSkin.Rgb(OverlayTheme.All.First(t => t.Id == "purple").Shell));
        while (Shell(await Next(web)) != wanted)
        {
        }

        _settings.Highlight = OverlayHighlight.Own;
        _settings.HighlightColor = 0xFF0000;

        while ((await Next(web))[(OverlayFrame.CommonFloats + 16)..][..3] is not [1, 0, 0])
        {
        }
    }

    [Fact]
    public void HighlightUsesLightbarColor()
    {
        var usual = PadSkin.Rgb(OverlaySettings.UsualHighlight);
        var s = new OverlaySettings();
        Assert.Equal(usual, OverlayTheme.Accent(s, Vector3.One));
        s.Highlight = OverlayHighlight.Lightbar;
        // Dimmed, but the same colour.
        Assert.Equal(new Vector3(0, 1, 0), OverlayTheme.Accent(s, new Vector3(0, 0.25f, 0)));
        // The light is off.
        Assert.Equal(usual, OverlayTheme.Accent(s, Vector3.Zero));
        Assert.Equal(OverlayTheme.All.Length, OverlayTheme.All.Select(t => t.Id).Distinct().Count());
    }

    [Fact]
    public async Task CustomColorIsTheme()
    {
        var own = PadSkin.Find("white") with { Id = "own-1", Name = "Mine", Shell = 0x123456 };
        var red = PadSkin.Find("red");
        _settings.Theme = own.Id;
        Assert.Equal(own, OverlayTheme.Skin(_settings, red, [own]));

        List<PadSkin> skins = [own];
        using var vm = new OverlayViewModel(_server, _settings, () => skins, () => { }, a => a());
        Assert.Equal(own, vm.Themes.First());
        Assert.Equal(own.Id, vm.Theme.Value);

        _pad!.OwnSkins = skins;
        using var web = await Open();
        var shell = PadPose.Linear(PadSkin.Rgb(own.Shell));
        Assert.Equal([shell.X, shell.Y, shell.Z], (await Next(web))[40..43]);

        // Deleted in the paint shop: falls back to the colour of the app.
        skins = [];
        Assert.Equal(red, OverlayTheme.Skin(_settings, red, skins));
        Assert.Equal(OverlayTheme.AsInTheApp, vm.Theme.Value);
    }

    [Fact]
    public void FullTiltReturns()
    {
        var gentle = new GentleTilt();
        var full = new GentleTilt(full: true);
        gentle.Step(Quaternion.Identity, 0.016f);
        full.Step(Quaternion.Identity, 0.016f);
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 1);
        var g = Quaternion.Identity;
        var f = Quaternion.Identity;

        for (var i = 0; i < 20; i++)
        {
            (g, f) = (gentle.Step(turned, 0.016f), full.Step(turned, 0.016f));
        }

        float Angle(Quaternion q) => 2 * MathF.Acos(Math.Min(1, MathF.Abs(q.W)));

        Assert.InRange(Angle(g), 0.05f, 0.15f);
        Assert.InRange(Angle(f), 0.8f, 1);

        for (var i = 0; i < 2000; i++)
        {
            f = full.Step(turned, 0.016f);
        }

        Assert.InRange(Angle(f), 0, 0.02f);
    }

    [Fact]
    public void ViewModelStartsAndStops()
    {
        var settings = new OverlaySettings();
        var saved = 0;
        using var server = new OverlayServer(() => null, settings, port: 0);
        using var vm = new OverlayViewModel(server, settings, () => [], () => saved++, a => a());
        vm.IsOn.Value = true;
        Assert.Equal((RemoteServerState.Listening, true, 1, ""), (server.State, settings.Enabled, saved, vm.Problem));
        vm.Turn.Value = OverlayTurn.Full;
        vm.Glow.Value = false;
        vm.Lights.Value = false;
        Assert.Equal((OverlayTurn.Full, false, false, 4), (settings.Turn, settings.Glow, settings.Lights, saved));
        vm.IsOn.Value = false;
        Assert.Equal(RemoteServerState.Off, server.State);
    }
}
