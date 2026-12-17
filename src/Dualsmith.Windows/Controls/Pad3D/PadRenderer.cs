// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using System.Runtime.InteropServices;
using Dualsmith.Pad3D;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.Dxgi.Common;
using static Windows.Win32.Graphics.Direct3D.D3D_DRIVER_TYPE;
using static Windows.Win32.Graphics.Direct3D.D3D_FEATURE_LEVEL;
using static Windows.Win32.Graphics.Direct3D.D3D_PRIMITIVE_TOPOLOGY;
using static Windows.Win32.Graphics.Direct3D11.D3D11_BIND_FLAG;
using static Windows.Win32.Graphics.Direct3D11.D3D11_BLEND;
using static Windows.Win32.Graphics.Direct3D11.D3D11_BLEND_OP;
using static Windows.Win32.Graphics.Direct3D11.D3D11_COMPARISON_FUNC;
using static Windows.Win32.Graphics.Direct3D11.D3D11_CPU_ACCESS_FLAG;
using static Windows.Win32.Graphics.Direct3D11.D3D11_CREATE_DEVICE_FLAG;
using static Windows.Win32.Graphics.Direct3D11.D3D11_CULL_MODE;
using static Windows.Win32.Graphics.Direct3D11.D3D11_DEPTH_WRITE_MASK;
using static Windows.Win32.Graphics.Direct3D11.D3D11_FILL_MODE;
using static Windows.Win32.Graphics.Direct3D11.D3D11_FILTER;
using static Windows.Win32.Graphics.Direct3D11.D3D11_TEXTURE_ADDRESS_MODE;
using static Windows.Win32.Graphics.Direct3D11.D3D11_USAGE;
using static Windows.Win32.Graphics.Dxgi.Common.DXGI_FORMAT;

namespace Dualsmith.Controls.Pad3D;

/// <summary>Target area in a shared texture, in pixels.</summary>
internal readonly record struct TexturePart(uint X, uint Y, int Width, int Height);

/// <summary>Renders the controller with Direct3D 11 into a multisampled texture. Independent of XAML.</summary>
public sealed unsafe class PadRenderer : IDisposable
{
    // Shader constants, in the same order as in Pad.hlsl. The meaning of Accent, Button and Misc depends on what is
    // drawn: a mesh, the wall or the page light.
    [StructLayout(LayoutKind.Sequential)]
    private struct Constants
    {
        public Matrix4x4 World, ViewProj;
        public Vector4 Eye, Lightbar, Accent, Touch0, Touch1, Misc;
        public Vector4 PlayerLeds, PlayerLed5, Button, Shell, Center, Keys, Ink, Second, Sticks;
        public Vector4 LampFrom, LampColor, RightColor, LeftColor, Sway;
    }

    private const DXGI_FORMAT ColorFormat = DXGI_FORMAT_B8G8R8A8_UNORM;
    // Combines supersampling with MSAA, which alone does not smooth edges inside textures and highlights.
    // 2x with 4 samples looks the same, but takes twice the time and three times the memory.
    private const int Samples = 2;
    private const float Oversize = 1.5f;

    private static (int Width, int Height) Big(int width, int height) =>
        ((int)MathF.Round(width * Oversize), (int)MathF.Round(height * Oversize));

    private readonly ComObjects _objects = new();
    private readonly ID3D11VertexShader* _vs, _glowVs, _fullVs, _wavesVs, _snowVs, _sparksVs, _hammerVs;
    private readonly ID3D11PixelShader* _ps, _glowPs, _lightPs, _shrinkPs, _nothingPs, _wavesPs, _snowPs, _sparksPs,
        _hammerPs;
    private readonly ID3D11InputLayout* _layout;
    private readonly ID3D11Buffer* _constants, _vertices, _indices;
    private readonly ID3D11RasterizerState* _raster;
    private readonly ID3D11DepthStencilState* _depthOn, _depthRead, _depthOff;
    private readonly ID3D11SamplerState* _sampler, _shrink;
    // ID3D11ShaderResourceView pointers: colour, normals, roughness.
    private readonly List<nint[]> _materials = [];
    private readonly ID3D11ShaderResourceView* _label;
    private readonly ID3D11BlendState* _blend;
    private readonly List<(PadPiece Piece, int IndexStart, int IndexCount, int VertexStart)> _draws = [];
    // Most recently used first.
    private readonly List<Targets> _targets = [];

