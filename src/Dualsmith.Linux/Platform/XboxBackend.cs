// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Buffers.Binary;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;

namespace Dualsmith.Platform;

/// <summary>
/// Virtual Xbox 360 controller that matches a real one using the "xpad" driver. Also replaces Xbox Series in settings
/// that come from Windows.
/// </summary>
internal sealed class XboxBackend : IVirtualPadBackend
{
    public string Name => "uinput";

    public bool IsAvailable(out string error)
    {
        error = VirtualInput.IsAllowed ? "" : "emulation.NoAccessToUinput";
        return error == "";
    }

    public IVirtualPad Create(EmulationTarget target, DualSenseDevice? device = null) =>
        target is EmulationTarget.Xbox360 or EmulationTarget.XboxSeries
            ? new XboxPad()
            : throw new ArgumentOutOfRangeException(nameof(target));

    public void Dispose() { }
}

internal sealed class XboxPad : IVirtualPad
{
    // Codes from linux/input-event-codes.h, such as BTN_SOUTH.
    private static readonly (VirtualButton From, ushort Code)[] Buttons =
    [
        (VirtualButton.A, 0x130), (VirtualButton.B, 0x131), (VirtualButton.X, 0x133), (VirtualButton.Y, 0x134),
        (VirtualButton.LeftShoulder, 0x136), (VirtualButton.RightShoulder, 0x137), (VirtualButton.Back, 0x13A),
        (VirtualButton.Start, 0x13B), (VirtualButton.Guide, 0x13C), (VirtualButton.LeftThumb, 0x13D),
        (VirtualButton.RightThumb, 0x13E),
    ];

    private const ushort LeftX = 0, LeftY = 1, LeftTrigger = 2, RightX = 3, RightY = 4, RightTrigger = 5;
    private const ushort PadX = 0x10, PadY = 0x11;
    // Same values as in xpad.c.
    private const int StickNoise = 16, StickMiddle = 128;

    private static readonly VirtualAxis[] Axes =
    [
        new(LeftX, short.MinValue, short.MaxValue, StickNoise, StickMiddle),
        new(LeftY, short.MinValue, short.MaxValue, StickNoise, StickMiddle),
        new(RightX, short.MinValue, short.MaxValue, StickNoise, StickMiddle),
        new(RightY, short.MinValue, short.MaxValue, StickNoise, StickMiddle),
        new(LeftTrigger, 0, byte.MaxValue), new(RightTrigger, 0, byte.MaxValue),
        new(PadX, -1, 1), new(PadY, -1, 1),
    ];

    private const int MaxEffects = 16;

    private readonly VirtualInput _input = new(
        "Microsoft X-Box 360 pad", (0x045E, 0x028E, 0x0114), Buttons.Select(b => b.Code), axes: Axes,
        effects: MaxEffects);

    private readonly Microsoft.Win32.SafeHandles.SafeFileHandle _wake = Libc.NewEvent();
    private readonly Thread _listener;
    private readonly RumbleEffects _effects = new();
    private volatile bool _disposed;

    public event Action<PadFeedback>? Feedback;
    public event Action<long>? Taken;

    public XboxPad()
    {
        _listener = new Thread(Listen) { IsBackground = true, Name = "Virtual Xbox controller" };
        _listener.Start();
    }

