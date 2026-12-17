// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Platform;
using Xunit;

namespace Dualsmith.Tests;

public class SingleInstanceTests
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    // A simulated instance whose thread holds the mutex until it ends.
    private sealed class Copy
    {
        private readonly ManualResetEventSlim _taken = new(), _end = new();
        private readonly Thread _thread;

        public SingleInstance Instance { get; }
        public bool Runs { get; private set; }

        public Copy(string folder, bool show = true, int patience = 0)
        {
            Instance = new SingleInstance(folder);
            _thread = new Thread(() =>
            {
                Runs = Instance.TryAcquire(show, TimeSpan.FromMilliseconds(patience));
                _taken.Set();

                if (Runs)
                {
                    _end.Wait();
                }
            });
            _thread.Start();
        }

        public Copy Started()
        {
            Assert.True(_taken.Wait(10_000));
            return this;
        }

        public void End()
        {
            _end.Set();
            _thread.Join();
            Instance.Dispose();
        }
    }

    [Fact]
    public void SecondInstanceActivatesFirst()
    {
        var first = new Copy(_folder).Started();
        var second = new Copy(_folder.ToUpperInvariant() + "\\").Started();
        Assert.True(first.Runs);
        Assert.False(second.Runs);
        Assert.True(first.Instance.ShowRequest!.WaitOne(0));
        second.End();
        first.End();
    }

    [Fact]
    public void AutostartDoesNotOpenWindow()
    {
        var first = new Copy(_folder).Started();
        var second = new Copy(_folder, show: false).Started();
        Assert.False(second.Runs);
        Assert.False(first.Instance.ShowRequest!.WaitOne(0));
        second.End();
        first.End();
    }

    [Fact]
    public void ReplacesClosingInstance()
    {
        var first = new Copy(_folder).Started();
        var second = new Copy(_folder, patience: 10_000);
        Thread.Sleep(100);
        first.End();
        Assert.True(second.Started().Runs);
        Assert.False(second.Instance.ShowRequest!.WaitOne(0));
        second.End();
    }

    [Fact]
    public void DataFoldersAreIndependent()
    {
        var first = new Copy(_folder).Started();
        var second = new Copy(_folder + "2").Started();
        Assert.True(first.Runs && second.Runs);
        second.End();
        first.End();
    }
}
