// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class PageHistoryTests
{
    private readonly PageHistory _history = new();

    private void Open(string page, string? profile)
    {
        _history.SetNext(new(page, profile));
        _history.Visit(page);
    }

    private void Back() => _history.Visit(_history.StepBack()!.Value.Page);

    [Fact]
    public void GoesBackInOrder()
    {
        Assert.False(_history.CanGoBack);
        Assert.Null(_history.StepBack());
        _history.Visit("tester");
        _history.Visit("sound");
        Back();
        Assert.Equal("tester", _history.Now.Page);
        Back();
        Assert.Equal("home", _history.Now.Page);
        Assert.False(_history.CanGoBack);
    }

    [Fact]
    public void IgnoresSamePage()
    {
        _history.Visit("tester");
        _history.Visit("tester");
        Back();
        Assert.Equal("home", _history.Now.Page);
    }

    [Fact]
    public void ProfileAppliesOnlyToSetupPages()
    {
        Open("lighting", "race");
        _history.Visit("emulation");
        Assert.Equal("race", _history.Now.Profile);
        _history.Visit("sound");
        Assert.Null(_history.Now.Profile);
        _history.Visit("lighting");
        Assert.Null(_history.Now.Profile);
        Back();
        Back();
        Assert.Equal(new PageStop("emulation", "race"), _history.Now);
    }

    [Fact]
    public void BackRestoresProfile()
    {
        _history.Visit("games");
        Open("lighting", "race");
        Back();
        Assert.Equal(new PageStop("games", "race"), _history.Now);
    }

    [Fact]
    public void HistoryIsLimited()
    {
        for (var i = 0; i < 200; i++)
        {
            _history.Visit(i % 2 == 0 ? "tester" : "sound");
        }

        var steps = 0;
        for (; _history.CanGoBack; steps++)
        {
            Back();
        }

        Assert.Equal(50, steps);
    }
}
