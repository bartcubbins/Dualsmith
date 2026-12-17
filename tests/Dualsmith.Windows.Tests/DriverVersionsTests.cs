// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Settings;
using Dualsmith.Platform;
using Xunit;

namespace Dualsmith.Tests;

public class DriverVersionsTests
{
    private readonly AppSettings _settings = new();
    private readonly List<string> _asked = [];
    private DateTime _now = new(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private Func<Version?> _newest = () => new(9, 0, 0, 0);

    private DriverVersions Create() => new(_settings, () => { }, repository =>
    {
        _asked.Add(repository);
        return Task.FromResult(_newest());
    }, () => _now);

    [Theory]
    [InlineData("v.0.9.8.1", "0.9.8.1")]
    [InlineData("v1.5.230.0", "1.5.230.0")]
    [InlineData("1.5.230", "1.5.230.0")]
    [InlineData("nightly", null)]
    public void ParsesVersions(string text, string? version) =>
        Assert.Equal(version, DriverVersions.Parse(text)?.ToString());

    [Fact]
    public void TestedVersionsMatchAddresses()
    {
        foreach (var package in DriverPackage.All)
        {
            Assert.NotNull(DriverVersions.Parse(package.Version));
            Assert.Contains(package.Version, package.Url);
        }
    }

    [Fact]
    public void ChecksPublisher()
    {
        DriverRemoval.Entry[] programs =
        [
            new("a", "HidHide", "Somebody", "", "7.0"),
            new("b", "Nefarius HidHide", "Nefarius Software Solutions e.U.", "", "1.5.230"),
            new("c", "USBip 0.9.8.1", "usbip-win2", "", "0.9.8.1"),
        ];
        Assert.Equal(new Version(1, 5, 230, 0), DriverVersions.Installed(DriverPackage.HidHide, programs));
        Assert.Equal(new Version(0, 9, 8, 1), DriverVersions.Installed(DriverPackage.UsbIp, programs));
        Assert.Null(DriverVersions.Installed(DriverPackage.UsbIp, programs[..2]));
    }

    [Fact]
    public async Task ComparesWithTestedVersion()
    {
        var versions = Create();
        var tested = DriverVersions.Parse(DriverPackage.UsbIp.Version);
        Assert.Equal(DriverAge.Unknown, versions.GetAge(DriverPackage.UsbIp, null));
        Assert.Equal(DriverAge.Older, versions.GetAge(DriverPackage.UsbIp, new(0, 9, 7, 0)));
        Assert.Equal(DriverAge.Tested, versions.GetAge(DriverPackage.UsbIp, tested));
        Assert.Equal(DriverAge.Untested, versions.GetAge(DriverPackage.UsbIp, new(1, 0, 0, 0)));

        await versions.CheckIfDue();
        Assert.Equal(DriverAge.CanBeNewer, versions.GetAge(DriverPackage.UsbIp, tested));
        Assert.Equal(["vadimgrn/usbip-win2", "nefarius/HidHide"], _asked);
    }

    [Fact]
    public async Task ChecksDailyWhenAllowed()
    {
        await Create().CheckIfDue();
        await Create().CheckIfDue();
        Assert.Equal(2, _asked.Count);

        _now += TimeSpan.FromHours(25);
        _settings.UpdatesEvery = UpdateInterval.Never;
        await Create().CheckIfDue();
        Assert.Equal(2, _asked.Count);

        _settings.UpdatesEvery = UpdateInterval.Daily;
        _newest = () => throw new HttpRequestException();
        // Offline: keeps the known versions.
        await Create().CheckIfDue();
        Assert.Equal(new Version(9, 0, 0, 0), Create().GetNewest(DriverPackage.HidHide));
    }
}
