// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Android.Animation;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Remote;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;

namespace Dualsmith.Droid.Pad3D;

/// <summary>One controller in the scene.</summary>
internal sealed class PadLayer(string id)
{
    public string Id => id;
    public PadPose Pose { get; } = new() { Rotation = PadOrbit.GetRestRotation(null), Lightbar = UsualLight };

    /// <summary>In dp.</summary>
    public PadPlace Place { get; set; }

    /// <summary>Rotation in the picture plane, in radians.</summary>
    public float Lean { get; set; }

    /// <summary>Strength of the glow and shadow, 0..1.</summary>
    public float Light { get; set; }

    /// <summary>Start time of the floating animation, so that it begins at the centre.</summary>
    public double FloatsSince { get; set; }

    /// <summary>State of the last frame.</summary>
    public (PadPlace Place, float Lean, float Light) Drawn { get; set; }

    /// <summary>Light colour of the small controllers, since the PC only sends that of the selected one.</summary>
    public static readonly Vector3 UsualLight = new(0.02f, 0.32f, 1);
}

/// <summary>
/// Positions of the controllers, like on the home page of the Windows app: the selected one floats in front, the others
/// are small and pale behind it. Selecting another one swaps them.
/// </summary>
/// <param name="accent">Highlight colour for pressed buttons.</param>
/// <param name="isDark">Whether the page has a dark background.</param>
internal sealed class PadStage(Vector3 accent, bool isDark)
{
    private const double EntranceSeconds = 1.1;
    private const float SmallWidth = 104, Shape = 2 / 3f, SmallDistance = 1.12f, Pale = 0.5f;
    private const float NobodyDistance = 1.24f, NobodyOpacity = 0.5f;

    // The corners where the other controllers are shown: side and height.
    private static readonly (bool IsLeft, float Y)[] Corners =
    [
        (false, 0.2f), (true, 0.2f), (true, 0.8f), (false, 0.8f)
    ];

    private static readonly InputState Untouched = new() { LeftX = 128, LeftY = 128, RightX = 128, RightY = 128 };

    private readonly Dictionary<string, PadLayer> _all = [];

    // The selected controller first. Selecting another one swaps the two, the rest keep their places.
    private readonly List<string> _order = [];

    // Placeholder shown while no controller is connected, as in the Windows app.
    private readonly PadLayer _nobody = new("") { Pose = { Distance = NobodyDistance } };

    private PadLayer? _front, _going;
    private bool _comesFromNobody;
    private PadSwap? _swap;
    private double _swapBegan, _shownAt = double.NegativeInfinity, _appeared = double.NaN, _last;
    private float _leanBefore;
    private Quaternion _goingFrom;
    private int _drawnCount;

    private readonly HatSway _hatSway = new();

    /// <summary>Easter eggs, only active when the controller fills the page.</summary>
    public PadSecrets Secrets => field ??= new(() => ShowsAll && Moves && _front != _nobody);

    /// <summary>Main controller, null if nothing has been shown yet.</summary>
    public PadPose? Front => _front?.Pose;

    public bool IsDark => isDark;

    /// <summary>Strength of <see cref="Waves"/>, 0..1.</summary>
    public float WavesStrength => !ShowsAll ? 0 : _front == _nobody ? Waves.WithoutPad : 1;

    /// <summary>Without animations there is no snow, as static flakes would look odd.</summary>
    public bool Snows => WavesStrength >= 1 && Moves && Store.Settings.Snow && Snow.IsSeason(DateTime.Now);

    public PadOrbit Orbit { get; private set; } = NewOrbit();

    private static PadOrbit NewOrbit() => new() { ReturnsAfter = 3 };

    /// <summary>View size in dp.</summary>
    public Vector2 Size { get; set; } = Vector2.One;

    public bool ShowsAll { get; set; }

    /// <summary>Pulsates the lightbar while connecting.</summary>
    public bool IsBusy { get; set; }

