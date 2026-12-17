// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Dualsmith.Core.Remote;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;

namespace Dualsmith.Droid;

/// <summary>Colours of the 3D model, shared with the PC. The lighting of the scene is a setting of the phone.</summary>
internal sealed class PaintPage(RemoteClient client) : Page(client)
{
    private const int LongestName = 40, SkinWidth = 104, FinishColumns = 3, Gap = 8;

    private readonly LinearLayout _skins = new(Ui.Context) { Orientation = Orientation.Horizontal };
    private readonly HorizontalScrollView _strip = new(Ui.Context) { HorizontalScrollBarEnabled = false };
    private PaintViewModel _vm = null!;
    private View _content = null!;
    private string[] _shownOwn = [];

    protected override bool IsLive => false;

    /// <summary>Lighting selection, used here and in the settings.</summary>
    public static Segment Scenes()
    {
        var s = Store.Settings;
        return Ui.Combo(
            "scene.Title", SceneViewModel.Scenes, new Setting<string>(() => s.Scene, v => s.Scene = v, Store.Save));
    }

    // The skin that matches the colour of the real controller.
    private PadSkin Real => PadSkin.Find(BodyColor.Find(Client.Pad?.BodyColor)?.Skin);

    public override View Build()
    {
        var vm = _vm = new PaintViewModel(Client.Colors, () => null, Client.EditPaint, () => Real);
        _strip.AddView(_skins);
        ShowSkins();
        Ui.Bind(vm, () =>
        {
            if (!vm.Own.Select(s => s.Id).SequenceEqual(_shownOwn))
            {
                ShowSkins();
            }
        });

        var name = Ui.Row(0, "paint.Name", out var shown, Resource.Drawable.ic_next, PromptName);
        Ui.Bind(vm, () => shown.Show(vm.Title));

        _content = Ui.Groups(
            Ui.Stack(
                _strip,
                Ui.Columns(
                    Ui.Button("paint.Random", Shuffle, icon: Resource.Drawable.ic_star),
                    Ui.ShowWhen(
                        vm,
                        () => vm.IsOwn,
                        Ui.Button("paint.Delete", Remove, icon: Resource.Drawable.ic_delete)))),
            Ui.Stack(8, Ui.WithInlineIcons(Ui.Caption("paint.Finish")), Finishes()),
            Ui.Group("paint.Colors",
                Ui.ShowWhen(vm, () => vm.IsOwn, name),
                Ui.ColorPick("paint.Shell", vm.Shell),
                Ui.ShowWhen(vm, () => vm.HasSecond, Ui.ColorPick("paint.Second", vm.Second)),
                Ui.ColorPick("paint.Center", vm.Center),
                Ui.ColorPick("common.Sticks", vm.Sticks),
                Ui.ColorPick("paint.Keys", vm.Keys),
                Ui.ColorPick("paint.Ink", vm.Ink),
                Ui.Toggle("paint.Retro", vm.IsRetro)),
            Ui.Stack(8, new Segments(Scenes()), Ui.GroupNote("paint.Note")));
        StateChanged();
        return _content;
    }

    private LinearLayout Finishes()
    {
        var rows = PaintViewModel.Finishes
            .Select(f => new PaintTile(
                _vm,
                () => Loc.T(f.Name),
                () => PaintViewModel.ApplyFinish(_vm.Now, f.Finish),
                () => _vm.Finish.Value == f.Finish,
                () => _vm.Finish.Value = f.Finish))
            .Chunk(FinishColumns)
            .Select(row => Ui.Columns(Gap, [.. row]));
        return Ui.Stack(Gap, [.. rows]);
    }

    // Custom skins come before the built-in ones.
    private void ShowSkins()
    {
        _shownOwn = [.. _vm.Own.Select(s => s.Id)];
        _skins.RemoveAllViews();
        AddSkin(PadSkin.Auto, () => Real, "settings.SameAsTheController");

        foreach (var id in _shownOwn)
        {
            AddSkin(id, () => Client.Colors.FindSkin(id));
        }

        foreach (var skin in PadSkin.All)
        {
            AddSkin(skin.Id, () => skin);
        }

        _strip.Post(ShowChosen);
    }

    private void AddSkin(string id, Func<PadSkin> skin, string? name = null)
    {
        var tile = new PaintTile(
            _vm,
            () => Loc.T(name ?? skin().Name),
            skin,
            () => _vm.Chosen.Value == id,
            () => _vm.Chosen.Value = id);
        _skins.AddView(tile, new LinearLayout.LayoutParams(Ui.Dp(SkinWidth), ViewGroup.LayoutParams.MatchParent)
        {
            LeftMargin = _skins.ChildCount > 0 ? Ui.Dp(Gap) : 0
        });
    }

    // Scrolls to the selected skin.
    private void ShowChosen()
    {
        var chosen = Enumerable.Range(0, _skins.ChildCount)
            .Select(_skins.GetChildAt)
            .OfType<PaintTile>()
            .FirstOrDefault(t => t.IsChosen);
        if (chosen != null)
        {
            _strip.SmoothScrollTo(chosen.Left - (_strip.Width - chosen.Width) / 2, 0);
        }
    }

    private void Shuffle()
    {
        _vm.Shuffle();
        ShowChosen();
    }

    private void Remove() => Ui.Confirm(
        "paint.DeleteQuestion", Loc.F("paint.DeleteText", _vm.Title), "paint.Delete", _vm.Remove);

    private void PromptName() =>
        Ui.PromptText("paint.Name", "paint.Name", _vm.Title, LongestName, name => _vm.Name.Value = name);

    public override void StateChanged()
    {
        // Disabled until the colours have arrived from the PC.
        _content.Visible(Client.KnowsColors);
        _vm.Poll();
    }
}
