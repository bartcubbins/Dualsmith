// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Hid;

/// <summary>
/// Simulated DualSense for trying the app without a controller. Plays a loop of movements (see
/// <see cref="DemoScript"/>) and answers calibration commands using memory only.
/// </summary>
/// <param name="how">Battery, stick wear and movement, applied immediately.</param>
public sealed class DemoPad(int number, DemoPadSettings how) : IHidDevice
{
    /// <summary>Maximum number of demo controllers.</summary>
    public const int Max = 4;

    private const int RateHz = 250, FeatureLength = 64;
    // The second bit of the first byte marks a local address, which real controllers never have.
    private const string KeyStart = "02:DE:50:00:00:";

    private readonly bool _bluetooth = how.IsBluetooth;
    private readonly string _color = how.Color;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Random _noise = new(number);
    private readonly byte[] _answer = new byte[FeatureLength], _measured = new byte[FeatureLength];
    private ushort[] _calibration = [.. Enumerable.Range(1, 12).Select(i => (ushort)(i * 300))];
    private readonly Lock _features = new();
    private bool _unlocked;
    private long _sent, _ahead;
    private volatile bool _disposed;
    private volatile FastPlayback? _fast;

    // Reports played without delays.
    private sealed class FastPlayback(Func<double, DemoScript.Moment> script, int count)
    {
        public readonly TaskCompletionSource Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Sent { get; private set; }
        public bool IsOver => Sent == count;
        public DemoScript.Moment Next() => script(Sent++ / (double)RateHz);
    }

    public DemoPad(int number, bool isBluetooth) : this(number, DemoPadSettings.Usual[isBluetooth ? 1 : 0]) { }

    /// <summary>Whether it already matches these settings.</summary>
    public bool Fits(DemoPadSettings wanted) =>
        ReferenceEquals(how, wanted) && _bluetooth == wanted.IsBluetooth && _color == wanted.Color;

    /// <summary>Replaces the default movements. Called on the input thread.</summary>
    public Func<DemoScript.Moment>? Script { get; set; }

    /// <summary>Plays a script as fast as possible, for example to skip a calibration step.</summary>
    /// <returns>Completes when all reports have been processed.</returns>
    public Task Rush(Func<double, DemoScript.Moment> script, double seconds)
    {
        var rush = new FastPlayback(script, (int)(seconds * RateHz));
        _fast = rush;
        return rush.Done.Task;
    }

    public static string GetPath(int number) => $"demo:{number}";

    /// <summary>Whether a profile key belongs to a demo controller.</summary>
    public static bool IsKey(string key) => key.StartsWith(KeyStart, StringComparison.OrdinalIgnoreCase);

    public bool IsDemo => true;
    public string Path => GetPath(number);
    public ushort VendorId => DualSenseDevice.SonyVid;
    public ushort ProductId => DualSenseDevice.PidDualSense;
    public ushort VersionNumber => 0x0100;
    public ushort UsagePage => 1;
    public ushort Usage => 5;
    public int InputReportLength => _bluetooth ? InputParser.BtFullReportLength : 64;
    public int OutputReportLength => _bluetooth ? 547 : 48;
    public int FeatureReportLength => FeatureLength;

    public int Read(byte[] buffer)
    {
        // Keeps the real report rate, even if Windows wakes the thread less often.
        while (!_disposed && _fast == null && _clock.Elapsed.TotalSeconds * RateHz < _sent - _ahead)
        {
            Thread.Sleep(4);
        }

        if (_disposed) return 0;

        var rush = _fast;
        if (rush is { IsOver: true })
        {
            // The last report has been handled by the time the next one is requested.
            _fast = null;
            rush.Done.TrySetResult();
            rush = null;
        }

        if (rush != null)
        {
            _ahead++;
        }

        var time = _sent++ / (double)RateHz;
        // Out of phase.
        var now = rush?.Next()
            ?? Script?.Invoke()
            ?? (how.Moves ? DemoScript.At(time + number * DemoScript.Seconds / 3) : default);
        Array.Clear(buffer);

        if (!_bluetooth)
        {
            buffer[0] = InputParser.ReportIdUsb;
            Fill(buffer.AsSpan(1, 63), time, now);
            return InputReportLength;
        }

        var report = buffer.AsSpan(0, InputParser.BtFullReportLength);
        report[0] = InputParser.ReportIdBtFull;
        report[1] = (byte)(_sent << 4);
        Fill(report.Slice(2, 63), time, now);
        Crc32.Append(Crc32.SeedInput, report);

        return InputReportLength;
    }

