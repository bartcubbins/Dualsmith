// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Views;

/// <summary>Guides: topics on the left, the selected one on the right as an animated tutorial.</summary>
public sealed partial class GuidePage : UserControl
{
    private const double Narrow = 720;

    // Preserved while the app runs.
    private static int _chosen;

    /// <summary>First topic about a page, or null.</summary>
    public static string? GetTopic(string page) =>
        page == "home"
            ? null
            : GuideTopic.All.FirstOrDefault(t => t.Page == page && t.Title != "guide.Problems")?.Title;

    public static void Choose(string title) =>
        _chosen = Math.Max(0, Array.FindIndex(GuideTopic.All, t => t.Title == title));

    private readonly List<Button> _steps = [];
    private GuideScreen? _screen;
    private int _shown = -1;

    public GuidePage()
    {
        InitializeComponent();
        var template = (DataTemplate)Resources["Topic"];

        foreach (var topic in GuideTopic.All)
        {
            Topics.Items.Add(Repeater.CreateElement(template, topic));
            Box.Items.Add(Loc.T(topic.Title));
        }

        Show(_chosen);
    }

    private void Arrange(object sender, SizeChangedEventArgs e)
    {
        var isNarrow = e.NewSize.Width < Narrow;
        All.ColumnDefinitions[0].Width = new GridLength(isNarrow ? 0 : 290);
        All.ColumnSpacing = isNarrow ? 0 : 20;
        Topics.Visibility = VisibleIf.Not(isNarrow);
        Box.Visibility = isNarrow ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ChooseInList(object sender, SelectionChangedEventArgs e) => Show(Topics.SelectedIndex);

    private void ChooseInBox(object sender, SelectionChangedEventArgs e) => Show(Box.SelectedIndex);

    private void Show(int index)
    {
        // The list and the dropdown update each other.
        if (index < 0 || index == _shown) return;

        _chosen = _shown = index;
        Topics.SelectedIndex = index;
        Box.SelectedIndex = index;
        var topic = GuideTopic.All[index];
        Heading.Text = Loc.T(topic.Title);
        OpenPage.Content = Loc.F("guide.OpenThePage", MainWindow.GetTitle(topic.Page));

        Lines.Children.Clear();
        _steps.Clear();
        _screen = null;

        var lines = topic.Lines;
        foreach (var line in lines)
        {
            if (line.Number > 0 && _screen == null)
            {
                _screen = new GuideScreen(
                    topic,
                    [.. lines
                        .Where(l => l.Number > 0)
                        .Select((l, i) => GuidePlayer.GetLength(l.Text, topic.Scenes[i].Seconds))]);
                _screen.StepChanged += Mark;
                Lines.Children.Add(_screen);
            }

            var made = Repeater.CreateElement((DataTemplate)Resources[line.Number > 0 ? "Step" : "Words"], line);
            if (made is Button step)
            {
                _steps.Add(step);
            }

            Lines.Children.Add(made);
        }
    }

    // Highlights the current step.
    private void Mark(int now)
    {
        for (var i = 0; i < _steps.Count; i++)
        {
            ((Border)_steps[i].Content).Style = i == now ? Ui.Style("StepNowStyle") : null;
        }
    }

    private void GoToStep(object sender, RoutedEventArgs e) => _screen?.GoToStep(_steps.IndexOf((Button)sender));

    private void Open(object sender, RoutedEventArgs e) => App.Window?.Open(GuideTopic.All[_shown].Page);
}
