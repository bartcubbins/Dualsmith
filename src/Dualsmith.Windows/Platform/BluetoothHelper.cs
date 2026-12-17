// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;

namespace Dualsmith.Platform;

public static class BluetoothHelper
{
    /// <summary>Disconnects a Bluetooth device by its MAC address on any local radio.</summary>
    public static bool Disconnect(ulong mac)
    {
        var p = new Native.BLUETOOTH_FIND_RADIO_PARAMS
        {
            Size = Marshal.SizeOf<Native.BLUETOOTH_FIND_RADIO_PARAMS>()
        };
        var find = Native.BluetoothFindFirstRadio(ref p, out var radio);
        if (find == IntPtr.Zero)
        {
            return false;
        }

        var ok = false;
        try
        {
            do
            {
                var m = mac;
                ok |= Native.DeviceIoControl(
                    radio,
                    Native.IOCTL_BTH_DISCONNECT_DEVICE,
                    ref m,
                    sizeof(ulong),
                    IntPtr.Zero,
                    0,
                    out _,
                    IntPtr.Zero);
                Native.CloseHandle(radio);
            }
            while (!ok && Native.BluetoothFindNextRadio(find, out radio));
        }
        finally
        {
            Native.BluetoothFindRadioClose(find);
        }

        return ok;
    }
}
