// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

public sealed class PadCloakTests
{
    private readonly FakeHiding _hiding = new();
    private readonly DeviceProfile _profile = new();
    private readonly PadCloak _cloak;
    private string[] _connections = ["cable", "bluetooth"];

    public PadCloakTests()
    {
        _profile.Emulation.HideRealController = true;
        _cloak = new(_profile, () => _connections, _hiding);
    }

    [Fact]
    public void HidesAllConnections()
    {
        Assert.True(_cloak.HideAll(out var error));
        Assert.Equal("", error);
        Assert.Equal(["bluetooth", "cable"], _hiding.Hidden);

        _cloak.End();
        Assert.Empty(_hiding.Hidden);
    }

    [Fact]
    public void HidesLaterConnection()
    {
        _connections = ["cable"];
        _cloak.HideAll(out _);

        _connections = ["cable", "bluetooth"];
        _cloak.FollowConnections();

        Assert.Equal(["bluetooth", "cable"], _hiding.Hidden);
    }

    [Fact]
    public void RevealsRemovedConnection()
    {
        _cloak.HideAll(out _);

        _connections = ["cable"];
        _cloak.FollowConnections();

        Assert.Equal(["cable"], _hiding.Hidden);
    }

    [Fact]
    public void HidesOnlyWhenEnabled()
    {
        _cloak.Refresh(out _);
        Assert.Empty(_hiding.Hidden);

        _cloak.HideAll(out _);
        _profile.Emulation.HideRealController = false;
        _cloak.Refresh(out _);
        Assert.Empty(_hiding.Hidden);
    }

    [Fact]
    public void KeepsUserHiddenDevices()
    {
        _profile.Emulation.HideRealController = false;
        _hiding.Hidden.Add("cable");

        _cloak.HideAll(out _);
        _cloak.End();

        Assert.Equal(["cable"], _hiding.Hidden);
    }

    [Fact]
    public void RevealsLeftovers()
    {
        _connections = ["cable"];
        _hiding.Hidden.UnionWith(["cable", "bluetooth"]);

        _cloak.FollowConnections();
        Assert.Equal(["bluetooth"], _hiding.Hidden);

        _connections = ["cable", "bluetooth"];
        _cloak.FollowConnections();
        Assert.Empty(_hiding.Hidden);
    }

    [Fact]
    public void NewConnectionKeepsUserList()
    {
        _profile.Emulation.HideRealController = false;
        _hiding.Hidden.Add("cable");

        _cloak.FollowConnections();

        Assert.Equal(["cable"], _hiding.Hidden);
    }

    [Fact]
    public void FailureDoesNotStopOthers()
    {
        _hiding.Refused = "cable";

        Assert.False(_cloak.HideAll(out var error));
        Assert.Equal("refused", error);
        Assert.Equal(["bluetooth"], _hiding.Hidden);
    }
}
