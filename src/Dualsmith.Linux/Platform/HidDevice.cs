// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Dualsmith.Core;
using Dualsmith.Core.Hid;
using Microsoft.Win32.SafeHandles;

namespace Dualsmith.Platform;

/// <summary>Controller access through /dev/hidraw. Works alongside the kernel driver.</summary>
internal sealed class HidDevice : IHidDevice
{
    private const char Driver = 'H';
    private const int LongestDescription = 4096, LongestText = 256, MinFeature = 64;
    private const int PauseMs = 2000;

    private readonly SafeFileHandle _file, _wake = Libc.NewEvent();
    private readonly HidReports _reports;
    private readonly Lock _writeLock = new(), _featureLock = new();
    private volatile bool _disposed, _writesPaused, _featuresPaused;

    public string Path { get; }
    public ushort VendorId { get; }
    public ushort ProductId { get; }
    public ushort VersionNumber { get; }
    public ushort UsagePage => _reports.UsagePage;
    public ushort Usage => _reports.Usage;
    public int InputReportLength => _reports.LongestInput;
    public int OutputReportLength => _reports.LongestOutput;
    public int FeatureReportLength => _reports.LongestFeature;

    /// <summary>Throws <see cref="Win32Exception"/> with errno.</summary>
    public HidDevice(string path)
    {
        Path = path;
        _file = Libc.Open(path, Libc.ReadWrite);
        if (_file.IsInvalid) throw Error();

        try
        {
            // The bus, followed by the unique id.
            var ids = new byte[8];
            if (Libc.Control(_file, Order.ReadCode(Driver, 3, ids.Length), ids) < 0)
            {
                throw Error();
            }

            VendorId = BinaryPrimitives.ReadUInt16LittleEndian(ids.AsSpan(4));
            ProductId = BinaryPrimitives.ReadUInt16LittleEndian(ids.AsSpan(6));
            VersionNumber = Version(path);
            _reports = new HidReports(Description());
        }
        catch (Win32Exception)
        {
            _file.Dispose();
            _wake.Dispose();
            throw;
        }
    }

    private Win32Exception Error() =>
        new(Marshal.GetLastPInvokeError(), Loc.F("app.CouldNotOpenTheDevice", Path));

    private byte[] Description()
    {
        var length = new byte[4];
        if (Libc.Control(_file, Order.ReadCode(Driver, 1, length.Length), length) < 0)
        {
            throw Error();
        }

        // The driver expects the buffer size and writes its reply after it.
        var text = new byte[4 + LongestDescription];
        length.CopyTo(text, 0);
        if (Libc.Control(_file, Order.ReadCode(Driver, 2, text.Length), text) < 0) throw Error();

        return text[4..(4 + BinaryPrimitives.ReadInt32LittleEndian(length))];
    }

