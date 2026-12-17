// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;

namespace Dualsmith.Controls.Pad3D;

/// <summary>Offscreen OpenGL context. Independent of the one Uno uses for the windows on its own thread.</summary>
internal sealed partial class OffscreenGl : IDisposable
{
    private const string Library = "libEGL.so.1";
    private const int None = 0x3038;

    // The names of the software renderers of Mesa.
    private static readonly string[] Slow = ["llvmpipe", "softpipe", "swrast"];

    private readonly nint _display, _surface, _context;
    private readonly bool _isSlow;

    public Gl Gl { get; }

    /// <summary>
    /// Rejects software rendering, which would put a high load on the CPU. Can be allowed for tests on machines without
    /// a graphics card.
    /// </summary>
    public OffscreenGl() : this(Environment.GetEnvironmentVariable("DUALSMITH_SOFTWARE_GL") == "1") { }

    // takesSlow: accept software rendering.
    private OffscreenGl(bool takesSlow)
    {
        const int x11 = 0x31D5, desktop = 0x30A2;
        _display = eglGetPlatformDisplay(x11, 0, 0);
        if (_display == 0 || !eglInitialize(_display, out _, out _) || !eglBindAPI(desktop))
        {
            throw NoContext();
        }

        const int surfaceType = 0x3033, intoMemory = 0x0001, renderable = 0x3040, withDesktop = 0x0008;
        const int red = 0x3024, green = 0x3023, blue = 0x3022, alpha = 0x3021;
        int[] wanted =
        [
            surfaceType, intoMemory, renderable, withDesktop, red, 8, green, 8, blue, 8, alpha, 8, None
        ];
        if (!eglChooseConfig(_display, wanted, out var config, 1, out var count) || count == 0) throw NoContext();

        // Never drawn to, but some drivers require a surface.
        const int width = 0x3057, height = 0x3056;
        _surface = eglCreatePbufferSurface(_display, config, [width, 1, height, 1, None]);

        const int major = 0x3098, minor = 0x30FB, profile = 0x30FD, core = 1;
        _context = eglCreateContext(_display, config, 0, [major, 3, minor, 3, profile, core, None]);
        if (_surface == 0 || _context == 0) throw NoContext();

        try
        {
            using var _ = MakeCurrent();
            Gl = new Gl(eglGetProcAddress);
            var renderer = Gl.Renderer;
            _isSlow = Slow.Any(renderer.Contains);
            if (_isSlow && !takesSlow)
            {
                throw new NotSupportedException($"Only the processor would draw: {renderer}");
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private static NotSupportedException NoContext() => new($"There is no OpenGL 3.3 (EGL {eglGetError():X4})");

    /// <summary>Only a software renderer is available.</summary>
    public static bool IsSlow()
    {
        try
        {
            using var gl = new OffscreenGl(takesSlow: true);
            return gl._isSlow;
        }
        catch (Exception ex) when (ex is NotSupportedException or DllNotFoundException or EntryPointNotFoundException)
        {
            // Unknown.
            return false;
        }
    }

    /// <summary>Makes the context current until disposed. One thread at a time.</summary>
    public Turn MakeCurrent() =>
        eglMakeCurrent(_display, _surface, _surface, _context) ? new Turn(_display) : throw NoContext();

    public readonly struct Turn(nint display) : IDisposable
    {
        public void Dispose() => eglMakeCurrent(display, 0, 0, 0);
    }

    public void Dispose()
    {
        eglDestroyContext(_display, _context);
        eglDestroySurface(_display, _surface);
        eglTerminate(_display);
    }

    [LibraryImport(Library)]
    private static partial nint eglGetPlatformDisplay(int platform, nint display, nint attributes);

    [LibraryImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool eglInitialize(nint display, out int major, out int minor);

    [LibraryImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool eglBindAPI(int api);

    [LibraryImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool eglChooseConfig(nint display, int[] wanted, out nint config, int max, out int count);

    [LibraryImport(Library)]
    private static partial nint eglCreatePbufferSurface(nint display, nint config, int[] attributes);

    [LibraryImport(Library)]
    private static partial nint eglCreateContext(nint display, nint config, nint shared, int[] attributes);

    [LibraryImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool eglMakeCurrent(nint display, nint draw, nint read, nint context);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint eglGetProcAddress(string name);

    [LibraryImport(Library)]
    private static partial int eglGetError();

    [LibraryImport(Library)]
    private static partial int eglDestroyContext(nint display, nint context);

    [LibraryImport(Library)]
    private static partial int eglDestroySurface(nint display, nint surface);

    [LibraryImport(Library)]
    private static partial int eglTerminate(nint display);
}
