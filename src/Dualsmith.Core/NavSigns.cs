// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core;

/// <summary>
/// SVG icons of the navigation pane. All styles are generated from the same shapes (design/menu-icons) and follow the
/// theme and accent colour.
/// </summary>
public static class NavSigns
{
    public const string
        Lines = "lines",
        Duotone = "duotone",
        Symbols = "symbols",
        Solid = "solid",
        Filled = "filled",
        DarkButtons = "darkButtons",
        Buttons = "buttons";

    /// <summary>Menu entries by group, separated by a line.</summary>
    public static readonly string[][] Groups =
    [
        ["home", "paint"], ["emulation", "games"], ["lighting", "sound", "trackpad"], ["calibration", "tester", "info"],
        ["overlay", "phone"]
    ];

    /// <summary>
    /// The order determines the colour, cycling through triangle, circle, cross and square. The last ones are at the
    /// bottom of the menu.
    /// </summary>
    public static readonly string[] Pages = [.. Groups.SelectMany(g => g), "guide", "support", "settings"];

    private static readonly string[]
        OnLight = ["#2f7fd6", "#cf4f8c", "#1a9a78", "#d94a4a"],
        OnDark = ["#8ab8f5", "#f29ac2", "#62d6b4", "#f58080"];

    private static readonly (string Top, string Bottom)[] Caps =
    [
        ("#4a90e2", "#2766bd"), ("#d56a9d", "#a9427a"), ("#2ea886", "#1a7d63"), ("#e06262", "#b83f44")
    ];

    /// <summary>Whether the selected page looks different.</summary>
    public static bool ShowsChoice(string look) =>
        look is not (Duotone or Symbols or Solid or Filled or DarkButtons or Buttons);

    /// <param name="accent">#rrggbb</param>
    /// <param name="read">Reads a file from the app folder Assets/Nav.</param>
    public static string Draw(
        string look, string page, bool isChosen, bool isDark, string accent, Func<string, string> read)
    {
        var color = Math.Max(0, Array.IndexOf(Pages, page)) % 4;
        var own = (isDark ? OnDark : OnLight)[color];
        var text = isDark ? "#ffffff" : "#1b1b1b";
        return look switch
        {
            Duotone => Open(Part("filled", accent, 0.28) + Part("regular", accent)),
            Symbols => Open(Part("regular", own)),
            Solid => Open(Part("filled", own)),
            Filled => Open(Part("regular", text, 0.9) + Part("filled", own, 0.45)),
            // Lighter in the dark theme, otherwise the button would be invisible.
            DarkButtons => Cap(isDark ? ("#646976", "#3a3d47") : ("#4a4d57", "#1a1b20"), OnDark[color]),
            Buttons => Cap(Caps[color], "#ffffff"),
            _ => Open(isChosen ? Part("filled", accent) : Part("regular", text)),
        };

        string Part(string kind, string fill, double opacity = 1)
        {
            var shape = Inner(read($"{page}-{kind}.svg")).Replace("currentColor", fill);
            return FormattableString.Invariant($"<g opacity=\"{opacity}\">{shape}</g>");
        }

        static string Open(string inside) =>
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 20 20\">{inside}</svg>";

        string Cap((string Top, string Bottom) cap, string sign) => Open(
            $"""
            <defs>
              <linearGradient id="cap" x1="0" y1="0" x2="0" y2="1">
                <stop offset="0" stop-color="{cap.Top}"/>
                <stop offset="1" stop-color="{cap.Bottom}"/>
              </linearGradient>
            </defs>
            <circle cx="10" cy="10" r="10" fill="url(#cap)"/>
            <g transform="translate(4 4) scale(0.6)">{Part("filled", sign)}</g>
            """);
    }

    private static string Inner(string svg)
    {
        var from = svg.IndexOf('>') + 1;
        return svg[from..svg.LastIndexOf("</svg>", StringComparison.Ordinal)];
    }
}
