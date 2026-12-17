// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.Hid;

namespace Dualsmith.Core.DualSense;

public enum ConnectionType { Usb, Bluetooth }

/// <summary>A layer contributes to the final output report. Higher priority is applied later (wins).</summary>
public interface IOutputLayer
{
    int Priority { get; }
    void Apply(DualSenseDevice device, OutputState output, double timeSeconds);
}

public sealed class ReportStats
{
    public double RateHz;
    public double IntervalAvgMs, IntervalMinMs, IntervalMaxMs;
    public long TotalReports;
    public long CrcErrors;
    public long DroppedSeq;
    public LinkQuality Link;
}

/// <summary>Raw feature report access. Reports include the report id at byte 0.</summary>
public interface IFeatureTransport
{
    bool SetFeature(ReadOnlySpan<byte> report);
    byte[]? GetFeature(byte reportId);
}

public sealed class DualSenseDevice : IFeatureTransport, IDisposable
{
    public const ushort SonyVid = 0x054C;
    public const ushort PidDualSense = 0x0CE6;
    public const ushort PidDualSenseEdge = 0x0DF2;

    public static bool IsDualSense(ushort vendor, ushort product) =>
        vendor == SonyVid && product is PidDualSense or PidDualSenseEdge;

    private const byte CalibrationReport = 0x05, PairingReport = 0x09, FirmwareReport = 0x20;

    private readonly IHidDevice _hid;
    private readonly Thread _inputThread;
    private readonly Thread _outputThread;
    private readonly CancellationTokenSource _cts = new();
    private readonly List<IOutputLayer> _layers = new();
    private readonly AutoResetEvent _outputSignal = new(false);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private int _btSeq, _soundNumber;
    private volatile bool _microphoneOn;
    private readonly object _microphoneLock = new();
    private MicrophoneHandler? _microphone;
    private byte[]? _lastSent;
    private long _lastSentTicks;
    private bool _lightbarSetupPending = true;
    private volatile bool _disposed;
    private volatile bool _outputEnabled;
    // Disconnecting or gone, no more writes.
    private volatile bool _leaves;

    public string Path => _hid.Path;
    public string InstanceId { get; set; } = "";

    /// <summary>
    /// Windows assigns the same id to all parts of a device, which is how the matching audio device is found.
    /// </summary>
    public Guid? ContainerId { get; set; }

    public ConnectionType Connection { get; }
    public bool IsBluetooth => Connection == ConnectionType.Bluetooth;
    public bool IsEdge => _hid.ProductId == PidDualSenseEdge;
    public ushort VendorId => _hid.VendorId;
    public ushort ProductId => _hid.ProductId;
    public ushort VersionNumber => _hid.VersionNumber;
    public int InputReportLength => _hid.InputReportLength;
    public int OutputReportLength => _hid.OutputReportLength;
    public int FeatureReportLength => _hid.FeatureReportLength;
    public ushort UsagePage => _hid.UsagePage;
    public ushort Usage => _hid.Usage;

    public string Manufacturer { get; private set; } = "";
    public string Product { get; private set; } = "";
    public string HidSerial { get; private set; } = "";
    public FirmwareInfo? Firmware { get; private set; }
    public PairingInfo? Pairing { get; private set; }
    public ImuCalibration? Imu { get; private set; }

    /// <summary>
    /// Firmware 02.15 and later enables vibration with a different bit, see <see cref="OutputLayout"/>.
    /// </summary>
    public bool VibrationV2 => Firmware != null && Firmware.UpdateVersion >= 0x0215;

    /// <summary>
    /// From BDM-020 on, player LEDs 1+5 and 2+4 are wired together. Assumed for unknown boards too, because a symmetric
    /// pattern is always correct.
    /// </summary>
    public bool HasPairedPlayerLeds => Firmware == null || (Firmware.HardwareInfo >> 8 & 0xFF) >= 4;

    /// <summary>Stable id used for per-controller profiles (MAC when available).</summary>
    public string Key => Pairing?.DeviceMacText ?? MacFromSerial(HidSerial) ?? Path;

    /// <summary>
    /// Over Bluetooth the HID serial is the MAC ("001122aabbcc"). Normalised so USB and BT share one profile.
    /// </summary>
    public static string? MacFromSerial(string serial) =>
        serial.Length == 12 && serial.All(char.IsAsciiHexDigit)
            ? string.Join(':', serial.ToUpperInvariant().Chunk(2).Select(p => new string(p)))
            : null;

