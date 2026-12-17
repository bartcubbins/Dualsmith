// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Effects;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Xunit;

namespace Dualsmith.Tests;

public class PadMenuTests
{
    private static readonly PadPiece[] Pieces = new PadModel().Pieces;

    private static PadZone At(PadPose pose, Vector3 point, float aspect)
    {
        var p = Vector4.Transform(
            new Vector4(Vector3.Transform(point, pose.Rotation), 1), pose.Camera(aspect).ViewProj);
        return pose.ZoneAt(Pieces, new Vector2(p.X, p.Y) / p.W, aspect);
    }

    private static Vector3 Front(PadPart part, int side) =>
        Pieces.First(p => p.Part == part && p.Side == side) is { } p
            ? new((p.Min.X + p.Max.X) / 2, (p.Min.Y + p.Max.Y) / 2, p.Max.Z)
            : default;

    [Theory]
    [InlineData(0.32f, 0, 1.4f)]
    [InlineData(0.45f, 0.14f, 1.0f)]
    [InlineData(0.2f, -0.14f, 2.2f)]
    public void FindsPartUnderPointer(float pitch, float yaw, float aspect)
    {
        var pose = new PadPose
        {
            Distance = 1.24f,
            Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch)
                * Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw)
        };
        foreach (var side in new[] { -1, 1 })
        {
            Assert.Equal(PadZone.Sticks, At(pose, Front(PadPart.Stick, side), aspect));
        }

        foreach (var part in new[]
        {
            PadPart.Cross,
            PadPart.Circle,
            PadPart.Square,
            PadPart.Triangle,
            PadPart.Create,
            PadPart.Options
        })
        {
            Assert.Equal(PadZone.Buttons, At(pose, Front(part, Pieces.First(p => p.Part == part).Side), aspect));
        }

        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(PadZone.Buttons, At(pose, Front(PadPart.DPad, i), aspect));
        }

        Assert.Equal(
            PadZone.Touchpad,
            At(pose, Front(PadPart.Touchpad, Pieces.First(p => p.Part == PadPart.Touchpad).Side), aspect));
        Assert.Equal(PadZone.Games, At(pose, Front(PadPart.PS, Pieces.First(p => p.Part == PadPart.PS).Side), aspect));

        var light = Pieces.First(p => p.Part == PadPart.Light);
        foreach (var x in new[] { light.Min.X + 0.05f, light.Max.X - 0.05f })
        {
            Assert.Equal(PadZone.Light, At(pose, new(x, light.Max.Y - 1, light.Max.Z), aspect));
        }

        Assert.Equal(PadZone.Sound, At(pose, new(0, 1.05f, light.Max.Z), aspect));
        foreach (var side in new[] { -1, 1 })
        {
            var t = Pieces.First(p => p.Part == PadPart.Trigger && p.Side == side);
            Assert.Equal(
                PadZone.Buttons,
                At(pose, new((t.Min.X + t.Max.X) / 2, t.Max.Y - 0.3f, (t.Min.Z + t.Max.Z) / 2), aspect));
        }

        // The grips.
        foreach (var x in new[] { -6.5f, 6.5f })
        {
            Assert.Equal(PadZone.None, At(pose, new(x, -3, 0.8f), aspect));
        }

        Assert.Equal(PadZone.None, pose.ZoneAt(Pieces, new(0.98f, 0.98f), aspect));
    }

    [Fact]
    public void NoMenuFromBehind()
    {
        var pose = new PadPose { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI) };
        for (var x = -0.9f; x < 1; x += 0.1f)
        {
            Assert.Equal(PadZone.None, pose.ZoneAt(Pieces, new(x, 0.1f), 1.4f));
        }
    }

    [Fact]
    public void HoveredPartGlows()
    {
        var pose = new PadPose();
        var stick = Pieces.First(p => p.Part == PadPart.Stick);

        for (var i = 0; i < 30; i++)
        {
            pose.Point(PadZone.Sticks, 0.3f);
        }

        Assert.InRange(pose.Animate(stick).Pressed, 0.55f, 0.61f);
        Assert.Equal(0, pose.Animate(Pieces.First(p => p.Part == PadPart.Cross)).Pressed);

        for (var i = 0; i < 40; i++)
        {
            pose.Point(PadZone.None, 0.3f);
        }

        Assert.InRange(pose.Animate(stick).Pressed, 0, 0.01f);
    }

    [Fact]
    public void HatPosition()
    {
        var hat = PadHat.Create();
        var touchpad = Pieces.First(p => p.Part == PadPart.Touchpad);

        // Touches the touchpad.
        Assert.InRange(touchpad.Max.Y, hat.Min.Y, hat.Max.Y);
        // On the right side.
        Assert.InRange(hat.Min.X, 0, touchpad.Max.X);
        Assert.All(hat.Indices, i => Assert.True(i < hat.Vertices.Length));

        var pose = new PadPose();
        Assert.False(pose.Has(hat));
        Assert.True(pose.Has(touchpad));

        pose.Hat = 1;
        Assert.True(pose.Has(hat));
        Assert.Equal(Matrix4x4.Identity, pose.Animate(hat).Move);
    }

    [Fact]
    public void LightFollowsController()
    {
        const float aspect = 1.6f;
        var pose = new PadPose { Rotation = PadOrbit.GetRestRotation(null) };
        var (left, right) = pose.LightFrom(aspect);

        Assert.Equal(-left.X, right.X, 0.001f);
        Assert.Equal(left.Y, right.Y, 0.001f);
        Assert.InRange(right.Y, 0.2f, 0.9f);

        pose.Rotation *= Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.6f);
        var turned = pose.LightFrom(aspect);
        Assert.True(MathF.Abs(turned.Right.X - right.X) > 0.02f);
        // No longer symmetric.
        Assert.True(MathF.Abs(turned.Left.X + turned.Right.X) > 0.02f);
    }

    [Fact]
    public void PompomSettles()
    {
        const float frame = 1 / 60f;
        var untouched = new InputState { LeftX = 128, LeftY = 128, RightX = 128, RightY = 128 };
        var sway = new HatSway();
        var rest = PadOrbit.GetRestRotation(null);
        Assert.InRange(sway.Step(frame, rest, untouched).Length(), 0, 0.001f);

        // Lags behind a quick turn.
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.4f) * rest;
        var max = 0f;
        for (var i = 0; i < 30; i++)
        {
            max = MathF.Max(max, sway.Step(frame, turned, untouched).Length());
        }

        Assert.InRange(max, 0.4f, 0.9f);

        var last = default(Vector3);
        for (var i = 0; i < 600; i++)
        {
            last = sway.Step(frame, rest, untouched);
        }

        Assert.InRange(last.Length(), 0, 0.001f);
    }
}

