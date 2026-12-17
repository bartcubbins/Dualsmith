// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Dualsmith.Pad3D;

namespace Dualsmith.Controls.Pad3D;

/// <summary>OpenGL bindings used by the renderer.</summary>
internal sealed unsafe class Gl
{
    public const int
        ColorBit = 0x4000,
        DepthBit = 0x100,
        Triangles = 4,
        TriangleStrip = 5,
        Less = 0x201,
        One = 1,
        OneMinusSrcAlpha = 0x303,
        DstAlpha = 0x304,
        DepthTest = 0xB71,
        CullFace = 0xB44,
        Blend = 0xBE2,
        Multisample = 0x809D,
        UnsignedByte = 0x1401,
        Short = 0x1402,
        UnsignedInt = 0x1405,
        Float = 0x1406,
        Red = 0x1903,
        Rgba = 0x1908,
        Rg = 0x8227,
        Rgba8 = 0x8058,
        R8 = 0x8229,
        Rg8 = 0x822B,
        Srgb8Alpha8 = 0x8C43,
        Depth24 = 0x81A6,
        Texture2D = 0xDE1,
        Texture0 = 0x84C0,
        MagFilter = 0x2800,
        MinFilter = 0x2801,
        WrapS = 0x2802,
        WrapT = 0x2803,
        MaxLevel = 0x813D,
        Linear = 0x2601,
        LinearMipmapLinear = 0x2703,
        Repeat = 0x2901,
        ClampToEdge = 0x812F,
        UnpackAlignment = 0xCF5,
        ArrayBuffer = 0x8892,
        ElementArrayBuffer = 0x8893,
        StaticDraw = 0x88E4,
        VertexShader = 0x8B31,
        FragmentShader = 0x8B30,
        CompileStatus = 0x8B81,
        LinkStatus = 0x8B82,
        Framebuffer = 0x8D40,
        ReadFramebuffer = 0x8CA8,
        DrawFramebuffer = 0x8CA9,
        Renderbuffer = 0x8D41,
        ColorAttachment0 = 0x8CE0,
        DepthAttachment = 0x8D00,
        FramebufferComplete = 0x8CD5,
        MaxSamples = 0x8D57;

    // One line per function, with its argument types.
    private readonly delegate* unmanaged<int, void>
        _enable,
        _disable,
        _clear,
        _depthMask,
        _depthFunc,
        _useProgram,
        _activeTexture,
        _bindVertexArray,
        _enableVertexAttrib,
        _compileShader,
        _linkProgram,
        _deleteProgram,
        _deleteShader,
        _generateMipmap;

    private readonly delegate* unmanaged<int, int, void>
        _blendFunc,
        _bindTexture,
        _bindBuffer,
        _bindFramebuffer,
        _bindRenderbuffer,
        _pixelStore,
        _uniform1i,
        _attachShader;

    private readonly delegate* unmanaged<int, int*, void>
        _genTextures,
        _genBuffers,
        _genVertexArrays,
        _genFramebuffers,
        _genRenderbuffers,
        _deleteTextures,
        _deleteBuffers,
        _deleteVertexArrays,
        _deleteFramebuffers,
        _deleteRenderbuffers,
        _getInteger;

    private readonly delegate* unmanaged<float, float, float, float, void> _clearColor;
    private readonly delegate* unmanaged<int, int, int, int, void> _viewport, _framebufferRenderbuffer;
    private readonly delegate* unmanaged<int, int, int, void> _texParameter, _drawArrays;
    private readonly delegate* unmanaged<int, nint, void*, int, void> _bufferData;
    private readonly delegate* unmanaged<int, int, int, byte, int, nint, void> _vertexAttribPointer;
    private readonly delegate* unmanaged<int, int, int, int, int, int, int, int, void*, void> _texImage;
    private readonly delegate* unmanaged<int, int> _createShader, _checkFramebuffer;
    private readonly delegate* unmanaged<int> _createProgram, _getError;
    private readonly delegate* unmanaged<int, int, byte**, int*, void> _shaderSource;
    private readonly delegate* unmanaged<int, int, int*, void> _getShader, _getProgram;
    private readonly delegate* unmanaged<int, int, int*, byte*, void> _shaderLog, _programLog;
    private readonly delegate* unmanaged<int, byte*, int> _uniformLocation;
    private readonly delegate* unmanaged<int, byte*> _getString;
    private readonly delegate* unmanaged<int, float, float, float, float, void> _uniform4;
    private readonly delegate* unmanaged<int, int, byte, float*, void> _uniformMatrix;
    private readonly delegate* unmanaged<int, int, int, nint, void> _drawElements;
    private readonly delegate* unmanaged<int, int, int, int, int, void> _storageMultisample;
    private readonly delegate* unmanaged<int, int, int, int, int, int, int, int, int, int, void> _blit;
    private readonly delegate* unmanaged<int, int, int, int, int, int, void*, void> _readPixels;