    public string ModelName => IsEdge ? "DualSense Edge" : "DualSense";
    public string DisplayName => $"{ModelName} ({(IsBluetooth ? "Bluetooth" : "USB")})";

    /// <summary>Latest parsed state. Replaced atomically, safe to read from any thread.</summary>
    public InputState State { get; private set; } = new();

    /// <summary>Copy of the latest raw input report.</summary>
    public byte[] LastRawReport { get; private set; } = [];

    /// <summary>Copy of the latest output report sent to the device.</summary>
    public byte[] LastOutputReport => _hid.RealOutput ?? _lastSent ?? [];

    public ReportStats Stats { get; private set; } = new();

    public LinkHistory LinkHistory { get; } = new();

    /// <summary>Also detects a complete loss of reports, which does not show up in the counters.</summary>
    public LinkQuality Link => Stats.Link != LinkQuality.None && IsSilent ? LinkQuality.Weak : Stats.Link;

    private bool IsSilent => Stopwatch.GetElapsedTime(State.ReceivedTicks).TotalSeconds > 1;

    /// <summary>Raised on the input thread for every report. Keep handlers fast.</summary>
    public event Action<DualSenseDevice, InputState>? InputReceived;

    /// <summary>A corrupted report and its timestamp. Used for statistics only.</summary>
    public event Action<long, byte[]>? DamagedReceived;

    public delegate void MicrophoneHandler(ReadOnlySpan<byte> frame);

    /// <summary>
    /// An Opus frame, Bluetooth only, raised on the input thread. The microphone is on while there are subscribers.
    /// </summary>
    public event MicrophoneHandler MicrophoneReceived
    {
        add
        {
            lock (_microphoneLock)
            {
                _microphone += value;
                if (_hid.IsLinked)
                {
                    _microphoneOn = _hid.Listen(frame => RaiseEvent(frame.AsSpan()));
                }
                else if (!_microphoneOn)
                {
                    SetMicrophone(true);
                }
            }
        }
        remove
        {
            lock (_microphoneLock)
            {
                _microphone -= value;
                if (_microphone == null && _hid.IsLinked)
                {
                    _microphoneOn = false;
                    _hid.Listen(null);
                }
                else if (_microphone == null && _microphoneOn)
                {
                    SetMicrophone(false);
                }
            }
        }
    }

    /// <summary>
    /// Call after hiding or unhiding the controller. The microphone may only be on while it is hidden.
    /// </summary>
    public void FollowHiding()
    {
        lock (_microphoneLock)
        {
            if (_microphone == null || !IsBluetooth) return;

            if (!_microphoneOn)
            {
                SetMicrophone(true);
            }
            else if (!_hid.ReserveInput(true))
            {
                SetMicrophone(false);
            }
        }
    }

    /// <summary>The Bluetooth microphone is in use.</summary>
    public bool IsMicrophoneOn => _microphoneOn;

    /// <summary>Raised once when the device stops responding (unplugged / BT off).</summary>
    public event Action<DualSenseDevice>? Disconnected;

    /// <summary>For code that may have missed <see cref="Disconnected"/>.</summary>
    public bool HasGone { get => _hasGone; private set => _hasGone = value; }
    private volatile bool _hasGone;

    /// <summary>Simulated controller for trying the app without a real one.</summary>
    public bool IsDemo => _hid.IsDemo;

    /// <summary>The controller is owned by another process, which forwards its reports. Read-only.</summary>
    internal bool IsLinked => _hid.IsLinked;

    /// <summary>Used by <see cref="Background.PadServer"/>.</summary>
    internal IHidDevice Hid => _hid;

    public DualSenseDevice(IHidDevice hid)
    {
        _hid = hid;
        Connection = _hid.InputReportLength >= InputParser.BtFullReportLength
            ? ConnectionType.Bluetooth
            : ConnectionType.Usb;

        LinkHistory.Add(_hid.Past);
        ReadStaticInfo();

        _inputThread = new Thread(InputLoop)
        {
            IsBackground = true,
            Name = "DualSense input",
            Priority = ThreadPriority.AboveNormal
        };
        _outputThread = new Thread(OutputLoop) { IsBackground = true, Name = "DualSense output" };
        _inputThread.Start();
        if (!_hid.IsLinked)
        {
            _outputThread.Start();
        }
    }