    public void Submit(VirtualState v, InputState source, ImuCalibration? imu)
    {
        var events = new (ushort, ushort, int)[Buttons.Length + Axes.Length];
        var at = 0;

        foreach (var (from, code) in Buttons)
        {
            // There is no touchpad, so its click is mapped to Back, like in the Windows app.
            var isDown = v.Buttons.Contains(from)
                || (from == VirtualButton.Back && v.Buttons.Contains(VirtualButton.TouchpadClick));
            events[at++] = (Event.Key, code, isDown ? 1 : 0);
        }

        // The kernel only forwards changes.
        void Axis(ushort code, int value) => events[at++] = (Event.Absolute, code, value);

        Axis(LeftX, Stick(v.LX));
        Axis(LeftY, Stick(v.LY));
        Axis(RightX, Stick(v.RX));
        Axis(RightY, Stick(v.RY));
        Axis(LeftTrigger, Ds4Report.Trigger(v.LT));
        Axis(RightTrigger, Ds4Report.Trigger(v.RT));
        Axis(PadX, Direction(VirtualButton.DPadLeft, VirtualButton.DPadRight));
        Axis(PadY, Direction(VirtualButton.DPadUp, VirtualButton.DPadDown));

        _input.Send(events);
        // Delivered to the kernel when the call returns.
        Taken?.Invoke(source.ReceivedTicks);

        int Direction(VirtualButton less, VirtualButton more) =>
            (v.Buttons.Contains(more) ? 1 : 0) - (v.Buttons.Contains(less) ? 1 : 0);
    }

    private static int Stick(double v) => (int)Math.Round(Math.Clamp(v, -1, 1) * short.MaxValue);

    private void Listen()
    {
        try
        {
            var last = ((byte)0, (byte)0);
            while (!_disposed)
            {
                var now = Environment.TickCount64;
                if (Libc.WaitForInput(_input.File, _wake, _effects.NextChange(now)))
                {
                    while (!_disposed && _input.Receive() is { } e)
                    {
                        Handle(e.Kind, e.Code, e.Value);
                    }
                }

                var motors = _effects.At(Environment.TickCount64);
                if (_disposed || motors == last) continue;

                last = motors;
                Feedback?.Invoke(new PadFeedback(motors.Strong, motors.Weak, null, null));
            }
        }
        catch (ObjectDisposedException)
        {
            // Emulation was turned off.
        }
        catch (Exception ex)
        {
            ErrorLog.Once("Virtual Xbox controller", ex);
        }
    }

    private const char Driver = 'U';

    private void Handle(ushort kind, ushort code, int value)
    {
        // UI_FF_UPLOAD, UI_FF_ERASE
        const ushort store = 1, forget = 2;

        switch (kind, code)
        {
            case (Event.FromSystem, store): Store(value); break;
            case (Event.FromSystem, forget): EraseEffect(value); break;
            case (Event.Force, < MaxEffects): _effects.Play(code, value, Environment.TickCount64); break;
        }
    }

    // The game is blocked until the request is answered.
    private void Store(int request)
    {
        // struct uinput_ff_upload: request id, return value, the effect and the one it replaces.
        // struct ff_effect: type, id, direction, trigger (two fields), length, delay, and type-specific data from
        // offset
        // 16. For rumble these are the two motor strengths.
        const int effect = 8, length = 104;
        var data = new byte[length];
        BinaryPrimitives.WriteInt32LittleEndian(data, request);
        if (Libc.Control(_input.File, Order.ReadWriteCode(Driver, 200, length), data) < 0) return;

        ushort Number(int at) => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(effect + at));

        if (Number(0) == Event.Rumble)
        {
            _effects.Store((short)Number(2), Number(16), Number(18), Number(10), Number(12));
        }

        // Success.
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), 0);
        Libc.Control(_input.File, Order.WriteCode(Driver, 201, length), data);
    }

    private void EraseEffect(int request)
    {
        // struct uinput_ff_erase: request id, return value, effect id.
        const int length = 12;
        var data = new byte[length];
        BinaryPrimitives.WriteInt32LittleEndian(data, request);
        if (Libc.Control(_input.File, Order.ReadWriteCode(Driver, 202, length), data) < 0) return;

        _effects.Remove(BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8)));
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), 0);
        Libc.Control(_input.File, Order.WriteCode(Driver, 203, length), data);
    }

    public void Dispose()
    {
        if (_disposed) return;

        _disposed = true;
        Libc.Signal(_wake);
        _input.Dispose();

        if (Thread.CurrentThread != _listener)
        {
            _listener.Join(500);
        }
    }
}
