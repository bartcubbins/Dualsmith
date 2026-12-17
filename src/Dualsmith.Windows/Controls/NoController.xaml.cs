// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Pad3D;
using Dualsmith.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>
/// Placeholder without a controller, with instructions for connecting one. Also used in the tray popup.
/// </summary>
public sealed partial class NoController : UserControl
{
    private bool _isSmall;

    public NoController()
    {
        InitializeComponent();
        // Static picture, only redrawn when the size changes.
        Ui.RunEvery(this, 200, () =>
        {
            if (_isSmall || App.Window is not { IsMinimized: true })
            {
                Pad.UpdateIdle();
            }

            BoundText.SetMessage(Problem, AppServices.Devices.Problem);
        });
    }

    /// <summary>Page version with waves in the background.</summary>
    public static NoController OnPage()
    {
        var view = new NoController();
        view.Pad.LightsTheWindow = true;
        view.Pad.WavesStrength = Waves.WithoutPad;

        return view;
    }

    /// <summary>Small version for the tray popup.</summary>
    /// <param name="behind">Element for the waves in the background.</param>
    public static NoController Small(PageLight behind)
    {
        var view = new NoController { _isSmall = true };
        view.Pad.Light = behind;
        view.Pad.WavesStrength = Waves.WithoutPad;
        view.Pad.MinHeight = 0;
        view.Pad.Height = 180;
        view.Words.Margin = new Thickness(20, 0, 20, 24);
        view.Words.Spacing = 8;
        view.Heading.FontSize = 15;
        view.Heading.LineHeight = 20;

        return view;
    }

    /// <summary>Animates the background, called for every frame.</summary>
    public void Draw()
    {
        if (_isSmall || App.Window is { IsInFront: true })
        {
            Pad.UpdateIdle();
        }
    }

    private bool HasSettings { get; } = DesktopSettings.Bluetooth != null;

    private void OpenBluetooth(object sender, RoutedEventArgs e) => DesktopSettings.Bluetooth?.Open();
}
