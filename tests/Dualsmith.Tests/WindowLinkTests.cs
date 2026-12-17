// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Dualsmith.Core.Background;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Communication between the background process and the window process.</summary>
public sealed class WindowLinkTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;
    private readonly CancellationTokenSource _stop = new(TimeSpan.FromSeconds(30));

    public void Dispose() => Directory.Delete(_folder, true);

    private static AppSettings Some()
    {
        var s = new AppSettings();
        s.Profiles["a"] = new DeviceProfile { Name = "a" };
        s.Profiles["b"] = new DeviceProfile { Name = "b" };
        return s;
    }

    private async Task Until(Func<bool> done)
    {
        while (!done())
        {
            await Task.Delay(5, _stop.Token);
        }
    }

    [Fact]
    public void PatchContainsOnlyChanges()
    {
        var s = Some();
        var before = SettingsPatch.Read(s);
        Assert.Empty(SettingsPatch.GetChanges(before, SettingsPatch.Read(s)));

        s.Profiles["a"].Lighting.Brightness = 0.25;
        var patch = SettingsPatch.GetChanges(before, SettingsPatch.Read(s));
        Assert.Equal("""{"Profiles":{"a":{"Lighting":{"Brightness":0.25}}}}""", patch.ToJsonString());
    }

    [Fact]
    public void PatchKeepsObjects()
    {
        var (here, there) = (Some(), Some());
        var before = SettingsPatch.Read(here);
        here.Theme = "Dark";
        here.Profiles["a"].Audio.SoundSource = "some output";
        here.Profiles["a"].Games.Add(new GameProfile { Id = "1", Name = "One" });
        here.Profiles.Remove("b");
        here.Profiles["c"] = new DeviceProfile { Name = "c" };

        var (profile, audio) = (there.Profiles["a"], there.Profiles["a"].Audio);
        SettingsPatch.ApplyTo(SettingsPatch.GetChanges(before, SettingsPatch.Read(here)), there);
        Assert.True(JsonNode.DeepEquals(SettingsPatch.Read(here), SettingsPatch.Read(there)));
        Assert.Same(profile, there.Profiles["a"]);
        Assert.Same(audio, there.Profiles["a"].Audio);

        // A new list item, and one that was reset to null.
        before = SettingsPatch.Read(here);
        var game = there.Profiles["a"].Games[0];
        here.Profiles["a"].Games[0].Settings.Lighting.Brightness = 0.5;
        here.Profiles["a"].Audio.SoundSource = null;
        SettingsPatch.ApplyTo(SettingsPatch.GetChanges(before, SettingsPatch.Read(here)), there);
        Assert.True(JsonNode.DeepEquals(SettingsPatch.Read(here), SettingsPatch.Read(there)));
        Assert.Same(game, there.Profiles["a"].Games[0]);
    }

    [Fact]
    public void KeepsRecentUserChange()
    {
        var s = Some();
        List<SettingsNews> sent = [];
        var sync = new SettingsSync(
            SettingsPatch.Read(s), () => SettingsPatch.Read(s), p => SettingsPatch.ApplyTo(p, s), sent.Add);

        s.IdleMinutes = 7;
        sync.Flush();
        sync.Flush();
        Assert.Equal(1, Assert.Single(sent).Number);

        // The other side has not received it yet.
        sync.ApplyPatch(new JsonObject { ["IdleMinutes"] = 3, ["Theme"] = "Dark" }, 0);
        Assert.Equal((7, "Dark"), (s.IdleMinutes, s.Theme));

        // Received, and then changed by someone else.
        sync.ApplyPatch(new JsonObject { ["IdleMinutes"] = 3 }, 1);
        Assert.Equal(3, s.IdleMinutes);
        sync.Flush();
        Assert.Single(sent);
    }

    private sealed class Host : IWindowHost
    {
        public AppSettings Now { get; } = Some();
        public ConcurrentQueue<WindowOrder> Orders { get; } = [];
        public int Gone;

        /// <summary>Commands never finish, as if the process had stopped responding.</summary>
        public bool IsStuck { get; init; }

        public bool IsNew => true;
        public long SettingsMark { get; set; }
        public JsonObject Settings => SettingsPatch.Read(Now);
        public void Merge(JsonObject patch) => SettingsPatch.ApplyTo(patch, Now);

        public BackgroundState State => new(
            [new PadState("a", Running: EmulationTarget.DualShock4)],
            new(RemoteServerState.Off, "", 0, null, []), new("", 0, RemoteServerState.Off, ""), "a", null, 0, true);

        public IReadOnlyList<HistoryNews> Histories => [];

        public Task<PadAnswer> Execute(WindowOrder order)
        {
            Orders.Enqueue(order);
            if (IsStuck) return new TaskCompletionSource<PadAnswer>().Task;

            return Task.FromResult(new PadAnswer(order.Id, true, Text: Now.Theme));
        }

        public void OnWindowClosed() => Interlocked.Increment(ref Gone);
    }

    private string Place => Path.Combine(_folder, Link.Socket);

    [Fact]
    public async Task OrderAppliesAfterSettings()
    {
        var host = new Host();
        using var server = new PadServer(() => [], Place, host);
        server.Start();
        using (var link = await PadLink.Connect(Place, _stop.Token))
        {
            Assert.True(link.Welcome!.IsNew);
            Assert.Equal(EmulationTarget.DualShock4, Assert.Single(link.State!.Pads).Running);

            var settings = Some();
            var sync = new SettingsSync(
                SettingsPatch.Read(settings), () => SettingsPatch.Read(settings),
                p => SettingsPatch.ApplyTo(p, settings), link.Send);
            link.BeforeOrder = sync.Flush;
            link.SettingsCame += sync.ApplyPatch;
            link.Start();
            settings.Theme = "Light";
            var answer = await link.SendOrderAndWait(new(OrderKind.Game, "a", "1"));
            Assert.Equal("Light", answer?.Text);
            Assert.Equal((OrderKind.Game, "a", "1"), host.Orders.Select(o => (o.What, o.Pad, o.Text)).Single());

            host.Now.IdleMinutes = 21;
            host.SettingsMark++;
            await Until(() => settings.IdleMinutes == 21);
            Assert.Equal("Light", settings.Theme);
        }

        await Until(() => host.Gone == 1);
    }

    [Fact]
    public async Task EventsWaitForWindow()
    {
        var started = 0;
        using var server = new PadServer(() => [], Place, new Host(), (_, number) => started = number);
        server.Start();
        server.NotifyIfOpen(new(EventKind.Reload));
        server.Notify(new(EventKind.Popup));
        server.Notify(new(EventKind.Popup, X: 5, Y: 6));
        Assert.Equal(1, started);

        ConcurrentQueue<WindowEvent> heard = [];
        using (var first = await PadLink.Connect(Place, _stop.Token))
        {
            first.EventCame += heard.Enqueue;
            first.Start();
            await Until(() => !heard.IsEmpty);
            Assert.Equal((EventKind.Popup, 5), (heard.Single().What, heard.Single().X));

            // It is about to exit, but the event arrived after that decision.
            Assert.False((await first.SendOrderAndWait(new(OrderKind.Leave, Value: 0)))?.Done);

            // The event has been received. Later ones go to the next process.
            Assert.True((await first.SendOrderAndWait(new(OrderKind.Leave, Value: 1)))?.Done);
            server.Notify(new(EventKind.Show, "sound"));
            Assert.Equal(1, started);
        }

        await Until(() => Volatile.Read(ref started) == 2);
        // Reported late, the second one still receives the pending events.
        Assert.False(server.OnLaunchEnded(1));
        using var second = await PadLink.Connect(Place, _stop.Token);
        second.EventCame += heard.Enqueue;
        second.Start();
        await Until(() => heard.Count == 2);
        Assert.Equal((EventKind.Show, "sound"), (heard.Last().What, heard.Last().Text));
    }

    public static TheoryData<byte[]> LastWords =>
    [
        [],                                            // killed
        [200, 0, 0, 0, RemoteChannel.Json, (byte)'{'], // killed while sending
        [5, 0, 0, 0, RemoteChannel.Json, .. "{oops"u8],
        [0xFF, 0xFF, 0xFF, 0xFF, RemoteChannel.Json]
    ];

    [Theory]
    [MemberData(nameof(LastWords))]
    public async Task NextWindowConnectsAfterCrash(byte[] lastWords)
    {
        var host = new Host();
        using var server = new PadServer(() => [], Place, host);
        server.Start();
        await using (var crashed = await LinkPlace.Open(Place, _stop.Token))
        {
            await Until(() => server.HasWindow);
            await crashed.WriteAsync(lastWords, _stop.Token);
        }

        await Until(() => Volatile.Read(ref host.Gone) == 1);
        Assert.False(server.HasWindow);

        using var link = await PadLink.Connect(Place, _stop.Token);
        link.Start();
        Assert.True((await link.SendOrderAndWait(new(OrderKind.Game, "a", "1")))?.Done);
    }

    [Fact]
    public async Task WindowNoticesCrashOfBackground()
    {
        var host = new Host { IsStuck = true };
        var server = new PadServer(() => [], Place, host);
        server.Start();
        using (var link = await PadLink.Connect(Place, _stop.Token))
        {
            link.Start();
            var order = link.SendOrderAndWait(new(OrderKind.Game, "a", "1"));
            await Until(() => !host.Orders.IsEmpty);

            server.Dispose();
            Assert.Null(await order.WaitAsync(TimeSpan.FromSeconds(5)));
            // The window exits.
            await link.Closed.WaitAsync(_stop.Token);
        }

        if (!OperatingSystem.IsWindows())
        {
            // A killed process leaves its socket behind.
            await File.WriteAllTextAsync(Place, "");
        }

        using var next = new PadServer(() => [], Place, new Host());
        next.Start();
        using var again = await PadLink.Connect(Place, _stop.Token);
        again.Start();
        Assert.True((await again.SendOrderAndWait(new(OrderKind.Game, "a", "1")))?.Done);
    }
}
