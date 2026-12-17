// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Dualsmith.Core;
using Dualsmith.Core.Hid;
using Microsoft.Win32.SafeHandles;

namespace Dualsmith.Platform;

/// <summary>
/// Thin wrapper over a Windows HID device. Uses three handles: one for the read loop, one for output reports and a
/// synchronous one for feature reports. Over Bluetooth a feature request can take 100 ms, which would interrupt audio
/// output.
/// </summary>
public sealed unsafe class HidDevice : IHidDevice
{
    private readonly SafeFileHandle _readHandle;
    private readonly SafeFileHandle _ioHandle, _featureHandle;
    private readonly FileStream _readStream;
    private readonly object _ioLock = new(), _featureLock = new();
    private volatile bool _disposed, _writesPaused, _featuresPaused;

    // Windows accesses both until a write completes.
    private const int LongestReport = 1024;
    private readonly byte* _toWrite = (byte*)NativeMemory.AllocZeroed(LongestReport);

    private readonly NativeOverlapped* _writing =
        (NativeOverlapped*)NativeMemory.AllocZeroed((nuint)sizeof(NativeOverlapped));

    private readonly ManualResetEvent _written = new(false);
    private const int WriteMs = 2000, CancelMs = 200;
    private readonly string _instance;
    // The driver did not respond, not even to the cancellation.
    private bool _stuck;

    public string Path { get; }
    public ushort VendorId { get; }
    public ushort ProductId { get; }
    public ushort VersionNumber { get; }
    public ushort UsagePage { get; }
    public ushort Usage { get; }
    public int InputReportLength { get; }
    public int OutputReportLength { get; }
    public int FeatureReportLength { get; }

    private HidDevice(
        string path,
        string instance,
        SafeFileHandle readHandle,
        SafeFileHandle ioHandle,
        SafeFileHandle featureHandle)
    {
        Path = path;
        _instance = instance;
        _readHandle = readHandle;
        _ioHandle = ioHandle;
        _featureHandle = featureHandle;

        var attrs = new Native.HIDD_ATTRIBUTES { Size = Marshal.SizeOf<Native.HIDD_ATTRIBUTES>() };
        if (Native.HidD_GetAttributes(_featureHandle, ref attrs))
        {
            VendorId = attrs.VendorID;
            ProductId = attrs.ProductID;
            VersionNumber = attrs.VersionNumber;
        }

        if (Native.HidD_GetPreparsedData(_featureHandle, out var preparsed))
        {
            try
            {
                var caps = new Native.HIDP_CAPS { Reserved = new ushort[17] };
                Native.HidP_GetCaps(preparsed, ref caps);
                UsagePage = caps.UsagePage;
                Usage = caps.Usage;
                InputReportLength = caps.InputReportByteLength;
                OutputReportLength = caps.OutputReportByteLength;
                FeatureReportLength = caps.FeatureReportByteLength;
            }
            finally
            {
                Native.HidD_FreePreparsedData(preparsed);
            }
        }

        // Usually only one report is pending. The larger buffer covers short delays, because lost reports would cause
        // gaps in the microphone audio.
        Native.HidD_SetNumInputBuffers(_readHandle, 64);
        _readStream = new FileStream(_readHandle, FileAccess.Read, 0, isAsync: true);
    }

