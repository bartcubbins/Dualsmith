// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;

namespace Dualsmith.ViewModels;

/// <summary>A setting for controls that do not depend on its type.</summary>
public interface ISetting : INotifyPropertyChanged
{
    object? Any { get; set; }
}

/// <summary>A bindable value that reads from and writes to a settings object.</summary>
public sealed class Setting<T>(Func<T> read, Action<T> write, Action? changed = null) : ObservableObject, ISetting
{
    public T Value
    {
        get => read();
        set
        {
            if (EqualityComparer<T>.Default.Equals(read(), value)) return;

            write(value);
            OnPropertyChanged();
            changed?.Invoke();
        }
    }

    object? ISetting.Any
    {
        get => Value;
        set => Value = (T)value!;
    }

    /// <summary>Call if the value was changed elsewhere.</summary>
    public void Refresh() => OnPropertyChanged(nameof(Value));
}

/// <summary>
/// Base for settings view models. Each edit schedules a save and raises a change for all properties, so dependent
/// values can be plain properties. Independent of WinUI. Animated content is not bound, pages draw it directly.
/// </summary>
public abstract class SettingsGroup(Action save) : ObservableObject
{
    private readonly List<Action> _refresh = [];

    protected Setting<T> Edit<T>(Func<T> read, Action<T> write)
    {
        var s = new Setting<T>(read, write, Changed);
        _refresh.Add(s.Refresh);
        return s;
    }

    protected void Changed()
    {
        save();
        OnPropertyChanged("");
    }

    /// <summary>Reloads all values after an external change.</summary>
    public virtual void Refresh()
    {
        foreach (var r in _refresh)
        {
            r();
        }

        OnPropertyChanged("");
    }
}
