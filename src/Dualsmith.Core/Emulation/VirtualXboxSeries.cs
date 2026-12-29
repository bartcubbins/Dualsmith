// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Emulation;

/// <summary>
/// An Xbox Series controller connected by cable. It uses GIP, the protocol of all controllers since the Xbox One, which
/// has motors in the triggers and a Share button. Numbers such as 3.1.5.4 are the sections of the specification
/// <see href="https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-gipusb/e7c90904-5e21-426e-b9ad-d82adeee0dbc">
/// [MS-GIPUSB]</see>.
/// </summary>
public sealed class VirtualXboxSeries : UsbDevice, IDisposable
{
    // Message types (3.1.5.4).
    private const byte Acknowledge = 0x01, Hello = 0x02, Status = 0x03, Metadata = 0x04, State = 0x05, Guide = 0x07;
    internal const byte Motors = 0x09, Input = 0x20;

    // Header flags (2.2.10.2).
    private const byte SystemMessage = 0x20, WantsAnswer = 0x10, FirstFragment = 0x40, Fragment = 0x80;

    internal const byte MotorsLength = 9;
    private const int InputHeader = 4, InputLength = 32, ShareOffset = 14;
    // With its header it fills a packet of 64 bytes.
    private const int FragmentLength = 58;

    private const ushort Vendor = 0x045E, Product = 0x0B12;
    // Windows remembers the metadata per version, so change it along with that.
    private const ushort Firmware = 1;

    // 2.2.7
    private static readonly byte[] About =
    [
        18, 1,            // length, type
        0x00, 0x02,       // USB 2.0
        0xFF, 0x47, 0xD0, // vendor-specific class, GIP
        64,               // maximum packet size of endpoint 0
        Vendor & 0xFF, Vendor >> 8, Product & 0xFF, Product >> 8,
        0x00, 0x01,       // release 1.0
        1, 2, 3,          // string indexes: manufacturer, product, serial number
        1,                // configurations
    ];

    // 2.2.8 and 2.2.9: one interface without audio, with an interrupt endpoint in each direction.
    private static readonly byte[] Configuration =
    [
        9, 2, 32, 0, 1, 1, 0, 0xA0, 250,
        9, 4, 0, 0, 2, 0xFF, 0x47, 0xD0, 0,
        7, 5, 0x01, 3, 64, 0, 4,
        7, 5, 0x81, 3, 64, 0, 4,
    ];

    private static readonly byte[] Description = GipMetadata.Build(
        Firmware, 0, [GipMetadata.NoSecurity, .. GipMetadata.Standard, GipMetadata.ShareButton], InputLength);

    // The bits of the two button bytes (3.1.5.6.1.1). Guide and Share are reported separately.
    private static readonly (VirtualButton Button, ushort Bit)[] Buttons =
    [
        (VirtualButton.Start, 0x0004), (VirtualButton.Back, 0x0008),
        (VirtualButton.A, 0x0010), (VirtualButton.B, 0x0020), (VirtualButton.X, 0x0040), (VirtualButton.Y, 0x0080),
        (VirtualButton.DPadUp, 0x0100), (VirtualButton.DPadDown, 0x0200),
        (VirtualButton.DPadLeft, 0x0400), (VirtualButton.DPadRight, 0x0800),
        (VirtualButton.LeftShoulder, 0x1000), (VirtualButton.RightShoulder, 0x2000),
        (VirtualButton.LeftThumb, 0x4000), (VirtualButton.RightThumb, 0x8000),
    ];

    private static readonly byte[] AllMotorsOff = [0, 0x0F, .. new byte[MotorsLength - 2]];

    private readonly byte[] _id;
    private readonly Lock _lock = new();
    private readonly Timer _clock, _motorsEnd;
    // 2.2.10.3: input reports are counted separately.
    private byte _number, _inputNumber, _metadataNumber;
    private bool _isKnown, _isStarted, _isGuidePressed;
    private int _statuses;
    private byte[] _lastInput = [];
    private PadFeedback _last = new(0, 0, null, null);

    /// <param name="key">Identifies the physical controller, so that Windows recognises the virtual one next time.
    /// </param>
    public VirtualXboxSeries(string? key = null) : this(CreateId(key)) { }

    private VirtualXboxSeries(byte[] id) : base(
        About, Configuration, "Microsoft", "Controller", Convert.ToHexString(id) + new string('0', 16))
    {
        _id = id;
        _clock = new Timer(_ => Tick());
        _motorsEnd = new Timer(_ => StopMotors());
    }

    // 2.2.1.3: two controllers must not have the same id. The hash does not reveal the address.
    private static byte[] CreateId(string? key) =>
    [
        .. key == null
            ? RandomNumberGenerator.GetBytes(4)
            : SHA256.HashData(Encoding.UTF8.GetBytes("Xbox Series " + key))[..4],
        0xFB, 0xFF, 0, 0,
    ];

