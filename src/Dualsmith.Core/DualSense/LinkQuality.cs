// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.DualSense;

/// <summary>Bluetooth connection quality, from one to four bars.</summary>
public enum LinkQuality
{
    /// <summary>Connected by cable, or not measured yet.</summary>
    None,
    Weak,
    Fair,
    Good,
    Strong,
}