    // The release number is only available from the parent USB device.
    private static ushort Version(string path)
    {
        try
        {
            // HID device -> interface -> USB device.
            var device = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(PadSearch.DeviceFolder(path)));
            return Convert.ToUInt16(File.ReadAllText($"{device}/bcdDevice").Trim(), 16);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            // Bluetooth.
            return 0;
        }
    }

    public int Read(byte[] buffer)
    {
        try
        {
            while (!_disposed)
            {
                if (!Libc.WaitForInput(_file, _wake)) continue;

                // Longer than any report, so that nothing is truncated.
                return Math.Max(Libc.Read(_file, buffer), 0);
            }
        }
        catch (ObjectDisposedException)
        {
            // Closed in the meantime.
        }

        return 0;
    }

    /// <summary>Linux expects the exact report length, so no padding is added.</summary>
    public bool Write(ReadOnlySpan<byte> report)
    {
        lock (_writeLock)
        {
            return !_disposed && !_writesPaused && Libc.Write(_file, report);
        }
    }

    public byte[]? GetFeature(byte reportId)
    {
        // Reports are parsed by offset, so always provide the full length.
        var length = GetLength(reportId, MinFeature);
        var report = new byte[Math.Max(length, MinFeature)];
        report[0] = reportId;

        lock (_featureLock)
        {
            if (_disposed || _featuresPaused) return null;

            return Libc.Control(_file, Order.ReadWriteCode(Driver, 7, length), report) > 0 ? report : null;
        }
    }

    public bool SetFeature(ReadOnlySpan<byte> report)
    {
        // Pad to the length the controller expects.
        var whole = new byte[Math.Max(GetLength(report[0], report.Length), report.Length)];
        report.CopyTo(whole);

        lock (_featureLock)
        {
            return !_disposed
                && !_featuresPaused
                && Libc.Control(_file, Order.ReadWriteCode(Driver, 6, whole.Length), whole) >= 0;
        }
    }

    private int GetLength(byte feature, int otherwise) =>
        _reports.FeatureLength(feature) is > 0 and var length ? length : otherwise;

    public void Pause(bool features = true)
    {
        _writesPaused = true;
        _featuresPaused = features;

        // Waits for pending writes.
        foreach (var traffic in features ? new[] { _writeLock, _featureLock } : [_writeLock])
        {
            if (traffic.TryEnter(PauseMs))
            {
                traffic.Exit();
            }
        }
    }

    public void Resume() => _writesPaused = _featuresPaused = false;

    // Exclusive input, required because of a bug in hid-playstation, see the notice in EventGrab.cs.

    // The last audio reports are still in flight when the microphone is turned off, and the driver only recovers with
    // the next regular input reports.
    private const int LastSoundMs = 500;

    private readonly Lock _keepLock = new();
    // Change counter, so that an outdated release does not cancel a new request.
    private int _keeps;

    private string Id => System.IO.Path.GetFileName(Path);

    public bool ReserveInput(bool on)
    {
        if (KernelPatch.IsHere) return true;

        lock (_keepLock)
        {
            var change = ++_keeps;
            if (on)
            {
                if (!_disposed && EventGrab.Shared.TryGrab(Id, GrabReason.Microphone)) return true;

                EventGrab.Shared.Release(Id, GrabReason.Microphone);
                return false;
            }

            _ = Task.Delay(LastSoundMs).ContinueWith(_ =>
            {
                lock (_keepLock)
                {
                    if (change == _keeps && !_disposed)
                    {
                        EventGrab.Shared.Release(Id, GrabReason.Microphone);
                    }
                }
            }, TaskScheduler.Default);
            return true;
        }
    }

    // Linux reports manufacturer and product as one string: "Sony Interactive Entertainment DualSense Wireless
    // Controller".
    private const string Maker = "Sony Interactive Entertainment";

    public string GetManufacturer() => GetText(4).StartsWith(Maker) ? Maker : "";

    public string GetProduct()
    {
        var name = GetText(4);
        return name.StartsWith(Maker) ? name[Maker.Length..].Trim() : name;
    }

    /// <summary>The Bluetooth address without colons, like on Windows.</summary>
    public string GetSerial() => GetText(8).Replace(":", "");

    private string GetText(uint what)
    {
        var text = new byte[LongestText];
        lock (_featureLock)
        {
            if (_disposed || Libc.Control(_file, Order.ReadCode(Driver, what, text.Length), text) < 0)
            {
                return "";
            }
        }

        var end = Array.IndexOf(text, (byte)0);
        return Encoding.UTF8.GetString(text, 0, end < 0 ? text.Length : end).Trim();
    }

    public void Dispose()
    {
        lock (_writeLock)
        {
            if (_disposed) return;

            _disposed = true;
        }

        Libc.Signal(_wake);
        lock (_keepLock)
        {
            // Another controller may get the same name.
            EventGrab.Shared.Release(Id, GrabReason.Microphone);
        }

        lock (_featureLock)
        {
            // Wait for running requests. A read in progress keeps the file open until it returns.
            _file.Dispose();
        }
    }
}
