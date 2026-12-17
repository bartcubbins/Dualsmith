// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;

// Load system libraries only from System32. This prevents DLL hijacking, for example if the portable app runs from the
// downloads folder. Opus specifies its own path.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
