// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;

namespace Dualsmith.ViewModels;

/// <summary>Lighting of the 3D view.</summary>
public sealed class SceneViewModel : SettingsGroup
{
    public static readonly (string, string)[] Scenes = [.. PadScene.All.Select(s => (s.Id, s.Name))];

    public Setting<string> Chosen { get; }

    public SceneViewModel(AppSettings s, Action save) : base(save) =>
        Chosen = Edit(() => PadScene.Find(s.Scene).Id, v => s.Scene = v);
}