    /// <summary>The first frame has been drawn. Entrance animations wait for this.</summary>
    public bool IsReady { get; set; }

    /// <summary>Controllers to draw, back to front.</summary>
    public List<PadLayer> Shown { get; } = [];

    // False if animations are disabled in the Android settings.
    private static bool Moves => ValueAnimator.AreAnimatorsEnabled();

    public void RestartEntrance() => _appeared = double.NaN;

    /// <param name="colors">Skin of the selected controller and the custom skins.</param>
    public void Show(IReadOnlyList<RemotePad> pads, RemotePad chosen, AppSettings colors, double now)
    {
        foreach (var gone in _all.Keys.Where(id => id != chosen.Id && pads.All(p => p.Id != id)).ToList())
        {
            _all.Remove(gone);
            _order.Remove(gone);
        }

        foreach (var pad in pads.Append(chosen))
        {
            if (!_all.TryGetValue(pad.Id, out var layer))
            {
                _all[pad.Id] = layer = new PadLayer(pad.Id) { FloatsSince = now };
                _order.Add(pad.Id);
            }

            // The selected controller may have just been painted here, which the PC does not know yet.
            var skin = pad.Id == chosen.Id ? colors.PadSkin : pad.Skin;
            layer.Pose.Skin = skin == PadSkin.Auto
                ? PadSkin.Find(BodyColor.Find(pad.BodyColor)?.Skin)
                : colors.FindSkin(skin);
            layer.Pose.Scene = PadScene.Find(Store.Settings.Scene);
            layer.Pose.Accent = accent;
            layer.Pose.IsOnDark = isDark;
        }

        if (_front?.Id == chosen.Id) return;

        _comesFromNobody = _front == _nobody;
        if (_comesFromNobody)
        {
            RestartEntrance();
        }

        Change(_all[chosen.Id], now);
    }

    /// <summary>Shows the state without a connection or controller.</summary>
    public void ShowNobody()
    {
        if (_front == _nobody) return;

        _all.Clear();
        _order.Clear();
        _going = null;
        _swap = null;
        _front = _nobody;
        Orbit = NewOrbit();
        RestartEntrance();
    }

    private void Change(PadLayer next, double now)
    {
        var before = _front;
        _front = next;
        Orbit = NewOrbit();

        // Only swap if the previous controller is still connected.
        _going = Moves && now - _shownAt < 1 && before != null && _all.ContainsKey(before.Id) ? before : null;
        _swap = null;

        if (_going != null)
        {
            // Without a position it fades in from the distance.
            var behind = Shown.Contains(next)
                ? next.Place
                : new PadPlace(Size * new Vector2(0.86f, 0.3f), 0.3f, 0);
            _swap = new PadSwap(new PadPlace(Size / 2, 1, 1), behind);
            _swapBegan = now;
            _leanBefore = next.Lean;
            _goingFrom = _going.Pose.Rotation;
        }

        var at = _order.IndexOf(next.Id);
        (_order[0], _order[at]) = (_order[at], _order[0]);
    }

    /// <summary>Advances the animation. Returns true if the picture has changed.</summary>
    /// <param name="live">State of the selected controller, null = unchanged.</param>
    public bool Step(LiveState? live, double now, Vector2 turn, Quaternion? motion)
    {
        if (_front is not { } front) return false;

        var passed = (float)Math.Clamp(now - _last, 0, 0.1);
        var ease = 1 - MathF.Exp(-passed * 30);
        _last = _shownAt = now;

        if (front == _nobody)
        {
            front.Pose.Follow(Untouched, [], ease);
            front.Pose.Lightbar = GetIdleLight(now);
            front.Pose.Scene = PadScene.Find(Store.Settings.Scene);
            // An easter egg may have changed the skin.
            front.Pose.Skin = PadSkin.Find("black");
        }
        else if (live != null)
        {
            front.Pose.Follow(live.Input, live.Output, ease);
            Secrets.Follow(live.Input, passed, now);
        }

        foreach (var other in _all.Values.Where(l => l != front))
        {
            other.Pose.Follow(Untouched, [], ease);
        }

        var yaw = StepSwap(now) ?? -1.3f * Entering(now);
        PlaceHats(front.Pose);
        var trick = Secrets.Play(front.Pose, now);
        front.Pose.Rotation = Orbit.Step(
            passed, ease, turn, motion, yaw + (trick?.Yaw ?? 0), trick?.Pitch ?? 0);
        front.Pose.HatSway = front.Pose.Hat > 0
            ? _hatSway.Step(passed, front.Pose.Rotation, live?.Input ?? Untouched)
            : default;
        Arrange(front, now);

        var wavesMove = WavesStrength > 0 && Moves && Waves.Step(now);
        return IsNew() | wavesMove;
    }

