// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Platform;

/// <summary>
/// Force feedback effects of a virtual device. Games upload effects and start them by id, while the device is
/// responsible for timing and mixing.
/// </summary>
internal sealed class RumbleEffects
{
    private sealed record Effect(ushort Strong, ushort Weak, int Milliseconds, int Delay);

    private readonly Dictionary<int, Effect> _stored = [];
    private readonly Dictionary<int, (long Start, long End)> _playing = [];

    /// <summary>Also updates an effect that is playing.</summary>
    /// <param name="milliseconds">0 = until stopped.</param>
    public void Store(int id, ushort strong, ushort weak, int milliseconds, int delay) =>
        _stored[id] = new Effect(strong, weak, milliseconds, delay);

    public void Remove(int id)
    {
        _stored.Remove(id);
        _playing.Remove(id);
    }

    /// <param name="times">Number of repetitions, 0 = stop.</param>
    /// <param name="now">Current time in milliseconds.</param>
    public void Play(int id, int times, long now)
    {
        if (times <= 0 || !_stored.TryGetValue(id, out var effect))
        {
            _playing.Remove(id);
            return;
        }

        var start = now + effect.Delay;
        var end = effect.Milliseconds == 0
            ? long.MaxValue
            : now + (long)times * (effect.Delay + effect.Milliseconds);
        _playing[id] = (start, end);
    }

    /// <summary>Motor strengths at this time, 0..255.</summary>
    public (byte Strong, byte Weak) At(long now)
    {
        int strong = 0, weak = 0;
        foreach (var (id, (start, end)) in _playing)
        {
            if (now < start || now >= end) continue;

            strong += _stored[id].Strong;
            weak += _stored[id].Weak;
        }

        return (Byte(strong), Byte(weak));

        static byte Byte(int sum) => (byte)(Math.Min(sum, ushort.MaxValue) >> 8);
    }

    /// <summary>Milliseconds until an effect starts or ends, -1 for none.</summary>
    public int NextChange(long now)
    {
        var next = long.MaxValue;
        foreach (var (start, end) in _playing.Values)
        {
            if (start > now)
            {
                next = Math.Min(next, start);
            }

            if (end > now)
            {
                next = Math.Min(next, end);
            }
        }

        return next == long.MaxValue ? -1 : (int)Math.Min(next - now, int.MaxValue);
    }
}
