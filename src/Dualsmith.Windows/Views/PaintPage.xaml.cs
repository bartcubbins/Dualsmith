// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Numerics;
using Dualsmith.Controls;
using Dualsmith.Core;
using Dualsmith.Core.Settings;
using Dualsmith.Pad3D;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Dualsmith.Views;

/// <summary>Predefined and custom skins of the 3D model.</summary>
public sealed partial class PaintPage : UserControl
{
    private static readonly byte[] Light = NoticeColors.GetReport(NoticeLight.Blue);

    private PaintViewModel Vm { get; }

    private readonly AppSettings _settings;
    private readonly DeviceContext? _demo;
    private readonly FrameLimit _limit = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private string[] _shownOwn = [];

    private DeviceContext? Shown => _demo ?? AppServices.Selected;

    /// <param name="demo">Controller of a guide. Changes are discarded in this case.</param>
    public PaintPage(DeviceContext? demo = null)
    {
        _demo = demo;
        _settings = demo == null ? AppServices.Settings.Settings : new AppSettings();
        Vm = new PaintViewModel(
            _settings,
            () => demo == null ? Shown?.Profile : null,
            demo == null ? AppServices.Settings.Save : () => { },
            () => AppServices.GetRealSkin(Shown));
        InitializeComponent();

        foreach (var (finish, name) in PaintViewModel.Finishes)
        {
            Finishes.Children.Add(new FinishTile(Vm, finish, name));
        }

        ShowTiles();
        Ui.Bind(Vm, "", () =>
        {
            if (!Vm.Own.Select(s => s.Id).SequenceEqual(_shownOwn))
            {
                ShowTiles();
            }
        });
        Sight.OnEachFrame(this, OnFrame);
    }

    // Custom skins come before the built-in ones.
    private void ShowTiles()
    {
        _shownOwn = [.. Vm.Own.Select(s => s.Id)];
        Tiles.Children.Clear();
        Tiles.Children.Add(new PaintTile(
            Vm,
            PadSkin.Auto,
            () => AppServices.GetRealSkin(Shown),
            "settings.SameAsTheController"));

        foreach (var id in _shownOwn)
        {
            Tiles.Children.Add(new PaintTile(Vm, id, () => _settings.FindSkin(id)));
        }

        foreach (var skin in PadSkin.All)
        {
            Tiles.Children.Add(new PaintTile(Vm, skin.Id, () => skin));
        }

        Tiles.Fit();
    }

    private void OnFrame(object? sender, object e)
    {
        if (!_limit.IsDue(60)) return;

        Vm.Poll();

        // Reduced movement, so that colours are easier to compare while the reflections still move.
        var turn = Floating.IsAllowed ? 0.12f * MathF.Sin((float)_clock.Elapsed.TotalSeconds * 0.45f) : 0;
        var pad = Shown?.Device;
        Pad.Update(
            Vm.Now,
            pad?.State,
            pad is { LastOutputReport: { Length: > 0 } output } ? output : Light,
            Quaternion.CreateFromAxisAngle(Vector3.UnitZ, turn));
    }

    private void Shuffle(object sender, RoutedEventArgs e) => Vm.Shuffle();

    private async void Remove(object sender, RoutedEventArgs e)
    {
        if (await this.Confirm("paint.DeleteQuestion", Loc.F("paint.DeleteText", Vm.Title), "paint.Delete"))
        {
            Vm.Remove();
        }
    }
}
