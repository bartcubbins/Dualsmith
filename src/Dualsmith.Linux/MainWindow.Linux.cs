// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.Background;
using Dualsmith.Platform;

namespace Dualsmith;

// Linux only: asks for access to the controllers.
public sealed partial class MainWindow
{
    private readonly InfoBar _access = new()
    {
        IsClosable = false,
        Margin = new Thickness(24, 0, 24, 8),
        Severity = InfoBarSeverity.Warning
    };

    partial void InitializeDesktop()
    {
        var allow = Ui.Button("app.AllowAccess", () => _ = GrantAccess(), accent: true);
        _access.ActionButton = allow;
        Grid.SetRow(_access, 1);
        Root.Children.Add(_access);
        StartTimer(500, ShowAccess).Start();
        ShowAccess();
    }

    private void ShowAccess()
    {
        var problem = AppServices.Devices.Problem;
        _access.IsOpen = SystemAccess.IsNeeded || problem != null;
        if (_access.IsOpen)
        {
            _access.Message = problem ?? Loc.T("app.AllowAccessNote");
        }
    }

    private async Task GrantAccess()
    {
        _access.ActionButton.IsEnabled = false;
        try
        {
            var problem = await SystemAccess.Allow();
            if (problem != "")
            {
                _access.Content = Ui.Note(problem);
            }
            else
            {
                _access.ClearValue(InfoBar.ContentProperty);
                WindowSide.Current!.Link.SendOrder(new(OrderKind.AccessChanged));
            }
        }
        catch (Exception ex)
        {
            // The method is not awaited.
            ErrorLog.Once("Access", ex);
        }
        finally
        {
            _access.ActionButton.IsEnabled = true;
            ShowAccess();
        }
    }
}
