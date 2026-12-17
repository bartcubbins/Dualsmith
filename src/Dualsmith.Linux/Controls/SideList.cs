// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Windows.Foundation;

namespace Dualsmith.Controls;

/// <summary>
/// Vertical list next to its settings. In a narrow window it moves above them and uses several columns.
/// </summary>
public sealed partial class SideList : ListView
{
    public SideList() => InitializeComponent();
}

/// <summary>Equal columns, as many as fit, or a single one if the list is narrow.</summary>
internal sealed partial class EqualRowsPanel : Panel
{
    private const double Wide = 440, Min = 270;

    private static int ColumnsIn(double width) => width >= Wide ? (int)(width / Min) : 1;

    protected override Size MeasureOverride(Size room)
    {
        var columns = double.IsInfinity(room.Width) ? 1 : ColumnsIn(room.Width);
        foreach (var child in Children)
        {
            child.Measure(new Size(room.Width / columns, double.PositiveInfinity));
        }

        var width = double.IsInfinity(room.Width) ? Children.Max(c => c.DesiredSize.Width) : room.Width;
        return new Size(width, Children.Chunk(columns).Sum(GetHeight));
    }

    protected override Size ArrangeOverride(Size room)
    {
        var columns = ColumnsIn(room.Width);
        var (width, top) = (room.Width / columns, 0.0);

        foreach (var row in Children.Chunk(columns))
        {
            for (var i = 0; i < row.Length; i++)
            {
                row[i].Arrange(new Rect(i * width, top, width, GetHeight(row)));
            }

            top += GetHeight(row);
        }

        return room;
    }

    private static double GetHeight(UIElement[] row) => row.Max(c => c.DesiredSize.Height);
}
