// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;
using MuteLight = Dualsmith.Core.DualSense.MuteLed;

namespace Dualsmith.Pad3D;

/// <summary>Camera orbit with smooth, frame rate independent movement.</summary>
public sealed class PadOrbit
{
    private const float RestPitch = 0.32f, MaxPitch = 1.5f;
    // Radians per second with the stick at the edge.
    private const float TurnSpeed = 3.5f;

    private float _yaw, _pitch = RestPitch, _shownYaw, _shownPitch = RestPitch;
    // Seconds.
    private float _untouched, _returning;
    private bool _returns;

    /// <summary>Seconds without interaction before the model turns back. 0 keeps it where it was left.</summary>
    public float ReturnsAfter { get; init; }

    /// <summary>The model is being dragged.</summary>
    public bool IsHeld { get; set; }

    /// <summary>Rotates the model, in radians.</summary>
    public void Drag(float x, float y)
    {
        _yaw += x;
        _pitch = Math.Clamp(_pitch + y, -MaxPitch, MaxPitch);

        if (x != 0 || y != 0)
        {
            _untouched = 0;
            _returns = false;
        }
    }

    public void Reset()
    {
        _returns = false;
        _yaw = MathF.IEEERemainder(_yaw, 2 * MathF.PI);
        _shownYaw = MathF.IEEERemainder(_shownYaw, 2 * MathF.PI);
        _yaw = 0;
        _pitch = RestPitch;
    }

    /// <param name="passed">Seconds since the last frame.</param>
    /// <param name="ease">Interpolation factor, 0..1.</param>
    /// <param name="turn">Rotation speed, -1..1 to the right and up.</param>
    /// <param name="motion">Additional rotation in sensor axes.</param>
    /// <param name="yaw">Additional yaw of this frame.</param>
    /// <param name="pitch">Additional pitch of this frame.</param>
    public Quaternion Step(
        float passed, float ease, Vector2 turn, Quaternion? motion, float yaw = 0, float pitch = 0)
    {
        Drag(turn.X * TurnSpeed * passed, -turn.Y * TurnSpeed * passed);
        _untouched = IsHeld ? 0 : _untouched + passed;
        if (ReturnsAfter > 0 && _untouched >= ReturnsAfter && (_yaw != 0 || _pitch != RestPitch))
        {
            Reset();
            _returns = true;
            _returning = 0;
        }

        if (_returns)
        {
            // Eases in over 0.6 seconds.
            _returning += passed;
            ease = 1 - MathF.Exp(-passed * 4 * Math.Min(_returning / 0.6f, 1));
        }

        _shownYaw += (_yaw - _shownYaw) * ease;
        _shownPitch += (_pitch - _shownPitch) * ease;

        var tilted = Quaternion.CreateFromAxisAngle(Vector3.UnitX, _shownPitch + pitch);
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, _shownYaw + yaw);
        return AddRotation(motion, tilted * turned);
    }

    /// <summary>Orientation when the user has not turned the model.</summary>
    /// <param name="motion">Additional rotation in sensor axes.</param>
    public static Quaternion GetRestRotation(Quaternion? motion) =>
        AddRotation(motion, Quaternion.CreateFromAxisAngle(Vector3.UnitX, RestPitch));

    // Converts sensor axes to model axes.
    private static Quaternion AddRotation(Quaternion? motion, Quaternion q) =>
        motion is { } m ? q * new Quaternion(m.X, -m.Z, m.Y, m.W) : q;

    /// <summary>Has a dead zone so that a worn stick does not turn the model. Small movements are slower.</summary>
    public static Vector2 FromStick(byte x, byte y)
    {
        const double dead = 0.15;
        var (px, py) = StickProcessor.Normalize(x, y);
        var length = Math.Sqrt(px * px + py * py);
        if (length <= dead) return default;

        var part = Math.Min((length - dead) / (1 - dead), 1);
        var speed = part * part;
        return new Vector2((float)(px / length * speed), (float)(-py / length * speed));
    }
}

