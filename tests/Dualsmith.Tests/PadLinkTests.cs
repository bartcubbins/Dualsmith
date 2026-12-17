// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Background;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Hid;
using Dualsmith.Core.Remote;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Runs both sides in one process with fake controllers.</summary>
public sealed class PadLinkTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;
    private readonly CancellationTokenSource _stop = new(TimeSpan.FromSeconds(30));
    private List<DualSenseDevice> _real = [new(new DemoPad(0, false)), new(new DemoPad(1, true))];

    private string Place => Path.Combine(_folder, "window.socket");

    public void Dispose()
    {
        _real.ForEach(d => d.Dispose());
        Directory.Delete(_folder, true);
    }

    private async Task Until(Func<bool> done)
    {
        while (!done())
        {
            await Task.Delay(5, _stop.Token);
        }
    }

    [Fact]
    public async Task WindowGetsControllers()
    {
        using var server = new PadServer(() => _real, Place);
        server.Start();
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Place));
        }

        using var link = await PadLink.Connect(Place, _stop.Token, false);
        List<FoundPad> found = [];
        List<string> lost = [];
        link.Found += p => { lock (found) found.Add(p); };
        link.Lost += p => { lock (lost) lost.Add(p); };
        link.Start();
        await Until(() => { lock (found) return found.Count == 2; });

        foreach (var real in _real)
        {
            // Reads calibration, address and firmware through the socket.
            var isGone = false;
            using var shown = new DualSenseDevice(found.Single(f => f.Path == real.Path).Open()!);
            shown.Disconnected += _ => isGone = true;
            Assert.Equal((real.Key, real.IsBluetooth, true), (shown.Key, shown.IsBluetooth, shown.IsDemo));
            Assert.Equal(real.Firmware?.UpdateVersion, shown.Firmware?.UpdateVersion);
            Assert.NotNull(shown.Imu);
            Assert.Equal(real.ReadBodyColor(), await Task.Run(shown.ReadBodyColor));

            // Reports and the actual light of the controller are transferred.
            real.OutputEnabled = true;
            var count = 0;
            shown.InputReceived += (_, _) => Interlocked.Increment(ref count);
            await Until(() => Volatile.Read(ref count) >= 100 && shown.LastOutputReport.Length > 0);
            // Reports may be dropped: the queues discard them if the computer is too slow for a moment.
            Assert.Equal(0, shown.Stats.CrcErrors);

            _real = [.. _real.Where(d => d != real)];
            server.Refresh();
            await Until(() => isGone);
            Assert.Contains(real.Path, lost);
            real.Dispose();
        }
    }

    [Fact]
    public async Task DisconnectRemovesControllers()
    {
        var server = new PadServer(() => _real, Place);
        server.Start();
        using var link = await PadLink.Connect(Place, _stop.Token, false);
        var pads = new System.Collections.Concurrent.ConcurrentQueue<FoundPad>();
        var lost = 0;
        link.Found += pads.Enqueue;
        link.Lost += _ => Interlocked.Increment(ref lost);
        link.Start();
        await Until(() => pads.Count == 2);

        server.Dispose();
        await link.Closed.WaitAsync(_stop.Token);
        Assert.Equal(2, lost);
        // Returns immediately.
        Assert.Null(pads.First().Open()!.GetFeature(5));
        Assert.False(File.Exists(Place));
    }

    [Fact]
    public async Task RejectsOtherVersion()
    {
        using var server = new PadServer(() => _real, Place, version: RemoteProtocol.Version + 1);
        server.Start();
        var refused = await Assert.ThrowsAsync<RemoteRefused>(() => PadLink.Connect(Place, _stop.Token, false));
        Assert.Equal(RemoteError.OtherVersion, refused.Error);
    }
}