    private void Fill(Span<byte> d, double time, DemoScript.Moment now)
    {
        // Slightly worn sticks: off-centre and not perfectly round.
        byte Axis(double v, double center, double range) =>
            (byte)Math.Clamp(Math.Round(127.5 + center + v * range + _noise.NextDouble() - 0.5), 0, 255);

        var far = how.Drift * 127.5;
        d[0] = Axis(now.LeftX, far, 122);
        d[1] = Axis(now.LeftY, -far * 0.7, 124);
        d[2] = Axis(now.RightX, -far * 0.7, 125);
        d[3] = Axis(now.RightY, far * 0.7, 121);
        d[4] = (byte)(now.L2 * 255);
        d[5] = (byte)(now.R2 * 255);
        d[6] = (byte)_sent;

        // Same bits as in InputParser.
        var hat = InputParser.HatFromButtons(
            Has(Buttons.DPadUp), Has(Buttons.DPadRight), Has(Buttons.DPadDown), Has(Buttons.DPadLeft));
        d[7] = (byte)((int)hat | Bit(Has(Buttons.Square), 4) | Bit(Has(Buttons.Triangle), 7));
        d[8] = (byte)(Bit(Has(Buttons.L1), 0)
            | Bit(Has(Buttons.R1), 1)
            | Bit(now.L2 > 0.1, 2)
            | Bit(now.R2 > 0.1, 3)
            | Bit(Has(Buttons.Create), 4)
            | Bit(Has(Buttons.Options), 5)
            | Bit(Has(Buttons.L3), 6)
            | Bit(Has(Buttons.R3), 7));
        d[9] = (byte)Bit(Has(Buttons.PS), 0);

        // Tilts like a steering wheel: rotation around z, with gravity shifting to x.
        BinaryPrimitives.WriteInt16LittleEndian(d[15..], (short)_noise.Next(-2, 3));
        BinaryPrimitives.WriteInt16LittleEndian(d[17..], (short)_noise.Next(-2, 3));
        BinaryPrimitives.WriteInt16LittleEndian(d[19..], (short)(now.Turning * GyroPerDegree + _noise.Next(-2, 3)));
        BinaryPrimitives.WriteInt16LittleEndian(d[21..], (short)(Math.Sin(now.Lean * Math.PI / 180) * Gravity));
        BinaryPrimitives.WriteInt16LittleEndian(d[23..], (short)(Math.Cos(now.Lean * Math.PI / 180) * Gravity));
        // Thirds of a microsecond.
        BinaryPrimitives.WriteUInt32LittleEndian(d[27..], (uint)(ulong)(time * 3_000_000));
        // Temperature.
        d[31] = 28;

        Finger(d.Slice(32, 4), now.Finger);
        Finger(d.Slice(36, 4), null);

        // Battery level and charging state, then the cable state.
        const int data = 0x08, power = 0x10;
        var charging = how.IsCharging ? ChargingState.Charging : ChargingState.Discharging;
        d[52] = (byte)(Math.Clamp(how.Battery / 10, 0, 9) | (int)charging << 4);
        d[53] = (byte)((_bluetooth ? 0 : data | power) | (how.IsCharging ? power : 0));

        bool Has(Buttons b) => (now.Buttons & b) != 0;

        static int Bit(bool pressed, int bit) => pressed ? 1 << bit : 0;
    }

    private const double GyroPerDegree = 16.4;
    private const short Gravity = 8192;

