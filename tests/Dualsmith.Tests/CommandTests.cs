// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class CommandTests
{
    [Fact]
    public void RaisesOnlyRealChanges()
    {
        var told = new List<string?>();
        var lamp = new Lamp();
        lamp.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        lamp.Color = "blue";
        lamp.Color = "blue";
        lamp.Everything();

        Assert.Equal([nameof(Lamp.Color), ""], told);
        Assert.Equal(1, lamp.Changes);
    }

    [Fact]
    public async Task DisabledWhileRunning()
    {
        var work = new TaskCompletionSource();
        var runs = 0;
        var states = new List<bool>();
        var command = new AsyncRelayCommand(() =>
        {
            runs++;
            return work.Task;
        });
        command.CanExecuteChanged += (_, _) => states.Add(command.CanExecute(null));

        var first = command.ExecuteAsync();
        // The second press.
        command.Execute(null);
        Assert.False(command.CanExecute(null));
        work.SetResult();
        await first;

        Assert.Equal(1, runs);
        Assert.Equal([false, true], states);
    }

    [Fact]
    public async Task EnabledAfterFailure()
    {
        var command = new AsyncRelayCommand(() => throw new IOException("unplugged"));

        await Assert.ThrowsAsync<IOException>(command.ExecuteAsync);

        Assert.True(command.CanExecute(null));
    }

    /// <summary>The app logs these exceptions, see App.xaml.cs.</summary>
    [Fact]
    public void FailureReachesUiThread()
    {
        var before = SynchronizationContext.Current;
        var window = new WindowThread();
        SynchronizationContext.SetSynchronizationContext(window);
        try
        {
            new AsyncRelayCommand(() => throw new IOException("unplugged")).Execute(null);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }

        Assert.IsType<IOException>(window.Error);
    }

    [Fact]
    public void FollowsCondition()
    {
        var ready = false;
        var command = new AsyncRelayCommand(() => Task.CompletedTask, () => ready);
        Assert.False(command.CanExecute(null));

        ready = true;

        Assert.True(command.CanExecute(null));
    }

    private sealed class Lamp : ObservableObject
    {
        public int Changes { get; private set; }

        public string Color
        {
            get;
            set
            {
                if (SetProperty(ref field, value))
                {
                    Changes++;
                }
            }
        } = "";

        public void Everything() => OnPropertyChanged("");
    }

    private sealed class WindowThread : SynchronizationContext
    {
        public Exception? Error { get; private set; }

        public override void Post(SendOrPostCallback d, object? state)
        {
            try
            {
                d(state);
            }
            catch (Exception ex)
            {
                Error = ex;
            }
        }
    }
}