    /// <param name="instance">Device instance id, as used by <see cref="HidHide"/>.</param>
    public static HidDevice Open(string path, string instance)
    {
        var read = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE,
            Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
            IntPtr.Zero,
            Native.OPEN_EXISTING,
            Native.FILE_FLAG_OVERLAPPED,
            IntPtr.Zero);
        if (read.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), Loc.F("app.CouldNotOpenTheDevice", path));
        }

        var io = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE,
            Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
            IntPtr.Zero,
            Native.OPEN_EXISTING,
            Native.FILE_FLAG_OVERLAPPED,
            IntPtr.Zero);
        if (io.IsInvalid)
        {
            var err = Marshal.GetLastWin32Error();
            read.Dispose();
            throw new Win32Exception(err, Loc.F("app.CouldNotOpenTheDevice", path));
        }

        var feature = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE,
            Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
        if (feature.IsInvalid)
        {
            var err = Marshal.GetLastWin32Error();
            read.Dispose();
            io.Dispose();
            throw new Win32Exception(err, Loc.F("app.CouldNotOpenTheDevice", path));
        }

        return new HidDevice(path, instance, read, io, feature);
    }

    /// <summary>Reads VID and PID without keeping the device open. Returns false if it cannot be opened.</summary>
    public static bool TryGetIds(string path, out ushort vid, out ushort pid)
    {
        vid = pid = 0;
        using var h = Native.CreateFile(
            path,
            0,
            Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
            IntPtr.Zero,
            Native.OPEN_EXISTING,
            0,
            IntPtr.Zero);
        if (h.IsInvalid)
        {
            return false;
        }

        var attrs = new Native.HIDD_ATTRIBUTES { Size = Marshal.SizeOf<Native.HIDD_ATTRIBUTES>() };
        if (!Native.HidD_GetAttributes(h, ref attrs))
        {
            return false;
        }

        vid = attrs.VendorID;
        pid = attrs.ProductID;
        return true;
    }

    /// <summary>Blocks until an input report arrives. Returns the number of bytes, 0 if the device is gone.</summary>
    public int Read(byte[] buffer)
    {
        try
        {
            return _readStream.Read(buffer, 0, Math.Max(InputReportLength, 1));
        }
        catch (OperationCanceledException)
        {
            return 0;
        }
        catch (IOException)
        {
            return 0;
        }
        catch (ObjectDisposedException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Writes an output report, padded with zeros to the length Windows expects (like hidapi). Uses a timeout, because
    /// the Bluetooth driver may never answer once a controller is gone.
    /// </summary>
    public bool Write(ReadOnlySpan<byte> report)
    {
        var len = Math.Max(OutputReportLength, report.Length);
        if (len > LongestReport) return false;

        lock (_ioLock)
        {
            if (_disposed || _writesPaused || _stuck) return false;

            var buffer = new Span<byte>(_toWrite, len);
            report.CopyTo(buffer);
            buffer[report.Length..].Clear();
            _written.Reset();
            *_writing = new NativeOverlapped { EventHandle = _written.SafeWaitHandle.DangerousGetHandle() };
            if (Native.WriteFile(_ioHandle, _toWrite, len, null, _writing)) return true;
            if (Marshal.GetLastWin32Error() != Native.ERROR_IO_PENDING) return false;

            if (!_written.WaitOne(WriteMs))
            {
                Native.CancelIoEx(_ioHandle, (IntPtr)_writing);
                if (!_written.WaitOne(CancelMs))
                {
                    _stuck = true;
                    return false;
                }
            }

            return Native.GetOverlappedResult(_ioHandle, _writing, out _, false);
        }
    }

    /// <summary>
    /// Stops sending and waits for pending writes. Required before disconnecting on purpose: an aborted write stays in
    /// the Bluetooth driver forever and prevents the process from exiting.
    /// </summary>
    /// <param name="features">False to keep feature reports working.</param>
    public void Pause(bool features = true)
    {
        _writesPaused = true;
        _featuresPaused = features;

        foreach (var traffic in features ? new[] { _ioLock, _featureLock } : [_ioLock])
        {
            if (Monitor.TryEnter(traffic, WriteMs))
            {
                Monitor.Exit(traffic);
            }
        }
    }

    public void Resume() => _writesPaused = _featuresPaused = false;

    public byte[]? GetFeature(byte reportId)
    {
        var buffer = new byte[Math.Max(FeatureReportLength, 64)];
        buffer[0] = reportId;

        lock (_featureLock)
        {
            if (_disposed || _featuresPaused)
            {
                return null;
            }

            return Native.HidD_GetFeature(_featureHandle, buffer, FeatureReportLength) ? buffer : null;
        }
    }

    public bool SetFeature(ReadOnlySpan<byte> report)
    {
        var buffer = new byte[Math.Max(FeatureReportLength, report.Length)];
        report.CopyTo(buffer);

        lock (_featureLock)
        {
            if (_disposed || _featuresPaused)
            {
                return false;
            }

            return Native.HidD_SetFeature(_featureHandle, buffer, FeatureReportLength);
        }
    }

    /// <summary>
    /// SDL, used by many games, interprets the audio data as buttons and sticks. In Steam this can even turn off the
    /// controller, which is the function of PS + Triangle.
    /// </summary>
    public bool ReserveInput(bool on) => !on || HidHide.IsHidden(_instance);

    public string GetManufacturer() => GetString(Native.HidD_GetManufacturerString);
    public string GetProduct() => GetString(Native.HidD_GetProductString);
    public string GetSerial() => GetString(Native.HidD_GetSerialNumberString);

    private string GetString(Func<SafeFileHandle, StringBuilder, int, bool> fn)
    {
        var sb = new StringBuilder(256);
        lock (_featureLock)
        {
            return !_disposed && fn(_featureHandle, sb, sb.Capacity * 2) ? sb.ToString() : string.Empty;
        }
    }

    public void Dispose()
    {
        lock (_ioLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        try { Native.CancelIoEx(_readHandle, IntPtr.Zero); } catch { }
        try { _readStream.Dispose(); } catch { }
        _readHandle.Dispose();

        if (_stuck)
        {
            // May block, and Windows still accesses the buffer.
            Task.Run(_ioHandle.Dispose);
        }
        else
        {
            _ioHandle.Dispose();
            NativeMemory.Free(_toWrite);
            NativeMemory.Free(_writing);
        }

        lock (_featureLock)
        {
            // Waits for a running request.
            _featureHandle.Dispose();
        }
    }
}