    // 2.2.6: Windows chooses the driver by the compatible id XGIP10, which it finds with these two requests.
    protected override byte[]? Descriptor(byte type, byte index) => (type, index) == (3, 0xEE)
        ? [18, 3, .. Encoding.Unicode.GetBytes("MSFT100"), 0x90, 0]
        : base.Descriptor(type, index);

    protected override byte[]? HandleSpecial(ReadOnlySpan<byte> setup, ReadOnlySpan<byte> data) =>
        (setup[0], setup[1], setup[4]) == (0xC0, 0x90, 4)
            ? [40, 0, 0, 0, 0, 1, 4, 0, 1, .. new byte[8], 1, .. "XGIP10"u8, .. new byte[16]]
            : null;

    protected override void Start()
    {
        lock (_lock)
        {
            Restart();
        }
    }

    // Says hello every 500 ms until the host responds (3.1.5.5.1).
    private void Restart()
    {
        _isKnown = _isStarted = _isGuidePressed = false;
        RunEvery(0.5);
    }

    private void RunEvery(double seconds) => _clock.Change(TimeSpan.Zero, TimeSpan.FromSeconds(seconds));

    private void Tick()
    {
        lock (_lock)
        {
            if (!_isKnown)
            {
                SendSystem(
                    Hello,
                    [
                        .. _id, Vendor & 0xFF, Vendor >> 8, Product & 0xFF, Product >> 8,
                        (byte)Firmware, 0, 0, 0, 0, 0, 0, 0, // major, minor, build and revision
                        1, 0, 1, 0, 1, 0, 1, 0,              // versions: hardware, radio, security, GIP
                    ]);
            }
            else if (_isStarted)
            {
                // 3.1.5.5.2: every second at first, then every 20 seconds.
                // Full power, no battery.
                SendSystem(Status, [0x80, 0, 0, 0]);
                if (++_statuses == 10)
                {
                    _clock.Change(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(20));
                }
            }
        }
    }

    private static byte Next(ref byte number) => number = number == byte.MaxValue ? (byte)1 : (byte)(number + 1);

    private void SendSystem(byte type, ReadOnlySpan<byte> data) =>
        RaiseMessage([type, SystemMessage, Next(ref _number), (byte)data.Length, .. data]);

    // 3.1.5.2: the host acknowledges the first and the last fragment.
    private void SendMetadata()
    {
        Next(ref _number);
        _metadataNumber = _number;

        for (var at = 0; at < Description.Length; at += FragmentLength)
        {
            var part = Description.AsSpan(at, Math.Min(FragmentLength, Description.Length - at));
            var isFirst = at == 0;
            var isLast = at + part.Length == Description.Length;
            var flags = Fragment | SystemMessage
                | (isFirst ? FirstFragment : 0)
                | (isFirst || isLast ? WantsAnswer : 0);

            SendFragment((byte)flags, isFirst ? Description.Length : at, part);
        }
    }

    // Position: offset of the data, or the total length in the first and the closing fragment. Always two bytes.
    private void SendFragment(byte flags, int position, ReadOnlySpan<byte> data) => RaiseMessage(
    [
        Metadata, flags, _metadataNumber, (byte)data.Length, (byte)(position | 0x80), (byte)(position >> 7), .. data
    ]);

    /// <summary>
    /// Returns the input report, or null if nothing has changed or the host does not want input yet.
    /// </summary>
    public byte[]? Update(VirtualState state)
    {
        lock (_lock)
        {
            if (!_isStarted) return null;

            // 3.1.5.5.6: the Guide button is a virtual key, the Windows key.
            var isGuidePressed = state.Buttons.Contains(VirtualButton.Guide);
            if (isGuidePressed != _isGuidePressed)
            {
                _isGuidePressed = isGuidePressed;
                SendSystem(Guide, [(byte)(isGuidePressed ? 1 : 0), 0x5B]);
            }

            var report = InputReport(state);
            if (report.AsSpan(InputHeader).SequenceEqual(_lastInput)) return null;

            _lastInput = report[InputHeader..];
            report[2] = Next(ref _inputNumber);

            return report;
        }
    }

    /// <summary>Input report without its number (3.1.5.6.1.1).</summary>
    public static byte[] InputReport(VirtualState v)
    {
        var r = new byte[InputHeader + InputLength];
        r[0] = Input;
        r[3] = InputLength;

        ushort buttons = 0;
        foreach (var (button, bit) in Buttons)
        {
            if (v.Buttons.Contains(button))
            {
                buttons |= bit;
            }
        }

        var data = r.AsSpan(InputHeader);
        BinaryPrimitives.WriteUInt16LittleEndian(data, buttons);
        BinaryPrimitives.WriteUInt16LittleEndian(data[2..], Trigger(v.LT));
        BinaryPrimitives.WriteUInt16LittleEndian(data[4..], Trigger(v.RT));

        // The Y axis is inverted compared to a DualSense.
        BinaryPrimitives.WriteInt16LittleEndian(data[6..], Axis(v.LX));
        BinaryPrimitives.WriteInt16LittleEndian(data[8..], Axis(-v.LY));
        BinaryPrimitives.WriteInt16LittleEndian(data[10..], Axis(v.RX));
        BinaryPrimitives.WriteInt16LittleEndian(data[12..], Axis(-v.RY));

        // The touchpad is where the real controller has its Share button.
        data[ShareOffset] = (byte)(v.Buttons.Contains(VirtualButton.TouchpadClick) ? 1 : 0);

        return r;
    }