    private static void Finger(Span<byte> p, (double X, double Y)? at)
    {
        // No touch.
        p[0] = 0x80;
        if (at is not { } f) return;

        var x = (int)(f.X * (InputState.TouchpadWidth - 1));
        var y = (int)(f.Y * (InputState.TouchpadHeight - 1));
        p[0] = 1;
        p[1] = (byte)x;
        p[2] = (byte)(x >> 8 & 0x0F | (y & 0x0F) << 4);
        p[3] = (byte)(y >> 4);
    }

    public bool Write(ReadOnlySpan<byte> report) => !_disposed;

    public byte[]? GetFeature(byte reportId)
    {
        using var hold = _features.EnterScope();
        var b = new byte[FeatureLength];
        b[0] = reportId;

        switch (reportId)
        {
            // Calibration of the motion sensors.
            case 0x05:
                // 8856 at 540 degrees per second is GyroPerDegree.
                const short turned = 8856, speed = 540;
                short[] imu =
                [
                    0, 0, 0, // no gyroscope bias
                    turned, -turned, turned, -turned, turned, -turned, speed, speed,
                    Gravity, -Gravity, Gravity, -Gravity, Gravity, -Gravity,
                ];
                for (var i = 0; i < imu.Length; i++)
                {
                    BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(1 + i * 2), imu[i]);
                }

                return b;
            // Address, in reverse order.
            case 0x09:
                var mac = Convert.FromHexString(KeyStart.Replace(":", "") + $"{number + 1:X2}");
                for (var i = 0; i < mac.Length; i++)
                {
                    b[6 - i] = mac[i];
                }

                return b;
            // Firmware: date and time, hardware, version, update version.
            case 0x20:
                Encoding.ASCII.GetBytes("Jun 19 202512:00:00").CopyTo(b, 1);
                BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(24), 0x00000513);
                BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(28), 0x0110002A);
                BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(44), 0x0630);

                return b;
            case HardwareCalibration.TestAnswer: return (byte[])_answer.Clone();
            case HardwareCalibration.StickAnswer: return (byte[])_measured.Clone();
            default: return null;
        }
    }

    public bool SetFeature(ReadOnlySpan<byte> r)
    {
        using var hold = _features.EnterScope();
        if (r[0] == HardwareCalibration.StickCommand)
        {
            // Starts, samples or ends the calibration. Always succeeds.
            _measured[0] = HardwareCalibration.StickAnswer;
            _measured[1] = 1;
            _measured[2] = r[3];
            _measured[3] = r[1] == HardwareCalibration.End ? HardwareCalibration.Done : HardwareCalibration.Running;

            return true;
        }

        if (r[0] != HardwareCalibration.TestCommand) return true;

        Array.Clear(_answer);
        _answer[0] = HardwareCalibration.TestAnswer;
        _answer[1] = r[1];
        _answer[2] = r[2];
        _answer[3] = HardwareCalibration.Finished;

        // The device and the action, see HardwareCalibration and TestCommands.
        const int calibrationBytes = HardwareCalibration.FineTuneCount * 2;
        switch (r[1], r[2])
        {
            case (HardwareCalibration.FineTune, 2):
                Buffer.BlockCopy(_calibration, 0, _answer, 4, calibrationBytes);
                break;
            case (HardwareCalibration.FineTune, 1):
                _calibration = MemoryMarshal.Cast<byte, ushort>(r.Slice(3, calibrationBytes)).ToArray();
                break;
            case (HardwareCalibration.Nvs, 2): _unlocked = true; break;
            case (HardwareCalibration.Nvs, 1): _unlocked = false; break;
            case (HardwareCalibration.Nvs, 3): _answer[4] = (byte)(_unlocked ? 0 : 1); break;
            // The serial number, which contains the colour code.
            case (1, 19):
                Encoding.ASCII.GetBytes($"DEMO{_color}{number + 1:D11}").CopyTo(_answer, 4);
                break;
        }

        return true;
    }

    public void Pause(bool features = true) { }
    public void Resume() { }
    public string GetManufacturer() => "Demo";
    public string GetProduct() => "DualSense";
    public string GetSerial() => "";

    public void Dispose()
    {
        _disposed = true;
        _fast?.Done.TrySetResult();
    }
}

