// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>Effect of a trigger with its parameters.</summary>
public sealed partial class TriggerEffectEditor : UserControl
{
    public TriggerEffectEditor() => InitializeComponent();

    public TriggerEffectViewModel? Effect
    {
        get;
        set
        {
            if (field == value || value == null) return;

            field = value;
            // Create a new list, because the old one is bound to the previous effect.
            var list = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, Header = value.Name };
            var all = (StackPanel)Kind.Parent;
            all.Children[0] = Kind = list;
            Pick.Bind(list, TriggerEffectViewModel.Types, value.Type);
            Ui.Bind(value.Type, nameof(value.Type.Value), () => Show(value));
            Ui.Bind(value, nameof(value.Shape), () => ShowShape(value));
        }
    }

    /// <param name="pressed">How far the trigger is pressed, 0..1.</param>
    public void Update(double pressed) => Graph.Update(pressed);

    private void ShowShape(TriggerEffectViewModel effect)
    {
        if (effect != Effect) return;

        var shape = effect.Shape;
        Graph.Show(shape);
        Graph.Visibility = shape.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Show(TriggerEffectViewModel effect)
    {
        if (effect != Effect) return;

        Repeater.SetItems(Parameters, effect.Parameters);
        Bytes.Visibility = effect.IsRaw ? Visibility.Visible : Visibility.Collapsed;

        if (effect.IsRaw)
        {
            Bytes.Text = effect.Bytes;
        }
    }

    private void ParseBytes(object sender, TextChangedEventArgs e)
    {
        if (Effect is { IsRaw: true } effect)
        {
            effect.SetBytes(Bytes.Text);
        }
    }
}
