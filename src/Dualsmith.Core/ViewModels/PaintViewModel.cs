// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;

namespace Dualsmith.ViewModels;

/// <summary>
/// Built-in and custom skins. Editing a built-in skin creates a custom copy. The selection is stored per controller,
/// custom skins are shared.
/// </summary>
public sealed class PaintViewModel : SettingsGroup
{
    public static readonly (PadFinish Finish, string Name)[] Finishes =
    [
        (PadFinish.Matte, "paint.Matte"), (PadFinish.Gloss, "paint.Gloss"), (PadFinish.Metallic, "paint.Metallic"),
        (PadFinish.Chameleon, "paint.Chameleon"), (PadFinish.Chrome, "paint.Chrome"), (PadFinish.Fade, "paint.Fade")
    ];

    private readonly AppSettings _s;
    private readonly Func<DeviceProfile?> _pad;
    private readonly Func<PadSkin> _real;
    private readonly Random _random;
    // Created randomly and not modified since.
    private string? _rolled;
    private (string, PadSkin, List<PadSkin>) _seen;

    /// <summary>Skin id, or "auto".</summary>
    public Setting<string> Chosen { get; }
    public Setting<PadFinish> Finish { get; }
    public Setting<Rgb> Shell { get; }
    public Setting<Rgb> Second { get; }
    public Setting<Rgb> Center { get; }
    public Setting<Rgb> Keys { get; }
    public Setting<Rgb> Ink { get; }
    public Setting<Rgb> Sticks { get; }
    public Setting<bool> IsRetro { get; }
    public Setting<string> Name { get; }

    /// <summary>Skin currently shown on the model.</summary>
    public PadSkin Now => _s.GetSkin(_pad(), _real());

    public IReadOnlyList<PadSkin> Own => _s.OwnSkins;
    public bool IsOwn => _s.OwnSkins.Any(o => o.Id == Id);
    public bool HasSecond => Now.HasSecond;
    public string Title => Loc.T(Now.Name);

    private string Id
    {
        get => _s.GetSkinId(_pad());
        set
        {
            if (_pad() is { } pad)
            {
                pad.Skin = value;
            }
            else
            {
                _s.PadSkin = value;
            }
        }
    }

    /// <param name="pad">Controller to paint. Null applies to all controllers without their own skin.</param>
    /// <param name="real">Closest predefined skin.</param>
    public PaintViewModel(
        AppSettings s, Func<DeviceProfile?> pad, Action save, Func<PadSkin> real, Random? random = null) : base(save)
    {
        (_s, _pad, _real, _random) = (s, pad, real, random ?? Random.Shared);
        _seen = (Id, real(), s.OwnSkins);
        Chosen = Edit(() => Id, v =>
        {
            Id = v;
            Refresh();
        });
        Finish = Part(p => p.Finish, ApplyFinish);
        Shell = Color(p => p.Shell, (p, c) => p with { Shell = c });
        Second = Color(p => p.Second, (p, c) => p with { Second = c });
        Center = Color(p => p.Center, (p, c) => p with { Center = c });
        Keys = Color(p => p.Keys, (p, c) => p with { Keys = c });
        Ink = Color(p => p.Ink, (p, c) => p with { Ink = c });
        Sticks = Color(p => p.Sticks ?? PadSkin.Black, (p, c) => p with { Sticks = c });
        IsRetro = Part(p => p.IsRetro, (p, v) => p with { IsRetro = v });
        Name = Edit(() => IsOwn ? Now.Name : "", v =>
        {
            if (IsOwn && !string.IsNullOrWhiteSpace(v))
            {
                SaveSkin(Now with { Name = v.Trim() });
            }
        });
    }

    /// <summary>Picks up changes made elsewhere and controller changes. Cheap enough to call every frame.</summary>
    public void Poll()
    {
        var now = (Id, _real(), _s.OwnSkins);
        if (now == _seen) return;

        _seen = now;
        Refresh();
    }

    private Setting<Rgb> Color(Func<PadSkin, int> read, Func<PadSkin, int, PadSkin> write) =>
        Part(p => Rgb.From(read(p)), (p, c) => write(p, c.Number));

    private Setting<T> Part<T>(Func<PadSkin, T> read, Func<PadSkin, T, PadSkin> write) =>
        Edit(() => read(Now), v =>
        {
            _rolled = null;
            SaveSkin(write(Now, v));
        });

    /// <summary>Two-tone finishes need a second colour that differs visibly from the first.</summary>
    public static PadSkin ApplyFinish(PadSkin skin, PadFinish finish) => skin with
    {
        Finish = finish,
        Second = PadSkin.UsesSecond(finish) && (skin.Second == 0 || skin.Second == skin.Shell)
            ? PaintMixer.Neighbor(skin.Shell)
            : skin.Second
    };

    private void SaveSkin(PadSkin skin)
    {
        if (IsOwn)
        {
            _s.OwnSkins = [.. _s.OwnSkins.Select(o => o.Id == skin.Id ? skin : o)];
        }
        else
        {
            Add(skin);
        }

        Refresh();
    }

    private void Add(PadSkin skin)
    {
        var number = 1;
        while (_s.OwnSkins.Any(o => o.Name == Loc.F("paint.OwnNumber", number)))
        {
            number++;
        }

        var own = skin with { Id = $"own-{Guid.NewGuid():N}", Name = Loc.F("paint.OwnNumber", number) };
        _s.OwnSkins = [.. _s.OwnSkins, own];
        Id = own.Id;
    }

    /// <summary>Picks random colours. Replaces the previous random skin, but never one made by the user.</summary>
    public void Shuffle()
    {
        var mixed = PaintMixer.Mix(_random);
        if (IsOwn && _rolled == Id)
        {
            SaveSkin(mixed with { Id = Now.Id, Name = Now.Name });
        }
        else
        {
            Add(mixed);
            Refresh();
        }

        _rolled = Id;
        Changed();
    }

    public void Remove()
    {
        if (!IsOwn) return;

        var gone = Id;
        _s.OwnSkins = [.. _s.OwnSkins.Where(o => o.Id != gone)];
        Id = PadSkin.Auto;
        Refresh();
        Changed();
    }
}
