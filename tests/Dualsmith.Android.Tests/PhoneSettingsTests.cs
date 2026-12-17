// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using Dualsmith.Droid;
using Xunit;

namespace Dualsmith.Tests;

public class PhoneSettingsTests
{
    [Fact]
    public void RoundTrip()
    {
        var settings = new PhoneSettings { Language = "uk", TellsBattery = true, PhoneId = "a" };
        var text = JsonSerializer.Serialize(settings, PhoneJson.Default.PhoneSettings);
        var read = JsonSerializer.Deserialize(text, PhoneJson.Default.PhoneSettings)!;

        Assert.Equal(("uk", true, false, "a"), (read.Language, read.TellsBattery, read.TellsConnection, read.PhoneId));
        Assert.True(read.Tells);
        Assert.Null(read.Pc);
        Assert.DoesNotContain("\"Tells\"", text);
    }
}
