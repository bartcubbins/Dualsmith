// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core;

/// <param name="Color">Colour of the icon.</param>
/// <param name="Sign">Path data of the icon on a 24 x 24 grid.</param>
/// <param name="Address">URL of the page.</param>
public sealed record DonationWay(string Name, int Color, string Sign, string Address);

/// <summary>Donation links. Only services allowed by the Microsoft Store.</summary>
public static class Donations
{
    /// <summary>In display order. The first one is preselected.</summary>
    public static readonly DonationWay[] Ways =
    [
        new(
            "PayPal",
            0x0070E0,
            "M9.2,5.5 H13.6 C16.3,5.5 17.6,7.2 17.1,9.6 C16.6,12.3 14.6,13.6 11.9,13.6 H10.6 L9.7,18.5 H6.7 Z M11.6,7.9 L11,11.2 H12.1 C13.3,11.2 14,10.6 14.2,9.5 C14.4,8.4 13.9,7.9 12.8,7.9 Z",
            "https://paypal.me/cubbins"),
        new(
            "Ko-fi",
            0xFF5E5B,
            "M5.5,8 H14.8 V13.6 C14.8,15.5 13.6,16.7 11.7,16.7 H8.6 C6.7,16.7 5.5,15.5 5.5,13.6 Z M15.6,8.6 C17.8,8.6 19.2,9.8 19.2,11.6 C19.2,13.4 17.8,14.6 15.6,14.6 V13 C16.8,13 17.6,12.5 17.6,11.6 C17.6,10.7 16.8,10.2 15.6,10.2 Z",
            "https://ko-fi.com/cubbins"),
    ];
}