/// <summary>Clickable parts of the controller.</summary>
public enum PadZone { None, Sticks, Buttons, Touchpad, Light, Sound, Games }

/// <summary>
/// Background behind the controller. The app draws the glow on the page itself, the overlay needs it in the picture.
/// </summary>
public enum PadBehind { Shadow, ShadowAndLight, Nothing }

/// <summary>Pose and lighting of the model. Pressed amounts are 0..1.</summary>
public sealed class PadPose
{
    // One model unit is a centimetre, see PadModel.

    // Half of the bounding box with a margin, for the camera.
    private static readonly Vector3 Half = new(8, 5.2f, 3);

    // The distance of the wall with the shadow and the glow. Also defined in Pad.hlsl.
    private const float WallBehind = 5.2f;

    public readonly float[] Pressed = new float[Enum.GetValues<PadPart>().Length];
    public readonly float[] DPad = new float[4];
    public Vector2 LeftStick, RightStick;
    public float L1, R1, L2, R2, L3, R3, Touchpad;
    // Position on the body, z = active.
    public Vector3 Touch0, Touch1;
    // sRGB 0..1.
    public Vector3 Lightbar;
    public byte PlayerLeds;
    public float PlayerLedBrightness = 1;
    public float MuteLed;
    public Vector3 Accent = new(0.0f, 0.47f, 0.95f);
    public Quaternion Rotation = Quaternion.Identity;
    public PadSkin Skin = PadSkin.All[0];
    public PadScene Scene = PadScene.All[0];
    public PadBehind Behind;

    /// <summary>Size of the hat, see <see cref="PadHat"/>. 0 = none, 1 = full size.</summary>
    public float Hat;

    /// <summary>Swing of the pompom, see <see cref="Pad3D.HatSway"/>.</summary>
    public Vector3 HatSway;

    /// <summary>Current effect of an easter egg, or null.</summary>
    public PadTrick? Trick { get; private set; }

    private PadPose? _second;

    /// <summary>Applies an effect to this frame, except its rotation. Null removes it.</summary>
    public void Apply(PadTrick? trick)
    {
        Trick = trick;
        if (trick == null) return;

        Skin = trick.Skin ?? Skin;
        Lightbar = trick.Light ?? Lightbar;
        Hat = trick.Hat ?? Hat;
        if (trick.Input is { } input)
        {
            Follow(input, [], 1);
        }
    }

    /// <summary>
    /// This controller and that of <see cref="PadTrick.Second"/>, back to front. The depth buffer must be cleared before
    /// each one.
    /// </summary>
    public PadPose[] GetLayers()
    {
        if (Trick is not { Second: { } trick }) return [this];

        var second = _second ??= new PadPose();
        second.Distance = Distance;
        second.Scene = Scene;
        second.HatSway = HatSway;
        second.Apply(trick);
        second.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, trick.Pitch - Trick.Pitch)
            * Rotation
            * Quaternion.CreateFromAxisAngle(Vector3.UnitY, trick.Yaw - Trick.Yaw);

