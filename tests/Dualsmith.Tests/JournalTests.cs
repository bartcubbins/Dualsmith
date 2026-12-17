// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Xunit;

namespace Dualsmith.Tests;

public sealed class JournalTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("journal-").FullName;
    private string File => Path.Combine(_folder, "events.log");

    private Journal Create(int saveAfterMs = Timeout.Infinite) =>
        new(() => _folder, () => new DateTime(2026, 12, 24, 9, 5, 7), saveAfterMs);

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void WritesAreDelayed()
    {
        var j = Create();
        j.Add("One");
        j.Add("Two\r\nlines");
        Assert.False(System.IO.File.Exists(File));
        j.Save();
        Assert.Equal("2026-12-24 09:05:07 One\n2026-12-24 09:05:07 Two lines\n", System.IO.File.ReadAllText(File));

        var written = System.IO.File.GetLastWriteTimeUtc(File);
        // No changes.
        j.Save();
        Assert.Equal(written, System.IO.File.GetLastWriteTimeUtc(File));
    }

    [Fact]
    public void WritesAutomatically()
    {
        var j = Create(20);
        foreach (var text in new[] { "One", "Two" })
        {
            j.Add(text);
            Assert.True(SpinWait.SpinUntil(() => System.IO.File.Exists(File) && Read().Contains(text), 5000));
        }
    }

    private string Read()
    {
        // Allow writing, otherwise reading at the wrong moment makes the journal lose the line.
        using var file = new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return new StreamReader(file).ReadToEnd();
    }

    [Fact]
    public void RepeatedEntriesAreMerged()
    {
        var j = Create();
        for (var i = 0; i < 1000; i++)
        {
            j.Add("Connected");
        }

        j.Save();
        var lines = System.IO.File.ReadAllLines(File);
        Assert.Equal((301, "... and 700 more"), (lines.Length, lines[^1]));
    }

    [Fact]
    public void DropsOldestLines()
    {
        var j = Create();
        for (var i = 0; i < 5_000; i++)
        {
            j.Add($"Line {i:0000} {new string('x', 40)}");
            if (i % 50 == 0)
            {
                j.Save();
                Assert.InRange(new FileInfo(File).Length, 1, 100_000);
            }
        }

        j.Save();
        var numbers = System.IO.File.ReadAllLines(File).Select(l => int.Parse(l.Split(' ')[3])).ToArray();
        // Complete lines without gaps.
        Assert.Equal(Enumerable.Range(numbers[0], numbers.Length), numbers);
        Assert.Equal(4_999, numbers[^1]);
        Assert.Single(Directory.GetFiles(_folder));
    }

    [Fact]
    public void CutsLongEntry()
    {
        var log = new LogFile("errors.log", 1000, "\n\n");
        log.Append(_folder, new string('a', 5000) + "\n\n");
        log.Append(_folder, new string('b', 5000) + "\n\n");
        log.Append(_folder, "c\n\n");
        Assert.InRange(new FileInfo(Path.Combine(_folder, "errors.log")).Length, 1, 1000);
    }

    [Fact]
    public void WorksWithoutFolder()
    {
        var j = new Journal(() => null, () => default);
        j.Add("One");
        Assert.Equal("", j.ReadTail());
    }
}

public class DonationsTests
{
    [Fact]
    public void DonationsUsePaymentServices()
    {
        Assert.Equal(["PayPal", "Ko-fi"], Donations.Ways.Select(w => w.Name));

        foreach (var way in Donations.Ways)
        {
            Assert.StartsWith("https://", way.Address);
            Assert.DoesNotContain(' ', way.Address);
        }
    }
}
