// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using System.Runtime.InteropServices;
using Android.Content;
using Android.Opengl;
using Android.Views;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;
using Google.Android.Material.Color;
using Java.Nio;
using Javax.Microedition.Khronos.Egl;
using Javax.Microedition.Khronos.Opengles;
using ByteOrder = Java.Nio.ByteOrder;
using EGLConfig = Javax.Microedition.Khronos.Egl.EGLConfig;
using EGLDisplay = Javax.Microedition.Khronos.Egl.EGLDisplay;

namespace Dualsmith.Droid.Pad3D;

/// <summary>
/// Live 3D view of the controller. Drag to rotate, double tap to reset. Tapping one of the small controllers behind it
/// selects it.
/// </summary>
internal sealed class PadView : GLSurfaceView
{
    private readonly Renderer _renderer;
    private readonly GestureDetector _taps;
    private float _x, _y;

    /// <summary>Source of the controllers, null without a connection.</summary>
    public RemoteClient? Client { set => _renderer.Client = value; }

    /// <summary>Also shows the other controllers.</summary>
    public bool ShowsAll { set => _renderer.ShowsAll = value; }

    /// <inheritdoc cref="PadStage.IsBusy"/>
    public bool IsBusy { set => _renderer.IsBusy = value; }

    /// <summary>
    /// Shows the exact orientation of the controller, for testing it. Otherwise the model slowly returns to its usual
    /// position, so the way the controller is held and drift do not matter.
    /// </summary>
    public bool IsExact { set => _renderer.IsExact = value; }

    /// <summary>Reduces movement on the paint page, so that colours are easier to compare.</summary>
    public bool IsPainted { set => _renderer.IsPainted = value; }

    /// <summary>An easter egg started, or null when it ended.</summary>
    public event Action<string>? MottoChanged;

    /// <summary>The user tapped a controller, the argument is its id.</summary>
    public event Action<string>? Chosen;

    /// <summary>Called once on the UI thread: null after the first frame, otherwise an error message.</summary>
    public event Action<string?>? Ready;

    /// <param name="background">Colour behind the model, which avoids a transparent view.</param>
    /// <param name="accent">Highlight colour for pressed buttons.</param>
    public PadView(Context context, Android.Graphics.Color background, Android.Graphics.Color accent) : base(context)
    {
        SetEGLContextClientVersion(3);
        SetEGLConfigChooser(new SmoothEdges());
        PreserveEGLContextOnPause = true;
        _renderer = new Renderer(
            new Vector3(background.R, background.G, background.B) / 255,
            new Vector3(accent.R, accent.G, accent.B) / 255,
            !MaterialColors.IsColorLight(background),
            Resources!.DisplayMetrics!.Density,
            error => Post(() => Ready?.Invoke(error)),
            text => MottoChanged?.Invoke(text));
        SetRenderer(_renderer);
        // Saves battery, since the model is still most of the time.
        RenderMode = Rendermode.WhenDirty;
        _taps = new GestureDetector(context, new Taps(ResetView, e =>
        {
            if (_renderer.PadAt(ToDp(e.GetX(), e.GetY())) is { } id)
            {
                Chosen?.Invoke(id);
            }
        }));
    }

    private Vector2 ToDp(float x, float y) => new Vector2(x, y) / Resources!.DisplayMetrics!.Density;

    /// <summary>Plays the entrance animation with the next frame.</summary>
    public void RestartEntrance() => _renderer.RestartEntrance();

    public void ResetView() => _renderer.ResetView();

    /// <summary>Uses the current orientation as the centre, for example after switching controllers.</summary>
    public void Recenter() => _renderer.Recenter(default);

    /// <summary>Called for every frame on the UI thread.</summary>
    /// <param name="live">State to show, null = unchanged.</param>
    /// <param name="now">Current time in seconds.</param>
    public void Follow(LiveState? live, double now)
    {
        if (Width > 0 && Height > 0 && _renderer.Follow(live, now, ToDp(Width, Height)))
        {
            RequestRender();
        }
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e == null) return false;

        _taps.OnTouchEvent(e);
        _renderer.SetHeld(e.ActionMasked is not (MotionEventActions.Up or MotionEventActions.Cancel));

        if (e.ActionMasked == MotionEventActions.Move)
        {
            // Dragging across the whole width is about half a turn.
            var k = 3f / Math.Max(Width, 1);
            _renderer.Drag((e.GetX() - _x) * k, (e.GetY() - _y) * k);
            _renderer.Shake((e.GetX() - _x) / Resources!.DisplayMetrics!.Density);
        }

