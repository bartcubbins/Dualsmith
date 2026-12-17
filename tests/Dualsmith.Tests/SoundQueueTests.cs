// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Audio;
using Xunit;

namespace Dualsmith.Tests;

public class SoundQueueTests
{
    private readonly SoundQueue _queue = new();
    private readonly short[] _block = new short[SoundQueue.Block];

    [Fact]
    public void BuffersTwoBlocks()
    {
        Add(1);
        Assert.False(_queue.Take(_block));

        Add(2);
        Assert.Equal((true, 1), (_queue.Take(_block), _block[0]));
        Assert.Equal((true, 2), (_queue.Take(_block), _block[0]));
        Assert.False(_queue.Take(_block));

        // After an underrun it buffers again.
        Add(3);
        Assert.False(_queue.Take(_block));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void DropsOldSamples(int behind)
    {
        _queue.Behind = behind;
        for (short i = 1; i <= 8 + behind; i++)
        {
            Add(i);
        }

        Assert.True(_queue.Take(_block));
        Assert.Equal(7, _block[0]);
    }

    private void Add(short value) => _queue.Append(SoundQueue.Block).Fill(value);
}