    private void ReadStaticInfo()
    {
        Manufacturer = _hid.GetManufacturer();
        Product = _hid.GetProduct();
        HidSerial = _hid.GetSerial();

        // Reading the calibration also switches a Bluetooth controller from simple to full reports.
        // Directly after connecting over Bluetooth, feature requests may fail for a moment, so retry for up to three
        // seconds.
        for (var attempt = 0; attempt < 15; attempt++)
        {
            Imu ??= ImuCalibration.Parse(_hid.GetFeature(CalibrationReport));
            Pairing ??= PairingInfo.Parse(_hid.GetFeature(PairingReport));
            Firmware ??= FirmwareInfo.Parse(_hid.GetFeature(FirmwareReport));
            if (Imu != null && Pairing != null && Firmware != null) break;
            Thread.Sleep(200);
        }
    }

    public byte[]? GetFeature(byte reportId) => _hid.GetFeature(reportId);

    public bool SetFeature(ReadOnlySpan<byte> report) => _hid.SetFeature(report);

    /// <summary>Hold while doing a 0x80/0x81 or 0x82/0x83 exchange so replies are not mixed up.</summary>
    public object CommandLock { get; } = new();

    // The report for a factory test command: device, action and arguments.
    private byte[] TestReport(ReadOnlySpan<byte> command)
    {
        var report = new byte[64];
        report[0] = TestCommands.Request;
        command.CopyTo(report.AsSpan(1));

        if (IsBluetooth)
        {
            Crc32.Append(Crc32.SeedSetFeature, report);
        }

        return report;
    }

    /// <summary>
    /// Executes a factory test command, see <see cref="TestCommands"/>. Returns the payload, or null when the
    /// firmware does not answer (unsupported command).
    /// </summary>
    public byte[]? RunTestCommand(byte deviceId, byte actionId)
    {
        lock (CommandLock)
        {
            if (!_hid.SetFeature(TestReport([deviceId, actionId]))) return null;

            for (var attempt = 0; attempt < 6; attempt++)
            {
                var r = _hid.GetFeature(TestCommands.Answer);
                if (r != null && r[1] == deviceId && r[2] == actionId && r[3] == TestCommands.Finished)
                {
                    return r[4..];
                }

                Thread.Sleep(10);
            }
        }

        return null;
    }

    /// <summary>
    /// Colour code taken from the serial number, see <see cref="BodyColor"/>. Null if the controller does not answer.
    /// </summary>
    public string? ReadBodyColor() =>
        // The serial number, see TestCommands.Known.
        RunTestCommand(1, 19) is { Length: >= 17 } r
            ? BodyColor.GetCode(FirmwareInfo.Ascii(r.AsSpan(0, 17)).Trim())
            : null;

    /// <summary>Sends a factory test command that has no answer, such as the test tone.</summary>
    public bool SendTestCommand(ReadOnlySpan<byte> command)
    {
        lock (CommandLock)
        {
            return _hid.SetFeature(TestReport(command));
        }
    }

    /// <summary>Reboots the controller, like its reset button. Unsaved changes in its memory are lost.</summary>
    public bool Restart()
    {
        Journal.Note("The controller is restarted by the app");
        _hid.Pause(features: false);
        var sent = SendTestCommand([1, 1]);
        // It may disconnect before confirming the command.
        ResumeAfterDelay(true);

        return sent;
    }

    // Goes: false if the controller is known to stay connected.
    private void ResumeAfterDelay(bool goes)
    {
        _leaves = goes;
        Task.Delay(goes ? 5000 : 0).ContinueWith(_ =>
        {
            if (_disposed) return;

            _leaves = false;
            _hid.Resume();
        });
    }

    /// <summary>
    /// Reads the usage counters with test command 0x70/1. The answer comes in pages of 56 bytes, status 3 means more
    /// follow and 2 is the last page. Null if the firmware does not support it.
    /// </summary>
    public byte[]? ReadUsageBlock()
    {
        const byte device = 0x70, action = 1;
        const int page = 56, maxPages = 6;
        var block = new List<byte>();

        lock (CommandLock)
        {
            if (!_hid.SetFeature(TestReport([device, action]))) return null;

            for (var attempt = 0; attempt < maxPages * 4 && block.Count < maxPages * page; attempt++)
            {
                var r = _hid.GetFeature(TestCommands.Answer);
                if (r is { Length: >= 4 + page }
                    && r[1] == device
                    && r[2] == action
                    && r[3] is TestCommands.Finished or TestCommands.MoreFollows)
                {
                    block.AddRange(r.AsSpan(4, page));
                    if (r[3] == TestCommands.Finished) break;
                }
                else
                {
                    Thread.Sleep(10);
                }
            }
        }

        return block.Count == 0 ? null : [.. block];
    }

