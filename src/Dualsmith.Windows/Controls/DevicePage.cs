// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>
/// Base for pages about a controller. Created by <see cref="PageFrame"/> and discarded when another controller is
/// selected.
/// </summary>
public abstract partial class DevicePage : UserControl
{
    internal PageFrame Frame { get; }
    internal DeviceContext Context { get; }

    /// <summary>The page is shown in a guide and must not change anything outside of it.</summary>
    protected bool IsDemo => Frame.Demo != null;

    private protected DevicePage(PageFrame frame, DeviceContext ctx)
    {
        Frame = frame;
        Context = ctx;
        IsTabStop = false;
    }

    /// <summary>The page uses the sticks, so they do not navigate.</summary>
    public virtual bool NeedsSticks => false;

    /// <summary>The page uses all buttons. Only holding circle leaves it.</summary>
    public virtual bool NeedsButtons => false;

    /// <summary>Buttons are temporarily used for something else and do not navigate.</summary>
    public virtual bool KeepsButtons => false;

    /// <summary>A keyboard key mapped to a controller button was pressed.</summary>
    public virtual void OnButtons(Buttons button) { }

    /// <summary>A letter from A to Z was typed.</summary>
    public virtual void OnLetter(char letter) { }

    /// <summary>Progress of holding circle to leave the page.</summary>
    /// <param name="part">Progress, 0..1.</param>
    public virtual void ShowLeaving(double part) { }

    /// <summary>The settings were changed elsewhere, for example on the phone.</summary>
    public virtual void RefreshSettings() { }

    /// <summary>Frame rate limit for pages without fast movement, 0 = limit from the settings.</summary>
    protected internal virtual int MaxFps => 0;

    /// <summary>Updates texts and charts at the reduced rate set in <see cref="PageFrame"/>.</summary>
    protected internal virtual void OnFrame(InputState s) { }

    /// <summary>Updates animations at the frame rate from the settings.</summary>
    protected internal virtual void OnSmoothFrame(InputState s) { }

    /// <summary>Called on the input thread for every report.</summary>
    protected internal virtual void OnReport(DualSenseDevice device, InputState s) { }

    /// <summary>Called when the page is closed or the controller changes.</summary>
    protected internal virtual void OnLeave() { }
}
