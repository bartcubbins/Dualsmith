// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Concurrent;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Hid;

namespace Dualsmith.Tests;

/// <summary>Fake Bluetooth controller that only sends what a test provides and records what it receives.</summary>
internal sealed class SilentHid : IHidDevice
{
    private readonly BlockingCollection<byte[]> _reports = [];

    public ConcurrentQueue<byte[]> Written { get; } = [];
    public string Path => "fake";
    public ushort VendorId => 0x054C;
    public ushort ProductId => 0x0CE6;
    public ushort VersionNumber => 0x100;
    public ushort UsagePage => 1;
    public ushort Usage => 5;
    public int InputReportLength => InputParser.BtFullReportLength;
    public int OutputReportLength => 547;
    public int FeatureReportLength => 64;

    public int Read(byte[] buffer)
    {
        if (!_reports.TryTake(out var report, Timeout.Infinite)) return 0;

        report.CopyTo(buffer, 0);
        return report.Length;
    }

    public void Say(byte[] report) => _reports.Add(report);

    /// <summary>Whether exclusive input is supported.</summary>
    public bool CanKeepInput { get; set; } = true;

    /// <summary>Requested states, with the number of reports written before each of them.</summary>
    public List<(bool On, int After)> Kept { get; } = [];

    public bool ReserveInput(bool on)
    {
        Kept.Add((on, Written.Count));
        return CanKeepInput;
    }

    public bool Write(ReadOnlySpan<byte> report)
    {
        Written.Enqueue(report.ToArray());
        return true;
    }

    public byte[]? GetFeature(byte reportId) => null;
    public bool SetFeature(ReadOnlySpan<byte> report) => true;
    public void Pause(bool features = true) { }
    public void Resume() { }
    public string GetManufacturer() => "";
    public string GetProduct() => "";
    public string GetSerial() => "A0B1C2D3E4F5";
    public void Dispose() => _reports.CompleteAdding();
}