    private void InputLoop()
    {
        try
        {
            ReadInput();
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Input", ex);
        }

        if (_disposed) return;

        HasGone = true;
        try
        {
            Disconnected?.Invoke(this);
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Disconnecting", ex);
        }
    }

    // Reads reports until the controller is disconnected.
    private void ReadInput()
    {
        var buffer = new byte[Math.Max(_hid.InputReportLength, 128)];
        var counter = new ReportCounter(IsBluetooth, LinkHistory);

        while (!_cts.IsCancellationRequested)
        {
            var n = _hid.Read(buffer);
            if (n <= 0)
            {
                _leaves = true;
                return;
            }

            if (IsBluetooth && SoundReports.MicrophoneFrame(buffer.AsSpan(0, n)) is { Length: > 0 } sound)
            {
                // These share the sequence number with input reports.
                counter.Skip();
                if (Crc32.Verify(Crc32.SeedInput, buffer.AsSpan(0, InputParser.BtFullReportLength)))
                {
                    RaiseEvent(sound);
                }

                continue;
            }

            if (InputParser.Parse(buffer.AsSpan(0, n), IsBluetooth) is not { } state) continue;

            if (_hid.ReadAt is > 0 and var at)
            {
                state.ReceivedTicks = at;
            }

            if (counter.Add(state) is { } stats)
            {
                Stats = stats;
            }

            var raw = buffer.AsSpan(0, n).ToArray();
            if (!state.CrcOk)
            {
                // Otherwise it would cause phantom button presses.
                DamagedReceived?.Invoke(state.ReceivedTicks, raw);
                continue;
            }

            LastRawReport = raw;
            State = state;
            RaiseEvent(state);
        }
    }

    // An exception in a subscriber must not stop the read loop.

    private void RaiseEvent(InputState state)
    {
        try
        {
            InputReceived?.Invoke(this, state);
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Input", ex);
        }
    }

    private void RaiseEvent(ReadOnlySpan<byte> sound)
    {
        try
        {
            _microphone?.Invoke(sound);
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Microphone", ex);
        }
    }

    public void AddLayer(IOutputLayer layer)
    {
        lock (_layers)
        {
            if (!_layers.Contains(layer))
            {
                _layers.Add(layer);
                _layers.Sort((a, b) => a.Priority.CompareTo(b.Priority));
            }
        }

        RequestOutput();
    }

    public void RemoveLayer(IOutputLayer layer)
    {
        lock (_layers)
        {
            _layers.Remove(layer);
        }

        RequestOutput();
    }

    /// <summary>
    /// Enabled by the device manager once this connection is selected. If a controller is connected twice and both
    /// connections send animations, the lightbar flickers.
    /// </summary>
    public bool OutputEnabled
    {
        get => _outputEnabled;
        set
        {
            if (value)
            {
                _lightbarSetupPending = true;
            }

            _outputEnabled = value;
            RequestOutput();
        }
    }

    /// <summary>Wakes the output thread to send a report immediately.</summary>
    public void RequestOutput() => _outputSignal.Set();

    /// <summary>Re-sends the "lightbar setup" command, releasing the firmware blue light.</summary>
    public void ResetLightbar()
    {
        _lightbarSetupPending = true;
        RequestOutput();
    }

    private byte NextSequence() => (byte)Interlocked.Increment(ref _btSeq);

    // Time after the last audio before the light may use the full rate again.
    private const int SoundPauseMs = 1000;
    private long _lastSound = -SoundPauseMs;

    /// <summary>
    /// Sends one Opus frame with its vibration over Bluetooth. Either may be empty, see <see cref="SoundReports"/>.
    /// </summary>
    public bool SendSound(ReadOnlySpan<byte> frame, ReadOnlySpan<sbyte> vibration, bool headphones)
    {
        Volatile.Write(ref _lastSound, Environment.TickCount64);
        return _hid.Write(SoundReports.Sound(
            NextSequence(), (byte)_soundNumber++, frame, vibration, headphones, _microphoneOn));
    }

