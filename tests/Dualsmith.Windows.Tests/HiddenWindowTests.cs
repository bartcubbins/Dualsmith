// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Platform;
using Xunit;

namespace Dualsmith.Tests;

public class HiddenWindowTests
{
    [Fact]
    public void KeepsOtherNotificationFlags()
    {
        static bool Is(string profile) => DesktopNotices.IsUnrestricted(
            [0x43, 0x42, 1, .. System.Text.Encoding.Unicode.GetBytes($"Microsoft.QuietHoursProfile.{profile}"), 0xCA]);

        Assert.True(Is("Unrestricted"));
        Assert.False(Is("PriorityOnly"));
        Assert.False(DesktopNotices.IsUnrestricted([]));
    }

    [Fact]
    public void RunsWorkInOrder()
    {
        List<string> done = [];
        var threads = new HashSet<int>();
        var steps = 0;

        void Do(string work)
        {
            done.Add(work);
            threads.Add(Environment.CurrentManagedThreadId);
        }

        using var made = new ManualResetEventSlim();
        HiddenWindow window = null!;
        var thread = new Thread(() =>
        {
            using (window = new HiddenWindow())
            {
                window.Post(() => Do("before"));
                made.Set();
                window.Run(10, () => steps++);
                Do("end");
            }
        });
        thread.Start();
        Assert.True(made.Wait(5000));

        window.Post(() => Do("first"));
        // Does not affect the others.
        window.Post(() => throw new InvalidOperationException("A test"));
        window.Post(() => Do("second"));
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref steps) > 2, 5000));
        window.Post(window.End);

        Assert.True(thread.Join(5000));
        Assert.Equal(["before", "first", "second", "end"], done);
        Assert.Equal(thread.ManagedThreadId, Assert.Single(threads));
    }
}
