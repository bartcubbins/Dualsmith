// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Emulation;

/// <summary>Pressed buttons as a bit set, to avoid allocations for every report.</summary>
public struct VirtualButtons
{
    private uint _bits;

    public void Add(VirtualButton button) => _bits |= 1u << (int)button;
    public readonly bool Contains(VirtualButton button) => (_bits & 1u << (int)button) != 0;
}