    // The selected controller wears the hat, also during a swap.
    private void PlaceHats(PadPose front)
    {
        foreach (var layer in _all.Values)
        {
            layer.Pose.Hat = 0;
        }

        if (!Snows) return;

        front.Hat = _swap?.Way ?? 1;
        if (_going is { } going)
        {
            going.Pose.Hat = 1 - front.Hat;
        }
    }

    /// <summary>The model is being dragged by hand.</summary>
    /// <param name="by">In dp.</param>
    public void Shake(float by) => Secrets.Shake(by, _last);

    // The additional rotation of the selected controller during a swap, otherwise null.
    private float? StepSwap(double now)
    {
        if (_swap is not { } swap || _going is not { } going) return null;

        swap.Step(now - _swapBegan);
        // Replaces the entrance animation.
        _appeared = 0;
        // Start from the current pose and straighten on the way.
        var straight = PadOrbit.GetRestRotation(null) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, -swap.Yaw);
        going.Pose.Rotation = Quaternion.Slerp(_goingFrom, straight, swap.Way);

        if (swap.IsOver)
        {
            going.FloatsSince = now;
            _going = null;
            _swap = null;
        }

        return swap.Yaw;
    }

    // Progress of the entrance animation, from 1 to 0.
    private float Entering(double now)
    {
        if (!Moves) return 0;

        if (double.IsNaN(_appeared) && IsReady)
        {
            _appeared = now;
        }

        var part = double.IsNaN(_appeared) ? 0 : (float)Math.Min((now - _appeared) / EntranceSeconds, 1);
        return MathF.Pow(1 - part, 3);
    }

    // Off, or pulsing like a controller that is searching for its console.
    private Vector3 GetIdleLight(double now)
    {
        const double seconds = 2.6;
        if (!IsBusy) return Vector3.Zero;

        var wave = Moves ? 0.5f - 0.5f * MathF.Cos((float)(now % seconds / seconds) * 2 * MathF.PI) : 1;
        return PadLayer.UsualLight * wave;
    }

    private void Arrange(PadLayer front, double now)
    {
        Shown.Clear();
        if (ShowsAll)
        {
            var small = SmallScale(front.Pose.Distance);
            var place = 0;

            foreach (var id in _order.Skip(1).Take(Corners.Length))
            {
                var layer = _all[id];
                var (isLeft, y) = Corners[place];
                var (move, lean) = Float(now - layer.FloatsSince, 3.6f, 5.2f, 4, 5.5 + place * 1.3);
                place++;
                if (layer == _going) continue;

                var far = SmallWidth * 0.55f;
                layer.Place = new PadPlace(
                    new Vector2(isLeft ? far : Size.X - far, Size.Y * y) + move, small, Pale);
                (layer.Lean, layer.Light) = (lean, 0);
                Shown.Add(layer);
            }
        }

        var (floats, _) = Float(now, 4, 8, 0, 7);
        if (_swap is { } swap && _going is { } going)
        {
            going.Place = swap.Going with { Middle = swap.Going.Middle + floats * (1 - swap.Way) };
            (going.Lean, going.Light) = (0, 1 - swap.Way);
            front.Place = swap.Coming with { Middle = swap.Coming.Middle + floats * swap.Way };
            (front.Lean, front.Light) = (_leanBefore * (1 - swap.Way), swap.Way);
            Shown.Add(going);
        }
        else
        {
            // The live model replaces the pale one and gains its colours while turning.
            var isNobody = front == _nobody;
            var opacity = isNobody ? NobodyOpacity
                : _comesFromNobody ? 1 - (1 - NobodyOpacity) * Entering(now)
                : 1;
            _comesFromNobody &= opacity < 1;
            front.Place = new PadPlace(Size / 2 + floats, 1, opacity);
            (front.Lean, front.Light) = (0, isNobody ? 0 : 1);
        }

        Shown.Add(front);
    }

    // A slight hovering motion. Each axis has its own period, so the path never repeats exactly. x: amplitude, like y.
    // angle: amplitude in degrees. seconds: duration of half a cycle.
    private static (Vector2 Move, float Lean) Float(double time, float x, float y, float angle, double seconds)
    {
        if (!Moves) return default;

        return (new Vector2(x * Swing(1.37), y * Swing(1)), angle * MathF.PI / 180 * Swing(1.71));

        float Swing(double slower) => (float)Math.Sin(Math.PI * time / (seconds * slower));
    }

    // Scale of a background controller relative to the selected one.
    private float SmallScale(float distance)
    {
        var rest = PadOrbit.GetRestRotation(null);
        var small = new PadPose { Distance = SmallDistance, Rotation = rest }
            .PointsPerCm(new Vector2(SmallWidth, SmallWidth * Shape));
        return small / new PadPose { Distance = distance, Rotation = rest }.PointsPerCm(Size);
    }

    // Skips frames without a visible change to save battery.
    private bool IsNew()
    {
        const float pixel = 0.1f, part = 0.002f, lean = 0.0005f;
        var isNew = Shown.Count != _drawnCount;

        foreach (var l in Shown)
        {
            var (place, leaned, light) = l.Drawn;
            isNew |= l.Pose.IsNew()
                | Vector2.Distance(place.Middle, l.Place.Middle) >= pixel
                | MathF.Abs(place.Scale - l.Place.Scale) >= part
                | MathF.Abs(place.Opacity - l.Place.Opacity) >= part
                | MathF.Abs(leaned - l.Lean) >= lean
                | MathF.Abs(light - l.Light) >= part;
        }

        if (!isNew) return false;

        _drawnCount = Shown.Count;
        foreach (var l in Shown)
        {
            l.Drawn = (l.Place, l.Lean, l.Light);
        }

        return true;
    }

    /// <summary>Small controller at this position, or null.</summary>
    public string? FindSmallPad(Vector2 place) => Shown
        .Where(l => l != _front && l != _going)
        .FirstOrDefault(l => MathF.Abs(place.X - l.Place.Middle.X) < SmallWidth / 2
            && MathF.Abs(place.Y - l.Place.Middle.Y) < SmallWidth * Shape / 2)
        ?.Id;

    /// <summary>Converts dp to -1..1 from the centre, up is positive.</summary>
    public Vector2 InPicture(Vector2 place) => (place / Size * 2 - Vector2.One) * new Vector2(1, -1);

    /// <summary>Moves a controller from the centre to its place.</summary>
    public Matrix4x4 InPicture(PadLayer layer)
    {
        var aspect = Size.X / Size.Y;
        var middle = InPicture(layer.Place.Middle);

        // Rotate in a space with equal scale on both axes.
        return Matrix4x4.CreateScale(layer.Place.Scale * aspect, layer.Place.Scale, 1)
            * Matrix4x4.CreateRotationZ(-layer.Lean)
            * Matrix4x4.CreateScale(1 / aspect, 1, 1)
            * Matrix4x4.CreateTranslation(middle.X, middle.Y, 0);
    }
}
