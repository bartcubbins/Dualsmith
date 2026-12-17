// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Controls.Pad3D;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Dualsmith.Controls;

/// <summary>Live 3D view of the controller. Drag to rotate, double click to reset.</summary>
public sealed partial class Pad3DView : UserControl
{
    // Shared renderer, because creating one takes 0.3 seconds. Released when unused for a while.
    private const int KeepSeconds = 60;
    private static Task<PadRenderer>? _shared;
    private static int _views;
    private static DispatcherQueueTimer? _release;

    // Transparent, but receives mouse events.
    private readonly Grid _host = new() { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };

    private readonly TextBlock _message = new()
    {
        Text = Loc.T("app.BuildingTheModel"),
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        Opacity = 0.6
    };

    private readonly PadPose _pose = new();
    private PadRenderer? _renderer;
    private PadCanvas? _picture3D, _goingPicture;
    private (int Width, int Height, float Scale) _size;
    private PadOrbit _orbit = new();
    private Windows.Foundation.Point _drag;
    private bool _loaded;

    // Simple mode shows a static picture without using the GPU. Also used if the model cannot be rendered.
    private bool _still;
    private readonly Image _picture = new() { Stretch = Stretch.Uniform, IsHitTestVisible = false };
    private string _shownFile = "";

    /// <summary>Tooltip for each clickable part. Null disables clicking.</summary>
    public Func<PadZone, string>? ZoneText { get; set; }
    public event Action<PadZone>? ZoneClicked;

    private readonly TextBlock _labelText = new();

    private readonly Border _label = new()
    {
        Style = Ui.Style("CalloutStyle"),
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top,
        IsHitTestVisible = false,
        Visibility = Visibility.Collapsed,
        RenderTransform = new TranslateTransform(),
    };

    private PadZone _zone;
    private Windows.Foundation.Point _pressed;

    private static readonly InputCursor
        Turn = InputSystemCursor.Create(InputSystemCursorShape.SizeAll),
        Hand = InputSystemCursor.Create(InputSystemCursorShape.Hand);

    private void Point(Windows.Foundation.Point? at)
    {
        if (ZoneText == null) return;

        var w = _host.ActualWidth;
        var h = _host.ActualHeight;

        var zone = _still ? GetZone(at, w, h) : at is { } p && _renderer != null && w > 0 && h > 0
            ? _pose.ZoneAt(
                _renderer.Pieces, new Vector2((float)(p.X / w * 2 - 1), (float)(1 - p.Y / h * 2)), (float)(w / h))
            : PadZone.None;
        if (zone != _zone)
        {
            _zone = zone;
            ProtectedCursor = zone != PadZone.None ? Hand
                : _still ? null
                : Turn;
            _label.Visibility = zone == PadZone.None ? Visibility.Collapsed : Visibility.Visible;

            if (zone != PadZone.None)
            {
                _labelText.Text = ZoneText(zone);
            }
        }

        if (zone == PadZone.None) return;

        var move = (TranslateTransform)_label.RenderTransform;
        move.X = Math.Min(at!.Value.X + 16, Math.Max(0, w - _label.ActualWidth - 8));
        move.Y = Math.Max(0, at.Value.Y - 44);
    }

    // The picture is centred in the control and keeps its aspect ratio.
    private PadZone GetZone(Windows.Foundation.Point? at, double w, double h)
    {
        var pw = _picture.ActualWidth;
        var ph = _picture.ActualHeight;
        return at is { } p && pw > 0 && ph > 0
            ? PadPicture.ZoneAt((p.X - (w - pw) / 2) / pw, (p.Y - (h - ph) / 2) / ph)
            : PadZone.None;
    }

    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private double _last;

    /// <summary>1 = the controller fills the picture, larger values make it smaller.</summary>
    public double Distance { set => _pose.Distance = (float)value; }

    /// <summary>
    /// Fades a missing controller towards the page colour, 0..1. Unlike opacity, nothing shines through.
    /// </summary>
    public double Paleness { get; set => _picture.Opacity = 1 - (field = value); }

    /// <summary>Seconds before the model turns back after being dragged. Unset = never.</summary>
    public double ReturnsAfter { set => _orbit = new() { ReturnsAfter = (float)value }; }