public class LightStripTests
{
    private static readonly LightMode[] Shown = [.. LightingViewModel.UsualEffects.Select(m => m.Value)];

    [Fact]
    public void ModesAreListedOnce() =>
        Assert.Equal(
            LightingViewModel.Modes.Select(m => m.Value).Where(m => m != LightMode.Off).Order(), Shown.Order());

    [Fact]
    public void EffectPictures()
    {
        var l = new LightingSettings { Mode = LightMode.Fire, Brightness = 0.3 };
        var seen = new HashSet<string>();

        foreach (var mode in Shown)
        {
            var strip = new LightStrip(l, mode);
            strip.Draw(0);
            var first = strip.Pixels.ToArray();
            Assert.True(seen.Add(Convert.ToHexString(first)), $"{mode} looks like another one");
            Assert.True(first.Where((_, i) => i % 4 != 3).Max() > 200, $"{mode} is dark");
            strip.Draw(0.5);
            Assert.Equal(strip.Moves, !first.SequenceEqual(strip.Pixels));
        }

        Assert.Equal((LightMode.Fire, 0.3), (l.Mode, l.Brightness));
    }

    [Fact]
    public void SwitchKeepsMode()
    {
        var l = new LightingSettings();
        var vm = new LightingViewModel(l, new ChargingSettings(), new Setting<bool>(() => false, _ => { }), () => { });
        vm.Mode.Value = LightMode.Ocean;
        vm.IsOn.Value = false;
        Assert.Equal((LightMode.Off, LightMode.Ocean), (l.Mode, vm.Chosen));

        var read =
            System.Text.Json.JsonSerializer.Deserialize<LightingSettings>(
                System.Text.Json.JsonSerializer.Serialize(l))!;
        Assert.Equal((LightMode.Off, LightMode.Ocean), (read.Mode, read.LastMode));

        vm.IsOn.Value = true;
        Assert.Equal(LightMode.Ocean, l.Mode);
        // From the tray popup.
        l.Mode = LightMode.Off;
        vm.Mode.Value = LightMode.Fire;
        Assert.True(vm.IsOn.Value);
    }

    [Fact]
    public void SkipsIdenticalFrames()
    {
        var pose = new PadPose();
        Assert.True(pose.IsNew());
        Assert.False(pose.IsNew());

        // Sensor noise at rest.
        pose.LeftStick.X = 1 / 127.5f;
        pose.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.0001f);
        Assert.False(pose.IsNew());

        // Slow movements accumulate, because the pose is compared with the last drawn one.
        var drawn = 0;
        for (var i = 2; i <= 100; i++)
        {
            pose.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.0001f * i);
            if (pose.IsNew())
            {
                drawn++;
            }
        }

        Assert.InRange(drawn, 20, 50);

        foreach (var change in new Action[]
                 {
                     () => pose.LeftStick.X = 0.5f, () => pose.R2 = 0.01f, () => pose.Lightbar.Y = 1 / 255f,
                     () => pose.PlayerLeds = 1, () => pose.Hat = 1, () => pose.DPad[3] = 1,
                     () => pose.Pressed[(int)PadPart.Cross] = 1, () => pose.Touch1 = new(1, 2, 1),
                     () => pose.Skin = PadSkin.All[1],
                     () => pose.Point(PadZone.Light, 1), pose.Invalidate,
                 })
        {
            change();
            Assert.True(pose.IsNew());
            Assert.False(pose.IsNew());
        }
    }
}