    private static D3D11_TEXTURE2D_DESC Flat(
        DXGI_FORMAT format, int width, int height, D3D11_BIND_FLAG use, int samples = 1) => new()
    {
        Width = (uint)width,
        Height = (uint)height,
        MipLevels = 1,
        ArraySize = 1,
        Format = format,
        SampleDesc = new DXGI_SAMPLE_DESC { Count = (uint)samples },
        Usage = D3D11_USAGE_DEFAULT,
        BindFlags = use,
    };

    // Render targets for one size. The page and the tray popup may alternate.
    private sealed class Targets : IDisposable
    {
        private readonly ComObjects _objects = new();
        public readonly int Width, Height;
        public readonly ID3D11Texture2D* Color, Resolved, Final;
        public readonly ID3D11RenderTargetView* Target, FinalTarget;
        public readonly ID3D11ShaderResourceView* ResolvedView;
        public readonly ID3D11DepthStencilView* DepthView;
        public long UsedAt;

        public Targets(ID3D11Device* device, int width, int height)
        {
            Width = width;
            Height = height;

            try
            {
                Final = Texture(Flat(ColorFormat, width, height, D3D11_BIND_RENDER_TARGET));
                FinalTarget = View(Final);
                (width, height) = Big(width, height);
                Color = Texture(Flat(ColorFormat, width, height, D3D11_BIND_RENDER_TARGET, Samples));
                Target = View(Color);
                Resolved = Texture(Flat(
                    ColorFormat, width, height, D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE));

                ID3D11ShaderResourceView* resolved;
                device->CreateShaderResourceView(
                    (ID3D11Resource*)Resolved, (D3D11_SHADER_RESOURCE_VIEW_DESC*)null, &resolved);
                ResolvedView = _objects.Add(resolved);
                var depth = Texture(Flat(DXGI_FORMAT_D32_FLOAT, width, height, D3D11_BIND_DEPTH_STENCIL, Samples));
                ID3D11DepthStencilView* depthView;

                device->CreateDepthStencilView(
                    (ID3D11Resource*)depth, (D3D11_DEPTH_STENCIL_VIEW_DESC*)null, &depthView);
                DepthView = _objects.Add(depthView);
            }
            catch
            {
                Dispose();
                throw;
            }

            ID3D11Texture2D* Texture(D3D11_TEXTURE2D_DESC about)
            {
                ID3D11Texture2D* texture;
                device->CreateTexture2D(&about, null, &texture);
                return _objects.Add(texture);
            }

            ID3D11RenderTargetView* View(ID3D11Texture2D* texture)
            {
                ID3D11RenderTargetView* view;
                device->CreateRenderTargetView((ID3D11Resource*)texture, (D3D11_RENDER_TARGET_VIEW_DESC*)null, &view);
                return _objects.Add(view);
            }
        }

        public void Dispose() => _objects.Dispose();
    }

    /// <summary>Resources created from the device must be released before it is disposed.</summary>
    internal event Action? Closing;

    /// <summary>Null after Dispose.</summary>
    internal ID3D11Device* Device { get; private set; }
    internal ID3D11DeviceContext* Context { get; private set; }

    /// <summary>Without vertices, only the bounds.</summary>
    public IEnumerable<PadPiece> Pieces => _draws.Select(d => d.Piece);

