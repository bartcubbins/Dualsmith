// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using Dualsmith.Core;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;

namespace Dualsmith.Platform;

/// <summary>
/// Virtual device created on first use, so that no virtual keyboard exists unless the feature is used. Does nothing
/// without permission.
/// </summary>
internal sealed class LazyInput(string name, Func<string, VirtualInput> make) : IDisposable
{
    private readonly Lock _lock = new();
    private VirtualInput? _input;
    private bool _failed;

    public void Send(params ReadOnlySpan<(ushort, ushort, int)> events)
    {
        lock (_lock)
        {
            if (_failed) return;

            try
            {
                (_input ??= make(name)).Send(events);
            }
            catch (Win32Exception ex)
            {
                _failed = true;
                ErrorLog.Once(name, ex);
            }
        }
    }

    /// <summary>Retries after a failure, for example once permissions were granted.</summary>
    public void TryAgain()
    {
        lock (_lock)
        {
            _failed = false;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _input?.Dispose();
            _input = null;
            _failed = true;
        }
    }
}

/// <summary>Virtual mouse. Works on X11 and Wayland.</summary>
internal sealed class VirtualMouse : IMouseOutput, IDisposable
{
    private const int Notch = 120;

    public const ushort LeftButton = 0x110, RightButton = 0x111, MiddleButton = 0x112, Back = 0x113, Forward = 0x114;

    private readonly LazyInput _input = new("Dualsmith mouse", name => new VirtualInput(
        name, (0, 0, 1), [LeftButton, RightButton, MiddleButton, Back, Forward],
        [
            Event.MoveX, Event.MoveY, Event.Wheel, Event.WheelSideways, Event.WheelFine, Event.WheelSidewaysFine
        ]));

    private int _wheel, _sideways;

    public void Move(int dx, int dy)
    {
        if (dx != 0 || dy != 0)
        {
            _input.Send((Event.Relative, Event.MoveX, dx), (Event.Relative, Event.MoveY, dy));
        }
    }

    public void Button(ushort code, bool down) => _input.Send((Event.Key, code, down ? 1 : 0));
    public void Left(bool down) => Button(LeftButton, down);
    public void Right(bool down) => Button(RightButton, down);
    public void Wheel(int delta) => Scroll(delta, Event.WheelFine, Event.Wheel, ref _wheel);

    public void WheelSideways(int delta) =>
        Scroll(delta, Event.WheelSidewaysFine, Event.WheelSideways, ref _sideways);

    // Newer programs read high-resolution scroll events, older ones only full notches.
    private void Scroll(int delta, ushort fine, ushort whole, ref int rest)
    {
        rest += delta;
        var notches = rest / Notch;
        rest -= notches * Notch;

        if (notches == 0)
        {
            _input.Send((Event.Relative, fine, delta));
        }
        else
        {
            _input.Send((Event.Relative, fine, delta), (Event.Relative, whole, notches));
        }
    }

    public void TryAgain() => _input.TryAgain();
    public void Dispose() => _input.Dispose();
}

/// <summary>Virtual keyboard. Also sends the mouse buttons that have key codes.</summary>
internal sealed class VirtualKeyboard(VirtualMouse mouse) : IKeyOutput, IDisposable
{
    private const int Notch = 120;

    private readonly LazyInput _input = new("Dualsmith keyboard", name => new VirtualInput(
        name, (0, 0, 1), KeyCodes.All));

    public void Key(int code, bool down)
    {
        switch (code)
        {
            // The first codes are the buttons of a mouse.
            case 1: mouse.Left(down); return;
            case 2: mouse.Right(down); return;
            case 4: mouse.Button(VirtualMouse.MiddleButton, down); return;
            case 5: mouse.Button(VirtualMouse.Back, down); return;
            case 6: mouse.Button(VirtualMouse.Forward, down); return;
            case KeyStroke.WheelUp or KeyStroke.WheelDown:
                if (down)
                {
                    mouse.Wheel(code == KeyStroke.WheelUp ? Notch : -Notch);
                }

                return;
        }

        if (KeyCodes.FromWindows(code) is var key and > 0)
        {
            _input.Send((Event.Key, key, down ? 1 : 0));
        }
    }

    public void TryAgain() => _input.TryAgain();
    public void Dispose() => _input.Dispose();
}
