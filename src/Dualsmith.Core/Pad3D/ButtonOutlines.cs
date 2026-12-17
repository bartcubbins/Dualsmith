// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using Dualsmith.Core.Settings;

namespace Dualsmith.Pad3D;

/// <summary>Button positions in the picture of the button map, traced from the 3D model.</summary>
public static class ButtonOutlines
{
    /// <summary>Horizontal centre of the picture.</summary>
    public const double Middle = 525;

    /// <summary>SVG path and centre of a button in picture pixels.</summary>
    public static (string Outline, double X, double Y) GetOutline(SourceButton button) => button switch
    {
        SourceButton.L2Digital => (LeftTrigger, 287, 97),
        SourceButton.R2Digital => (RightTrigger, 763, 97),
        SourceButton.L1 => (LeftBumper, 268, 122),
        SourceButton.R1 => (RightBumper, 782, 122),
        SourceButton.Create =>
            ("M317 167L325 169L327 171L333 191L333 198L332 202L327 205L318 204L315 200L310 181L310 174L312 170Z",
                321, 186),
        SourceButton.Options =>
            ("M733 167L725 169L723 171L717 191L717 198L718 202L723 205L732 204L735 200L740 181L740 174L738 170Z",
                729, 186),
        SourceButton.TouchpadLeftHalf => (LeftTouchpad, 440, 208),
        SourceButton.TouchpadRightHalf => (RightTouchpad, 610, 208),
        SourceButton.TouchpadClick => (Round(Middle, 208, 34), Middle, 208),
        SourceButton.DPadUp =>
            ("M250 205L265 205L275 209L281 217L283 225L282 246L258 267L233 247L231 222L233 212L239 207Z", 257, 232),
        SourceButton.DPadDown =>
            ("M257 288L283 309L285 337L280 344L273 348L257 349L243 347L235 339L234 326L236 305Z", 260, 322),
        SourceButton.DPadLeft =>
            ("M197 251L218 252L226 254L247 277L225 300L201 302L190 298L186 293L184 269L188 254Z", 212, 277),
        SourceButton.DPadRight =>
            ("M299 255L320 256L326 259L329 264L332 279L330 296L326 301L316 304L292 303L270 280L287 257Z", 305, 279),
        SourceButton.Triangle => (Round(796, 217, 28), 796, 217),
        SourceButton.Circle => (Round(854, 278, 27.5), 854, 278),
        SourceButton.Cross => (Round(788, 338, 27.5), 788, 338),
        SourceButton.Square => (Round(730, 279, 28), 730, 279),
        SourceButton.L3 => (Round(390, 397, 51), 390, 397),
        SourceButton.R3 => (Round(660, 397, 51), 660, 397),
        SourceButton.PS => (Round(Middle, 378, 30), Middle, 378),
        SourceButton.Mute => (RoundedRect(501, 411, 49, 18, 9), Middle, 420),
        // Only the DualSense Edge has these, and they are not in the picture.
        SourceButton.LeftFn => (RoundedRect(362, 456, 56, 16, 8), 390, 464),
        SourceButton.RightFn => (RoundedRect(632, 456, 56, 16, 8), 660, 464),
        SourceButton.LeftPaddle => (RoundedRect(196, 400, 24, 96, 12), 208, 448),
        _ => (RoundedRect(830, 400, 24, 96, 12), 842, 448),
    };

    private const string LeftTrigger =
        "M291 94L319 97L327 101L330 108L333 128L328 129L323 114L319 107L304 103L285 100L265 101L239 107L256 100L270 97Z";

    private const string RightTrigger =
        "M759 94L731 97L723 101L720 108L717 128L722 129L727 114L731 107L746 103L765 100L785 101L811 107L794 100L780 97Z";

    private const string LeftBumper =
        "M274 101L296 102L319 108L326 121L327 130L317 133L303 132L269 137L205 149L207 128L212 122L234 109L249 104Z";

    private const string RightBumper =
        "M776 101L754 102L731 108L724 121L723 130L733 133L747 132L781 137L845 149L843 128L838 122L816 109L801 104Z";

    private const string LeftTouchpad =
        "M525 115L485 115L429 117L387 120L366 124L359 128L355 133L351 142L351 157L359 196"
        + "L378 273L381 282L390 294L398 300L407 304L422 306L525 306Z";

    private const string RightTouchpad =
        "M525 115L565 115L621 117L663 120L684 124L691 128L695 133L699 142L699 157L691 196"
        + "L672 273L669 282L660 294L652 300L643 304L628 306L525 306Z";

    // SVG paths: a circle made of two arcs, and a rounded rectangle.
    private static string Round(double x, double y, double r) =>
        FormattableString.Invariant($"M{x - r} {y}A{r} {r} 0 1 1 {x + r} {y}A{r} {r} 0 1 1 {x - r} {y}Z");

    private static string RoundedRect(double x, double y, double w, double h, double r) => string.Create(
        CultureInfo.InvariantCulture,
        $"M{x + r} {y}"
        + $"L{x + w - r} {y}A{r} {r} 0 0 1 {x + w} {y + r}"
        + $"L{x + w} {y + h - r}A{r} {r} 0 0 1 {x + w - r} {y + h}"
        + $"L{x + r} {y + h}A{r} {r} 0 0 1 {x} {y + h - r}"
        + $"L{x} {y + r}A{r} {r} 0 0 1 {x + r} {y}Z");
}