    public PadRenderer(PadModel model)
    {
        Device = CreateDevice(out var context);
        Context = context;

        try
        {
            var vs = Compiled("VS");
            _vs = VertexShader(vs);
            _ps = PixelShader(Compiled("PS"));
            _glowVs = VertexShader(Compiled("GlowVS"));
            _glowPs = PixelShader(Compiled("GlowPS"));
            _lightPs = PixelShader(Compiled("LightPS"));
            _fullVs = VertexShader(Compiled("FullVS"));
            _shrinkPs = PixelShader(Compiled("ShrinkPS"));
            _nothingPs = PixelShader(Compiled("NothingPS"));
            _wavesVs = VertexShader(Compiled("WavesVS"));
            _wavesPs = PixelShader(Compiled("WavesPS"));
            _snowVs = VertexShader(Compiled("SnowVS"));
            _snowPs = PixelShader(Compiled("SnowPS"));
            _sparksVs = VertexShader(Compiled("SparksVS"));
            _sparksPs = PixelShader(Compiled("SparksPS"));
            _hammerVs = VertexShader(Compiled("HammerVS"));
            _hammerPs = PixelShader(Compiled("HammerPS"));
            _layout = Layout(vs);

            var vertices = new List<PadVertex>();
            var indices = new List<uint>();
            AddPieces(model, vertices, indices);

            foreach (var m in model.Materials)
            {
                _materials.Add(Material(m, model.TextureSize));
            }

            _label = Label();
            _sampler = Sampler(D3D11_FILTER_ANISOTROPIC, D3D11_TEXTURE_ADDRESS_WRAP, 8);
            _shrink = Sampler(D3D11_FILTER_MIN_MAG_MIP_LINEAR, D3D11_TEXTURE_ADDRESS_CLAMP, 1);

            _vertices = Buffer<PadVertex>(CollectionsMarshal.AsSpan(vertices), D3D11_BIND_VERTEX_BUFFER);
            _indices = Buffer<uint>(CollectionsMarshal.AsSpan(indices), D3D11_BIND_INDEX_BUFFER);
            _constants = Buffer<Constants>([default], D3D11_BIND_CONSTANT_BUFFER);
            _raster = Rasterizer();
            _depthOn = Depth(true, D3D11_DEPTH_WRITE_MASK_ALL);
            _depthRead = Depth(true, D3D11_DEPTH_WRITE_MASK_ZERO);
            _depthOff = Depth(false, D3D11_DEPTH_WRITE_MASK_ZERO);
            _blend = Premultiplied();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private static ID3D11Device* CreateDevice(out ID3D11DeviceContext* context)
    {
        ID3D11Device* device = null;
        ID3D11DeviceContext* made = null;
        var level = D3D_FEATURE_LEVEL_11_0;

        // WARP is slow but works without a usable GPU.
        foreach (var type in new[] { D3D_DRIVER_TYPE_HARDWARE, D3D_DRIVER_TYPE_WARP })
        {
            if (PInvoke.D3D11CreateDevice(
                null,
                type,
                default,
                D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                &level,
                1,
                PInvoke.D3D11_SDK_VERSION,
                &device,
                null,
                &made).Succeeded)
            {
                context = made;
                return device;
            }
        }

        throw new InvalidOperationException(Dualsmith.Core.Loc.T("app.Direct3D11IsUnavailable"));
    }

    // Puts the vertices of all parts into one buffer. _draws stores where each part starts.
    private void AddPieces(PadModel model, List<PadVertex> vertices, List<uint> indices)
    {
        // Transparent plastic is drawn last.
        foreach (var piece in model.Pieces.Append(PadHat.Create()).OrderBy(p => p.Alpha < 1))
        {
            var bounds = piece with { Vertices = [], Indices = [] };
            _draws.Add((bounds, indices.Count, piece.Indices.Length, vertices.Count));
            vertices.AddRange(piece.Vertices);
            indices.AddRange(piece.Indices);
        }
    }

    private nint[] Material(PadMaterial material, int size) =>
    [
        (nint)Texture(DXGI_FORMAT_BC1_UNORM_SRGB, size, size, Blocks(material.Color, size, 8)),
        (nint)Texture(DXGI_FORMAT_BC5_UNORM, size, size, Blocks(material.Normal, size, 16)),
        (nint)Texture(DXGI_FORMAT_BC4_UNORM, size, size, Blocks(material.Roughness, size, 8)),
    ];

    private ID3D11RasterizerState* Rasterizer()
    {
        var about = new D3D11_RASTERIZER_DESC
        {
            FillMode = D3D11_FILL_SOLID,
            CullMode = D3D11_CULL_NONE,
            DepthClipEnable = true,
            MultisampleEnable = true
        };
        ID3D11RasterizerState* state;
        Device->CreateRasterizerState(&about, &state);

        return _objects.Add(state);
    }

    // The compiled functions of Pad.hlsl, see tools/ShaderBuilder.
    private static byte[] Compiled(string name)
    {
        using var stream = typeof(PadRenderer).Assembly.GetManifestResourceStream(name + ".cso")!;
        var code = new byte[stream.Length];
        stream.ReadExactly(code);

        return code;
    }

    private ID3D11VertexShader* VertexShader(byte[] code)
    {
        ID3D11VertexShader* shader;
        fixed (byte* p = code)
        {
            Device->CreateVertexShader(p, (nuint)code.Length, null, &shader);
        }

        return _objects.Add(shader);
    }

    private ID3D11PixelShader* PixelShader(byte[] code)
    {
        ID3D11PixelShader* shader;
        fixed (byte* p = code)
        {
            Device->CreatePixelShader(p, (nuint)code.Length, null, &shader);
        }

        return _objects.Add(shader);
    }

    // Matches the fields of PadVertex.
    private ID3D11InputLayout* Layout(byte[] vertexShader)
    {
        fixed (byte*
            code = vertexShader,
            position = "POSITION"u8,
            normal = "NORMAL"u8,
            tangent = "TANGENT"u8,
            uv = "TEXCOORD"u8)
        {
            var fields = stackalloc D3D11_INPUT_ELEMENT_DESC[]
            {
                new()
                {
                    SemanticName = new PCSTR(position),
                    Format = DXGI_FORMAT_R32G32B32_FLOAT,
                    AlignedByteOffset = 0
                },
                new()
                {
                    SemanticName = new PCSTR(normal),
                    Format = DXGI_FORMAT_R16G16B16A16_SNORM,
                    AlignedByteOffset = 12
                },
                new()
                {
                    SemanticName = new PCSTR(tangent),
                    Format = DXGI_FORMAT_R16G16B16A16_SNORM,
                    AlignedByteOffset = 20
                },
                new() { SemanticName = new PCSTR(uv), Format = DXGI_FORMAT_R32G32_FLOAT, AlignedByteOffset = 28 },
            };
            ID3D11InputLayout* layout;
            Device->CreateInputLayout(fields, 4, code, (nuint)vertexShader.Length, &layout);

            return _objects.Add(layout);
        }
    }

    private ID3D11Buffer* Buffer<T>(ReadOnlySpan<T> content, D3D11_BIND_FLAG use) where T : unmanaged
    {
        var about = new D3D11_BUFFER_DESC
        {
            ByteWidth = (uint)(content.Length * sizeof(T)),
            Usage = D3D11_USAGE_DEFAULT,
            BindFlags = use
        };
        ID3D11Buffer* buffer;

        fixed (T* p = content)
        {
            var data = new D3D11_SUBRESOURCE_DATA { pSysMem = p };
            Device->CreateBuffer(&about, &data, &buffer);
        }

        return _objects.Add(buffer);
    }

    private ID3D11SamplerState* Sampler(D3D11_FILTER filter, D3D11_TEXTURE_ADDRESS_MODE outside, uint anisotropy)
    {
        var about = new D3D11_SAMPLER_DESC
        {
            Filter = filter,
            AddressU = outside,
            AddressV = outside,
            AddressW = outside,
            MaxAnisotropy = anisotropy,
            ComparisonFunc = D3D11_COMPARISON_NEVER,
            MaxLOD = float.MaxValue,
        };
        ID3D11SamplerState* sampler;
        Device->CreateSamplerState(&about, &sampler);

        return _objects.Add(sampler);
    }

    private ID3D11DepthStencilState* Depth(bool test, D3D11_DEPTH_WRITE_MASK write)
    {
        var about = new D3D11_DEPTH_STENCIL_DESC
        {
            DepthEnable = test,
            DepthWriteMask = write,
            DepthFunc = D3D11_COMPARISON_LESS_EQUAL
        };
        ID3D11DepthStencilState* state;
        Device->CreateDepthStencilState(&about, &state);

        return _objects.Add(state);
    }

    private ID3D11BlendState* Premultiplied()
    {
        var about = new D3D11_BLEND_DESC();
        about.RenderTarget._0 = new D3D11_RENDER_TARGET_BLEND_DESC
        {
            BlendEnable = true,
            RenderTargetWriteMask = 15,
            SrcBlend = D3D11_BLEND_ONE,
            DestBlend = D3D11_BLEND_INV_SRC_ALPHA,
            BlendOp = D3D11_BLEND_OP_ADD,
            SrcBlendAlpha = D3D11_BLEND_ONE,
            DestBlendAlpha = D3D11_BLEND_INV_SRC_ALPHA,
            BlendOpAlpha = D3D11_BLEND_OP_ADD,
        };
        ID3D11BlendState* state;
        Device->CreateBlendState(&about, &state);

        return _objects.Add(state);
    }

    // Levels: mip levels: row pitch in bytes and data.
    private ID3D11ShaderResourceView* Texture(
        DXGI_FORMAT format, int width, int height, List<(int Row, ReadOnlyMemory<byte> Data)> levels)
    {
        var pins = levels.Select(l => l.Data.Pin()).ToArray();
        try
        {
            var data = levels.Select((l, i) => new D3D11_SUBRESOURCE_DATA
            {
                pSysMem = pins[i].Pointer,
                SysMemPitch = (uint)l.Row
            }).ToArray();
            var about = Flat(format, width, height, D3D11_BIND_SHADER_RESOURCE) with
            {
                MipLevels = (uint)levels.Count,
                Usage = D3D11_USAGE_IMMUTABLE
            };
            ID3D11Texture2D* texture;

            fixed (D3D11_SUBRESOURCE_DATA* p = data)
            {
                Device->CreateTexture2D(&about, p, &texture);
            }

            // The view keeps a reference to the texture.
            using var mine = new ComObjects();
            mine.Add(texture);
            ID3D11ShaderResourceView* view;
            Device->CreateShaderResourceView((ID3D11Resource*)texture, (D3D11_SHADER_RESOURCE_VIEW_DESC*)null, &view);

            return _objects.Add(view);
        }
        finally
        {
            foreach (var p in pins)
            {
                p.Dispose();
            }
        }
    }

    // Block-compressed textures: 4 x 4 pixels per block, with all mip levels in sequence.
    private static List<(int Row, ReadOnlyMemory<byte> Data)> Blocks(byte[] data, int size, int blockSize)
    {
        var levels = new List<(int, ReadOnlyMemory<byte>)>();
        var offset = 0;

        for (var n = size / 4; n >= 1; n /= 2)
        {
            levels.Add((n * blockSize, data.AsMemory(offset, n * blockSize * n)));
            offset += n * blockSize * n;
        }

        return levels;
    }

    private ID3D11ShaderResourceView* Label()
    {
        var (width, height, pixels) = PadModel.Label();
        var levels = new List<(int Row, ReadOnlyMemory<byte> Data)> { (width, pixels) };

        // Each mip level averages 2 x 2 pixels of the previous one.
        for (int w = width / 2, h = height / 2; w >= 8 && h >= 8; w /= 2, h /= 2)
        {
            var from = pixels;
            var small = new byte[w * h];
            for (var i = 0; i < small.Length; i++)
            {
                var at = i / w * 2 * (w * 2) + i % w * 2;
                small[i] = (byte)((from[at] + from[at + 1] + from[at + w * 2] + from[at + w * 2 + 1] + 2) / 4);
            }

            levels.Add((w, small));
            pixels = small;
        }

        return Texture(DXGI_FORMAT_R8_UNORM, width, height, levels);
    }

    private Targets TargetsFor(int width, int height)
    {
        var found = _targets.Find(t => t.Width == width && t.Height == height);
        if (found != null)
        {
            _targets.Remove(found);
        }
        else if (_targets.Count == 2)
        {
            _targets[1].Dispose();
            _targets.RemoveAt(1);
        }

        found ??= new Targets(Device, width, height);
        _targets.Insert(0, found);

        found.UsedAt = Environment.TickCount64;
        // One set takes tens of megabytes of GPU memory, and a page changes its size several times while opening, so
        // release unused ones after a second.
        if (_targets.Count == 2 && found.UsedAt - _targets[1].UsedAt > 1000)
        {
            _targets[1].Dispose();
            _targets.RemoveAt(1);
        }

        return found;
    }

    /// <summary>
    /// Draws one frame. The returned BGRA texture has premultiplied alpha, belongs to the renderer and is reused by
    /// the next call.
    /// </summary>
    /// <param name="desk">Draw the background.</param>
    internal ID3D11Texture2D* Draw(PadPose pose, int width, int height, bool desk = true)
    {
        ObjectDisposedException.ThrowIf(Device == null, this);
        var targets = TargetsFor(width, height);
        Begin(targets);

        var ratio = width / (float)height;
        if (desk && pose.Behind != PadBehind.Nothing)
        {
            DrawWall(Describe(pose, ratio), pose.Behind == PadBehind.ShadowAndLight);
        }

        foreach (var layer in pose.GetLayers())
        {
            Context->ClearDepthStencilView(targets.DepthView, (uint)D3D11_CLEAR_FLAG.D3D11_CLEAR_DEPTH, 1, 0);
            DrawPieces(layer, Describe(layer, ratio));
        }

        foreach (var burst in Sparks.Get(pose, width, height))
        {
            DrawSparks(burst, Sparks.GetColor(pose.IsOnDark));
        }

        if (Hammer.Get(pose, width, height) is { } hammer)
        {
            DrawHammer(hammer, width, height);
        }

        Shrink(targets, pose.Veil);
        return targets.Final;
    }

    private void Begin(Targets targets)
    {
        var c = Context;
        // Direct3D expects arrays, so take the address of each pointer.
        ID3D11RenderTargetView* target = targets.Target;
        ID3D11Buffer* constants = _constants;

        c->ClearRenderTargetView(target, [0, 0, 0, 0]);
        c->OMSetRenderTargets(1, &target, targets.DepthView);
        var (width, height) = Big(targets.Width, targets.Height);
        Viewport(width, height);
        c->RSSetState(_raster);
        c->OMSetBlendState(_blend, (float*)null, uint.MaxValue);
        c->VSSetConstantBuffers(0, 1, &constants);
        c->PSSetConstantBuffers(0, 1, &constants);
    }

    // The constants shared by the whole frame. The remaining ones are set per part or for the wall.
    private static Constants Describe(PadPose pose, float ratio)
    {
        var (eye, viewProj) = pose.Camera(ratio);
        // The shadow is on a wall behind the controller and follows its outline.
        var (shadowAt, shadow, slots) = pose.Wall(ratio);

        return new Constants
        {
            ViewProj = viewProj,
            Eye = new Vector4(eye, 1),
            Lightbar = new Vector4(PadPose.Linear(pose.Lightbar), 1),
            Touch0 = new Vector4(pose.Touch0, 0),
            Touch1 = new Vector4(pose.Touch1, 0),
            PlayerLeds = new Vector4(pose.Led(0), pose.Led(1), pose.Led(2), pose.Led(3)),
            PlayerLed5 = new Vector4(pose.Led(4)),
            Shell = pose.Shell,
            Center = PadPose.Paint(pose.Skin.Center),
            Keys = PadPose.Paint(pose.Skin.Keys),
            Ink = PadPose.Ink(pose.Skin),
            Second = PadPose.Second(pose.Skin),
            Sticks = PadPose.Sticks(pose.Skin),
            LampFrom = new Vector4(pose.Scene.From, pose.Scene.Room),
            LampColor = new Vector4(pose.Scene.Lamp, 1),
            RightColor = pose.Scene.Right,
            LeftColor = pose.Scene.Left,
            Accent = new Vector4(shadowAt, 0, 0),
            Button = shadow,
            Misc = slots,
        };
    }

    // isLit: include the glow of the lightbar.
    private void DrawWall(Constants k, bool isLit)
    {
        var c = Context;
        Send(k with { Lightbar = k.Lightbar with { W = isLit ? 1 : 0 } });
        c->OMSetDepthStencilState(_depthOff, 0);
        c->IASetInputLayout(null);
        c->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
        c->VSSetShader(_glowVs, null, 0);
        c->PSSetShader(_glowPs, null, 0);
        c->Draw(4, 0);
    }

    private void DrawPieces(PadPose pose, Constants k)
    {
        var c = Context;
        ID3D11ShaderResourceView* label = _label;
        ID3D11SamplerState* sampler = _sampler;
        ID3D11Buffer* vertices = _vertices;
        uint stride = (uint)sizeof(PadVertex), offset = 0;

        c->OMSetDepthStencilState(_depthOn, 0);
        c->IASetInputLayout(_layout);
        c->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        c->IASetVertexBuffers(0, 1, &vertices, &stride, &offset);
        c->IASetIndexBuffer(_indices, DXGI_FORMAT_R32_UINT, 0);
        c->VSSetShader(_vs, null, 0);
        c->PSSetShader(_ps, null, 0);
        c->PSSetSamplers(0, 1, &sampler);
        c->PSSetShaderResources(3, 1, &label);

        var material = -1;
        var accent = PadPose.Linear(pose.Accent);
        var body = pose.Body;

        foreach (var (piece, start, count, vertexStart) in _draws)
        {
            if (!pose.Has(piece)) continue;

            if (piece.Alpha < 1)
            {
                c->OMSetDepthStencilState(_depthRead, 0);
            }

            if (piece.Material != material)
            {
                fixed (nint* views = _materials[material = piece.Material])
                {
                    c->PSSetShaderResources(0, 3, (ID3D11ShaderResourceView**)views);
                }
            }

            var (move, pressed) = pose.Animate(piece);
            k.World = move * body;
            k.Accent = new Vector4(accent, pressed);
            k.Button = new Vector4((piece.Min + piece.Max) / 2, 0) { W = (piece.Max.X - piece.Min.X) / 2 };
            k.Misc = new Vector4((int)piece.Part, pose.Touchpad, pose.MuteLed, piece.Alpha);
            k.Sway = pose.GetSway(piece);
            Send(k);
            c->DrawIndexed((uint)count, (uint)start, vertexStart);
        }
    }

    // Sparks and the hammer are drawn on top of everything else.
    private void DrawSparks(Sparks.Burst burst, Vector4 color)
    {
        Send(new Constants { Accent = burst.About, Misc = burst.Hit, Ink = color });
        DrawOnTop(_sparksVs, _sparksPs, D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST, burst.Points);
    }

    private void DrawHammer(Hammer.Look look, int width, int height)
    {
        Send(new Constants
        {
            Accent = look.Place,
            Misc = look.Swing,
            Ink = look.Before,
            Button = new Vector4(width, height, 0, 0)
        });
        DrawOnTop(_hammerVs, _hammerPs, D3D_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP, 4);
    }

    // The vertex shader calculates the positions.
    private void DrawOnTop(
        ID3D11VertexShader* vs,
        ID3D11PixelShader* ps,
        Windows.Win32.Graphics.Direct3D.D3D_PRIMITIVE_TOPOLOGY topology,
        int points)
    {
        var c = Context;
        c->OMSetDepthStencilState(_depthOff, 0);
        c->IASetInputLayout(null);
        c->IASetPrimitiveTopology(topology);
        c->VSSetShader(vs, null, 0);
        c->PSSetShader(ps, null, 0);
        c->Draw((uint)points, 0);
    }

    // Resolves the multisampled picture and scales it down to the final size. veil: see PadPose.Veil.
    private void Shrink(Targets targets, Vector4 veil)
    {
        var c = Context;
        ID3D11RenderTargetView* target = targets.FinalTarget;
        ID3D11ShaderResourceView* resolved = targets.ResolvedView, nothing = null;
        ID3D11SamplerState* sampler = _shrink;

        Send(new Constants { Accent = veil });
        c->OMSetRenderTargets(0, null, null);
        c->ResolveSubresource((ID3D11Resource*)targets.Resolved, 0, (ID3D11Resource*)targets.Color, 0, ColorFormat);

        c->OMSetRenderTargets(1, &target, null);
        c->OMSetDepthStencilState(_depthOff, 0);
        c->OMSetBlendState(null, (float*)null, uint.MaxValue);
        Viewport(targets.Width, targets.Height);
        c->IASetInputLayout(null);
        c->VSSetShader(_fullVs, null, 0);
        c->PSSetShader(_shrinkPs, null, 0);
        c->PSSetSamplers(0, 1, &sampler);
        c->PSSetShaderResources(0, 1, &resolved);
        // Fullscreen triangle.
        c->Draw(3, 0);
        // Unbind, because it is rendered to again.
        c->PSSetShaderResources(0, 1, &nothing);
        c->OMSetRenderTargets(0, null, null);
    }

    private void Send(Constants k) =>
        Context->UpdateSubresource((ID3D11Resource*)_constants, 0, (D3D11_BOX*)null, &k, 0, 0);

    private void Viewport(int width, int height)
    {
        var all = new D3D11_VIEWPORT { Width = width, Height = height, MaxDepth = 1 };
        Context->RSSetViewports(1, &all);
    }

    /// <summary>Renders the intensity of the light from one slot.</summary>
    /// <param name="wall">
    /// Top left corner and size, in centimetres on the wall behind the controller relative to the slot, up is positive.
    /// </param>
    internal void DrawLight(ID3D11Texture2D* texture, TexturePart part, Vector4 wall) =>
        DrawOn(texture, part, new Constants { Accent = wall }, () => Fill(_lightPs));

    /// <summary>Renders the intensity of <see cref="Waves"/>. The colour is applied later.</summary>
    /// <param name="scale">Pixels per point.</param>
    /// <param name="menu">Right edge of the menu, in pixels.</param>
    internal void DrawWaves(ID3D11Texture2D* texture, TexturePart part, float scale, float menu)
    {
        // WaveSteps in Pad.hlsl.
        const uint steps = 120;
        DrawStrips(texture, part, scale, menu, _wavesVs, _wavesPs, 2 * (steps + 1), Waves.Lines);
    }

    /// <summary>Same for <see cref="Snow"/>.</summary>
    internal void DrawSnow(ID3D11Texture2D* texture, TexturePart part, float scale, float menu)
    {
        var count = (uint)Snow.CountFor(part.Width / scale, part.Height / scale);
        DrawStrips(texture, part, scale, menu, _snowVs, _snowPs, 4, count);
    }

    // Draws triangle strips across the page. The shader calculates their positions.
    private void DrawStrips(
        ID3D11Texture2D* texture,
        TexturePart part,
        float scale,
        float menu,
        ID3D11VertexShader* vs,
        ID3D11PixelShader* ps,
        uint points,
        uint count)
    {
        var k = new Constants
        {
            Accent = new Vector4(part.Width, part.Height, Waves.Time, scale),
            Misc = new Vector4(menu, 0, 0, 0)
        };
        DrawOn(texture, part, k, () =>
        {
            // The texture is shared with other pictures, so it cannot be cleared as a whole.
            Fill(_nothingPs);
            var c = Context;
            c->OMSetBlendState(_blend, (float*)null, uint.MaxValue);
            c->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
            c->VSSetShader(vs, null, 0);
            c->PSSetShader(ps, null, 0);
            c->DrawInstanced(points, count, 0, 0);
        });
    }

    // A single triangle that covers the whole target.
    private void Fill(ID3D11PixelShader* shader)
    {
        Context->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        Context->VSSetShader(_fullVs, null, 0);
        Context->PSSetShader(shader, null, 0);
        Context->Draw(3, 0);
    }

    // Renders directly into a region of a texture.
    private void DrawOn(ID3D11Texture2D* texture, TexturePart part, Constants k, Action draw)
    {
        ObjectDisposedException.ThrowIf(Device == null, this);
        var c = Context;
        using var mine = new ComObjects();
        ID3D11RenderTargetView* target;
        Device->CreateRenderTargetView((ID3D11Resource*)texture, (D3D11_RENDER_TARGET_VIEW_DESC*)null, &target);
        mine.Add(target);

        var constants = _constants;
        Send(k);
        c->VSSetConstantBuffers(0, 1, &constants);
        c->PSSetConstantBuffers(0, 1, &constants);
        c->OMSetRenderTargets(1, &target, null);
        c->OMSetDepthStencilState(_depthOff, 0);
        c->OMSetBlendState(null, (float*)null, uint.MaxValue);
        c->RSSetState(_raster);

        var place = new D3D11_VIEWPORT
        {
            TopLeftX = part.X,
            TopLeftY = part.Y,
            Width = part.Width,
            Height = part.Height,
            MaxDepth = 1,
        };
        c->RSSetViewports(1, &place);
        c->IASetInputLayout(null);
        draw();
        c->OMSetRenderTargets(0, null, null);
    }

    /// <summary>Renders a frame and reads it back as BGRA with premultiplied alpha. Used by the tools.</summary>
    public byte[] Read(PadPose pose, int width, int height, bool desk = true)
    {
        var drawn = Draw(pose, width, height, desk);
        var about = Flat(ColorFormat, width, height, 0) with
        {
            Usage = D3D11_USAGE_STAGING,
            CPUAccessFlags = D3D11_CPU_ACCESS_READ
        };
        ID3D11Texture2D* copy;
        Device->CreateTexture2D(&about, null, &copy);
        using var mine = new ComObjects();

        mine.Add(copy);
        Context->CopyResource((ID3D11Resource*)copy, (ID3D11Resource*)drawn);
        D3D11_MAPPED_SUBRESOURCE map;
        Context->Map((ID3D11Resource*)copy, 0, D3D11_MAP.D3D11_MAP_READ, 0, &map);
        var pixels = new byte[width * height * 4];

        for (var y = 0; y < height; y++)
        {
            new ReadOnlySpan<byte>(
                (byte*)map.pData + y * (long)map.RowPitch, width * 4).CopyTo(pixels.AsSpan(y * width * 4));
        }

        Context->Unmap((ID3D11Resource*)copy, 0);
        return pixels;
    }

    public void Dispose()
    {
        if (Device == null) return;

        Closing?.Invoke();
        Context->ClearState();
        foreach (var t in _targets)
        {
            t.Dispose();
        }

        _targets.Clear();
        _objects.Dispose();
        // Releases the memory immediately.
        Context->Flush();
        Context->Release();
        Device->Release();
        Device = null;
        Context = null;
    }
}
