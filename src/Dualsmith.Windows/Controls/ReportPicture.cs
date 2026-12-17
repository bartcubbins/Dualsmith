// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using Dualsmith.Core;
using Dualsmith.Core.History;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;

namespace Dualsmith.Controls;

/// <summary>Draws the controller report as a picture.</summary>
public static class ReportPicture
{
    // In pixels from the top left corner.
    private const int W = 1200, Edge = 56;
    private const int HeadHeight = 300, RowHeight = 54, BatteryHeight = 110, ChartHeight = 210;

    // The counters of the full report.
    private const int TitleHeight = 48, PressesInRow = 4, PressHeight = 58, FactHeight = 34;

    // The offset of the second column with the values.
    private const int ValuesAt = 350;

    private static readonly Color
        Paper = Color.FromArgb(0xF6, 0xF7, 0xF9),
        Ink = Color.FromArgb(0x1B, 0x1D, 0x22),
        Quiet = Color.FromArgb(0x5F, 0x65, 0x70),
        Hairline = Color.FromArgb(0xE1, 0xE4, 0xEA),
        Accent = Color.FromArgb(0x1F, 0x6F, 0xD6),
        Good = Color.FromArgb(0x23, 0x8B, 0x57),
        Fair = Color.FromArgb(0xC9, 0x82, 0x12),
        Bad = Color.FromArgb(0xD0, 0x45, 0x36),
        Unknown = Color.FromArgb(0xB9, 0xBE, 0xC8);

    /// <param name="padFile">Picture of the controller, see PadStills.</param>
    /// <returns>PNG data.</returns>
    public static byte[] Draw(ConditionReport report, string padFile)
    {
        var charts = report.Sticks.Where(c => c.Days.Length > 0).ToArray();
        var hasBattery = report.Battery.Length > 0;
        var height = HeadHeight
            + report.Rows.Length * RowHeight + 24
            + (hasBattery ? BatteryHeight : 0)
            + (charts.Length > 0 ? ChartHeight + 90 : 0) // including heading and dates
            + (report.Usage is { } counted ? GetHeight(counted) : 0)
            + 60;                                        // footer

        using var sheet = new Sheet(W, height, Paper);
        sheet.Box(Color.White, new RectangleF(24, 24, W - 48, height - 48), 20);
        sheet.Picture(padFile, new RectangleF(W - Edge - 360, 44, 360, 240));
        sheet.Text(report.Title, 38, true, Ink, new RectangleF(Edge, 92, 700, 60));
        sheet.Text(report.About, 20, false, Quiet, new RectangleF(Edge, 150, 700, 90));

        float y = HeadHeight;
        foreach (var row in report.Rows)
        {
            Rule(sheet, Edge, y, W - 2 * Edge);
            Mark(sheet, row.Result, Edge + 14, y + RowHeight / 2f);
            sheet.Text(Loc.T(row.Name), 20, true, Ink, new RectangleF(Edge + 46, y + 13, 300, 32));
            var ink = row.Result == CheckResult.Waiting ? Quiet : Ink;
            sheet.Text(
                row.Value, 20, false, ink, new RectangleF(Edge + ValuesAt, y + 13, W - 2 * Edge - ValuesAt, 32));
            y += RowHeight;
        }

        Rule(sheet, Edge, y, W - 2 * Edge);
        y += 24;

        if (hasBattery)
        {
            sheet.Text(Loc.T("health.FullBattery"), 20, true, Ink, new RectangleF(Edge, y + 8, 340, 32));
            var width = (W - 2 * Edge - ValuesAt) / 3f;

            foreach (var (i, value) in report.Battery.Index())
            {
                var x = Edge + ValuesAt + i * width;
                sheet.Text(value.Value, 24, true, Ink, new RectangleF(x, y, width, 34));
                sheet.Text(value.Name, 15, false, Quiet, new RectangleF(x, y + 36, width - 8, 44));
            }

            y += BatteryHeight;
        }

        if (charts.Length > 0)
        {
            sheet.Text(Loc.T("health.StickHistory"), 20, true, Ink, new RectangleF(Edge, y, 700, 32));
            const int gap = 48;
            var width = (W - 2 * Edge - gap) / 2f;

            for (var i = 0; i < charts.Length; i++)
            {
                Chart(
                    sheet, charts[i], new RectangleF(Edge + i * (width + gap), y + 40, width, ChartHeight + 20));
            }

            y += ChartHeight + 90;
        }

        if (report.Usage is { } usage)
        {
            Usage(sheet, usage, y);
        }

        var end = $"Dualsmith · {DateTime.Now:dd.MM.yyyy}";
        sheet.Text(end, 15, false, Quiet, new RectangleF(Edge, height - 62, 600, 24));
        return sheet.ToPng();
    }

    private static int GetRows(int count, int inRow) => (count + inRow - 1) / inRow;

    private static int GetHeight(UsageReport usage) =>
        (usage.Buttons.Length > 0 ? TitleHeight + GetRows(usage.Buttons.Length, PressesInRow) * PressHeight + 16 : 0)
        + usage.Groups.Sum(group => TitleHeight + GetRows(group.Rows.Length, 2) * FactHeight + 24);

