// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Pad3D;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Dualsmith.Controls;

/// <summary>
/// Hosts the page for the selected controller. Recreates it when another controller is selected and calls it for every
/// frame.
/// </summary>
internal sealed partial class PageFrame : UserControl
{
    // In simple mode everything is updated by the timer, at most 15 times per second.
    private const double SimpleFrameMs = 66;
    // Only the waves are animated then.
    private const int EmptyFps = 30;
    private readonly bool _simple = AppServices.Settings.Settings.SimpleMode;
    private readonly Func<PageFrame, DeviceContext, DevicePage> _make;
    private readonly FrameLimit _limit = new();
    private DeviceContext? _ctx;
    private bool _loaded;

    /// <summary>Null without a controller.</summary>
    public DevicePage? Page { get; private set; }

    /// <summary>State preserved when the page is recreated.</summary>
    public object? Kept { get; set; }

    /// <summary>Controller of a guide, shown regardless of the selection.</summary>
    public DeviceContext? Demo { get; init; }

    /// <summary>Handles dialogs in a guide.</summary>
    public Action<Views.StepDialog>? TakesDialog { get; init; }

    /// <summary>Navigates to a page by its tag, optionally for a profile.</summary>
    public Action<string, string?> Go { get; init; } = (page, profile) => App.Window?.Open(page, profile);

    /// <summary>The page uses the full width and at least the height of the window.</summary>
    public bool Fills { get; init; }

    /// <param name="frameMs">
    /// Interval of <see cref="DevicePage.OnFrame"/>. Texts and charts need no more than 15 updates per second.
    /// </param>
    public PageFrame(Func<PageFrame, DeviceContext, DevicePage> make, double frameMs = 15)
    {
        _make = make;
        IsTabStop = false;
        Ui.RunEvery(this, _simple ? Math.Max(frameMs, SimpleFrameMs) : frameMs, OnTick);
        Loaded += (_, _) =>
        {
            _loaded = true;
            Attach(Demo ?? AppServices.Selected);
        };
        Unloaded += (_, _) =>
        {
            _loaded = false;
            Detach();
        };
        if (!_simple)
        {
            Sight.OnEachFrame(this, OnRendering);
        }
    }

    /// <summary>Recreates the page after a major change.</summary>
    public void Remake()
    {
        if (_ctx == null) return;

        Page?.OnLeave();
        Page = _make(this, _ctx);
        Content = Fills ? Full(Page) : Ui.Page(Page);
    }

    private void Attach(DeviceContext? ctx)
    {
        Detach();
        _ctx = ctx;

        if (ctx == null)
        {
            Content = NoController.OnPage();
            return;
        }

        Remake();
        ctx.Device.InputReceived += OnReport;
    }

    private void Detach()
    {
        if (_ctx == null) return;

        _ctx.Device.InputReceived -= OnReport;
        Page?.OnLeave();
        Page = null;
        _ctx = null;
    }

    private static ScrollViewer Full(UIElement content)
    {
        var all = new Grid { Children = { content } };
        var view = new ScrollViewer { Content = all, HorizontalScrollMode = ScrollMode.Disabled };
        view.SizeChanged += (_, e) => all.MinHeight = e.NewSize.Height;

        return view;
    }

    private void OnReport(DualSenseDevice device, InputState state) => Page?.OnReport(device, state);

    private void OnRendering(object? sender, object e)
    {
        if (!_loaded || App.Window is { IsMinimized: true } || !_limit.IsDue(Page?.MaxFps ?? EmptyFps)) return;

        if (Page is { } page)
        {
            page.OnSmoothFrame(page.Context.Device.State);
        }
        else
        {
            (Content as NoController)?.Draw();
        }
    }

    private void OnTick()
    {
        if (!_loaded) return;

        var selected = Demo ?? AppServices.Selected;
        if (selected != _ctx)
        {
            Attach(selected);
        }

        if (Page is not { } page) return;

        var state = page.Context.Device.State;
        if (_simple && App.Window is not { IsMinimized: true })
        {
            page.OnSmoothFrame(state);
        }

        page.OnFrame(state);
    }
}
