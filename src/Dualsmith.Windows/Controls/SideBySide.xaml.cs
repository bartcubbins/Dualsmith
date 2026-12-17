// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace Dualsmith.Controls;

/// <summary>Two elements side by side, each with a title and a caption.</summary>
public sealed partial class SideBySide : UserControl
{
    private const double Tall = 270, Low = 244;

    public SideBySide()
    {
        InitializeComponent();
        ShowsBelow = false;
    }

    /// <summary>The user clicked a side, 0 = left, 1 = right.</summary>
    public event Action<int>? Chosen;

    /// <summary>Text keys.</summary>
    public string LeftName
    {
        get => LeftTitle.Text;
        set => LeftTitle.Text = Loc.T(value);
    }

    public string RightName
    {
        get => RightTitle.Text;
        set => RightTitle.Text = Loc.T(value);
    }

    public UIElement Left
    {
        get => LeftBox.Child;
        set => LeftBox.Child = value;
    }

    public UIElement Right
    {
        get => RightBox.Child;
        set => RightBox.Child = value;
    }

    /// <summary>Optional content below each side.</summary>
    public FrameworkElement? LeftBelow
    {
        get => LeftMore.Content as FrameworkElement;
        set => LeftMore.Content = value;
    }

    public FrameworkElement? RightBelow
    {
        get => RightMore.Content as FrameworkElement;
        set => RightMore.Content = value;
    }

    /// <summary>Reduces the height of the pictures.</summary>
    public bool ShowsBelow
    {
        get;
        set
        {
            field = value;
            LeftBox.Height = RightBox.Height = value ? Low : Tall;
            LeftMore.Visibility = RightMore.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>Dims the other side. Null resets both.</summary>
    public void Choose(int? index)
    {
        LeftColumn.Opacity = index == 1 ? 0.45 : 1;
        RightColumn.Opacity = index == 0 ? 0.45 : 1;
    }

    private void TapLeft(object sender, TappedRoutedEventArgs e) => Chosen?.Invoke(0);

    private void TapRight(object sender, TappedRoutedEventArgs e) => Chosen?.Invoke(1);
}