    private PageLight? _light;
    private bool _lightsTheWindow;

    /// <summary>Receives the lightbar colour for the glow. Optional.</summary>
    public PageLight? Light
    {
        // The window does not exist yet while its first page is created.
        get => _lightsTheWindow ? App.Window?.Light : _light;
        set => _light = value;
    }

    /// <summary>The glow covers the whole window including the menu.</summary>
    public bool LightsTheWindow { set => _lightsTheWindow = value; }

    /// <summary>Lets a page adjust the pose after it was updated.</summary>
    public Action<PadPose>? ConfigurePose { get; set; }

    /// <summary>Easter eggs, null if not supported here.</summary>
    public PadSecrets? Secrets { get; set; }

    private readonly HatSway _hatSway = new();

    /// <summary>Strength of <see cref="Waves"/> in <see cref="Light"/>, 0..1.</summary>
    public double WavesStrength { get; set; }

    // The hat is only shown together with the snow.
    private bool WearsHat =>
        WavesStrength >= 1 && Light is { IsOfWindow: true } && Snow.IsSnowing(AppServices.Settings.Settings);

    /// <summary>Fades in and turns towards the user once the model is loaded.</summary>
    public bool HasEntrance
    {
        get;
        set
        {
            field = value;
            _message.Visibility = value || _still ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private const double EntranceSeconds = 1.1, FadeSeconds = 0.2;
    private double _appeared = -1;

    // The page is recreated, so the new view shows both controllers during the transition.

    private sealed class LastPad
    {
        public DeviceContext? Pad;
        // In milliseconds.
        public long At;
        // May have been changed by dragging.
        public Quaternion Rotation;
    }

    // The last shown controller of each window, by the root of its content.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UIElement, LastPad> Last = [];

    /// <summary>Small controllers in the background. The previously selected one moves there.</summary>
    public FloatingPads? Others { get; set; }

    private LastPad? _last3D;
    private DeviceContext? _pad, _going;
    private Quaternion _goingFrom;
    private PadPose? _goingPose;
    private PadSwap? _swap;
    private double _swapBegan = double.NaN;

    private void Notice(DeviceContext ctx)
    {
        if (XamlRoot?.Content is not { } root || ctx.IsShow) return;

        var last = _last3D = Last.GetOrCreateValue(root);
        var before = last.Pad;
        var isRecent = Environment.TickCount64 - last.At < 1000;
        last.Pad = ctx;
        last.At = Environment.TickCount64;
        if (_pad == ctx) return;

        _pad = ctx;
        // Disconnected: nothing to swap with.
        var isThere = before != null && AppServices.Devices.Devices.Contains(before.Device);
        if (before == ctx || !isThere || !isRecent || !Floating.IsAllowed) return;

        _going = before;
        _goingFrom = last.Rotation;
    }

    // Updates the positions during a swap. Does nothing if the selection has not changed.
    private void StepSwap(double now)
    {
        if (_going is not { } going) return;

        if (_swap == null)
        {
            var size = new Vector2((float)_host.ActualWidth, (float)_host.ActualHeight);
            var behind = Others?.TakePicture(going.Device, _host, _pose)
                // The page shows a single controller, so the previous one moves away.
                ?? new PadPlace(size * new Vector2(0.86f, 0.3f), 0.3f, 0);
            _swap = new PadSwap(new PadPlace(size / 2, 1, 1), behind);
            _swapBegan = double.IsNaN(_swapBegan) ? now : _swapBegan;
            _goingPose = new PadPose { Distance = _pose.Distance };
        }

        _swap.Step(now - _swapBegan);
        // Replaces the entrance animation.
        _appeared = 0;

        if (_swap.IsOver)
        {
            EndSwap();
        }
    }

    private void EndSwap()
    {
        if (_going is { } going)
        {
            Others?.ReturnPicture(going.Device);
        }

        _going = null;
        _goingPose = null;
        _swap = null;
        _swapBegan = double.NaN;
        RemoveCanvas(ref _goingPicture);
        _picture3D?.Reset();
    }

    // Draws the outgoing controller and moves both.
    private void ShowSwap(PadRenderer renderer, PadSwap swap, DeviceContext going, PadPose pose)
    {
        pose.Skin = AppServices.GetSkin(going);
        pose.Scene = _pose.Scene;
        pose.Follow(going.Device.State, going.Device.LastOutputReport, 1);
        // Start from the current rotation and straighten on the way.
        var straight = PadOrbit.GetRestRotation(null) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, -swap.Yaw);
        pose.Rotation = Quaternion.Slerp(_goingFrom, straight, swap.Way);

        if (_goingPicture == null)
        {
            _goingPicture = new PadCanvas(renderer, _size.Width, _size.Height, _size.Scale);
            // Behind the new one.
            _host.Children.Insert(0, _goingPicture);
        }

        _goingPicture.Draw(pose);
        _goingPicture.Place(swap.Going);
        _picture3D!.Place(swap.Coming);
    }

    public Pad3DView()
    {
        Content = new Grid { Children = { _host, _message, _label } };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, Loc.T("app.ControllerModel"));
        _label.Child = _labelText;

        if (AppServices.Settings.Settings.SimpleMode)
        {
            ShowStaticPicture();
        }
        else
        {
            ProtectedCursor = Turn;
        }

        Loaded += (_, _) => Initialize();
        Unloaded += (_, _) =>
        {
            // Unloaded was raised late, the view is already loaded again.
            if (!_loaded || IsLoaded) return;

            _loaded = false;
            ReleaseSurface();
            _renderer = null;

            if (--_views == 0)
            {
                ReleaseLater(DispatcherQueue);
            }
        };

        _host.PointerPressed += (_, e) =>
        {
            var p = e.GetCurrentPoint(this);
            // A touch counts as the left button.
            if (!p.Properties.IsLeftButtonPressed) return;

            _drag = _pressed = p.Position;
            Point(_pressed);
            _host.CapturePointer(e.Pointer);
            _orbit.IsHeld = true;
            e.Handled = true;
        };
        _host.PointerMoved += (_, e) =>
        {
            var p = e.GetCurrentPoint(this);
            if (_orbit.IsHeld && !p.Properties.IsLeftButtonPressed)
            {
                // The left button was released while another one is still down, so there is no PointerReleased yet.
                _host.ReleasePointerCapture(e.Pointer);
                _orbit.IsHeld = false;
            }

            if (!_orbit.IsHeld)
            {
                Point(p.Position);
                return;
            }

            if (Far(p.Position))
            {
                // Dragging.
                Point(null);
            }

            var by = new Vector2((float)(p.Position.X - _drag.X), (float)(p.Position.Y - _drag.Y));
            var turn = by * _pose.RadiansPerPixel(new Vector2((float)_host.ActualWidth, (float)_host.ActualHeight));
            _orbit.Drag(turn.X, turn.Y);
            Secrets?.Shake(by.Length(), _clock.Elapsed.TotalSeconds);
            _drag = p.Position;
            e.Handled = true;
        };
        _host.PointerReleased += (_, e) =>
        {
            // A different button.
            if (!_orbit.IsHeld) return;

            _host.ReleasePointerCapture(e.Pointer);
            if (_zone != PadZone.None && !Far(e.GetCurrentPoint(this).Position))
            {
                ZoneClicked?.Invoke(_zone);
            }
        };
        // Also raised after a normal release.
        _host.PointerCaptureLost += (_, _) => _orbit.IsHeld = false;
        _host.PointerExited += (_, _) => Point(null);

        bool Far(Windows.Foundation.Point p) => Math.Abs(p.X - _pressed.X) + Math.Abs(p.Y - _pressed.Y) > 6;

        _host.DoubleTapped += (_, _) => ResetView();
    }