    // How often each button was pressed, with bars, then the other counters in two columns.
    private static void Usage(Sheet sheet, UsageReport usage, float y)
    {
        const int gap = 32, wideGap = 48;
        const HorizontalAlignment right = HorizontalAlignment.Right;
        if (usage.Buttons.Length > 0)
        {
            sheet.Text(Loc.T("info.ButtonPresses"), 20, true, Ink, new RectangleF(Edge, y, 600, 32));
            sheet.Text(usage.Total, 20, false, Quiet, new RectangleF(W - Edge - 480, y, 480, 32), right);
            y += TitleHeight;

            var width = (W - 2 * Edge - (PressesInRow - 1) * gap) / (float)PressesInRow;
            foreach (var (i, button) in usage.Buttons.Index())
            {
                var x = Edge + i % PressesInRow * (width + gap);
                var top = y + i / PressesInRow * PressHeight;
                sheet.Text(Loc.T(button.Name), 16, false, Quiet, new RectangleF(x, top, width - 96, 26));
                sheet.Text(button.Value, 18, true, Ink, new RectangleF(x + width - 130, top - 2, 130, 28), right);
                Bar(sheet, Hairline, x, top + 32, width);
                Bar(sheet, Accent, x, top + 32, width * (float)button.Part);
            }

            y += GetRows(usage.Buttons.Length, PressesInRow) * PressHeight + 16;
        }

        foreach (var group in usage.Groups)
        {
            sheet.Text(Loc.T(group.Title), 20, true, Ink, new RectangleF(Edge, y, 700, 32));
            y += TitleHeight;

            var rows = GetRows(group.Rows.Length, 2);
            var width = (W - 2 * Edge - wideGap) / 2f;
            foreach (var (i, row) in group.Rows.Index())
            {
                // First half on the left.
                var x = Edge + i / rows * (width + wideGap);
                var top = y + i % rows * FactHeight;
                sheet.Text(Loc.T(row.Name), 16, false, Quiet, new RectangleF(x, top, width - 170, 26));
                sheet.Text(row.Value, 16, true, Ink, new RectangleF(x + width - 160, top, 160, 26), right);
                Rule(sheet, x, top + FactHeight - 6, width);
            }

            y += rows * FactHeight + 24;
        }
    }

    private static void Bar(Sheet sheet, Color color, float x, float y, float width)
    {
        if (width < 1) return;

        const float thick = 6;
        // The round caps extend beyond the line.
        var end = x + MathF.Max(width - thick / 2, thick / 2 + 0.1f);
        sheet.Line(color, thick, new PointF(x + thick / 2, y + thick / 2), new PointF(end, y + thick / 2));
    }

    private static void Chart(Sheet sheet, StickCurve curve, RectangleF r)
    {
        sheet.Text(Loc.T(curve.Name), 16, true, Ink, new RectangleF(r.X, r.Y, r.Width, 24));
        sheet.Text(curve.Text, 15, false, Quiet, new RectangleF(r.X, r.Y + 23, r.Width, 22));
        var left = r.X + 44;
        var top = r.Y + 58;
        var bottom = r.Bottom - 28;

        // Percent to pixels.
        float Y(double v) => (float)(bottom - Math.Clamp(v / curve.Top, 0, 1) * (bottom - top));

        for (var i = 0; i <= 2; i++)
        {
            var v = curve.Top * i / 2;
            Rule(sheet, left, Y(v), r.Right - left);
            sheet.Text($"{v:0.#}%", 13, false, Quiet, new RectangleF(r.X, Y(v) - 10, 42, 20));
        }

        var from = curve.Days[0].Day.DayNumber;
        // 0 = a single day, drawn in the centre.
        var span = curve.Days[^1].Day.DayNumber - from;
        var points = curve.Days.Select(d => new PointF(
            span == 0 ? (left + r.Right) / 2 : left + (r.Right - left - 8) * (d.Day.DayNumber - from) / span,
            Y(d.Value))).ToArray();
        if (points.Length > 1)
        {
            sheet.Line(Accent, 2.5f, points);
        }

        // Mark the last day with a dot.
        sheet.Dot(Color.White, points[^1], 7);
        sheet.Dot(Accent, points[^1], 5);

        var last = $"{curve.Days[^1].Day:dd.MM.yyyy}";
        if (span == 0)
        {
            var middle = new RectangleF(left, bottom + 6, r.Right - left, 20);
            sheet.Text(last, 13, false, Quiet, middle, HorizontalAlignment.Center);
            return;
        }

        sheet.Text(
            $"{curve.Days[0].Day:dd.MM.yyyy}", 13, false, Quiet, new RectangleF(left, bottom + 6, 120, 20));
        sheet.Text(
            last, 13, false, Quiet, new RectangleF(r.Right - 120, bottom + 6, 120, 20), HorizontalAlignment.Right);
    }

    // A coloured circle with a tick, an exclamation mark, a cross or a dash.
    private static void Mark(Sheet sheet, CheckResult result, float x, float y)
    {
        var color = result switch
        {
            CheckResult.Good => Good,
            CheckResult.Fair => Fair,
            CheckResult.Bad => Bad,
            _ => Unknown
        };
        sheet.Dot(color, new PointF(x, y), 13);

        switch (result)
        {
            case CheckResult.Good:
                Sign(new(-5.5f, 0.5f), new(-1.5f, 4.5f), new(6, -4.5f));
                break;
            case CheckResult.Fair:
                Sign(new(0, -6), new(0, 1));
                sheet.Dot(Color.White, new PointF(x, y + 5.8f), 1.8f);
                break;
            case CheckResult.Bad:
                Sign(new(-4.5f, -4.5f), new(4.5f, 4.5f));
                Sign(new(-4.5f, 4.5f), new(4.5f, -4.5f));
                break;
            default: Sign(new(-5, 0), new(5, 0)); break;
        }

        void Sign(params PointF[] points) =>
            sheet.Line(Color.White, 2.6f, [.. points.Select(p => new PointF(x + p.X, y + p.Y))]);
    }

    // A thin line between two rows.
    private static void Rule(Sheet sheet, float x, float y, float width) =>
        sheet.Line(Hairline, 1, new PointF(x, y), new PointF(x + width, y));
}
