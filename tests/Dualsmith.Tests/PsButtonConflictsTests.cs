// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Xunit;

namespace Dualsmith.Tests;

public class PsButtonConflictsTests
{
    [Theory]
    [InlineData(EmulationTarget.None, false, true, false)]
    [InlineData(EmulationTarget.DualSense, false, true, false)]
    [InlineData(EmulationTarget.DualSense, true, false, false)]
    [InlineData(EmulationTarget.Xbox360, false, true, true)]
    [InlineData(EmulationTarget.Xbox360, true, false, true)]
    [InlineData(EmulationTarget.XboxSeries, false, true, true)]
    public void NamesOnlyActiveConflicts(EmulationTarget seen, bool isHidden, bool steam, bool gameBar)
    {
        var found = PsButtonConflicts.Find(seen, isHidden, steamRuns: () => true, gameBarOpens: () => true);

        Assert.Equal(new PsButtonConflicts(steam, gameBar), found);
        Assert.Equal(steam || gameBar, found.Message != "");
    }

    [Fact]
    public void NoConflictsNoMessage() =>
        Assert.Equal("", PsButtonConflicts.Find(EmulationTarget.Xbox360, false, () => false, () => false).Message);
}
