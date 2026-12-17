// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Audio;

/// <summary>Jitter buffer for stereo audio of the PC.</summary>
public sealed class SoundQueue
{
    public const int Block = SoundReports.BlockSamples * 2;

    private const int Enough = 2 * Block, TooMuch = 7 * Block;

    private readonly List<short> _samples = [];
    private bool _collecting = true;

    /// <summary>See <see cref="IPcSound.Behind"/>.</summary>
    public int Behind { get; set; }

    public int Count => _samples.Count;

    /// <summary>Reserves space at the end for the caller to fill.</summary>
    public Span<short> Append(int count)
    {
        var start = _samples.Count;
        CollectionsMarshal.SetCount(_samples, start + count);

        return CollectionsMarshal.AsSpan(_samples)[start..];
    }

    /// <summary>Reads the next block. Returns false if there is not enough data yet.</summary>
    public bool Take(Span<short> block)
    {
        // The clocks of PC and controller differ slightly, so the buffer slowly fills or drains.
        if (Count > TooMuch + Behind * Block)
        {
            TrimTo(Enough + Behind * Block);
        }

        if (Count < (_collecting ? Enough : Block))
        {
            _collecting = true;
            return false;
        }

        _collecting = false;
        CollectionsMarshal.AsSpan(_samples)[..Block].CopyTo(block);
        _samples.RemoveRange(0, Block);

        return true;
    }

    /// <summary>Drops everything except the newest samples.</summary>
    public void TrimTo(int count) => _samples.RemoveRange(0, Math.Max(0, Count - count));

    public void Clear()
    {
        _samples.Clear();
        _collecting = true;
    }
}