    private void ShowStaticPicture()
    {
        _still = true;
        _host.Opacity = 1;
        _host.Children.Add(_picture);
        _message.Visibility = Visibility.Collapsed;
        ProtectedCursor = null;
    }

    private void Initialize()
    {
        if (_loaded || _still) return;

        _loaded = true;
        _views++;
        _release?.Stop();
        Start();
    }

    /// <summary>Loads the model in the background to open the first page faster.</summary>
    public static Task<PadRenderer> Preload() => _shared ??= Task.Run(() => new PadRenderer(new PadModel()));

    /// <summary>Uses the renderer without a view. UI thread only.</summary>
    internal static async Task RunWithRenderer(DispatcherQueue queue, Action<PadRenderer> work)
    {
        _release?.Stop();
        work(await Preload());

        if (_views == 0)
        {
            ReleaseLater(queue);
        }
    }

    private static void ReleaseLater(DispatcherQueue queue)
    {
        if (_release == null)
        {
            _release = queue.CreateTimer();
            _release.Interval = TimeSpan.FromSeconds(KeepSeconds);
            _release.IsRepeating = false;
            _release.Tick += (_, _) => Logged.Run(Release);
        }

        _release.Start();
    }

    /// <summary>Frees the model and graphics resources unless a view is using them.</summary>
    public static void Release()
    {
        if (_views > 0 || _shared is not { IsCompleted: true } shared) return;

        _shared = null;
        if (shared.IsCompletedSuccessfully)
        {
            shared.Result.Dispose();
        }

        MemoryCleanup.CollectNow();
    }

