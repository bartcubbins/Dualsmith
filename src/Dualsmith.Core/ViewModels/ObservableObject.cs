// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Dualsmith.ViewModels;

/// <summary>Base class with change notification.</summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <param name="name">Empty if any property may have changed.</param>
    protected void OnPropertyChanged([CallerMemberName] string name = "") => PropertyChanged?.Invoke(this, new(name));

    /// <summary>Sets a field and raises PropertyChanged. Returns false if the value is unchanged.</summary>
    protected bool SetProperty<T>(ref T current, T value, [CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(current, value)) return false;

        current = value;
        OnPropertyChanged(name);

        return true;
    }
}