    private static ushort Trigger(double v) => (ushort)Math.Round(Math.Clamp(v, 0, 1) * 1023);

    private static short Axis(double v) => (short)Math.Round(Math.Clamp(v, -1, 1) * short.MaxValue);

    public override bool Receive(int endpoint, ReadOnlySpan<byte> data)
    {
        if (!CanReceive(endpoint)) return false;

        lock (_lock)
        {
            // 3.1.5.3: several short messages may share a packet.
            while (data.Length >= InputHeader)
            {
                var (type, flags, number) = (data[0], data[1], data[2]);
                var at = 3;
                var length = ReadNumber(data, ref at);
                var position = (flags & Fragment) != 0 ? ReadNumber(data, ref at) : 0;
                if (length > data.Length - at) break;

                var content = data.Slice(at, length);
                if ((flags & WantsAnswer) != 0)
                {
                    SendAcknowledge(type, flags, number, (flags & FirstFragment) != 0 ? length : position + length);
                }

                Handle(type, content);
                data = data[(at + length)..];
            }
        }

        return true;
    }

    // 2.2.10.4: seven bits per byte, the highest bit tells that another byte follows.
    private static int ReadNumber(ReadOnlySpan<byte> data, ref int at)
    {
        var value = 0;
        for (var shift = 0; at < data.Length && shift < 28; shift += 7)
        {
            var next = data[at++];
            value |= (next & 0x7F) << shift;
            if (next < 0x80) break;
        }

        return value;
    }

    // 3.1.5.1
    private void SendAcknowledge(byte type, byte flags, byte number, int received) => RaiseMessage(
    [
        Acknowledge, SystemMessage, number, 9,
        0, type, (byte)(flags & SystemMessage), (byte)received, (byte)(received >> 8), 0, 0, 0, 0
    ]);

    private void Handle(byte type, ReadOnlySpan<byte> data)
    {
        switch (type)
        {
            case Metadata when data.IsEmpty:
                _isKnown = true;
                SendMetadata();
                break;

            // The host has received all of the metadata (3.1.5.5.4.4).
            case Acknowledge when data is [_, Metadata, _, var low, var high, ..]
                && (low | high << 8) >= Description.Length:
                SendFragment(Fragment | SystemMessage, Description.Length, []);
                break;

            case State when data is [var state, ..]:
                Enter(state);
                break;

            case Motors when data is [0, _, _, _, _, _, var duration, var delay, var repeats, ..]:
                if (duration == 0)
                {
                    StopMotors();
                    break;
                }

                // In steps of 10 ms. The pauses between the pulses are ignored.
                _motorsEnd.Change((duration + delay) * 10 * (repeats + 1), Timeout.Infinite);
                RaiseOutput(data);
                break;
        }
    }

    // 3.1.5.5.5
    private void Enter(byte state)
    {
        const byte start = 0, stop = 1, off = 4, quiesce = 5, reset = 7;
        switch (state)
        {
            case start when !_isStarted:
                _isKnown = _isStarted = true;
                _lastInput = [];
                _statuses = 0;
                RunEvery(1);
                break;
            case stop:
                _isStarted = false;
                StopMotors();
                break;
            case quiesce:
                StopMotors();
                break;
            case off or reset:
                StopMotors();
                Restart();
                break;
        }
    }

    private void StopMotors()
    {
        lock (_lock)
        {
            _motorsEnd.Change(Timeout.Infinite, Timeout.Infinite);
            RaiseOutput(AllMotorsOff);
        }
    }

    /// <summary>Handles a motor command (3.1.5.6.1). Returns null if it is incomplete.</summary>
    public PadFeedback? Output(ReadOnlySpan<byte> command)
    {
        if (command is not [0, var which, var leftTrigger, var rightTrigger, var left, var right, ..]) return null;

        // Each motor has a bit. The others keep running as before.
        byte Level(int bit, byte percent, byte before) =>
            (which & bit) == 0 ? before : (byte)(Math.Min(percent, (byte)100) * 255 / 100);

        return _last = _last with
        {
            LeftTrigger = Level(8, leftTrigger, _last.LeftTrigger),
            RightTrigger = Level(4, rightTrigger, _last.RightTrigger),
            LargeMotor = Level(2, left, _last.LargeMotor),
            SmallMotor = Level(1, right, _last.SmallMotor),
        };
    }

    public void Dispose()
    {
        _clock.Dispose();
        _motorsEnd.Dispose();
    }
}