    /// <summary>Sends two Opus frames in one report, see <see cref="SoundReports.Pair"/>.</summary>
    public bool SendSounds(
        ReadOnlySpan<byte> first,
        ReadOnlySpan<byte> second,
        ReadOnlySpan<sbyte> firstVibration,
        ReadOnlySpan<sbyte> secondVibration,
        bool headphones)
    {
        Volatile.Write(ref _lastSound, Environment.TickCount64);
        var number = (byte)(_soundNumber + 1);
        _soundNumber += 2;

        return _hid.Write(SoundReports.Pair(
            NextSequence(), number, first, second, firstVibration, secondVibration, headphones, _microphoneOn));
    }

    private const int CalmMs = 3000;
    private long _calmUntil;

    /// <summary>
    /// The Bluetooth link cannot keep up. Lighting updates are reduced for a while to leave more bandwidth for audio.
    /// </summary>
    public void OnSoundLate() => Volatile.Write(ref _calmUntil, Environment.TickCount64 + CalmMs);

    // Audio and light share the radio, so animations run at a lower rate while audio or the microphone is active.
    private int TickMs =>
        !IsBluetooth || (!_microphoneOn && Environment.TickCount64 - Volatile.Read(ref _lastSound) >= SoundPauseMs) ? 16
            : Environment.TickCount64 < Volatile.Read(ref _calmUntil) ? 50
            : 32;

    private void SetMicrophone(bool on)
    {
        if (IsBluetooth && on && !_hid.ReserveInput(true))
        {
            Journal.Note("The microphone stays off: its sound would press buttons");
            return;
        }

        _microphoneOn = on;
        if (!IsBluetooth) return;

        _hid.Write(SoundReports.Microphone(NextSequence(), on));
        if (!on)
        {
            _hid.ReserveInput(false);
        }
    }

    private void OutputLoop()
    {
        // ~60 Hz animation tick. Reports are only written when they change (plus a slow keep-alive).
        while (!_cts.IsCancellationRequested)
        {
            // Rumble and triggers are sent immediately, see RequestOutput.
            _outputSignal.WaitOne(TickMs);
            if (_cts.IsCancellationRequested) break;
            if (!_outputEnabled) continue;

            try
            {
                var o = new OutputState();
                var t = _clock.Elapsed.TotalSeconds;
                IOutputLayer[] layers;

                lock (_layers)
                {
                    layers = _layers.ToArray();
                }

                foreach (var l in layers)
                {
                    l.Apply(this, o, t);
                }

                var setup = _lightbarSetupPending;
                // Compare without the BT sequence/CRC so animation-free output is not resent.
                var probe = OutputReportBuilder.Build(o, false, 0, VibrationV2, setup);

                var nowTicks = _clock.ElapsedMilliseconds;
                if (_lastSent != null
                    && !setup
                    && probe.AsSpan().SequenceEqual(_lastSent)
                    && nowTicks - _lastSentTicks < 2000)
                {
                    continue;
                }

                var report = IsBluetooth
                    ? OutputReportBuilder.Build(o, true, NextSequence(), VibrationV2, setup)
                    : probe;
                if (_hid.Write(report))
                {
                    _lastSent = probe;
                    _lastSentTicks = nowTicks;

                    if (setup)
                    {
                        _lightbarSetupPending = false;
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorLog.Once("Output", ex);
            }
        }
    }

    public bool DisconnectBluetooth()
    {
        // Use the MAC as key, even if the controller did not respond to the pairing request.
        if (IsDemo
            || !IsBluetooth
            || !ulong.TryParse(Key.Replace(":", ""), System.Globalization.NumberStyles.HexNumber, null, out var mac))
        {
            return false;
        }

        _hid.Pause();
        var done = AppPlatform.Current.DisconnectBluetooth(mac);
        ResumeAfterDelay(done);

        return done;
    }

    public void Dispose()
    {
        if (_disposed) return;

        _disposed = true;
        _cts.Cancel();
        try { _outputSignal.Set(); } catch (ObjectDisposedException) { }

        if (!_hid.IsLinked && Thread.CurrentThread != _outputThread)
        {
            _outputThread.Join(500);
        }

        // Turn rumble / triggers off before closing.
        if (_outputEnabled && !_leaves)
        {
            _hid.Write(OutputReportBuilder.Build(new OutputState(), IsBluetooth, NextSequence(), VibrationV2, false));
        }

        _hid.Dispose();
        if (Thread.CurrentThread != _inputThread)
        {
            _inputThread.Join(500);
        }

        // _outputSignal is not disposed, because other threads may still call RequestOutput().
    }
}