    /// <param name="find">Returns the address of a function, 0 if not available.</param>
    public Gl(Func<string, nint> find)
    {
        _enable = (delegate* unmanaged<int, void>)Find("glEnable");
        _disable = (delegate* unmanaged<int, void>)Find("glDisable");
        _clear = (delegate* unmanaged<int, void>)Find("glClear");
        _depthMask = (delegate* unmanaged<int, void>)Find("glDepthMask");
        _depthFunc = (delegate* unmanaged<int, void>)Find("glDepthFunc");
        _useProgram = (delegate* unmanaged<int, void>)Find("glUseProgram");
        _activeTexture = (delegate* unmanaged<int, void>)Find("glActiveTexture");
        _bindVertexArray = (delegate* unmanaged<int, void>)Find("glBindVertexArray");
        _enableVertexAttrib = (delegate* unmanaged<int, void>)Find("glEnableVertexAttribArray");
        _compileShader = (delegate* unmanaged<int, void>)Find("glCompileShader");
        _linkProgram = (delegate* unmanaged<int, void>)Find("glLinkProgram");
        _deleteProgram = (delegate* unmanaged<int, void>)Find("glDeleteProgram");
        _deleteShader = (delegate* unmanaged<int, void>)Find("glDeleteShader");
        _generateMipmap = (delegate* unmanaged<int, void>)Find("glGenerateMipmap");

        _blendFunc = (delegate* unmanaged<int, int, void>)Find("glBlendFunc");
        _bindTexture = (delegate* unmanaged<int, int, void>)Find("glBindTexture");
        _bindBuffer = (delegate* unmanaged<int, int, void>)Find("glBindBuffer");
        _bindFramebuffer = (delegate* unmanaged<int, int, void>)Find("glBindFramebuffer");
        _bindRenderbuffer = (delegate* unmanaged<int, int, void>)Find("glBindRenderbuffer");
        _pixelStore = (delegate* unmanaged<int, int, void>)Find("glPixelStorei");
        _uniform1i = (delegate* unmanaged<int, int, void>)Find("glUniform1i");
        _attachShader = (delegate* unmanaged<int, int, void>)Find("glAttachShader");

        _genTextures = (delegate* unmanaged<int, int*, void>)Find("glGenTextures");
        _genBuffers = (delegate* unmanaged<int, int*, void>)Find("glGenBuffers");
        _genVertexArrays = (delegate* unmanaged<int, int*, void>)Find("glGenVertexArrays");
        _genFramebuffers = (delegate* unmanaged<int, int*, void>)Find("glGenFramebuffers");
        _genRenderbuffers = (delegate* unmanaged<int, int*, void>)Find("glGenRenderbuffers");
        _deleteTextures = (delegate* unmanaged<int, int*, void>)Find("glDeleteTextures");
        _deleteBuffers = (delegate* unmanaged<int, int*, void>)Find("glDeleteBuffers");
        _deleteVertexArrays = (delegate* unmanaged<int, int*, void>)Find("glDeleteVertexArrays");
        _deleteFramebuffers = (delegate* unmanaged<int, int*, void>)Find("glDeleteFramebuffers");
        _deleteRenderbuffers = (delegate* unmanaged<int, int*, void>)Find("glDeleteRenderbuffers");
        _getInteger = (delegate* unmanaged<int, int*, void>)Find("glGetIntegerv");

        _clearColor = (delegate* unmanaged<float, float, float, float, void>)Find("glClearColor");
        _viewport = (delegate* unmanaged<int, int, int, int, void>)Find("glViewport");
        _framebufferRenderbuffer =
            (delegate* unmanaged<int, int, int, int, void>)Find("glFramebufferRenderbuffer");
        _texParameter = (delegate* unmanaged<int, int, int, void>)Find("glTexParameteri");
        _drawArrays = (delegate* unmanaged<int, int, int, void>)Find("glDrawArrays");
        _bufferData = (delegate* unmanaged<int, nint, void*, int, void>)Find("glBufferData");
        _vertexAttribPointer =
            (delegate* unmanaged<int, int, int, byte, int, nint, void>)Find("glVertexAttribPointer");
        _texImage =
            (delegate* unmanaged<int, int, int, int, int, int, int, int, void*, void>)Find("glTexImage2D");
        _createShader = (delegate* unmanaged<int, int>)Find("glCreateShader");
        _checkFramebuffer = (delegate* unmanaged<int, int>)Find("glCheckFramebufferStatus");
        _createProgram = (delegate* unmanaged<int>)Find("glCreateProgram");
        _getError = (delegate* unmanaged<int>)Find("glGetError");
        _shaderSource = (delegate* unmanaged<int, int, byte**, int*, void>)Find("glShaderSource");
        _getShader = (delegate* unmanaged<int, int, int*, void>)Find("glGetShaderiv");
        _getProgram = (delegate* unmanaged<int, int, int*, void>)Find("glGetProgramiv");
        _shaderLog = (delegate* unmanaged<int, int, int*, byte*, void>)Find("glGetShaderInfoLog");
        _programLog = (delegate* unmanaged<int, int, int*, byte*, void>)Find("glGetProgramInfoLog");
        _uniformLocation = (delegate* unmanaged<int, byte*, int>)Find("glGetUniformLocation");
        _getString = (delegate* unmanaged<int, byte*>)Find("glGetString");
        _uniform4 = (delegate* unmanaged<int, float, float, float, float, void>)Find("glUniform4f");
        _uniformMatrix = (delegate* unmanaged<int, int, byte, float*, void>)Find("glUniformMatrix4fv");
        _drawElements = (delegate* unmanaged<int, int, int, nint, void>)Find("glDrawElements");
        _storageMultisample =
            (delegate* unmanaged<int, int, int, int, int, void>)Find("glRenderbufferStorageMultisample");
        _blit = (delegate* unmanaged<int, int, int, int, int, int, int, int, int, int, void>)Find("glBlitFramebuffer");
        _readPixels = (delegate* unmanaged<int, int, int, int, int, int, void*, void>)Find("glReadPixels");

        nint Find(string name) => find(name) is not 0 and var place ? place : throw new InvalidOperationException(name);
    }

