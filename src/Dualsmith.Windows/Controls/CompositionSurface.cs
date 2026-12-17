// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Dualsmith.Controls.Pad3D;
using Microsoft.UI.Composition;
using Windows.Win32.Graphics.Direct3D11;

namespace Dualsmith.Controls;

/// <summary>COM interop for WinUI drawing surfaces that Direct3D renders to.</summary>
internal static unsafe class CompositionSurface
{
    /// <param name="texture">Shared texture that is larger than the surface, which starts at x and y.</param>
    public delegate void Drawing(ID3D11Texture2D* texture, uint x, uint y);

    private static IntPtr Query(object projected, string iid)
    {
        var id = new Guid(iid);
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(
            ((WinRT.IWinRTObject)projected).NativeObject.ThisPtr, in id, out var result));
        return result;
    }

    // UI thread only.
    private static (PadRenderer Renderer, CompositionGraphicsDevice Device)? _device;

    /// <summary>
    /// Shared by all pictures of the window. With one device per picture, each closed page leaked graphics memory.
    /// </summary>
    public static CompositionGraphicsDevice DeviceFor(Compositor compositor, PadRenderer renderer)
    {
        if (_device is { } made && made.Renderer == renderer) return made.Device;

        _device?.Device.Dispose();
        var device = CreateDevice(compositor, renderer);
        _device = (renderer, device);
        renderer.Closing += () =>
        {
            if (_device?.Device != device) return;

            device.Dispose();
            _device = null;
        };
        return device;
    }

    private static CompositionGraphicsDevice CreateDevice(Compositor compositor, PadRenderer renderer)
    {
        // ICompositorInterop
        var interop = Query(compositor, "FAB19398-6D19-4D8A-B752-8F096C396069");
        try
        {
            IntPtr result;
            var create = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)(*(void***)interop)[3];
            Marshal.ThrowExceptionForHR(create(interop, (IntPtr)renderer.Device, &result));

            try
            {
                return CompositionGraphicsDevice.FromAbi(result);
            }
            finally
            {
                Marshal.Release(result);
            }
        }
        finally
        {
            Marshal.Release(interop);
        }
    }

    public static void Draw(CompositionDrawingSurface surface, Drawing draw)
    {
        // ICompositionDrawingSurfaceInterop
        var interop = Query(surface, "2D6355C2-AD57-4EAE-92E4-4C3EFF65D578");
        try
        {
            var table = *(void***)interop;
            var iid = ID3D11Texture2D.IID_Guid;
            IntPtr texture;
            int* offset = stackalloc int[2];
            Marshal.ThrowExceptionForHR(
                ((delegate* unmanaged[Stdcall]<IntPtr, void*, Guid*, IntPtr*, int*, int>)table[3])(
                    interop, null, &iid, &texture, offset));
            draw((ID3D11Texture2D*)texture, (uint)offset[0], (uint)offset[1]);
            Marshal.Release(texture);
            Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, int>)table[4])(interop));
        }
        finally
        {
            Marshal.Release(interop);
        }
    }
}
