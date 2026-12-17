// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Controls.Pad3D;
using Dualsmith.Core.Effects;
using Windows.Win32;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.Graphics.Dxgi.Common;
using Windows.Win32.Graphics.Gdi;

namespace Dualsmith.Screen;

/// <summary>
/// Reads the monitor with the active window. The GPU scales the picture down first, and only the small one is read
/// back.
/// </summary>
internal sealed unsafe class ScreenReader : IScreenReader
{
    private const int AccessLost = unchecked((int)0x887A0026), AccessDenied = unchecked((int)0x80070005);
    private const int Timeout = unchecked((int)0x887A0027);
    private const int MaxWidth = 48;

    private readonly ComObjects _objects = new();
    private readonly ID3D11Device* _device;
    private readonly ID3D11DeviceContext* _context;
    private readonly IDXGIOutputDuplication* _copy;
    // Depend on the screen size.
    private readonly ComObjects _pictures = new();
    private ID3D11Texture2D* _whole, _tiny;
    private ID3D11ShaderResourceView* _view;
    private (uint Width, uint Height) _size;
    private uint _level;

    private readonly HMONITOR _monitor = Front;

    private static HMONITOR Front =>
        PInvoke.MonitorFromWindow(PInvoke.GetForegroundWindow(), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY);

    public bool IsCurrent => _monitor == Front;

    public static bool IsUsual(Exception ex) => ex.HResult is AccessLost or AccessDenied;

    public ScreenReader()
    {
        try
        {
            void* made;
            var id = IDXGIFactory1.IID_Guid;
            PInvoke.CreateDXGIFactory1(&id, &made).ThrowOnFailure();
            var factory = _objects.Add((IDXGIFactory1*)made);
            var (adapter, output) = Find(factory, _monitor);

            // Desktop duplication only works on the adapter of the monitor.
            ID3D11Device* device;
            ID3D11DeviceContext* context;
            var level = D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_0;
            PInvoke.D3D11CreateDevice(
                (IDXGIAdapter*)adapter,
                D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_UNKNOWN,
                default,
                D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                &level,
                1,
                PInvoke.D3D11_SDK_VERSION,
                &device,
                null,
                &context).ThrowOnFailure();
            _device = _objects.Add(device);
            _context = _objects.Add(context);

            // Give the game priority.
            var dxgi = _objects.Add(As<ID3D11Device, IDXGIDevice>(_device, IDXGIDevice.IID_Guid));
            dxgi->SetGPUThreadPriority(-7);

            IDXGIOutputDuplication* copy;
            ((IDXGIOutput1*)output)->DuplicateOutput((Windows.Win32.System.Com.IUnknown*)_device, &copy);
            _copy = _objects.Add(copy);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private static TTo* As<TFrom, TTo>(TFrom* from, Guid id) where TFrom : unmanaged where TTo : unmanaged
    {
        void* to;
        ((Windows.Win32.System.Com.IUnknown*)from)->QueryInterface(&id, &to).ThrowOnFailure();
        return (TTo*)to;
    }

    private (nint Adapter, nint Output) Find(IDXGIFactory1* factory, HMONITOR monitor)
    {
        IDXGIAdapter1* adapter;
        for (uint i = 0; factory->EnumAdapters1(i, &adapter).Succeeded; i++)
        {
            _objects.Add(adapter);
            IDXGIOutput* output;
            for (uint j = 0; adapter->EnumOutputs(j, &output).Succeeded; j++)
            {
                _objects.Add(output);
                if (output->GetDesc().Monitor == monitor)
                {
                    return ((nint)adapter, (nint)_objects.Add(As<IDXGIOutput, IDXGIOutput1>(
                        output, IDXGIOutput1.IID_Guid)));
                }
            }
        }

        throw new InvalidOperationException("The monitor belongs to no graphics card.");
    }

    public void Read(SeeScreen see)
    {
        DXGI_OUTDUPL_FRAME_INFO about;
        IDXGIResource* frame = null;
        var result = _copy->AcquireNextFrame(_whole == null ? 200u : 0, &about, &frame);
        if (result.Value == Timeout) return;

        result.ThrowOnFailure();
        try
        {
            // Only the mouse pointer has moved.
            if (_whole != null && about.LastPresentTime == 0) return;

            var screen = As<IDXGIResource, ID3D11Texture2D>(frame, ID3D11Texture2D.IID_Guid);
            try
            {
                D3D11_TEXTURE2D_DESC size;
                screen->GetDesc(&size);

                if (_size != (size.Width, size.Height))
                {
                    Prepare(size);
                }

                _context->CopySubresourceRegion((ID3D11Resource*)_whole, 0, 0, 0, 0, (ID3D11Resource*)screen, 0, null);
            }
            finally
            {
                screen->Release();
            }
        }
        finally
        {
            if (frame != null)
            {
                frame->Release();
            }

            // Required before the next frame.
            _copy->ReleaseFrame();
        }

        _context->GenerateMips(_view);
        _context->CopySubresourceRegion((ID3D11Resource*)_tiny, 0, 0, 0, 0, (ID3D11Resource*)_whole, _level, null);
        D3D11_MAPPED_SUBRESOURCE map;
        _context->Map((ID3D11Resource*)_tiny, 0, D3D11_MAP.D3D11_MAP_READ, 0, &map);
        var width = Smaller(_size.Width);
        var height = Smaller(_size.Height);

        see(
            new ReadOnlySpan<byte>(map.pData, (int)map.RowPitch * (height - 1) + width * 4),
            width,
            height,
            (int)map.RowPitch);
        _context->Unmap((ID3D11Resource*)_tiny, 0);
    }

    private int Smaller(uint size) => (int)Math.Max(1, size >> (int)_level);

    // The GPU repeatedly halves the picture, and one of the smallest mip levels is read.
    private void Prepare(D3D11_TEXTURE2D_DESC screen)
    {
        _pictures.Dispose();
        _whole = _tiny = null;
        _view = null;
        _size = (screen.Width, screen.Height);

        for (_level = 0; screen.Width >> (int)_level > MaxWidth;)
        {
            _level++;
        }

        var about = new D3D11_TEXTURE2D_DESC
        {
            Width = screen.Width,
            Height = screen.Height,
            MipLevels = _level + 1,
            ArraySize = 1,
            Format = screen.Format,
            SampleDesc = new DXGI_SAMPLE_DESC { Count = 1 },
            BindFlags = D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET,
            MiscFlags = D3D11_RESOURCE_MISC_FLAG.D3D11_RESOURCE_MISC_GENERATE_MIPS,
        };
        ID3D11Texture2D* made;
        _device->CreateTexture2D(&about, null, &made);
        _whole = _pictures.Add(made);
        ID3D11ShaderResourceView* view;

        _device->CreateShaderResourceView((ID3D11Resource*)_whole, null, &view);
        _view = _pictures.Add(view);

        (about.Width, about.Height, about.MipLevels) = ((uint)Smaller(screen.Width), (uint)Smaller(screen.Height), 1);
        about.BindFlags = default;
        about.MiscFlags = default;
        about.Usage = D3D11_USAGE.D3D11_USAGE_STAGING;
        about.CPUAccessFlags = D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ;
        _device->CreateTexture2D(&about, null, &made);
        _tiny = _pictures.Add(made);
    }

    public void Dispose()
    {
        _pictures.Dispose();
        _objects.Dispose();
    }
}