    public void ResetView() => _orbit.Reset();

    /// <summary>A keyboard key mapped to a controller button was pressed, for <see cref="Secrets"/>.</summary>
    public void OnButtons(Buttons button) => Secrets?.OnButtons(button, _clock.Elapsed.TotalSeconds);

    /// <summary>Same for a letter.</summary>
    public void OnLetter(char letter) => Secrets?.OnLetter(letter, _clock.Elapsed.TotalSeconds);

    /// <summary>See <see cref="PadSecrets.NeedsButtons"/>.</summary>
    public bool NeedsButtons => Secrets?.NeedsButtons(_clock.Elapsed.TotalSeconds) == true;

    private async void Start()
    {
        try
        {
            var loading = Preload();
            var isNew = !loading.IsCompleted;
            var renderer = await loading;
            if (isNew)
            {
                // Frees the decompressed model.
                MemoryCleanup.CollectSoon(DispatcherQueue);
            }

            if (!_loaded) return;

            _renderer = renderer;
            _message.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            OnRenderFailed(ex);
            ShowStaticPicture();
        }
    }

    private void OnRenderFailed(Exception ex)
    {
        ErrorLog.Once("3D picture", ex);
        ReleaseSurface();

        // Another view may already have replaced the shared renderer. Remember a permanent failure, so that not every
        // page tries again.
        if (ex is not NotSupportedException && _shared is { IsCompleted: true } shared
            && (!shared.IsCompletedSuccessfully || shared.Result == _renderer))
        {
            _shared = null;
        }

        _renderer?.Dispose();
        _renderer = null;
    }

    /// <param name="motion">Additional rotation in sensor axes.</param>
    /// <param name="turn">Rotation speed, -1..1 to the right and up.</param>
    public void Update(DeviceContext ctx, InputState s, Quaternion? motion = null, Vector2 turn = default)
    {
        // The output report has the USB layout and is the source of the light colours.
        Update(ctx, s, ctx.Device.LastOutputReport, motion, turn);
    }

    /// <summary>Shows the controller with a custom light, for example for a preview.</summary>
    /// <param name="output">Output report in USB layout, which contains the light.</param>
    public void Update(DeviceContext ctx, InputState s, byte[] output) =>
        Update(ctx, s, output, null, default);

    private void Update(DeviceContext ctx, InputState s, byte[] output, Quaternion? motion, Vector2 turn)
    {
        Notice(ctx);
        Update(AppServices.GetSkin(ctx), s, output, motion, turn);
    }

    /// <summary>Shows a controller that may already be disconnected.</summary>
    /// <param name="s">Null for a controller at rest.</param>
    /// <param name="output">Output report in USB layout, which contains the light.</param>
    /// <param name="motion">Additional rotation in sensor axes.</param>
    public void Update(PadSkin skin, InputState? s, byte[] output, Quaternion? motion = null) =>
        Update(skin, s ?? Untouched, output, motion, default);

    private static readonly InputState Untouched = new() { LeftX = 128, LeftY = 128, RightX = 128, RightY = 128 };

    /// <summary>Shows the placeholder without a controller.</summary>
    public void UpdateIdle()
    {
        var isMica = _lightsTheWindow && AppServices.Settings.Settings.Backdrop == SettingsViewModel.Mica;
        var page = WindowBackdrop.PageColor(ActualTheme == ElementTheme.Light, isMica);
        _pose.Veil = new Vector4(new Vector3(page.R, page.G, page.B) / 255, (float)Paleness);
        Update(PadSkin.Find("black"), Untouched, [], null, default);
    }

