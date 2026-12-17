// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections;
using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;

namespace Dualsmith.Controls;

/// <summary>
/// Localised text for XAML: Text="{c:T Key=settings.Language}". Several keys, separated by commas, are shown on
/// separate lines.
/// </summary>
[MarkupExtensionReturnType(ReturnType = typeof(string))]
public sealed partial class T : MarkupExtension
{
    public string Key { get; set; } = "";

    protected override object ProvideValue() =>
        string.Join('\n', Key.Split(',', StringSplitOptions.TrimEntries).Select(Loc.T));
}

/// <summary>Converts conditions to Visibility for x:Bind.</summary>
public static class VisibleIf
{
    public static Visibility Not(bool condition) => condition ? Visibility.Collapsed : Visibility.Visible;
    public static Visibility Both(bool one, bool other) => one && other ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility Key(PadAction action) =>
        action == PadAction.Key ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility Empty(string? text) =>
        string.IsNullOrEmpty(text) ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility Filled(string? text) =>
        string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
}

/// <summary>Displays a text from a view model and collapses the element while it is empty.</summary>
public sealed partial class BoundText : DependencyObject
{
    /// <summary>For a TextBlock.</summary>
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.RegisterAttached(
            "Text", typeof(string), typeof(BoundText), new PropertyMetadata(null, OnText));

    public static string? GetText(TextBlock of) => (string?)of.GetValue(TextProperty);
    public static void SetText(TextBlock of, string? value) => of.SetValue(TextProperty, value ?? "");

    private static void OnText(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var text = (TextBlock)d;
        text.Text = Loc.T((string)e.NewValue);
        text.Visibility = VisibleIf.Filled(text.Text);
    }

    /// <summary>For an InfoBar, collapsed while closed.</summary>
    public static readonly DependencyProperty MessageProperty =
        DependencyProperty.RegisterAttached(
            "Message", typeof(string), typeof(BoundText), new PropertyMetadata(null, OnMessage));

    public static string? GetMessage(InfoBar of) => (string?)of.GetValue(MessageProperty);
    public static void SetMessage(InfoBar of, string? value) => of.SetValue(MessageProperty, value ?? "");

    private static void OnMessage(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var bar = (InfoBar)d;
        bar.Message = Loc.T((string)e.NewValue);
        bar.IsOpen = bar.Message != "";
        bar.Visibility = VisibleIf.Filled(bar.Message);
    }
}

/// <summary>Creates elements from a template without containers or virtualisation. Intended for short lists.</summary>
public sealed partial class Repeater : DependencyObject
{
    public static readonly DependencyProperty TemplateProperty =
        DependencyProperty.RegisterAttached(
            "Template", typeof(DataTemplate), typeof(Repeater), new PropertyMetadata(null));

    public static DataTemplate? GetTemplate(FrameworkElement of) => (DataTemplate?)of.GetValue(TemplateProperty);
    public static void SetTemplate(FrameworkElement of, DataTemplate? value) => of.SetValue(TemplateProperty, value);

    /// <summary>Items source. The template must be set first.</summary>
    public static readonly DependencyProperty ItemsProperty = DependencyProperty.RegisterAttached(
        "Items", typeof(object), typeof(Repeater),
        new PropertyMetadata(null, (d, e) => Fill((FrameworkElement)d, e.NewValue)));

    public static object? GetItems(FrameworkElement of) => of.GetValue(ItemsProperty);
    public static void SetItems(FrameworkElement of, object? value) => of.SetValue(ItemsProperty, value);

    private static void Fill(FrameworkElement of, object? value)
    {
        var template = GetTemplate(of)
            ?? throw new InvalidOperationException($"{of.Name} has no template for its items");
        var made = (value as IEnumerable ?? Array.Empty<object>())
            .Cast<object>()
            .Select(item => CreateElement(template, item))
            .ToList();

        if (of is ItemsControl list)
        {
            list.Items.Clear();
            foreach (var one in made)
            {
                list.Items.Add(one);
            }
        }
        else if (of is Panel panel)
        {
            panel.Children.Clear();
            foreach (var one in made)
            {
                panel.Children.Add(one);
            }
        }
    }

    public static FrameworkElement CreateElement(DataTemplate template, object item)
    {
        var one = (FrameworkElement)template.LoadContent()!;
        one.DataContext = item;
        return one;
    }
}
