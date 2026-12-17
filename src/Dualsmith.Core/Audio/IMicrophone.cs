// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Audio;

public interface IMicrophone : IDisposable
{
    bool HasData { get; }
    bool Failed { get; }
    short[] Samples { get; }

    /// <summary>Copies the most recent samples, padded with silence at the start if there are not enough.</summary>
    void Latest(Span<short> target);
}
