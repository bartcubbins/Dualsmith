// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using Android.Content;
using Android.Graphics;
using Android.Hardware.Camera2;
using Android.Hardware.Camera2.Params;
using Android.Media;
using Android.OS;
using Android.Views;
using Dualsmith.Core.Remote;
using Size = Android.Util.Size;

namespace Dualsmith.Droid;

/// <summary>Camera preview with QR code detection. The camera is only open while the view is visible.</summary>
internal sealed class Scanner : TextureView, TextureView.ISurfaceTextureListener
{
    private readonly CameraManager _cameras;
    private Eye? _eye;
    private bool _on = true;

    /// <summary>Raised on the UI thread, repeatedly while the code is visible.</summary>
    public event Action<string>? Found;

    /// <summary>The camera failed. Raised on the UI thread.</summary>
    public event Action? Failed;

    public Scanner(Context context) : base(context)
    {
        _cameras = (CameraManager)context.GetSystemService(Context.CameraService)!;
        SurfaceTextureListener = this;
    }

    /// <summary>Pauses the camera and keeps the last picture.</summary>
    public bool On
    {
        get => _on;
        set
        {
            _on = value;
            Update();
        }
    }

    private void Update()
    {
        var needed = _on && IsAvailable && WindowVisibility == ViewStates.Visible;
        if (needed == (_eye != null)) return;

        _eye?.StopCamera();
        _eye = null;
        if (!needed) return;

        try
        {
            _eye = Open();
            Arrange();
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    private void Fail(Exception ex)
    {
        Android.Util.Log.Warn("Dualsmith", ex.ToString());
        Failed?.Invoke();
    }

    private Eye Open()
    {
        var all = _cameras.GetCameraIdList();

        CameraCharacteristics About(string id) => _cameras.GetCameraCharacteristics(id);

        var back = (int)LensFacing.Back;
        var id = all.FirstOrDefault(i =>
            (About(i).Get(CameraCharacteristics.LensFacing!) as Java.Lang.Integer)?.IntValue() == back)
            ?? all.FirstOrDefault() ?? throw new InvalidOperationException("No camera");
        var map = (StreamConfigurationMap)About(id).Get(CameraCharacteristics.ScalerStreamConfigurationMap!)!;
        // Sufficient for a code on a monitor. More pixels would only slow down detection.
        var size =
            map.GetOutputSizes((int)ImageFormatType.Yuv420888)!.MinBy(s => Math.Abs(s.Width * s.Height - 1280 * 720))!;
        SurfaceTexture!.SetDefaultBufferSize(size.Width, size.Height);

        var eye = new Eye(size, new Surface(SurfaceTexture));
        eye.Seen += text => Post(() =>
        {
            if (_eye == eye)
            {
                Found?.Invoke(text);
            }
        });
        eye.Lost += ex => Post(() =>
        {
            if (_eye == eye)
            {
                Fail(ex);
            }
        });
        _cameras.OpenCamera(id, eye, eye.Handler);

        return eye;
    }

    // Fills the view and keeps the aspect ratio in every orientation.
    private void Arrange()
    {
        if (_eye is not { } eye || Width == 0 || Height == 0) return;

        // In quarter turns.
        var turned = (int)(Display?.Rotation ?? SurfaceOrientation.Rotation0);
        // The sensor is mounted sideways.
        var w = eye.Size.Height;
        var h = eye.Size.Width;
        var x = Width / 2f;
        var y = Height / 2f;
        using var m = new Matrix();

        m.SetRectToRect(
            new RectF(0, 0, Width, Height),
            new RectF(x - w / 2f, y - h / 2f, x + w / 2f, y + h / 2f),
            Matrix.ScaleToFit.Fill);
        var sideways = turned % 2 == 1;
        var scale = Math.Max(Width / (float)(sideways ? h : w), Height / (float)(sideways ? w : h));
        m.PostScale(scale, scale, x, y);
        m.PostRotate(-90 * turned, x, y);
        SetTransform(m);
    }

    protected override void OnWindowVisibilityChanged(ViewStates visibility)
    {
        base.OnWindowVisibilityChanged(visibility);
        Update();
    }

    public void OnSurfaceTextureAvailable(SurfaceTexture surface, int width, int height) => Update();
    public void OnSurfaceTextureSizeChanged(SurfaceTexture surface, int width, int height) => Arrange();
    public void OnSurfaceTextureUpdated(SurfaceTexture surface) { }

    public bool OnSurfaceTextureDestroyed(SurfaceTexture surface)
    {
        _eye?.StopCamera();
        _eye = null;
        return true;
    }

    // The open camera. Runs on its own thread.
    private sealed class Eye : CameraDevice.StateCallback, ImageReader.IOnImageAvailableListener
    {
        private readonly HandlerThread _thread = new("scanner");
        private readonly ImageReader _reader;
        private readonly Surface _screen;
        private CameraDevice? _camera;
        private byte[] _picture = [];
        private long _next;
        private volatile bool _closed;

        public Size Size { get; }
        public Handler Handler { get; }
        public event Action<string>? Seen;
        public event Action<Exception>? Lost;

        public Eye(Size size, Surface screen)
        {
            Size = size;
            _screen = screen;
            _thread.Start();
            Handler = new Handler(_thread.Looper!);
            _reader = ImageReader.NewInstance(size.Width, size.Height, ImageFormatType.Yuv420888, 2);
            _reader.SetOnImageAvailableListener(this, Handler);
        }

        public override void OnOpened(CameraDevice camera)
        {
            _camera = camera;
            if (_closed)
            {
                camera.Close();
                return;
            }

            try
            {
#pragma warning disable CA1422, CS0618 // the replacement requires Android 9
                camera.CreateCaptureSession([_screen, _reader.Surface!], new Session(this), Handler);
#pragma warning restore CA1422, CS0618
            }
            catch (Exception ex)
            {
                Lost?.Invoke(ex);
            }
        }

        public override void OnDisconnected(CameraDevice camera) =>
            Lost?.Invoke(new InvalidOperationException("Another app has taken the camera"));

        public override void OnError(CameraDevice camera, CameraError error) =>
            Lost?.Invoke(new InvalidOperationException($"Camera: {error}"));

        private sealed class Session(Eye eye) : CameraCaptureSession.StateCallback
        {
            public override void OnConfigured(CameraCaptureSession session)
            {
                if (eye._closed) return;

                try
                {
                    var request = eye._camera!.CreateCaptureRequest(CameraTemplate.Preview);
                    request.AddTarget(eye._screen);
                    request.AddTarget(eye._reader.Surface!);
                    request.Set(
                        CaptureRequest.ControlAfMode!, Java.Lang.Integer.ValueOf((int)ControlAFMode.ContinuousPicture));
                    session.SetRepeatingRequest(request.Build(), null, eye.Handler);
                }
                catch (Exception ex)
                {
                    if (!eye._closed)
                    {
                        eye.Lost?.Invoke(ex);
                    }
                }
            }

            public override void OnConfigureFailed(CameraCaptureSession session) =>
                eye.Lost?.Invoke(new InvalidOperationException("The camera cannot do this size"));
        }

        public void OnImageAvailable(ImageReader? reader)
        {
            if (_closed) return;

            try
            {
                using var image = reader?.AcquireLatestImage();
                if (image == null) return;

                var stride = 0;
                var width = image.Width;
                var height = image.Height;

                try
                {
                    if (System.Environment.TickCount64 < _next) return;

                    // Keeps the phone cool.
                    _next = System.Environment.TickCount64 + 100;
                    stride = Copy(image);
                }
                finally
                {
                    // Images must be closed even if they are not processed: "using" only disposes the .NET wrapper, and
                    // the camera stops after two unclosed images.
                    image.Close();
                }

                if (PairingQr.Find(_picture, stride, width, height) is { } text)
                {
                    Seen?.Invoke(text);
                }
            }
            catch (Java.Lang.IllegalStateException)
            {
                // Closed in the meantime.
            }
        }

        // Copies the luminance plane into _picture. Returns the row pitch in bytes.
        private int Copy(Image image)
        {
            using var plane = image.GetPlanes()![0];
            using var data = plane.Buffer!;
            var stride = plane.RowStride;

            // The last row may be shorter than the stride.
            if (_picture.Length < stride * image.Height)
            {
                _picture = new byte[stride * image.Height];
            }

            Marshal.Copy(data.GetDirectBufferAddress(), _picture, 0, data.Remaining());
            return stride;
        }

        /// <summary>
        /// Closes the camera. Deliberately not Dispose: that would detach this object from its Java peer while pictures
        /// are still arriving. .NET cannot recreate the peer, which used to crash with a stack overflow. The garbage
        /// collector frees both once Java releases them.
        /// </summary>
        public void StopCamera()
        {
            if (_closed) return;

            _closed = true;
            // Close on the camera thread, so that no image is being processed. The thread ends afterwards.
            Handler.Post(() =>
            {
                _camera?.Close();
                _reader.Close();
                _screen.Release();
                _thread.QuitSafely();
            });
        }
    }
}
