// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Windows.Input;

namespace Dualsmith.ViewModels;

/// <summary>A command that is always enabled.</summary>
public sealed class RelayCommand(Action work) : ICommand
{
    /// <summary>Never raised, but required by the interface.</summary>
    public event EventHandler? CanExecuteChanged { add { } remove { } }

    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => work();
}

/// <summary>An asynchronous command that is disabled while running.</summary>
/// <param name="isPossible">Call <see cref="NotifyCanExecuteChanged"/> when the result changes.</param>
public sealed class AsyncRelayCommand(Func<Task> work, Func<bool>? isPossible = null) : ICommand
{
    private bool _isRunning;

    public event EventHandler? CanExecuteChanged;

    public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

    public bool CanExecute(object? parameter) => !_isRunning && (isPossible?.Invoke() ?? true);

    /// <summary>Button clicks are not awaited, so errors go to the global handler.</summary>
    public async void Execute(object? parameter) => await ExecuteAsync();

    /// <summary>Ignored while already running, as a second click can arrive before the button is disabled.</summary>
    public async Task ExecuteAsync()
    {
        if (_isRunning) return;

        _isRunning = true;
        NotifyCanExecuteChanged();

        try
        {
            await work();
        }
        finally
        {
            _isRunning = false;
            NotifyCanExecuteChanged();
        }
    }
}