        (_x, _y) = (e.GetX(), e.GetY());
        return true;
    }

    private sealed class Taps(Action twice, Action<MotionEvent> once) : GestureDetector.SimpleOnGestureListener
    {
        public override bool OnDown(MotionEvent e) => true;

        public override bool OnSingleTapUp(MotionEvent e)
        {
            once(e);
            return true;
        }

        public override bool OnDoubleTap(MotionEvent e)
        {
            twice();
            return true;
        }
    }

    // Picks 4x MSAA if available.
    private sealed class SmoothEdges : Java.Lang.Object, IEGLConfigChooser
    {
        public EGLConfig? ChooseConfig(IEGL10? egl, EGLDisplay? display)
        {
            const int
                red = 0x3024,
                green = 0x3023,
                blue = 0x3022,
                depth = 0x3025,
                type = 0x3040,
                es3 = 0x40,
                buffers = 0x3032,
                samples = 0x3031,
                end = 0x3038;
            foreach (var count in new[] { 4, 2, 0 })
            {
                int[] wanted =
                [
                    red, 8, green, 8, blue, 8, depth, 24, type, es3, buffers, count > 0 ? 1 : 0, samples,
                    count, end
                ];
                var configs = new EGLConfig[1];

                var found = new int[1];
                if (egl!.EglChooseConfig(display, wanted, configs, 1, found) && found[0] > 0)
                {
                    return configs[0];
                }
            }

            throw new InvalidOperationException("EGL");
        }
    }

    // Runs on the GL thread. The stage is shared with the UI thread and must be locked.
    private sealed class Renderer : Java.Lang.Object, IRenderer
    {
        // Size of PadVertex.
        private const int Stride = 36;
        // Segments per line, must match Waves.vert.
        private const int WaveSteps = 120;
        // Sufficient for phones and a quarter of the memory.
        private const int MaxTexture = 1024;

        private readonly Vector3 _background;
        private readonly float _density;
        private readonly Action<string?> _ready;
        private readonly PadStage _stage;
        private readonly List<(PadPiece Piece, int Start, int Count)> _draws = [];
        private readonly List<int[]> _materials = [];
        private readonly float[] _matrix = new float[16];
        private int _program, _glow, _veil, _sparks, _waves, _snow, _vertices, _indices, _label, _array, _empty;
        // Compiled when first needed, as that takes a moment.
        private int? _hammer;
        private Vector2 _pixels = Vector2.One;
        private float _aspect = 1;
        private bool _failed;
        private volatile bool _told;

        /// <param name="density">Pixels per dp.</param>
        public Renderer(
            Vector3 background, Vector3 accent, bool isDark, float density, Action<string?> ready,
            Action<string> mottoChanged)
        {
            (_background, _density, _ready) = (background, density, ready);
            _stage = new PadStage(accent, isDark);
            _stage.Secrets.TextChanged += () => mottoChanged(_stage.Secrets.Text);
        }

        public RemoteClient? Client { get; set; }
        public bool ShowsAll { get; set; }
        public bool IsBusy { get; set; }
        public bool IsPainted { get; set; }

        // The orientation of the controller when the view was reset.
        private Quaternion _rest = Quaternion.Identity;
        private Quaternion? _held;
        private GentleTilt _tilt = new(full: true);
        private double _tiltedAt;

        public bool IsExact
        {
            get;
            set
            {
                if (value && !field)
                {
                    Recenter(_held ?? default);
                }

                field = value;
            }
        }

        public void Drag(float x, float y) => _stage.Orbit.Drag(x, y);

        public void Shake(float by) => _stage.Shake(by);

        public void SetHeld(bool on) => _stage.Orbit.IsHeld = on;

        public void RestartEntrance() => _stage.RestartEntrance();

        /// <summary>Small controller at this position, or null.</summary>
        public string? PadAt(Vector2 place) => _stage.FindSmallPad(place);

        public void Recenter(Quaternion rest)
        {
            _rest = rest == default ? Quaternion.Identity : rest;
            _tilt = new(full: true);
        }

        public void ResetView()
        {
            if (_held is { } held)
            {
                Recenter(held);
            }

            _stage.Orbit.Reset();
        }

        public void OnSurfaceCreated(IGL10? gl, EGLConfig? config)
        {
            try
            {
                Build();
                _failed = false;
            }
            catch (Exception ex)
            {
                // The rest of the app works without the 3D view.
                _failed = true;
                _ready(ex.Message);
            }
        }

        public void OnSurfaceChanged(IGL10? gl, int width, int height)
        {
            GLES30.GlViewport(0, 0, width, height);
            _aspect = width / (float)Math.Max(height, 1);
            _pixels = new Vector2(width, height);
        }

        private void Build()
        {
            _program = Program("Pad");
            _glow = Program("Glow");
            _veil = Program("Veil");
            _sparks = Program("Sparks");
            _waves = Program("Waves");
            _snow = Program("Snow");
            _hammer = null;
            // Locations of the previous programs.
            _places.Clear();

            var model = new PadModel();
            BuildShape(model);
            BuildTextures(model);

            var error = GLES30.GlGetError();
            if (error != GLES30.GlNoError)
            {
                throw new InvalidOperationException($"OpenGL {error:X4}");
            }
        }

        private void BuildShape(PadModel model)
        {
            _draws.Clear();
            var vertices = new List<PadVertex>();
            var indices = new List<uint>();

            // Transparent plastic is drawn last.
            foreach (var piece in model.Pieces.Append(PadHat.Create()).OrderBy(p => p.Alpha < 1))
            {
                _draws.Add((piece with { Vertices = [], Indices = [] }, indices.Count, piece.Indices.Length));
                var first = (uint)vertices.Count;
                vertices.AddRange(piece.Vertices);

                foreach (var i in piece.Indices)
                {
                    indices.Add(first + i);
                }
            }

            var names = new int[2];
            GLES30.GlGenVertexArrays(2, names, 0);
            _array = names[0];
            _empty = names[1];
            GLES30.GlGenBuffers(2, names, 0);
            _vertices = names[0];
            _indices = names[1];
            GLES30.GlBindVertexArray(_array);
            Upload(GLES30.GlArrayBuffer, _vertices, MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(vertices)));
            Upload(GLES30.GlElementArrayBuffer, _indices, MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(indices)));
            GLES30.GlVertexAttribPointer(0, 3, GLES30.GlFloat, false, Stride, 0);
            GLES30.GlVertexAttribPointer(1, 4, GLES30.GlShort, true, Stride, 12);
            GLES30.GlVertexAttribPointer(2, 4, GLES30.GlShort, true, Stride, 20);
            GLES30.GlVertexAttribPointer(3, 2, GLES30.GlFloat, false, Stride, 28);

            for (var i = 0; i < 4; i++)
            {
                GLES30.GlEnableVertexAttribArray(i);
            }

            GLES30.GlBindVertexArray(0);
        }

        private void BuildTextures(PadModel model)
        {
            _materials.Clear();
            GLES30.GlPixelStorei(GLES30.GlUnpackAlignment, 1);
            foreach (var m in model.Materials)
            {
                _materials.Add(
                [
                    Texture(m.Color, model.TextureSize, 8, GLES30.GlSrgb8Alpha8, GLES30.GlRgba, Blocks.Color),
                    Texture(
                        m.Normal, model.TextureSize, 16, GLES30.GlRg8, GLES30.GlRg, (d, n) => Blocks.Channels(d, n, 2)),
                    Texture(
                        m.Roughness,
                        model.TextureSize,
                        8,
                        GLES30.GlR8,
                        GLES30.GlRed,
                        (d, n) => Blocks.Channels(d, n, 1)),
                ]);
            }

            var (width, height, label) = PadModel.Label();
            _label = NewTexture(GLES30.GlClampToEdge);
            GLES30.GlTexImage2D(
                GLES30.GlTexture2d,
                0,
                GLES30.GlR8,
                width,
                height,
                0,
                GLES30.GlRed,
                GLES30.GlUnsignedByte,
                Native(label));
            GLES30.GlGenerateMipmap(GLES30.GlTexture2d);

            GLES30.GlUseProgram(_program);
            var slot = 0;

            foreach (var map in new[] { "ColorMap", "NormalMap", "RoughMap", "LabelMap" })
            {
                GLES30.GlUniform1i(GLES30.GlGetUniformLocation(_program, map), slot++);
            }
        }

        private static Java.Nio.Buffer Native(ReadOnlySpan<byte> data)
        {
            var b = ByteBuffer.AllocateDirect(data.Length)!;
            b.Order(ByteOrder.NativeOrder()!);
            b.Put(data.ToArray());

            return b.Position(0)!;
        }

        private static void Upload(int target, int buffer, ReadOnlySpan<byte> data)
        {
            GLES30.GlBindBuffer(target, buffer);
            GLES30.GlBufferData(target, data.Length, Native(data), GLES30.GlStaticDraw);
        }

        private static int NewTexture(int wrap)
        {
            var name = new int[1];
            GLES30.GlGenTextures(1, name, 0);
            GLES30.GlBindTexture(GLES30.GlTexture2d, name[0]);
            GLES30.GlTexParameteri(GLES30.GlTexture2d, GLES30.GlTextureMinFilter, GLES30.GlLinearMipmapLinear);
            GLES30.GlTexParameteri(GLES30.GlTexture2d, GLES30.GlTextureMagFilter, GLES30.GlLinear);
            GLES30.GlTexParameteri(GLES30.GlTexture2d, GLES30.GlTextureWrapS, wrap);
            GLES30.GlTexParameteri(GLES30.GlTexture2d, GLES30.GlTextureWrapT, wrap);

            if (GLES30.GlGetString(GLES30.GlExtensions)?.Contains("texture_filter_anisotropic") == true)
            {
                GLES30.GlTexParameterf(GLES30.GlTexture2d, 0x84FE, 4);
            }

            return name[0];
        }

        private delegate byte[] Unpack(ReadOnlySpan<byte> data, int size);

        private static int Texture(byte[] data, int size, int blockSize, int format, int layout, Unpack unpack)
        {
            var texture = NewTexture(GLES30.GlRepeat);
            var offset = 0;
            var level = 0;

            for (var n = size; n >= 4; n /= 2)
            {
                var length = n / 4 * (n / 4) * blockSize;
                if (n <= MaxTexture)
                {
                    GLES30.GlTexImage2D(
                        GLES30.GlTexture2d,
                        level++,
                        format,
                        n,
                        n,
                        0,
                        layout,
                        GLES30.GlUnsignedByte,
                        Native(unpack(data.AsSpan(offset, length), n)));
                }

                offset += length;
            }

            GLES30.GlTexParameteri(GLES30.GlTexture2d, GLES30.GlTextureMaxLevel, level - 1);
            return texture;
        }

        private static int Program(string name)
        {
            static int Compile(int type, string file)
            {
                using var stream = typeof(PadModel).Assembly.GetManifestResourceStream(file)!;
                var shader = GLES30.GlCreateShader(type);
                GLES30.GlShaderSource(shader, new StreamReader(stream).ReadToEnd());
                GLES30.GlCompileShader(shader);
                var ok = new int[1];

                GLES30.GlGetShaderiv(shader, GLES30.GlCompileStatus, ok, 0);
                return ok[0] != 0
                    ? shader
                    : throw new InvalidOperationException($"{file}: {GLES30.GlGetShaderInfoLog(shader)}");
            }

            var program = GLES30.GlCreateProgram();
            GLES30.GlAttachShader(program, Compile(GLES30.GlVertexShader, name + ".vert"));
            GLES30.GlAttachShader(program, Compile(GLES30.GlFragmentShader, name + ".frag"));
            GLES30.GlLinkProgram(program);
            var linked = new int[1];

            GLES30.GlGetProgramiv(program, GLES30.GlLinkStatus, linked, 0);
            return linked[0] != 0
                ? program
                : throw new InvalidOperationException($"{name}: {GLES30.GlGetProgramInfoLog(program)}");
        }

        private readonly Dictionary<(int, string), int> _places = [];

        private int Place(int program, string name)
        {
            if (!_places.TryGetValue((program, name), out var place))
            {
                _places[(program, name)] = place = GLES30.GlGetUniformLocation(program, name);
            }

            return place;
        }

        private void Set(int program, string name, Vector4 v) =>
            GLES30.GlUniform4f(Place(program, name), v.X, v.Y, v.Z, v.W);

        private void Set(int program, string name, Matrix4x4 m)
        {
            // .NET matrices are row-major with row vectors, which matches the column-major layout of OpenGL.
            MemoryMarshal.Cast<Matrix4x4, float>(new ReadOnlySpan<Matrix4x4>(in m)).CopyTo(_matrix);
            GLES30.GlUniformMatrix4fv(Place(program, name), 1, false, _matrix, 0);
        }

        public void OnDrawFrame(IGL10? gl)
        {
            GLES30.GlClearColor(_background.X, _background.Y, _background.Z, 1);
            GLES30.GlDepthMask(true);
            GLES30.GlClear(GLES30.GlColorBufferBit | GLES30.GlDepthBufferBit);
            if (_failed) return;

            lock (_stage)
            {
                Draw();
            }

            if (_told) return;

            _told = true;
            _ready(null);
        }

        private void Draw()
        {
            GLES30.GlDisable(GLES30.GlCullFaceMode);
            GLES30.GlEnable(GLES30.GlBlend);
            GLES30.GlBlendFunc(GLES30.GlOne, GLES30.GlOneMinusSrcAlpha);

            // Draw the glow first, so that it never covers another controller.
            GLES30.GlDisable(GLES30.GlDepthTest);
            foreach (var layer in _stage.Shown.Where(l => l.Light > 0))
            {
                DrawWall(layer);
            }

            DrawWaves();
            DrawSnow();

            GLES30.GlEnable(GLES30.GlDepthTest);
            foreach (var layer in _stage.Shown)
            {
                // Clear the depth for each controller, so that they are simply layered.
                foreach (var pose in layer.Pose.GetLayers())
                {
                    GLES30.GlDepthMask(true);
                    GLES30.GlClear(GLES30.GlDepthBufferBit);
                    DrawPad(layer, pose);
                }

                if (layer.Place.Opacity < 1)
                {
                    Veil(1 - layer.Place.Opacity);
                }
            }

            if (_stage.Front is not { } front) return;

            GLES30.GlDisable(GLES30.GlDepthTest);
            var (width, height) = ((int)_pixels.X, (int)_pixels.Y);
            foreach (var burst in Sparks.Get(front, width, height))
            {
                DrawSparks(burst);
            }

            if (Hammer.Get(front, width, height) is { } hammer)
            {
                DrawHammer(hammer);
            }
        }

        private Vector4 Page => new(_pixels, Waves.Time, _density);

        private void DrawWaves()
        {
            if (_stage.WavesStrength <= 0) return;

            var light = _stage.Front?.Lightbar ?? default;
            GLES30.GlUseProgram(_waves);
            Set(_waves, "Page", Page);
            Set(_waves, "Color", new Vector4(Waves.GetColor(light, _stage.IsDark), _stage.WavesStrength));
            GLES30.GlBindVertexArray(_empty);
            GLES30.GlDrawArraysInstanced(GLES30.GlTriangleStrip, 0, 2 * (WaveSteps + 1), Waves.Lines);
        }

        private void DrawSnow()
        {
            if (!_stage.Snows) return;

            var size = _pixels / _density;
            GLES30.GlUseProgram(_snow);
            Set(_snow, "Page", Page);
            Set(_snow, "Color", new Vector4(Snow.GetColor(_stage.IsDark), 1));
            GLES30.GlBindVertexArray(_empty);
            GLES30.GlDrawArraysInstanced(GLES30.GlTriangleStrip, 0, 4, Snow.CountFor(size.X, size.Y));
        }

        // Sparks and the hammer are drawn on top of everything else.
        private void DrawSparks(Sparks.Burst burst)
        {
            GLES30.GlUseProgram(_sparks);
            Set(_sparks, "About", burst.About);
            Set(_sparks, "Hit", burst.Hit);
            Set(_sparks, "Color", Sparks.GetColor(_stage.IsDark));
            GLES30.GlBindVertexArray(_empty);
            GLES30.GlDrawArrays(GLES30.GlTriangles, 0, burst.Points);
        }

        private void DrawHammer(Hammer.Look look)
        {
            var program = _hammer ??= Program("Hammer");
            GLES30.GlUseProgram(program);
            Set(program, "Size", new Vector4(_pixels, 0, 0));
            Set(program, "Place", look.Place);
            Set(program, "Swing", look.Swing);
            Set(program, "Before", look.Before);
            GLES30.GlBindVertexArray(_empty);
            GLES30.GlDrawArrays(GLES30.GlTriangleStrip, 0, 4);
        }

        // The glow and shadow are drawn on a wall behind the controller and follow its outline.
        private void DrawWall(PadLayer layer)
        {
            var p = layer.Pose;
            var (shadowAt, shadow, slots) = p.Wall(_aspect);
            var half = p.WallSize(_aspect) / layer.Place.Scale;
            var middle = _stage.InPicture(layer.Place.Middle);

            GLES30.GlUseProgram(_glow);
            Set(_glow, "Wall", new Vector4(half, 0, 0));
            Set(_glow, "Shift", new Vector4(-middle * half, 0, 0));
            Set(_glow, "ShadowAt", new Vector4(shadowAt, 0, 0));
            Set(_glow, "Shadow", shadow);
            Set(_glow, "Slots", slots);
            Set(_glow, "Lightbar", new Vector4(PadPose.Linear(p.Lightbar), layer.Light));
            GLES30.GlBindVertexArray(_empty);
            GLES30.GlDrawArrays(GLES30.GlTriangleStrip, 0, 4);
        }

        // Fades the last drawn controller by blending the background colour over it. Real transparency would let its
        // parts show through each other.
        private void Veil(float part)
        {
            GLES30.GlDepthMask(false);
            // Behind existing geometry.
            GLES30.GlDepthFunc(GLES30.GlGreater);
            GLES30.GlUseProgram(_veil);
            Set(_veil, "Color", new Vector4(_background * part, part));
            GLES30.GlBindVertexArray(_empty);
            GLES30.GlDrawArrays(GLES30.GlTriangleStrip, 0, 4);
            GLES30.GlDepthFunc(GLES30.GlLess);
        }

        // P: the pose of the layer or the second controller of an easter egg.
        private void DrawPad(PadLayer layer, PadPose p)
        {
            var (eye, viewProj) = p.Camera(_aspect);
            var body = p.Body;
            var k = _program;

            GLES30.GlUseProgram(k);
            Set(k, "ViewProj", viewProj * _stage.InPicture(layer));

            foreach (var (name, value) in p.Values(eye))
            {
                Set(k, name, value);
            }

            GLES30.GlBindVertexArray(_array);
            GLES30.GlActiveTexture(GLES30.GlTexture0 + 3);
            GLES30.GlBindTexture(GLES30.GlTexture2d, _label);

            var material = -1;
            var accent = PadPose.Linear(p.Accent);

            foreach (var (piece, start, count) in _draws)
            {
                if (!p.Has(piece)) continue;

                GLES30.GlDepthMask(piece.Alpha >= 1);
                if (piece.Material != material)
                {
                    material = piece.Material;
                    for (var i = 0; i < 3; i++)
                    {
                        GLES30.GlActiveTexture(GLES30.GlTexture0 + i);
                        GLES30.GlBindTexture(GLES30.GlTexture2d, _materials[material][i]);
                    }
                }

                var (move, pressed) = p.Animate(piece);
                Set(k, "World", move * body);
                Set(k, "Sway", p.GetSway(piece));
                Set(k, "Accent", new Vector4(accent, pressed));
                Set(k, "Button", new Vector4((piece.Min + piece.Max) / 2, 0) { W = (piece.Max.X - piece.Min.X) / 2 });
                Set(k, "Misc", new Vector4((int)piece.Part, p.Touchpad, p.MuteLed, piece.Alpha));
                GLES30.GlDrawElements(GLES30.GlTriangles, count, GLES30.GlUnsignedInt, start * 4);
            }

            GLES30.GlBindVertexArray(0);
        }

        /// <summary>Moves the pose towards the latest state. Returns true if the picture has changed.</summary>
        /// <param name="size">View size in dp.</param>
        public bool Follow(LiveState? live, double now, Vector2 size)
        {
            Vector2 turn = default;
            Quaternion? motion = null;

            if (IsPainted)
            {
                motion = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.12f * (float)Math.Sin(now * 0.45));
            }
            else if (live != null)
            {
                _held = live.Rotation;
                if (Store.Settings.ModelTurn == ModelTurn.Stick)
                {
                    turn = PadOrbit.FromStick(live.Input.LeftX, live.Input.LeftY);
                }

                if (Store.Settings.ModelTurn == ModelTurn.Tilt)
                {
                    var passed = (float)Math.Clamp(now - _tiltedAt, 0, 0.1);
                    _tiltedAt = now;
                    motion = IsExact
                        ? Quaternion.Normalize(Quaternion.Inverse(_rest) * live.Rotation)
                        : _tilt.Step(live.Rotation, passed);
                }
            }

            lock (_stage)
            {
                _stage.Size = size;
                _stage.ShowsAll = ShowsAll;
                _stage.IsReady = _told;
                _stage.IsBusy = IsBusy;

                if (Client is { Pad: not null } client)
                {
                    _stage.Show(client.Pads, client.Pad, client.Colors, now);
                }
                else
                {
                    _stage.ShowNobody();
                }

                return _stage.Step(live, now, turn, motion);
            }
        }
    }
}