    public void Enable(int what) => _enable(what);
    public void Disable(int what) => _disable(what);

    public void Clear(int what) => _clear(what);
    public void ClearColor(Vector4 c) => _clearColor(c.X, c.Y, c.Z, c.W);
    public void DepthMask(bool on) => _depthMask(on ? 1 : 0);
    public void DepthFunc(int function) => _depthFunc(function);
    public void BlendFunc(int source, int target) => _blendFunc(source, target);
    public void Viewport(int width, int height) => _viewport(0, 0, width, height);
    public void Use(int program) => _useProgram(program);
    public void BindVertexArray(int array) => _bindVertexArray(array);
    public void DrawArrays(int mode, int count) => _drawArrays(mode, 0, count);

    /// <param name="first">Offset of the first index.</param>
    public void DrawElements(int first, int count) => _drawElements(Triangles, count, UnsignedInt, first * 4);

    public int Error() => _getError();

    public int Integer(int name)
    {
        int value;
        _getInteger(name, &value);
        return value;
    }

    /// <summary>Name of the graphics card or the software renderer.</summary>
    public string Renderer => Marshal.PtrToStringUTF8((nint)_getString(0x1F01)) ?? "";

    public int NewVertexArray()
    {
        int name;
        _genVertexArrays(1, &name);
        return name;
    }

    public void DeleteVertexArray(int name) => _deleteVertexArrays(1, &name);

    /// <summary>Creates a buffer and leaves it bound.</summary>
    public int NewBuffer(int target, ReadOnlySpan<byte> data)
    {
        int name;
        _genBuffers(1, &name);
        _bindBuffer(target, name);

        fixed (byte* first = data)
        {
            _bufferData(target, data.Length, first, StaticDraw);
        }

        return name;
    }

    public void DeleteBuffer(int name) => _deleteBuffers(1, &name);

    public void Attribute(int place, int size, int type, bool isPart, int stride, int offset)
    {
        _vertexAttribPointer(place, size, type, isPart ? (byte)1 : (byte)0, stride, offset);
        _enableVertexAttrib(place);
    }

    public int NewTexture(int wrap)
    {
        int name;
        _genTextures(1, &name);
        _bindTexture(Texture2D, name);
        _texParameter(Texture2D, MinFilter, LinearMipmapLinear);
        _texParameter(Texture2D, MagFilter, Linear);
        _texParameter(Texture2D, WrapS, wrap);
        _texParameter(Texture2D, WrapT, wrap);

        return name;
    }

    public void TightRows() => _pixelStore(UnpackAlignment, 1);

    public void Picture(int level, int format, int width, int height, int layout, ReadOnlySpan<byte> pixels)
    {
        fixed (byte* first = pixels)
        {
            _texImage(Texture2D, level, format, width, height, 0, layout, UnsignedByte, first);
        }
    }