    private void Update(PadSkin skin, InputState s, byte[] output, Quaternion? motion, Vector2 turn)
    {
        if (_still)
        {
            ShowStill(PadStills.Find(skin));
            return;
        }

        if (!_loaded && IsLoaded)
        {
            // Loaded and Unloaded can be raised in the wrong order while a dialog opens.
            Initialize();
        }

        if (_renderer is not { } renderer || !_loaded) return;

        var p = _pose;
        p.Skin = skin;
        p.Scene = PadScene.Find(AppServices.Settings.Settings.Scene);
        // Independent of the frame rate.
        var now = _clock.Elapsed.TotalSeconds;
        var passed = (float)Math.Min(now - _last, 0.1);
        var ease = 1 - MathF.Exp(-passed * 30);

        _last = now;
        p.Follow(s, output, ease);
        ConfigurePose?.Invoke(p);
        if (_host.ActualWidth < 16) return;

        p.Point(_zone, 1 - MathF.Exp(-passed * 12));
        StepSwap(now);
        p.Hat = WearsHat ? _swap?.Way ?? 1 : 0;
        p.IsOnDark = ActualTheme == ElementTheme.Dark;
        Secrets?.Follow(s, passed, now);
        var trick = Secrets?.Play(p, now);
        var yaw = (_swap?.Yaw ?? Entrance(now)) + (trick?.Yaw ?? 0);
        p.Rotation = _orbit.Step(passed, ease, turn, motion, yaw, trick?.Pitch ?? 0);
        p.HatSway = p.Hat > 0 ? _hatSway.Step(passed, p.Rotation, s) : default;

        if (_last3D != null)
        {
            _last3D.Rotation = p.Rotation;
        }

        try
        {
            if (!Prepare(renderer)) return;

            var light = p.Lightbar;
            if (_swap is { } swap && _goingPose is { } goes)
            {
                goes.Hat = WearsHat ? 1 - swap.Way : 0;
                ShowSwap(renderer, swap, _going!, goes);
                light = Vector3.Lerp(goes.Lightbar, light, swap.Way);
            }

            Light?.Show(renderer, this, p, light);
            if (WavesStrength > 0)
            {
                Light?.ShowWaves(renderer, light, (float)WavesStrength, now);
            }

            if (!p.IsNew()) return;

            _picture3D!.Draw(p);
        }
        catch (Exception ex)
        {
            // Happens when the graphics driver restarts.
            OnRenderFailed(ex);
            Start();
        }
    }

    private void ShowStill(string file)
    {
        if (_shownFile == file) return;

        _shownFile = file;
        _picture.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(file));
    }

    // The remaining rotation of the entrance animation, in radians.
    private float Entrance(double now)
    {
        if (!HasEntrance) return 0;

        if (_appeared < 0)
        {
            _appeared = now;
        }

        _host.Opacity = Math.Min((now - _appeared) / FadeSeconds, 1);
        var left = 1 - (float)Math.Min((now - _appeared) / EntranceSeconds, 1);
        return -1.3f * MathF.Pow(left, 3);
    }

    private bool Prepare(PadRenderer renderer)
    {
        var scale = (float)(XamlRoot?.RasterizationScale ?? 1);
        var size = ((int)(_host.ActualWidth * scale), (int)(_host.ActualHeight * scale), scale);
        if (size.Item1 < 16 || size.Item2 < 16) return false;
        if (_picture3D != null && size == _size) return true;

        ReleaseSurface();
        _size = size;

        _picture3D = new PadCanvas(renderer, _size.Width, _size.Height, _size.Scale);
        _host.Children.Add(_picture3D);
        return true;
    }

    private void ReleaseSurface()
    {
        Light?.Hide();
        // The size may have changed during the animation, so recalculate the positions.
        _swap = null;
        RemoveCanvas(ref _goingPicture);
        RemoveCanvas(ref _picture3D);
        _pose.Invalidate();
    }

    private void RemoveCanvas(ref PadCanvas? picture)
    {
        if (picture == null) return;

        _host.Children.Remove(picture);
        picture.Dispose();
        picture = null;
    }
}
