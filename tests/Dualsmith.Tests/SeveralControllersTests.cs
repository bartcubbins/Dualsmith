// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Xunit;

namespace Dualsmith.Tests;

public class SeveralControllersTests
{
    private const string Usb = "DualSense (USB)";

    [Fact]
    public void NamesAreUnique()
    {
        Assert.Equal([Usb], DeviceNames.GetNames([(Usb, "White")]));
        Assert.Equal([$"{Usb}, White", $"{Usb}, Cosmic Red"],
            DeviceNames.GetNames([(Usb, "White"), (Usb, "Cosmic Red")]));
        Assert.Equal(
            [$"{Usb}, White #1", Usb, $"{Usb}, White #2"],
            DeviceNames.GetNames([(Usb, "White"), (Usb, null), (Usb, "White")]));
    }

    [Fact]
    public void BlinkRestoresLight()
    {
        var o = new OutputState { LightR = 7 };
        IdentifyLayer.Blink(o, 0);
        Assert.Equal((255, 0b11111), (o.LightR, o.PlayerLeds));
        IdentifyLayer.Blink(o, IdentifyLayer.BlinkSeconds * 0.75);
        Assert.Equal((0, 0), (o.LightR, o.PlayerLeds));
        o.LightR = 7;
        IdentifyLayer.Blink(o, IdentifyLayer.Seconds);
        Assert.Equal(7, o.LightR);
    }
}