    public void LastLevel(int level) => _texParameter(Texture2D, MaxLevel, level);
    public void GenerateMipmaps() => _generateMipmap(Texture2D);
    public void DeleteTexture(int name) => _deleteTextures(1, &name);

    public void BindTexture(int slot, int name)
    {
        _activeTexture(Texture0 + slot);
        _bindTexture(Texture2D, name);
    }

    /// <summary>Uses the same shaders as the phone.</summary>
    public int NewProgram(string name)
    {
        var program = _createProgram();
        var vertex = Compile(VertexShader, name + ".vert");
        var fragment = Compile(FragmentShader, name + ".frag");
        _attachShader(program, vertex);
        _attachShader(program, fragment);
        _linkProgram(program);
        // Kept until the program is deleted.
        _deleteShader(vertex);
        _deleteShader(fragment);

        int linked;
        _getProgram(program, LinkStatus, &linked);
        return linked != 0 ? program : throw new InvalidOperationException($"{name}: {Log(_programLog, program)}");
    }

    public void DeleteProgram(int program) => _deleteProgram(program);

    private int Compile(int type, string file)
    {
        using var stream = typeof(PadModel).Assembly.GetManifestResourceStream(file)!;
        var text = new StreamReader(stream).ReadToEnd().Replace("#version 300 es", "#version 330 core");

        var shader = _createShader(type);
        var bytes = Encoding.UTF8.GetBytes(text);
        fixed (byte* first = bytes)
        {
            var source = first;
            var length = bytes.Length;
            _shaderSource(shader, 1, &source, &length);
        }

        _compileShader(shader);
        int ok;
        _getShader(shader, CompileStatus, &ok);

        return ok != 0 ? shader : throw new InvalidOperationException($"{file}: {Log(_shaderLog, shader)}");
    }

    private static string Log(delegate* unmanaged<int, int, int*, byte*, void> read, int name)
    {
        const int max = 2000;
        var text = stackalloc byte[max];
        int length;
        read(name, max, &length, text);

        return Encoding.UTF8.GetString(text, length);
    }

    public int Place(int program, string name)
    {
        fixed (byte* first = Encoding.UTF8.GetBytes(name + "\0"))
        {
            return _uniformLocation(program, first);
        }
    }

    public void Set(int place, int value) => _uniform1i(place, value);
    public void Set(int place, Vector4 v) => _uniform4(place, v.X, v.Y, v.Z, v.W);

    /// <summary>
    /// .NET matrices are row-major with row vectors, which matches the column-major layout of OpenGL without
    /// transposing.
    /// </summary>
    public void Set(int place, Matrix4x4 m) => _uniformMatrix(place, 1, 0, (float*)&m);

    /// <summary>Creates a multisampled framebuffer, or a readable one with a single sample.</summary>
    public (int Frame, int Color, int Depth) NewFrame(int samples, int width, int height)
    {
        int frame, color, depth;
        _genFramebuffers(1, &frame);
        _genRenderbuffers(1, &color);
        _genRenderbuffers(1, &depth);
        _bindFramebuffer(Framebuffer, frame);
        Attach(color, ColorAttachment0, Rgba8);
        Attach(depth, DepthAttachment, Depth24);

        var state = _checkFramebuffer(Framebuffer);
        return state == FramebufferComplete
            ? (frame, color, depth)
            : throw new InvalidOperationException($"OpenGL {state:X4}");

        void Attach(int buffer, int place, int format)
        {
            _bindRenderbuffer(Renderbuffer, buffer);
            _storageMultisample(Renderbuffer, samples, format, width, height);
            _framebufferRenderbuffer(Framebuffer, place, Renderbuffer, buffer);
        }
    }

    public void DeleteFrame((int Frame, int Color, int Depth) f)
    {
        _deleteFramebuffers(1, &f.Frame);
        _deleteRenderbuffers(1, &f.Color);
        _deleteRenderbuffers(1, &f.Depth);
    }

    public void BindFrame(int frame) => _bindFramebuffer(Framebuffer, frame);

    /// <summary>Resolves the multisampled framebuffer.</summary>
    public void Resolve(int from, int to, int width, int height)
    {
        const int nearest = 0x2600;
        _bindFramebuffer(ReadFramebuffer, from);
        _bindFramebuffer(DrawFramebuffer, to);
        _blit(0, 0, width, height, 0, 0, width, height, ColorBit, nearest);
        _bindFramebuffer(Framebuffer, to);
    }

    /// <summary>Reads RGBA pixels, bottom row first.</summary>
    public void Read(int width, int height, Span<byte> pixels)
    {
        fixed (byte* first = pixels)
        {
            _readPixels(0, 0, width, height, Rgba, UnsignedByte, first);
        }
    }
}
