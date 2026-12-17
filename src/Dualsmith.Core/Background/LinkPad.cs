// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Concurrent;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Hid;

namespace Dualsmith.Core.Background;

/// <summary>
/// A controller opened by the background process. Input reports and commands are forwarded, output reports are not,
/// because the background process already sends them.
/// </summary>
internal sealed class LinkPad(LinkedPad about, Func<int, PadAsk, byte, byte[]?, PadAnswer?> ask) : IHidDevice
{
    // Limited, because a window that was blocked does not need all of the old reports.
    private readonly BlockingCollection<(long At, byte[] Data)> _reports = new(boundedCapacity: 100);

    private volatile byte[]? _output;
    private volatile Action<byte[]>? _microphone;

    public string Path => about.Path;
    public ushort VendorId => about.VendorId;
    public ushort ProductId => about.ProductId;
    public ushort VersionNumber => about.VersionNumber;
    public ushort UsagePage => about.UsagePage;
    public ushort Usage => about.Usage;
    public int InputReportLength => about.InputLength;
    public int OutputReportLength => about.OutputLength;
    public int FeatureReportLength => about.FeatureLength;
    public bool IsDemo => about.IsDemo;
    public bool IsLinked => true;
    public byte[]? RealOutput => _output;
    public LinkPoint[] Past => about.Past;

    public void Receive(byte kind, long at, byte[] report)
    {
        if (kind == Link.Output)
        {
            _output = report;
            return;
        }

        if (kind == Link.Microphone)
        {
            _microphone?.Invoke(report);
            return;
        }

        try
        {
            _reports.TryAdd((at, report));
        }
        catch (InvalidOperationException)
        {
            // Already closed.
        }
    }

    public long ReadAt { get; private set; }

    public int Read(byte[] buffer)
    {
        if (!_reports.TryTake(out var report, Timeout.Infinite)) return 0;

        ReadAt = report.At;
        var length = Math.Min(report.Data.Length, buffer.Length);
        report.Data.AsSpan(0, length).CopyTo(buffer);
        return length;
    }

    public bool Write(ReadOnlySpan<byte> report) => true;

    public bool SetMicrophone(Action<byte[]>? microphone)
    {
        _microphone = microphone;
        return ask(about.Number, microphone != null ? PadAsk.ListenOn : PadAsk.ListenOff, 0, null) is { Done: true };
    }

    public byte[]? GetFeature(byte reportId) => ask(about.Number, PadAsk.GetFeature, reportId, null)?.Data;

    public bool SetFeature(ReadOnlySpan<byte> report) =>
        ask(about.Number, PadAsk.SetFeature, 0, report.ToArray()) is { Done: true };

    public void Pause(bool features = true) =>
        ask(about.Number, features ? PadAsk.Pause : PadAsk.PauseOutput, 0, null);

    public void Resume() => ask(about.Number, PadAsk.Resume, 0, null);

    public string GetManufacturer() => about.Manufacturer;
    public string GetProduct() => about.Product;
    public string GetSerial() => about.Serial;

    /// <summary>Readers still get what has already arrived.</summary>
    public void Dispose() => _reports.CompleteAdding();
}
