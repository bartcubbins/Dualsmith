// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.CompilerServices;
using Dualsmith.Core;

namespace Dualsmith.Tests;

internal static class TestLanguage
{
    /// <summary>Tests check texts in English, regardless of the system language.</summary>
    [ModuleInitializer]
    internal static void Use() => Loc.Set("en");
}