        return Trick.SecondIsBehind ? [second, this] : [this, second];
    }

    /// <summary>The background is dark. Only used by the sparks.</summary>
    public bool IsOnDark = true;

    /// <summary>Position and orientation of the controller.</summary>
    public Matrix4x4 Body =>
        Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Trick?.Shift ?? default);

    /// <summary>Zone under the mouse and the strength of its highlight.</summary>
    public PadZone Hover { get; private set; }
    private float _hover;

    public void Point(PadZone zone, float ease)
    {
        if (zone != PadZone.None && zone != Hover)
        {
            Hover = zone;
            _hover = 0;
        }

        _hover += ((zone == PadZone.None ? 0 : 1) - _hover) * ease;
    }

    private static PadZone GetZone(PadPart part) => part switch
    {
        PadPart.Body or PadPart.Well or PadPart.Socket or PadPart.Hat => PadZone.None,
        PadPart.Stick => PadZone.Sticks,
        PadPart.Touchpad => PadZone.Touchpad,
        PadPart.Light => PadZone.Light,
        PadPart.Mute => PadZone.Sound,
        PadPart.PS => PadZone.Games,
        _ => PadZone.Buttons,
    };

    /// <summary>Hit test for a point of the picture.</summary>
    /// <param name="at">-1..1 from the centre, up is positive.</param>
    public PadZone ZoneAt(IEnumerable<PadPiece> pieces, Vector2 at, float aspect)
    {
        var (eye, viewProj) = Camera(aspect);
        if (!Matrix4x4.Invert(viewProj, out var back)) return PadZone.None;

        var far = Vector4.Transform(new Vector4(at, 1, 1), back);
        var toBody = Quaternion.Conjugate(Rotation);
        var start = Vector3.Transform(eye, toBody);
        var way = Vector3.Normalize(Vector3.Transform(new Vector3(far.X, far.Y, far.Z) / far.W - eye, toBody));
        // Seen from the side or from behind.
        if (way.Z > -0.35f) return PadZone.None;

        var zone = PadZone.None;
        var nearest = float.MaxValue;
        PadPiece? light = null;
        // Intersection of the ray with the front plane. Bumpers and triggers are above its top edge.
        const float shellFront = 0.4f, shellTop = 4.9f;
        var overShell = (start + way * ((shellFront - start.Z) / way.Z)).Y < shellTop;

        foreach (var p in pieces)
        {
            var z = GetZone(p.Part);
            if (z == PadZone.Light)
            {
                // Surrounds the touchpad, so it is tested last.
                light = p;
            }
            else if (overShell && p.Part is (PadPart.Bumper or PadPart.Trigger))
            {
                // Mostly hidden inside the shell.
                continue;
            }
            else if (z != PadZone.None && Hit(p.Min, p.Max) is { } t && t < nearest)
            {
                zone = z;
                nearest = t;
            }
        }

        if (zone != PadZone.None || light == null) return zone;

        var front = light.Max.Z;
        // The speaker holes are part of the shell.
        if (Hit(new Vector3(-0.95f, 0.75f, front - 0.3f), new Vector3(0.95f, 1.4f, front)) != null)
        {
            return PadZone.Sound;
        }

        // Enlarges thin parts, so that they are easier to hit.
        var margin = new Vector3(0.3f, 0.3f, 0);
        return Hit(light.Min - margin, light.Max + margin) != null ? PadZone.Light : PadZone.None;

        // Slab test: returns the distance at which the ray enters the box, or null. The ray is inside while it is
        // between the planes of all three axes.
        float? Hit(Vector3 min, Vector3 max)
        {
            var a = (min - start) / way;
            var b = (max - start) / way;
            var enter = Vector3.Min(a, b);
            var leave = Vector3.Max(a, b);
            var first = MathF.Max(enter.X, MathF.Max(enter.Y, enter.Z));
            var last = MathF.Min(leave.X, MathF.Min(leave.Y, leave.Z));

            return first <= last && last > 0 ? first : null;
        }
    }

    /// <summary>1 = the controller fills the picture, larger values make it smaller.</summary>
    public float Distance = 1;

    /// <summary>
    /// Overlay colour with its opacity in W. Fades the controller towards the page colour without letting the
    /// background through.
    /// </summary>
    public Vector4 Veil;

    /// <summary>Half the visible size of the wall behind the controller, in centimetres.</summary>
    public Vector2 WallSize(float aspect)
    {
        var (eye, viewProj) = Camera(aspect);
        return (eye.Z + WallBehind) * new Vector2(1 / viewProj.M11, 1 / viewProj.M22);
    }

    /// <summary>Pixels per centimetre at this picture size.</summary>
    public float PointsPerCm(Vector2 size)
    {
        var (eye, viewProj) = Camera(size.X / size.Y);
        return size.Y / 2 * viewProj.M22 / eye.Z;
    }

    /// <summary>
    /// How far a drag by one pixel rotates the controller, in radians. Dragging across the whole controller is half a
    /// turn, on a small picture less.
    /// </summary>
    public float RadiansPerPixel(Vector2 size)
    {
        // The width of the controller in centimetres.
        const float width = 16, most = 0.01f;
        return MathF.Min(MathF.PI / (width * PointsPerCm(size)), most);
    }

    /// <summary>Pixel position of a point in the scene, from the top left corner.</summary>
    /// <param name="place">In centimetres. Does not rotate with the controller.</param>
    /// <param name="size">Picture size in pixels.</param>
    public Vector2 InPicture(Vector3 place, Vector2 size)
    {
        var p = Vector4.Transform(place, Camera(size.X / size.Y).ViewProj);
        return new Vector2(1 + p.X / p.W, 1 - p.Y / p.W) * size / 2;
    }

    /// <summary>Moves towards the current state of the controller.</summary>
    /// <param name="output">Last output report in USB layout, which contains the light.</param>
    /// <param name="ease">Interpolation factor, 0..1.</param>
    public void Follow(InputState s, byte[] output, float ease)
    {
        void Ease(ref float v, float target) => v += (target - v) * ease;
        void Press(ref float v, Buttons b) => Ease(ref v, s.IsPressed(b) ? 1 : 0);

        Press(ref Pressed[(int)PadPart.Cross], Buttons.Cross);
        Press(ref Pressed[(int)PadPart.Circle], Buttons.Circle);
        Press(ref Pressed[(int)PadPart.Square], Buttons.Square);
        Press(ref Pressed[(int)PadPart.Triangle], Buttons.Triangle);
        Press(ref Pressed[(int)PadPart.Create], Buttons.Create);
        Press(ref Pressed[(int)PadPart.Options], Buttons.Options);
        Press(ref Pressed[(int)PadPart.PS], Buttons.PS);
        Press(ref Pressed[(int)PadPart.Mute], Buttons.Mute);
        Press(ref DPad[0], Buttons.DPadUp);
        Press(ref DPad[1], Buttons.DPadRight);
        Press(ref DPad[2], Buttons.DPadDown);
        Press(ref DPad[3], Buttons.DPadLeft);
        Press(ref L1, Buttons.L1);
        Press(ref R1, Buttons.R1);
        Press(ref L3, Buttons.L3);
        Press(ref R3, Buttons.R3);
        Press(ref Touchpad, Buttons.Touchpad);
        L2 = s.L2 / 255f;
        R2 = s.R2 / 255f;
        LeftStick = Stick(s.LeftX, s.LeftY);
        RightStick = Stick(s.RightX, s.RightY);
        Touch0 = Finger(s.Touch0);
        Touch1 = Finger(s.Touch1);

        if (output.Length >= OutputReportBuilder.UsbReportLength)
        {
            // Skip the report id.
            var o = output.AsSpan(1);
            Lightbar = new Vector3(
                o[OutputLayout.LightAt], o[OutputLayout.LightAt + 1], o[OutputLayout.LightAt + 2]) / 255f;
            PlayerLeds = o[OutputLayout.PlayerLedsAt];
            PlayerLedBrightness = (LedBrightness)o[OutputLayout.PlayerBrightnessAt] switch
            {
                LedBrightness.High => 1,
                LedBrightness.Medium => 0.6f,
                _ => 0.3f
            };
            MuteLed = (MuteLight)o[OutputLayout.MuteLedAt] switch
            {
                MuteLight.On => 1,
                // One cycle in 2.5 seconds; the remainder keeps the precision of the float.
                MuteLight.Breathing => 0.5f + 0.5f * MathF.Sin(Environment.TickCount64 % 100_000 / 400f),
                _ => 0,
            };
        }
    }

    private static Vector2 Stick(byte x, byte y) => new((x - 127.5f) / 127.5f, (127.5f - y) / 127.5f);

    private static Vector3 Finger(TouchPoint t)
    {
        var p = PadModel.TouchpadPoint(t.X / (float)InputState.TouchpadWidth, t.Y / (float)InputState.TouchpadHeight);
        return new Vector3(p, t.Active ? 1 : 0);
    }

    public (Vector3 Eye, Matrix4x4 ViewProj) Camera(float aspect)
    {
        // Fit about 18 x 12 cm at any aspect ratio.
        const float width = 17.6f, height = 11.8f;
        // Vertical field of view in radians.
        const float fov = 0.42f;

        // Move the camera back if the controller is rotated and becomes taller or comes closer.
        var turn = Matrix4x4.CreateFromQuaternion(Rotation);
        var up = new Vector3(MathF.Abs(turn.M12), MathF.Abs(turn.M22), MathF.Abs(turn.M32));
        var forward = new Vector3(MathF.Abs(turn.M13), MathF.Abs(turn.M23), MathF.Abs(turn.M33));
        var tall = 2 * Vector3.Dot(Half, up) + 0.4f;
        var deep = Vector3.Dot(Half, forward);

        var visible = MathF.Max(MathF.Max(height, tall), width / aspect);
        var distance = visible / (2 * MathF.Tan(fov / 2)) + 1.5f + MathF.Max(deep - 4.5f, 0);
        distance *= Distance * (Trick?.Away ?? 1);

        var eye = new Vector3(0, 0, distance);
        var viewProj = Matrix4x4.CreateLookAt(eye, Vector3.Zero, Vector3.UnitY) *
                       Matrix4x4.CreatePerspectiveFieldOfView(fov, aspect, 5, distance + 40);

        return (eye, viewProj);
    }

    // The projected outline of an ellipsoid after a rotation: xx, xy and yy of the ellipse equation.
    private static Vector4 Outline(Vector3 size, Quaternion turn)
    {
        var a = Vector3.Transform(new Vector3(size.X, 0, 0), turn);
        var b = Vector3.Transform(new Vector3(0, size.Y, 0), turn);
        var c = Vector3.Transform(new Vector3(0, 0, size.Z), turn);
        var xx = a.X * a.X + b.X * b.X + c.X * c.X;
        var xy = a.X * a.Y + b.X * b.Y + c.X * c.Y;
        var yy = a.Y * a.Y + b.Y * b.Y + c.Y * c.Y;

        return new Vector4(yy, -xy, xx, 0) / (xx * yy - xy * xy);
    }

    // The upper end of the right light slot beside the touchpad.
    private static readonly Vector3 Slot = new(3.34f, 4.68f, 1.83f);

    /// <summary>Position of both light slots in the picture, -1..1, up is positive.</summary>
    public (Vector2 Left, Vector2 Right) LightFrom(float aspect)
    {
        var seen = Body * Camera(aspect).ViewProj;
        return (At(Slot with { X = -Slot.X }), At(Slot));

        Vector2 At(Vector3 point)
        {
            var p = Vector4.Transform(point, seen);
            return new Vector2(p.X, p.Y) / p.W;
        }
    }

    /// <summary>
    /// Shadow and light on the wall, in centimetres: position and shape of the shadow, then both light sources (left in
    /// XY, right in ZW).
    /// </summary>
    public (Vector2 ShadowAt, Vector4 Shadow, Vector4 Slots) Wall(float aspect)
    {
        // The shadow is that of an ellipsoid the size of the controller, rotated with it.
        var shadow = Vector3.Transform(new Vector3(0, 0.2f, 0), Body);
        var half = WallSize(aspect);
        // Same vertical offset as in the shaders.
        var middle = new Vector2(0, 0.4f);
        var (left, right) = LightFrom(aspect);
        (left, right) = (left * half - middle, right * half - middle);

        return (new Vector2(shadow.X, shadow.Y), Outline(new Vector3(8.8f, 4.6f, 3.2f), Rotation),
            new Vector4(left.X, left.Y, right.X, right.Y));
    }

    private float[] _drawn = [], _now = [];
    private (PadSkin?, PadScene?, PadBehind, PadZone, bool) _drawnLook;

    /// <summary>
    /// Whether the picture has visibly changed since this last returned true. Ignores sensor noise, which would
    /// otherwise cause a redraw every frame.
    /// </summary>
    public bool IsNew()
    {
        // Tolerances: a tenth of a pixel, two steps of 256, one step of 256.
        const float turn = 0.00015f, stick = 0.01f, light = 0.003f, sway = 0.004f;
        var i = 0;
        var isNew = false;

        if (_now.Length == 0)
        {
            // Larger than the number of values below.
            _now = new float[80];
            _drawn = new float[80];
        }

        void Add(float value, float min)
        {
            _now[i] = value;
            isNew |= MathF.Abs(value - _drawn[i++]) >= min;
        }

        Add(Rotation.X, turn);
        Add(Rotation.Y, turn);
        Add(Rotation.Z, turn);
        Add(Rotation.W, turn);
        Add(LeftStick.X, stick);
        Add(LeftStick.Y, stick);
        Add(RightStick.X, stick);
        Add(RightStick.Y, stick);
        Add(HatSway.X, sway);
        Add(HatSway.Y, sway);
        Add(HatSway.Z, sway);

        foreach (var v in Pressed)
        {
            Add(v, light);
        }

        foreach (var v in DPad)
        {
            Add(v, light);
        }

        ReadOnlySpan<float> others =
        [
            L1, R1, L2, R2, L3, R3, Touchpad, MuteLed, Hat, _hover, PlayerLeds, PlayerLedBrightness,
            Lightbar.X, Lightbar.Y, Lightbar.Z, Accent.X, Accent.Y, Accent.Z, Veil.X, Veil.Y, Veil.Z, Veil.W
        ];
        foreach (var v in others)
        {
            Add(v, light);
        }

        // The position is irrelevant without a touch.
        foreach (var t in (ReadOnlySpan<Vector3>)[Touch0, Touch1])
        {
            Add(t.Z, light);
            Add(t.Z * t.X, light);
            Add(t.Z * t.Y, light);
        }

        // An easter egg changes every frame, and so does the first frame after it.
        var look = (Skin, Scene, Behind, Hover, Trick != null);
        if (!isNew && Trick == null && _drawnLook == look) return false;

        (_drawn, _now, _drawnLook) = (_now, _drawn, look);
        return true;
    }

    /// <summary>Forces a redraw.</summary>
    public void Invalidate() => _drawnLook = default;

    /// <summary>Everything except the hat is always visible.</summary>
    public bool Has(PadPiece piece) => piece.Part != PadPart.Hat || Hat > 0;

    /// <summary>Transform of a piece and the strength of its highlight.</summary>
    public (Matrix4x4 Move, float Pressed) Animate(PadPiece piece)
    {
        var (move, pressed) = Moved(piece);
        if (Trick is { Lift: { } lift })
        {
            move *= Matrix4x4.CreateTranslation(lift(piece));
        }

        if (Trick is { Glow: { } glow })
        {
            pressed = MathF.Max(pressed, glow(piece));
        }

        // The body only glows around the speaker, see the shader.
        var pointed = Hover != PadZone.None
            && (GetZone(piece.Part) == Hover || (piece.Part == PadPart.Body && Hover == PadZone.Sound));
        return (move, pointed ? MathF.Max(pressed, _hover * 0.6f) : pressed);
    }

    // The transform of a pressed part, in centimetres and radians.
    private (Matrix4x4 Move, float Pressed) Moved(PadPiece piece)
    {
        const float stickTilt = 0.32f, triggerTilt = 0.28f;
        const float touchpadTravel = 0.05f, stickTravel = 0.13f, bumperTravel = 0.13f;
        const float smallButtonTravel = 0.04f, buttonTravel = 0.1f;

        var left = piece.Side < 0;
        switch (piece.Part)
        {
            case PadPart.Body or PadPart.Light or PadPart.Well or PadPart.Socket:
                return (Matrix4x4.Identity, 0);
            case PadPart.Hat:
                return (PadHat.GetGrowth(Hat), 0);
            case PadPart.Touchpad:
                return (Matrix4x4.CreateTranslation(0, 0, -touchpadTravel * Touchpad), Touchpad);
            case PadPart.Stick:
            {
                var s = left ? LeftStick : RightStick;
                var click = left ? L3 : R3;
                // Rotates around a point below the cap, like the real gimbal.
                var pivot = new Vector3(
                    (piece.Min.X + piece.Max.X) / 2, (piece.Min.Y + piece.Max.Y) / 2, piece.Max.Z - 1.3f);
                var tilt = Matrix4x4.CreateRotationX(-s.Y * stickTilt) * Matrix4x4.CreateRotationY(s.X * stickTilt);

                return (RotateAround(pivot, tilt) * Matrix4x4.CreateTranslation(0, 0, -stickTravel * click), click);
            }

            case PadPart.Bumper:
            {
                var v = left ? L1 : R1;
                return (Matrix4x4.CreateTranslation(0, -bumperTravel * v, 0), v);
            }

            case PadPart.Trigger:
            {
                var v = left ? L2 : R2;
                // The hinge is at the front, the rear end moves down.
                var pivot = new Vector3(0, (piece.Min.Y + piece.Max.Y) / 2, piece.Max.Z);
                return (RotateAround(pivot, Matrix4x4.CreateRotationX(-triggerTilt * v)), v);
            }

            default:
            {
                var v = piece.Part == PadPart.DPad ? DPad[piece.Side] : Pressed[(int)piece.Part];
                // Create, Options, PS and Mute have a short travel.
                var travel = piece.Part >= PadPart.Create ? smallButtonTravel : buttonTravel;
                return (Matrix4x4.CreateTranslation(piece.Axis * (-travel * v)), v);
            }
        }

        static Matrix4x4 RotateAround(Vector3 pivot, Matrix4x4 turn) =>
            Matrix4x4.CreateTranslation(-pivot) * turn * Matrix4x4.CreateTranslation(pivot);
    }

    /// <summary>Swing of the loose end of a piece. Only used by the hat, see <see cref="PadHat"/>.</summary>
    public Vector4 GetSway(PadPiece piece) => piece.Part == PadPart.Hat ? new Vector4(HatSway, 0) : default;

    /// <summary>Shell colour. Hot metal is brighter than any paint.</summary>
    public Vector4 Shell => Trick?.Shell is { } hot ? new Vector4(hot, 1) : Paint(Skin.Shell);

    /// <summary>Shader constants by name. The overlay page reads them in this order.</summary>
    public (string Name, Vector4 Value)[] Values(Vector3 eye) =>
    [
        ("Eye", new(eye, 1)), ("Lightbar", new(Linear(Lightbar), 1)), ("Touch0", new(Touch0, 0)),
        ("Touch1", new(Touch1, 0)), ("PlayerLeds", new(Led(0), Led(1), Led(2), Led(3))),
        ("PlayerLed5", new(Led(4))), ("Shell", Shell), ("Center", Paint(Skin.Center)),
        ("Keys", Paint(Skin.Keys)), ("Ink", Ink(Skin)), ("Second", Second(Skin)), ("Sticks", Sticks(Skin)),
        ("LampFrom", new(Scene.From, Scene.Room)), ("LampColor", new(Scene.Lamp, 1)), ("RightColor", Scene.Right),
        ("LeftColor", Scene.Left)
    ];

    public float Led(int i) => (PlayerLeds >> i & 1) * PlayerLedBrightness;

    public static Vector4 Paint(int color) => new(Linear(PadSkin.Rgb(color)), 1);

    /// <summary>Colour of the button symbols. W is 0 if they use their own colours.</summary>
    public static Vector4 Ink(PadSkin skin) => Paint(skin.Ink) with { W = skin.IsRetro ? 0 : 1 };

    /// <summary>Second shell colour. W is the finish.</summary>
    public static Vector4 Second(PadSkin skin) => Paint(skin.Second) with { W = (int)skin.Finish };

    /// <summary>Stick colour. W is 0 for the original black.</summary>
    public static Vector4 Sticks(PadSkin skin) => skin.Sticks is { } color ? Paint(color) : default;

    /// <summary>Approximate sRGB to linear conversion.</summary>
    public static Vector3 Linear(Vector3 c) => new(MathF.Pow(c.X, 2.2f), MathF.Pow(c.Y, 2.2f), MathF.Pow(c.Z, 2.2f));
}
