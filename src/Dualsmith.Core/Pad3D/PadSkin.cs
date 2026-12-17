// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using System.Text.Json.Serialization;

namespace Dualsmith.Pad3D;

/// <summary>Shell finish. Values are used by the shaders.</summary>
public enum PadFinish
{
    /// <summary>Plain plastic.</summary>
    Matte = 0,
    Gloss = 1,
    Metallic = 2,
    /// <summary>Colour depends on the viewing angle.</summary>
    Chameleon = 3,
    Chrome = 4,
    /// <summary>Gradient from the first colour at the top to the second on the grips.</summary>
    Fade = 5
}

/// <summary>Colours of the controller, sRGB 0xRRGGBB. Names are Sony's, shades are approximated.</summary>
/// <param name="Id">Stored in the settings.</param>
/// <param name="Center">Dark part between the grips.</param>
/// <param name="Ink">Colour of the button symbols.</param>
/// <param name="IsRetro">
/// Like the first PlayStation: coloured symbols and PS button, black bumpers and triggers.
/// </param>
/// <param name="Second">Second colour of the shell, only used by some finishes.</param>
/// <param name="Sticks">Null for black, as on most controllers.</param>
public sealed record PadSkin(
    string Id, string Name, int Shell, int Center, int Keys, int Ink, bool IsRetro = false,
    PadFinish Finish = PadFinish.Matte, int Second = 0, int? Sticks = null)
{
    /// <summary>Setting value for the skin closest to the real controller.</summary>
    public const string Auto = "auto";

    /// <summary>Default stick colour.</summary>
    public const int Black = 0x1C1C1F;

    public static readonly PadSkin[] All =
    [
        new("white", "White", 0xE1E1E1, 0x24262F, 0xE0E0E2, 0x8A8A8E),
        new("black", "Midnight Black", 0x35363B, 0x1D1D20, 0x101013, 0xE4E4E8),
        new("red", "Cosmic Red", 0xA8123A, 0x1F2129, 0x9C1440, 0xEE86A0),
        new("blue", "Starlight Blue", 0x62B4E4, 0x1F2129, 0x5CACDD, 0xC9ECFF),
        new("anniversary", "30th Anniversary", 0xA2A4AD, 0x5C6067, 0x4B4E54, 0xF6F6F8, true),
        new("silver", "Sterling Silver", 0xA9ABB0, 0x1F2129, 0x94969B, 0xEDEDF0, false, PadFinish.Metallic),
        new("volcanic", "Volcanic Red", 0xB3202E, 0x1F2129, 0x9E1C2A, 0xF4A8AE, false, PadFinish.Metallic),
        new("cobalt", "Cobalt Blue", 0x2B54C4, 0x1D1D20, 0x213D8A, 0xB9CBFF, false, PadFinish.Metallic),
        new("pink", "Nova Pink", 0xDB4F86, 0x1F2129, 0xD0477D, 0xFFD2E2),
        new("purple", "Galactic Purple", 0x6B53A6, 0x1F2129, 0x62499B, 0xD9CCFA),
        new("indigo", "Chroma Indigo", 0x4A78E0, 0x332C66, 0x352C78, 0xCFC8F2, false, PadFinish.Chameleon, 0x7A3CC8,
            0x352E6C),
        new("teal", "Chroma Teal", 0x52B573, 0x24505F, 0x1E5A77, 0x92F4F9, false, PadFinish.Chameleon, 0x0FA3A0,
            0x215367),
        new("pearl", "Chroma Pearl", 0xFFF1EA, 0xCDBBB8, 0xF0E2DF, 0x8F8088, false, PadFinish.Chameleon, 0xF3A9C4,
            0xCDBBB8),
        new("techno", "HyperPop Techno Red", 0x141416, 0x141416, 0x141416, 0xFF5A5E, false, PadFinish.Fade, 0xFF2A3C),
        new("remix", "HyperPop Remix Green", 0x141416, 0x141416, 0x141416, 0x9CFF5A, false, PadFinish.Fade, 0x78FF2E),
        new("rhythm", "HyperPop Rhythm Blue", 0x141416, 0x141416, 0x141416, 0x6CC4FF, false, PadFinish.Fade, 0x2A9BFF),
    ];

    /// <summary>Hard to see on a dark background.</summary>
    [JsonIgnore]
    public bool IsDark => Rgb(Shell).Length() < 0.5f && (Finish != PadFinish.Fade || Rgb(Second).Length() < 0.5f);

    [JsonIgnore]
    public bool HasSecond => UsesSecond(Finish);

    public static bool UsesSecond(PadFinish finish) => finish is PadFinish.Chameleon or PadFinish.Fade;

    /// <summary>Falls back to white.</summary>
    public static PadSkin Find(string? id) => All.FirstOrDefault(s => s.Id == id) ?? All[0];

    public static Vector3 Rgb(int c) => new Vector3(c >> 16 & 255, c >> 8 & 255, c & 255) / 255;
}
