// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using Dualsmith.Core;
using Dualsmith.Core.History;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Dualsmith.Controls;

/// <summary>Helpers and styles for UI created in code.</summary>
public static class Ui
{
    /// <summary>
    /// Calls <paramref name="tick"/> again and again while the control is on the screen. A timer that is still
    /// subscribed holds the control and the control holds the timer: .NET cannot see that circle through WinUI, and
    /// every closed page would stay in memory.
    /// </summary>
    public static void RunEvery(FrameworkElement control, double milliseconds, Action tick)
    {
        var timer = control.DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        control.Loaded += (_, _) =>
        {
            timer.Tick -= OnTick;
            timer.Tick += OnTick;
            timer.Start();
        };
        control.Unloaded += (_, _) =>
        {
            timer.Stop();
            timer.Tick -= OnTick;
        };

        void OnTick(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object e) => Logged.Run(tick);
    }

    public static Style Style(string key) => (Style)Application.Current.Resources[key];

    /// <summary>Highlights notes that currently apply.</summary>
    public static Style NoteStyle(bool isNow) => Style(isNow ? "AccentNoteStyle" : "NoteStyle");

    public static Style ButtonStyle(bool isMain) => Style(isMain ? "AccentButtonStyle" : "DefaultButtonStyle");

    public static Style ResultStyle(CheckResult result) => Style(result switch
    {
        CheckResult.Good => "GoodNoteStyle",
        CheckResult.Fair => "FairNoteStyle",
        CheckResult.Bad => "BadNoteStyle",
        _ => "NoteStyle",
    });

    /// <summary>Icon for the result, empty if unknown.</summary>
    public static string ResultSign(CheckResult result) => result switch
    {
        CheckResult.Good => "\uE73E",
        CheckResult.Fair => "\uE7BA",
        CheckResult.Bad => "\uE783",
        _ => "",
    };

    public static Windows.UI.Color ToColor(Rgb c) => Windows.UI.Color.FromArgb(255, c.R, c.G, c.B);

    /// <summary>Converts 0xRRGGBB.</summary>
    public static Windows.UI.Color ToColor(int c) =>
        Windows.UI.Color.FromArgb(255, (byte)(c >> 16), (byte)(c >> 8), (byte)c);

    public static SolidColorBrush ToBrush(int c) => new(ToColor(c));

    public static TextBlock Text(string text = "") =>
        new() { Text = Loc.T(text), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

    public static TextBlock Note(string text = "") => new() { Text = Loc.T(text), Style = Style("NoteStyle") };

    public static TextBlock Heading(string text) =>
        new() { Text = Loc.T(text), Style = Style("BodyStrongTextBlockStyle") };

    public static FontIcon Icon(string glyph, double size = 16) => new() { Glyph = glyph, FontSize = size };

    /// <summary>
    /// Scrollable page content. The margin is part of the content, because padding on the ScrollViewer would clip it.
    /// The nested grids work around a centring issue of ScrollViewer with MaxWidth.
    /// </summary>
    public static ScrollViewer Page(UIElement content) => new()
    {
        Content = new Grid
        {
            Padding = new Thickness(24, 8, 24, 24),
            Children = { new Grid { MaxWidth = 1400, Children = { content } } }
        },
        HorizontalScrollMode = ScrollMode.Disabled,
    };

    public static StackPanel Stack(params UIElement[] children) => Fill(new StackPanel { Spacing = 12 }, children);

    public static StackPanel Row(params UIElement[] children) =>
        Fill(new StackPanel { Spacing = 8, Orientation = Orientation.Horizontal }, children);

    private static StackPanel Fill(StackPanel p, UIElement[] children)
    {
        foreach (var c in children)
        {
            p.Children.Add(c);
        }

        return p;
    }

    /// <summary>
    /// Runs <paramref name="apply"/> now and each time the property changes. The page and its view model live equally
    /// long, so nothing unsubscribes.
    /// </summary>
    public static void Bind(INotifyPropertyChanged source, string property, Action apply)
    {
        source.PropertyChanged += (_, e) =>
        {
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == property)
            {
                apply();
            }
        };
        apply();
    }

    /// <summary>
    /// Shows the element only while the condition holds. Evaluated after every change of the view model.
    /// </summary>
    public static T ShowWhen<T>(INotifyPropertyChanged source, Func<bool> visible, T element) where T : FrameworkElement
    {
        void Apply() => element.Visibility = visible() ? Visibility.Visible : Visibility.Collapsed;

        source.PropertyChanged += (_, _) => Apply();
        Apply();
        return element;
    }

    public static CheckBox Check(string text, Setting<bool> setting)
    {
        var c = new CheckBox { Content = Loc.T(text), MinWidth = 0 };
        c.Click += (_, _) => setting.Value = c.IsChecked == true;
        Bind(setting, nameof(setting.Value), () => c.IsChecked = setting.Value);

        return c;
    }

    public static Button Button(string text, Action click, bool accent = false)
    {
        var b = new Button { Content = Loc.T(text), Style = ButtonStyle(accent) };
        b.Click += (_, _) => click();
        return b;
    }
}
