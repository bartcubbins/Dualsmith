// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Core.Emulation;
using Dualsmith.Core.Settings;

namespace Dualsmith.Platform;

/// <summary>Moves the Windows mouse pointer.</summary>
internal sealed class SystemMouse : IMouseOutput
{
    public void Move(int dx, int dy)
    {
        if (dx != 0 || dy != 0)
        {
            WindowsInput.Mouse(MouseFlag.Move, dx, dy);
        }
    }

    public void Left(bool down) => WindowsInput.Mouse(down ? MouseFlag.LeftDown : MouseFlag.LeftUp);
    public void Right(bool down) => WindowsInput.Mouse(down ? MouseFlag.RightDown : MouseFlag.RightUp);
    public void Wheel(int delta) => WindowsInput.Mouse(MouseFlag.Wheel, data: delta);
    public void WheelSideways(int delta) => WindowsInput.Mouse(MouseFlag.WheelSideways, data: delta);
}

/// <summary>MOUSEEVENTF_... constants.</summary>
internal static class MouseFlag
{
    public const uint
        Move = 0x0001,
        LeftDown = 0x0002,
        LeftUp = 0x0004,
        RightDown = 0x0008,
        RightUp = 0x0010,
        MiddleDown = 0x0020,
        MiddleUp = 0x0040,
        SideDown = 0x0080, // back and forward, distinguished by the data field
        SideUp = 0x0100,
        Wheel = 0x0800,
        WheelSideways = 0x1000;
}

/// <summary>Sends keyboard input and the mouse buttons that have virtual key codes.</summary>
internal sealed class SystemKeys : IKeyOutput
{
    // KEYEVENTF_... flags.
    private const uint Extended = 0x0001, Up = 0x0002, ScanCode = 0x0008;

    private const int PrintScreen = 0x2C, FirstMedia = 0xA6, LastMedia = 0xB7;

    // One notch of the wheel.
    private const int Notch = 120;

    public void Key(int code, bool down)
    {
        switch (code)
        {
            // The first codes are the buttons of a mouse.
            case 1: WindowsInput.Mouse(down ? MouseFlag.LeftDown : MouseFlag.LeftUp); return;
            case 2: WindowsInput.Mouse(down ? MouseFlag.RightDown : MouseFlag.RightUp); return;
            case 4: WindowsInput.Mouse(down ? MouseFlag.MiddleDown : MouseFlag.MiddleUp); return;
            case 5 or 6: WindowsInput.Mouse(down ? MouseFlag.SideDown : MouseFlag.SideUp, data: code - 4); return;
            case KeyStroke.WheelUp or KeyStroke.WheelDown:
                if (down)
                {
                    WindowsInput.Mouse(MouseFlag.Wheel, data: code == KeyStroke.WheelUp ? Notch : -Notch);
                }

                return;
        }

        // Games read scan codes instead of virtual keys. Volume, media and Print Screen are only available as virtual
        // keys.
        // MAPVK_VK_TO_VSC_EX
        const uint keyToPlace = 4;
        var isByMeaning = code is PrintScreen or >= FirstMedia and <= LastMedia;
        var scan = isByMeaning ? 0 : WindowsInput.MapVirtualKeyW((uint)code, keyToPlace);

        // Extended keys (arrows, right Ctrl) have the prefix E0 or E1.
        var isExtended = isByMeaning || scan >> 8 is 0xE0 or 0xE1;
        var flags = (down ? 0 : Up) | (isExtended ? Extended : 0);

        if (scan != 0)
        {
            WindowsInput.Keyboard(0, (ushort)(scan & 0xFF), flags | ScanCode);
        }
        else
        {
            WindowsInput.Keyboard((ushort)code, 0, flags);
        }
    }

    /// <summary>Sends a gamepad virtual key, which has no scan code.</summary>
    public static void Gamepad(int code, bool down) => WindowsInput.Keyboard((ushort)code, 0, down ? 0 : Up);
}

internal static class WindowsInput
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort Code, Scan;
        public uint Flags, Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct INPUTUNION
    {
        [FieldOffset(0)] public MOUSEINPUT Mouse;
        [FieldOffset(0)] public KEYBDINPUT Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        // 0 = mouse, 1 = keyboard.
        public int Type;
        public INPUTUNION Input;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    public static extern uint MapVirtualKeyW(uint code, uint type);

    private static void Send(INPUT input) => SendInput(1, [input], Marshal.SizeOf<INPUT>());

    public static void Mouse(uint flags, int dx = 0, int dy = 0, int data = 0) =>
        Send(new INPUT
        {
            Type = 0,
            Input = new INPUTUNION
            {
                Mouse = new MOUSEINPUT { X = dx, Y = dy, Data = unchecked((uint)data), Flags = flags }
            }
        });

    /// <summary>
    /// Sends an empty mouse move. Windows only allows the process that received the last input to set the foreground
    /// window.
    /// </summary>
    public static void Nothing() => Mouse(0);

    public static void Keyboard(ushort code, ushort scan, uint flags) =>
        Send(new INPUT
        {
            Type = 1,
            Input = new INPUTUNION { Keyboard = new KEYBDINPUT { Code = code, Scan = scan, Flags = flags } }
        });
}
