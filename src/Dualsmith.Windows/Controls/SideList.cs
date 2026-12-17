// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;

namespace Dualsmith.Controls;

/// <summary>
/// Vertical list next to its settings. In a narrow window it moves above them and uses several columns.
/// </summary>
public sealed partial class SideList : ListView
{
    private const double Wide = 440, Min = 270;

    // These types are only created by WinUI, so Native AOT would trim them and the casts below would fail.
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ItemsPanelTemplate))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ItemsWrapGrid))]
    public SideList()
    {
        SelectionMode = ListViewSelectionMode.Single;
        SizeChanged += (_, e) => Arrange(e.NewSize.Width);
    }

    private void Arrange(double width)
    {
        var one = Math.Floor(width / Math.Max(1, (int)(width / Min)));
        if (ItemsPanelRoot is ItemsWrapGrid now && width >= Wide)
        {
            now.ItemWidth = one;
        }
        else if (ItemsPanelRoot is ItemsWrapGrid != width >= Wide)
        {
            var panel = width >= Wide
                ? $"<ItemsWrapGrid Orientation='Horizontal' ItemWidth='{(int)one}' ItemHeight='60' />"
                : "<ItemsStackPanel />";
            ItemsPanel = (ItemsPanelTemplate)XamlReader.Load(
                "<ItemsPanelTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>"
                + panel
                + "</ItemsPanelTemplate>");
        }
    }
}
