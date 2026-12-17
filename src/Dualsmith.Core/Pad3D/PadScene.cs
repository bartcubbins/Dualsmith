// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

namespace Dualsmith.Pad3D;

/// <summary>
/// Lighting setup of the 3D view, linear RGB. The overlay and rendered pictures always use the studio.
/// </summary>
/// <param name="Id">Stored in the settings.</param>
/// <param name="From">Position of the lamp: right, up, towards the viewer.</param>
/// <param name="Room">Ambient brightness.</param>
/// <param name="Right">Light strip at the side. The last component is its effect on matt surfaces.</param>
public sealed record PadScene(
    string Id, string Name, Vector3 From, float Room, Vector3 Lamp, Vector4 Right, Vector4 Left)
{
    public static readonly PadScene[] All =
    [
        new(
            "studio",
            "scene.Studio",
            new(-0.38f, 0.62f, 0.72f),
            1,
            new(1, 0.985f, 0.96f),
            new(1.615f, 1.748f, 1.9f, 0.063f),
            new(1.4f, 1.33f, 1.232f, 0)),
        new(
            "soft",
            "scene.Soft",
            new(-0.1f, 0.5f, 0.86f),
            1.5f,
            new(0.72f, 0.72f, 0.72f),
            new(0.8f, 0.8f, 0.82f, 0.08f),
            new(0.8f, 0.8f, 0.8f, 0.08f)),
        new(
            "sunset",
            "scene.Sunset",
            new(0.72f, 0.3f, 0.62f),
            0.62f,
            new(1.25f, 0.68f, 0.34f),
            new(2.6f, 1.15f, 0.4f, 0.09f),
            new(0.45f, 0.55f, 1.3f, 0.16f)),
        new(
            "moon",
            "scene.Moonlight",
            new(-0.5f, 0.7f, 0.5f),
            0.42f,
            new(0.2f, 0.27f, 0.44f),
            new(0.45f, 0.65f, 1.3f, 0.06f),
            new(0.35f, 0.5f, 0.95f, 0.06f)),
        new(
            "city",
            "scene.City",
            new(-0.2f, 0.8f, 0.55f),
            0.45f,
            new(0.3f, 0.3f, 0.38f),
            new(2.4f, 0.3f, 1.5f, 0.24f),
            new(0.15f, 1.1f, 2.4f, 0.24f))
    ];

    /// <summary>Falls back to the studio scene.</summary>
    public static PadScene Find(string? id) => All.FirstOrDefault(s => s.Id == id) ?? All[0];
}
