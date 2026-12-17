// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dualsmith.Controls;

/// <summary>
/// Battery icon. The bolt pulses while charging, but only while visible, because every step redraws the window and
/// charging can take hours.
/// </summary>
public sealed partial class ChargeSign : UserControl
{
    private const float Pale = 0.25f;
    private static readonly TimeSpan Round = TimeSpan.FromSeconds(2.4);

    private readonly SlowGlow _glow;
    private bool _isSeen;

    public ChargeSign()
    {
        InitializeComponent();
        _glow = new SlowGlow(Lightning, Pale, Round);
        Size = 16;
        Sight.Follow(this, on =>
        {
            _isSeen = on;
            UpdateGlow();
        });
    }

    public double Size { get => Sign.FontSize; set => Sign.FontSize = Lightning.FontSize = value; }

    public BatteryLook Look
    {
        get;
        set
        {
            if (field == value) return;

            field = value;
            Sign.Glyph = value.Sign;
            Lightning.Visibility = value.Charges ? Visibility.Visible : Visibility.Collapsed;
            UpdateGlow();
        }
    }

    private void UpdateGlow()
    {
        _glow.Stop();
        if (_isSeen && Look.Charges && Floating.IsAllowed)
        {
            _glow.Start();
        }
    }
}
