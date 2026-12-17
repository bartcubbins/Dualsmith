// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Microsoft.UI.Xaml;

namespace Dualsmith.Controls;

/// <summary>Restarts the controller after confirmation, because it disconnects for a moment.</summary>
internal static class Restart
{
    public static async void Confirm(FrameworkElement at, DeviceContext ctx)
    {
        if (await at.Confirm("info.RestartTheControllerNow", "info.WhatTheRestartDoes", "info.Restart"))
        {
            await Task.Run(ctx.Device.Restart);
        }
    }
}
