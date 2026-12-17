// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Effects;

/// <summary>
/// What currently controls the lightbar. Everything except the first value overrides the user's settings.
/// </summary>
public enum LightSource { Usual, Charging, Charged, Game }
