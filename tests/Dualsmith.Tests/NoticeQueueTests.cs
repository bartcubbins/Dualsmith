// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Xunit;

namespace Dualsmith.Tests;

public class NoticeQueueTests
{
    private const double Seconds = 5;

    private readonly NoticeQueue _queue = new();

    private static Notice Of(string key, NoticeKind kind = NoticeKind.Connection, string title = "") =>
        new(kind, key, title, "", NoticeLight.Blue);

    [Fact]
    public void ShownInOrder()
    {
        Assert.True(_queue.Add(Of("A")));
        Assert.False(_queue.Add(Of("B")));
        Assert.False(_queue.Add(Of("A", NoticeKind.Battery)));

        Assert.Equal("A", _queue.Shown?.Key);
        Assert.Equal("B", _queue.Next()?.Key);
        Assert.Equal(NoticeKind.Battery, _queue.Next()?.Kind);
        Assert.Null(_queue.Next());
        Assert.Null(_queue.Shown);
    }

    [Fact]
    public void KeepsOnlyLatestState()
    {
        _queue.Add(Of("A", title: "connected"));
        Assert.True(_queue.Add(Of("A", title: "disconnected")));
        Assert.Equal("disconnected", _queue.Shown?.Title);

        _queue.Add(Of("B", title: "connected"));
        Assert.False(_queue.Add(Of("B", title: "disconnected")));
        Assert.Equal("disconnected", _queue.Next()?.Title);
        Assert.Null(_queue.Next());
    }

    [Fact]
    public void ShorterWhenOthersWait()
    {
        _queue.Add(Of("A"));
        _queue.Start(100);
        Assert.False(_queue.IsOver(104.9, Seconds, false));
        Assert.True(_queue.IsOver(105, Seconds, false));

        _queue.Add(Of("B"));
        Assert.False(_queue.IsOver(102, Seconds, false));
        Assert.True(_queue.IsOver(100 + NoticeQueue.ShortSeconds, Seconds, false));
    }

    [Fact]
    public void StaysUnderPointer()
    {
        _queue.Add(Of("A"));
        _queue.Start(0);
        Assert.False(_queue.IsOver(60, Seconds, true));
        Assert.False(_queue.IsOver(64, Seconds, false));
        Assert.True(_queue.IsOver(65, Seconds, false));
    }

    [Fact]
    public void EmptyQueueNeverExpires() => Assert.False(_queue.IsOver(1000, Seconds, false));
}
