// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>
/// Warns about other programs that react to the PS button, see <see cref="PsButtonConflicts"/>.
/// </summary>
public sealed partial class PsButtonConflictsBar : UserControl
{
    /// <summary>PS has a function in the app.</summary>
    public bool IsOn
    {
        get;
        set
        {
            field = value;
            Refresh();
        }
    }

    public PsButtonConflictsBar()
    {
        InitializeComponent();
        Ui.RunEvery(this, 2000, Refresh);
    }

    private void Refresh()
    {
        var found = IsOn && AppServices.Selected is { } pad ? PsButtonConflicts.Find(pad) : default;
        BoundText.SetMessage(Bar, found.Message);
        GameBarButton.Visibility = VisibleIf.Not(!found.HasGameBar);
        Visibility = VisibleIf.Filled(found.Message);
    }

    private void OpenGameBar(object sender, RoutedEventArgs e) => DesktopSettings.GameBar?.Open();
}