/// <summary>
/// Movements of the demo controller: everything the calibrations need, then buttons, touchpad and tilting. Does not use
/// cross and circle, which would interfere with the user's navigation.
/// </summary>
public static class DemoScript
{
    /// <param name="LeftX">-1..1, like the other axes. Down is positive.</param>
    /// <param name="Finger">Touch position, 0..1.</param>
    /// <param name="Lean">
    /// Tilt in degrees around the axis towards the player, with the angular rate <paramref name="Turning"/>.
    /// </param>
    public readonly record struct Moment(
        double LeftX,
        double LeftY,
        double RightX,
        double RightY,
        double L2,
        double R2,
        Buttons Buttons,
        (double X, double Y)? Finger,
        double Lean,
        double Turning);

    /// <summary>Total length. The other constants are the start and end times of each part.</summary>
    public const double Seconds = 48;

    private const double Corners = 4;
    private const double Circles = 13.5, CirclesEnd = 19.5;
    private const double Triggers = 21.5, TriggersEnd = 24;
    private const double Sides = 26;
    private const double Presses = 36, PressesEnd = 44;

    // The duration of a stick movement to the edge and back.
    private const double Push = 2;

    private static readonly (double X, double Y)[] CornersOrder =
        [(-0.71, -0.71), (0.71, -0.71), (-0.71, 0.71), (0.71, 0.71)];

    private static readonly (double X, double Y)[] SidesOrder = [(-1, 0), (1, 0), (0, -1), (0, 1)];

    private static readonly Buttons[] ButtonsOrder =
    [
        Buttons.Square, Buttons.Triangle,
        Buttons.DPadUp, Buttons.DPadRight, Buttons.DPadDown, Buttons.DPadLeft,
        Buttons.L1, Buttons.R1, Buttons.L3, Buttons.R3,
        Buttons.Create, Buttons.Options,
    ];

    public static Moment At(double time)
    {
        var t = time % Seconds;
        if (t is >= Corners and < Corners + 4 * Push) return Pushed(CornersOrder, t - Corners);
        if (t is >= Sides and < Sides + 4 * Push) return Pushed(SidesOrder, t - Sides);

        if (t is >= Circles and < CirclesEnd)
        {
            // Half a turn per second, the right stick in the opposite direction.
            var turn = (t - Circles) * Math.PI;
            var far = Edge(t, Circles, CirclesEnd);
            var x = Math.Sin(turn) * far;
            var y = -Math.Cos(turn) * far;

            return new(x, y, -x, y, 0, 0, Buttons.None, null, 0, 0);
        }

        if (t is >= Triggers and < TriggersEnd)
        {
            var press = Math.Pow(Math.Sin((t - Triggers) / (TriggersEnd - Triggers) * Math.PI), 2);
            return new(0, 0, 0, 0, press, press, Buttons.None, null, 0, 0);
        }

        if (t is < Presses or >= PressesEnd) return default;

        // Presses one button after another, draws circles on the touchpad and tilts 14 degrees to both sides.
        const double each = (PressesEnd - Presses) / 12;
        var at = t - Presses;
        var button = at % each < each * 0.6 ? ButtonsOrder[(int)(at / each)] : Buttons.None;
        var finger = (0.5 + 0.35 * Math.Cos(at * 1.7), 0.5 + 0.35 * Math.Sin(at * 1.7));

        // Two full cycles.
        const double lean = 14, sway = Math.PI / 2;
        return new(0, 0, 0, 0, 0, 0, button, finger, lean * Math.Sin(at * sway), lean * sway * Math.Cos(at * sway));
    }

    private static Moment Pushed((double X, double Y)[] order, double t)
    {
        const double held = 1.1;
        var (x, y) = order[(int)(t / Push)];
        var far = t % Push < held ? Edge(t % Push, 0, held) : 0;

        return new(x * far, y * far, x * far, y * far, 0, 0, Buttons.None, null, 0, 0);
    }

    // 1 between the two times, with a short ramp at both ends.
    private static double Edge(double t, double from, double to) => Math.Clamp(Math.Min(t - from, to - t) / 0.2, 0, 1);
}
