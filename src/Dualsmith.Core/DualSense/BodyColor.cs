// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.DualSense;

/// <summary>Factory colour, encoded in characters 5 and 6 of the serial number.</summary>
/// <param name="Skin">Id of the closest PadSkin.</param>
public sealed record BodyColor(string Code, string Name, string Skin)
{
    // Codes and names from https://github.com/dualshock-tools/dualshock-tools.github.io
    public static readonly BodyColor[] All =
    [
        new("00", "White", "white"),
        new("01", "Midnight Black", "black"),
        new("02", "Cosmic Red", "red"),
        new("03", "Nova Pink", "pink"),
        new("04", "Galactic Purple", "purple"),
        new("05", "Starlight Blue", "blue"),
        new("06", "Grey Camouflage", "black"),
        new("07", "Volcanic Red", "volcanic"),
        new("08", "Sterling Silver", "silver"),
        new("09", "Cobalt Blue", "cobalt"),
        new("10", "Chroma Teal", "teal"),
        new("11", "Chroma Indigo", "indigo"),
        new("12", "Chroma Pearl", "pearl"),
        new("13", "HyperPop Techno Red", "techno"),
        new("14", "HyperPop Remix Green", "remix"),
        new("15", "HyperPop Rhythm Blue", "rhythm"),
        new("30", "30th Anniversary", "anniversary"),
        new("Z1", "God of War Ragnarök", "white"),
        new("Z2", "Spider-Man 2", "red"),
        new("Z3", "Astro Bot", "white"),
        new("Z4", "Fortnite", "black"),
        new("Z5", "Monster Hunter Wilds", "red"),
        new("Z6", "The Last of Us", "black"),
        new("Z7", "Ghost of Yōtei Gold", "white"),
        new("Z8", "Ghost of Yōtei Black", "black"),
        new("ZA", "God of War 20th Anniversary", "white"),
        new("ZB", "Icon Blue", "blue"),
        new("ZC", "Astro Bot Joyful", "white"),
        new("ZD", "Marathon", "white"),
        new("ZE", "Genshin Impact", "white"),
        new("ZF", "007 First Light", "black"),
        new("ZH", "Grand Theft Auto VI Black", "black"),
        new("ZI", "Grand Theft Auto VI White", "white"),
        new("ZJ", "Marvel's Wolverine Battle Yellow", "white"),
        new("ZK", "Marvel's Wolverine Adamantium", "white"),
        new("ZM", "Gran Turismo", "white"),
    ];

    /// <summary>Colour code of a factory serial number, null if this is not one.</summary>
    public static string? GetCode(string serial) =>
        serial.Length >= 6 && serial.All(char.IsAsciiLetterOrDigit) ? serial[4..6].ToUpperInvariant() : null;

    public static BodyColor? Find(string? code) => All.FirstOrDefault(c => c.Code == code);
}
